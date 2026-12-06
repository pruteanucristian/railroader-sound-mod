using System;
using System.Collections.Generic;

namespace DynamicTrackAcoustics.Core
{
    /// <summary>
    /// Per-frame orchestration: reads cars, track and camera through the adapters, detects joint / switch
    /// crossings per axle, runs the low-speed brake models, routes everything through the camera rules and the
    /// voice budgets, and sends play commands to the audio output.
    /// </summary>
    public sealed class AcousticsEngine
    {
        private sealed class BrakeTrack
        {
            public LowSpeedBrakeModel Model;
            public BrakeAudioState State;
            public Routing Routing;
            public EnvironmentEffect Environment;
            public int ClunkCount;
        }

        private readonly AcousticsSettings _s;
        private readonly ITrainSource _trains;
        private readonly ITrackInfo _track;
        private readonly ICameraSource _camera;
        private readonly ISoundBank _bank;
        private readonly IAudioOutput _output;

        private readonly AxleCrossingDetector _detector;
        private readonly VoicePool _oneShots;
        private readonly BrakeVoiceAllocator _brakeVoices;
        private readonly string[] _activeBrakeLoop;

        private readonly Dictionary<string, BrakeTrack> _brakes = new Dictionary<string, BrakeTrack>();
        private readonly Dictionary<string, CarSnapshot> _byId = new Dictionary<string, CarSnapshot>();
        private readonly HashSet<string> _live = new HashSet<string>();
        private readonly List<string> _scratchIds = new List<string>();
        private readonly List<Crossing> _crossings = new List<Crossing>();
        private readonly List<BrakeCandidate> _brakeCandidates = new List<BrakeCandidate>();

        public AcousticsEngine(AcousticsSettings settings, ITrainSource trains, ITrackInfo track, ICameraSource camera,
            ISoundBank bank, IAudioOutput output)
        {
            _s = (settings ?? new AcousticsSettings()).Normalize();
            _trains = trains;
            _track = track;
            _camera = camera;
            _bank = bank;
            _output = output;
            _detector = new AxleCrossingDetector(_s.Joints);
            _oneShots = new VoicePool(_s.MaxJointVoices);
            _brakeVoices = new BrakeVoiceAllocator(_s.MaxBrakeVoices, _s.LowSpeedBrakes.VoicePitchOffsets);
            _activeBrakeLoop = new string[_brakeVoices.Capacity];
        }

        public AcousticsSettings Settings => _s;
        /// <summary>Diagnostics: one-shots sent to the output since start.</summary>
        public int OneShotsPlayed { get; private set; }
        /// <summary>Diagnostics: one-shots dropped by the voice budget since start.</summary>
        public int OneShotsDropped { get; private set; }
        /// <summary>One-shots attenuated (or dropped as inaudible) by masking.</summary>
        public int OneShotsMasked { get; private set; }
        public int ActiveOneShotVoices => _oneShots.ActiveCount;

        /// <summary>Receives the DebugJoints lines (null = no debug output).</summary>
        public Action<string> DebugLog { get; set; }
        /// <summary>Extra text appended to every DebugJoints line (the plugin's stock clack counters).</summary>
        public Func<string> DebugExtra { get; set; }

        private int _debugLeft = -1;
        private string _debugCarId;
        private double _debugTravelM;
        private double _debugTimeS;
        private double _debugLastJointM = double.NaN;
        private double _debugLastJointS;
        private Vec3 _debugLastJointPos;
        private readonly System.Text.StringBuilder _debugClacks = new System.Text.StringBuilder();
        private int _debugClackCount;

        private static bool IsLocomotive(CarSnapshot c)
        {
            for (int i = 0; i < c.Axles.Count; i++) if (c.Axles[i].Driven) return true;
            return false;
        }

        /// <summary>
        /// DebugJoints: follow the camera car, else the nearest locomotive, else the nearest car; measure its travel
        /// (speed integrated over time) and the time.
        /// </summary>
        private void UpdateDebugCar(IReadOnlyList<CarSnapshot> cars, CameraState camera, CarSnapshot cameraCar, float dt)
        {
            if (_debugLeft < 0) _debugLeft = _s.DebugJoints && DebugLog != null ? _s.DebugJointCount : 0;
            if (_debugLeft == 0) { _debugCarId = null; return; }

            CarSnapshot best = cameraCar;
            if (best == null)
            {
                float bestD = float.MaxValue;
                bool bestLoco = false;
                for (int i = 0; i < cars.Count; i++)
                {
                    var c = cars[i];
                    if (c == null || c.Id == null || c.Axles.Count == 0) continue;
                    bool loco = IsLocomotive(c);
                    float d = Vec3.Distance(c.Position, camera.Position);
                    if ((loco && !bestLoco) || (loco == bestLoco && d < bestD)) { bestD = d; best = c; bestLoco = loco; }
                }
            }
            if (best == null) { _debugCarId = null; return; }
            if (best.Id != _debugCarId)
            {
                _debugCarId = best.Id;
                _debugTravelM = 0;
                _debugTimeS = 0;
                _debugLastJointM = double.NaN;
                _debugClacks.Clear();
                _debugClackCount = 0;
            }
            _debugTravelM += Math.Abs(best.SpeedMps) * dt;
            _debugTimeS += dt;
        }

        /// <summary>Every impact of the debug car's axles: "a{axle}@{metres since axle 0's last joint}".</summary>
        private void DebugAnyAxle(CarSnapshot car, int axleIndex, Crossing crossing)
        {
            if (_debugLeft <= 0 || car.Id != _debugCarId || double.IsNaN(_debugLastJointM)) return;
            _debugClackCount++;
            if (_debugClacks.Length > 0) _debugClacks.Append(' ');
            _debugClacks.Append('a').Append(axleIndex);
            if (crossing.Kind != CrossingKind.Joint) _debugClacks.Append(crossing.Kind.ToString()[0]);
            _debugClacks.Append('@').Append((_debugTravelM - _debugLastJointM).ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
        }

        private void DebugCrossing(CarSnapshot car, AxleSnapshot axle, int classId, JointLayout layout, JointGrid grid,
            Crossing crossing, float speedKmh)
        {
            if (_debugLeft <= 0 || car.Id != _debugCarId) return;
            _debugLeft--;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string spacing, timing;
            if (double.IsNaN(_debugLastJointM))
            {
                spacing = "first";
                timing = "";
            }
            else
            {
                double dtJoint = _debugTimeS - _debugLastJointS;
                // The game shifts the world origin as the camera moves; a jump of hundreds of metres is that, not travel.
                float straight = Vec3.Distance(axle.WorldPosition, _debugLastJointPos);
                spacing = (_debugTravelM - _debugLastJointM).ToString("F2", inv) + " m";
                timing = string.Format(inv, " ({0:F2} s x {1:F1} km/h = {2:F1} m, straight line {3}); other clacks of this car since: {4} [{5}]",
                    dtJoint, speedKmh, dtJoint * speedKmh / 3.6,
                    straight < 200f ? straight.ToString("F1", inv) + " m" : "n/a (origin shift)",
                    _debugClackCount, _debugClacks);
            }
            _debugLastJointM = _debugTravelM;
            _debugLastJointS = _debugTimeS;
            _debugLastJointPos = axle.WorldPosition;
            _debugClacks.Clear();
            _debugClackCount = 0;
            string extra = DebugExtra != null ? DebugExtra() : null;
            DebugLog(string.Format(inv,
                "joint #{0} car {1}{2} axle 0/{3}: {4} seg {5} class {6} rail {7:F1} m{8}, at {9:F2}/{10:F1} m chainage {11:F1}, {12:F1} km/h, since previous {13}{14}{15}",
                _s.DebugJointCount - _debugLeft, car.Id, IsLocomotive(car) ? " (loco)" : "", car.Axles.Count, crossing.Kind,
                axle.SegmentId, classId, layout.RailLengthM, layout.Staggered ? " staggered" : "", axle.DistanceAlongSegmentM,
                _track.GetSegmentLength(axle.SegmentId), grid.ChainageAt(axle.DistanceAlongSegmentM), speedKmh, spacing,
                timing, extra != null ? "; " + extra : ""));
        }

        public void Update(float dt)
        {
            if (dt <= 0f) return;
            _oneShots.Update(dt);

            var camera = _camera.GetState();
            var cars = _trains.GetCars() ?? (IReadOnlyList<CarSnapshot>)Array.Empty<CarSnapshot>();

            _byId.Clear();
            _live.Clear();
            for (int i = 0; i < cars.Count; i++)
            {
                var c = cars[i];
                if (c == null || c.Id == null) continue;
                _byId[c.Id] = c;
                _live.Add(c.Id);
            }

            CarSnapshot cameraCar = null;
            if (camera.Mode == CameraMode.Interior && camera.CurrentCarId != null)
                _byId.TryGetValue(camera.CurrentCarId, out cameraCar);
            UpdateDebugCar(cars, camera, cameraCar, dt);

            _brakeCandidates.Clear();
            for (int i = 0; i < cars.Count; i++)
            {
                var car = cars[i];
                if (car == null || car.Id == null) continue;
                int offset = InteriorOffset(car, cameraCar);
                ProcessAxles(car, camera, offset, cameraCar);
                ProcessBrakes(car, dt, camera, offset);
            }

            FlushOneShots(dt);
            UpdateBrakeLoops();
            Cleanup();
        }

        // Axles of the adjacent car nearest the camera's car (its near truck, or its two nearest axles); -1 = none.
        private int _nearA = -1, _nearB = -1;

        /// <summary>
        /// The near end of the adjacent car: its two axles nearest the camera's car (one for a car with fewer than four
        /// axles). Measured to the camera car's centre, which is always nearer the coupled end.
        /// </summary>
        private void FindNearEndAxles(CarSnapshot car, CarSnapshot cameraCar)
        {
            _nearA = -1; _nearB = -1;
            float dA = float.MaxValue, dB = float.MaxValue;
            for (int i = 0; i < car.Axles.Count; i++)
            {
                float d = Vec3.Distance(car.Axles[i].WorldPosition, cameraCar.Position);
                if (d < dA) { _nearB = _nearA; dB = dA; _nearA = i; dA = d; }
                else if (d < dB) { _nearB = i; dB = d; }
            }
            if (car.Axles.Count < 4) _nearB = -1;
        }

        private static int InteriorOffset(CarSnapshot car, CarSnapshot cameraCar)
        {
            if (cameraCar == null || car.TrainId == null || car.TrainId != cameraCar.TrainId) return -1;
            return Math.Abs(car.IndexInTrain - cameraCar.IndexInTrain);
        }

        private void ProcessAxles(CarSnapshot car, CameraState camera, int offset, CarSnapshot cameraCar)
        {
            int n = car.Axles.Count;
            if (n == 0) return;
            if (offset == 1 && cameraCar != null) FindNearEndAxles(car, cameraCar);
            else { _nearA = -1; _nearB = -1; }
            float speedKmh = Math.Abs(car.SpeedMps) * 3.6f;
            bool emit = speedKmh >= _s.Joints.MinSpeedKmh;
            float axleLoad = car.MassKg / n;
            int leading = car.SpeedMps >= 0f ? 0 : n - 1;

            for (int i = 0; i < n; i++)
            {
                var axle = car.Axles[i];
                if (axle.SegmentId == null) continue;

                int classId = _track.GetTrackClass(axle.SegmentId);
                var profile = _s.GetTrackClass(classId);
                var layout = JointLayout.For(_s.RegionPreset, profile, _s.Joints);
                var grid = _track.GetJointGrid(axle.SegmentId);

                _crossings.Clear();
                _detector.Update(new AxleKey(car.Id, i), axle.SegmentId, axle.DistanceAlongSegmentM,
                    _track.GetSegmentLength(axle.SegmentId), layout, grid,
                    _track.GetFeatures(axle.SegmentId), emit, _crossings);
                if (_crossings.Count == 0) continue;
                if (_debugCarId != null && car.Id == _debugCarId)
                    for (int c = 0; c < _crossings.Count; c++)
                    {
                        if (i == 0) DebugCrossing(car, axle, classId, layout, grid, _crossings[c], speedKmh);
                        else DebugAnyAxle(car, i, _crossings[c]);
                    }

                var env = StructureAcoustics.For(
                    _track.GetStructure(axle.SegmentId, axle.DistanceAlongSegmentM, axle.WorldPosition), _s.Structures);
                for (int c = 0; c < _crossings.Count; c++)
                    PlayImpact(car, axle, i == leading, profile, layout, env, _crossings[c], speedKmh, axleLoad, camera, offset,
                        i == _nearA || i == _nearB);
            }
        }

        private void PlayImpact(CarSnapshot car, AxleSnapshot axle, bool leadingAxle, TrackClassProfile profile,
            JointLayout layout, EnvironmentEffect env, Crossing crossing, float speedKmh, float axleLoadKg,
            CameraState camera, int offset, bool nearEnd)
        {
            var js = _s.Joints;
            bool high = speedKmh >= js.HighBankSpeedKmh;
            SoundCategory category = crossing.IsSwitch
                ? (high ? SoundCategory.SwitchHigh : SoundCategory.SwitchLow)
                : JointBank(speedKmh, js);
            float bankPitch = crossing.IsSwitch ? 1f : JointBankPitch(speedKmh, js);

            float loadVolume, loadPitch;
            LoadModulation.ForAxle(axleLoadKg, axle.Driven, js, out loadVolume, out loadPitch);

            float volume = profile.JointVolume * loadVolume * LoadModulation.SpeedVolume(speedKmh, js) * env.VolumeMul
                           * (1f + js.VolumeJitter * JointHash.Signed(crossing.Hash, HashSalt.Volume));
            if (layout.Staggered && crossing.Rail >= 0) volume *= js.StaggeredRailVolume;
            if (crossing.Kind == CrossingKind.Frog) volume *= js.FrogVolume;
            else if (crossing.Kind == CrossingKind.Heel) volume *= js.HeelVolume;

            float pitch = bankPitch * loadPitch * (1f + profile.PitchJitter * JointHash.Signed(crossing.Hash, HashSalt.Pitch)) * env.PitchMul;

            TryPlay(category, crossing.Hash, HashSalt.Variant, volume, pitch, axle.WorldPosition, SourceAnchor.TrackFixed,
                car.Id, env, camera, offset, nearEnd ? _s.InteriorMix.AdjacentNearEndCutFraction : 1f);

            // Rigging rattle: once per car per joint (leading axle), decided by the joint's deterministic hash.
            if (!leadingAxle || crossing.Kind == CrossingKind.Heel) return;
            if (JointHash.Unit(crossing.Hash, HashSalt.Rattle) >= profile.RattleChance) return;

            float rattleVolume = volume * js.RattleVolume;
            if (crossing.Kind == CrossingKind.Frog && crossing.Reversed) rattleVolume *= 1f + js.ReversedRattleBoost;
            TryPlay(car.IsLoaded ? SoundCategory.RattleLoaded : SoundCategory.RattleEmpty, crossing.Hash,
                HashSalt.RattleVariant, rattleVolume, loadPitch * env.PitchMul, car.Position, SourceAnchor.CarAttached,
                car.Id, env, camera, offset);
        }

        /// <summary>Joint bank for a speed: Joint_Low below MidBankSpeedKmh, Joint_Mid up to HighBankSpeedKmh, then Joint_High.</summary>
        public static SoundCategory JointBank(float speedKmh, JointSettings js)
        {
            if (speedKmh >= js.HighBankSpeedKmh) return SoundCategory.JointHigh;
            if (speedKmh >= js.MidBankSpeedKmh) return SoundCategory.JointMid;
            return SoundCategory.JointLow;
        }

        /// <summary>
        /// Playback pitch of the joint bank. Each of the two lower bands rises in steps (equal in semitones) up to its
        /// crossover, where the next band takes over:
        /// Joint_Low: LowBankPitch up to AutoPitchStartKmh, then AutoPitchSteps steps up to AutoPitchMax in the last
        /// step before MidBankSpeedKmh.
        /// Joint_Mid: MidBankPitch from MidBankSpeedKmh, then MidAutoPitchSteps steps up to MidAutoPitchMax in the
        /// last step before HighBankSpeedKmh.
        /// Joint_High: HighBankPitch.
        /// </summary>
        public static float JointBankPitch(float speedKmh, JointSettings js)
        {
            if (speedKmh >= js.HighBankSpeedKmh) return js.HighBankPitch;
            if (speedKmh >= js.MidBankSpeedKmh)
                return Stepped(speedKmh, js.MidBankSpeedKmh, js.HighBankSpeedKmh, js.MidBankPitch, js.MidAutoPitchMax,
                    js.MidAutoPitchSteps, startsAtBase: true);
            return Stepped(speedKmh, js.AutoPitchStartKmh, js.MidBankSpeedKmh, js.LowBankPitch, js.AutoPitchMax,
                js.AutoPitchSteps, startsAtBase: false);
        }

        /// <summary>
        /// Pitch in equal steps from start to end. startsAtBase: the first step is at basePitch (a band entered at its
        /// crossover); otherwise basePitch holds up to start and the first step is already above it.
        /// </summary>
        private static float Stepped(float speedKmh, float start, float end, float basePitch, float maxPitch, int steps,
            bool startsAtBase)
        {
            float span = end - start;
            if (speedKmh <= start || span <= 0f) return basePitch;
            steps = Math.Max(1, steps);
            int step = Math.Min(steps, (int)((speedKmh - start) / span * steps) + 1); // 1..steps
            double t = startsAtBase ? (steps == 1 ? 1.0 : (step - 1) / (double)(steps - 1)) : step / (double)steps;
            return basePitch * (float)Math.Pow(maxPitch / basePitch, t);
        }

        private void ProcessBrakes(CarSnapshot car, float dt, CameraState camera, int offset)
        {
            BrakeTrack bt;
            if (!_brakes.TryGetValue(car.Id, out bt))
            {
                bt = new BrakeTrack { Model = new LowSpeedBrakeModel(_s.LowSpeedBrakes, car.Id) };
                _brakes[car.Id] = bt;
            }

            float speedKmh = Math.Abs(car.SpeedMps) * 3.6f;
            bt.State = bt.Model.Update(dt, speedKmh, car.BrakeCylinderPsi, car.WheelDiameterM);
            if (!bt.State.IsAudible && !bt.State.ClunkTriggered) return;

            bt.Environment = EnvironmentForCar(car);
            bt.Routing = CameraRouter.Route(camera, SourceAnchor.CarAttached, car.Position, offset, _s);

            if (bt.State.ClunkTriggered)
            {
                uint h = JointHash.Compute(car.Id, bt.ClunkCount++, 20);
                TryPlay(SoundCategory.SettleClunk, h, HashSalt.Variant, bt.State.ClunkVolume, bt.Environment.PitchMul,
                    car.Position, SourceAnchor.CarAttached, car.Id, bt.Environment, camera, offset);
            }

            if (bt.State.IsAudible && bt.Routing.Audible)
                _brakeCandidates.Add(new BrakeCandidate(car.Id, bt.Routing.Distance));
        }

        private EnvironmentEffect EnvironmentForCar(CarSnapshot car)
        {
            if (car.Axles.Count == 0 || car.Axles[0].SegmentId == null) return EnvironmentEffect.None;
            var a = car.Axles[0];
            return StructureAcoustics.For(_track.GetStructure(a.SegmentId, a.DistanceAlongSegmentM, a.WorldPosition), _s.Structures);
        }

        private void UpdateBrakeLoops()
        {
            if (_brakeVoices.Capacity == 0) return;
            _brakeVoices.Allocate(_brakeCandidates);

            for (int slot = 0; slot < _brakeVoices.Capacity; slot++)
            {
                string id = _brakeVoices.GetOccupant(slot);
                BrakeTrack bt;
                CarSnapshot car;
                if (id == null || !_brakes.TryGetValue(id, out bt) || !_byId.TryGetValue(id, out car))
                {
                    if (_activeBrakeLoop[slot] != null) _output.StopBrakeLoop(slot);
                    _activeBrakeLoop[slot] = null;
                    continue;
                }

                float pitchOffset = 1f + _brakeVoices.GetPitchOffset(slot);
                float gain = bt.Routing.Gain * bt.Environment.VolumeMul;
                _output.SetBrakeLoop(slot, new BrakeLoopCommand
                {
                    CarId = id,
                    Position = car.Position,
                    Mix = bt.State.Mix.Scaled(gain, pitchOffset * bt.Environment.PitchMul),
                    Environment = bt.Environment,
                    Doppler = bt.Routing.Doppler,
                    SpatialBlend = bt.Routing.SpatialBlend,
                    MaxDistance = bt.Routing.MaxDistance,
                    FullVolumeDistance = bt.Routing.FullVolumeDistance
                });
                _activeBrakeLoop[slot] = id;
            }
        }

        private void TryPlay(SoundCategory category, uint hash, uint variantSalt, float volume, float pitch, Vec3 position,
            SourceAnchor anchor, string carId, EnvironmentEffect env, CameraState camera, int offset, float cutFraction = 1f)
        {
            int variants = _bank.VariantCount(category);
            if (variants <= 0) return;

            var routing = CameraRouter.Route(camera, anchor, position, offset, _s);
            if (!routing.Audible) return;
            if (camera.Mode == CameraMode.Interior && cutFraction != 1f) routing.Gain = CameraRouter.PartialCut(routing.Gain, cutFraction);
            float finalVolume = volume * routing.Gain;
            if (finalVolume < 0.001f) return;

            int variant = JointHash.Pick(hash, variantSalt, variants);
            _pending.Add(new PendingShot
            {
                Distance = routing.Distance,
                Duration = _bank.GetDurationSeconds(category, variant),
                LevelDb = PerceivedDb(finalVolume, routing),
                Request = new SoundRequest
            {
                Category = category,
                Variant = variant,
                Volume = finalVolume,
                Pitch = pitch,
                Position = position,
                Anchor = anchor,
                CarId = carId,
                Environment = env,
                Doppler = routing.Doppler,
                SpatialBlend = routing.SpatialBlend,
                MaxDistance = routing.MaxDistance,
                FullVolumeDistance = routing.FullVolumeDistance
            }
            });
        }

        private struct PendingShot
        {
            public SoundRequest Request;
            public float Distance, Duration, LevelDb;
        }

        private readonly List<PendingShot> _pending = new List<PendingShot>();
        /// <summary>Level of the current masker at the listener, dB re full scale; decays after each loud sound.</summary>
        private float _maskerDb = float.NegativeInfinity;

        /// <summary>Level at the listener in dB, including the 3D distance rolloff for spatial sounds.</summary>
        private static float PerceivedDb(float volume, Routing routing)
        {
            float rolloff = DistanceRolloff.Gain(routing.Distance, routing.FullVolumeDistance, routing.MaxDistance);
            float level = volume * (1f + routing.SpatialBlend * (rolloff - 1f));
            return level > 1e-6f ? 20f * (float)Math.Log10(level) : -120f;
        }

        /// <summary>
        /// Masking extra attenuation in dB for a sound at levelDb under a masker at maskerDb: none while the sound is
        /// within ThresholdDb of the masker, rising over the next 6 dB to the full ReductionDb.
        /// </summary>
        public static float MaskingReductionDb(float levelDb, float maskerDb, MaskingSettings m)
        {
            if (!m.Enabled || float.IsNegativeInfinity(maskerDb)) return 0f;
            float over = (maskerDb - levelDb - m.ThresholdDb) / 6f;
            if (over <= 0f) return 0f;
            return (over > 1f ? 1f : over) * m.ReductionDb;
        }

        /// <summary>
        /// Plays this frame's one-shots. Sounds of the same frame mask each other both ways; the loudest then keeps
        /// masking later sounds while its level falls 20 dB over ReleaseSeconds (forward masking).
        /// </summary>
        private void FlushOneShots(float dt)
        {
            var m = _s.Masking;
            if (!float.IsNegativeInfinity(_maskerDb))
            {
                _maskerDb -= 20f * dt / Math.Max(0.001f, m.ReleaseSeconds);
                if (_maskerDb < -120f) _maskerDb = float.NegativeInfinity;
            }
            if (_pending.Count == 0) return;

            float frameMax = float.NegativeInfinity;
            for (int i = 0; i < _pending.Count; i++)
                if (_pending[i].LevelDb > frameMax) frameMax = _pending[i].LevelDb;
            float masker = Math.Max(_maskerDb, frameMax);

            for (int i = 0; i < _pending.Count; i++)
            {
                var p = _pending[i];
                float cut = MaskingReductionDb(p.LevelDb, masker, m);
                var req = p.Request;
                if (cut > 0f)
                {
                    req.Volume *= (float)Math.Pow(10.0, -cut / 20.0);
                    OneShotsMasked++;
                    if (req.Volume < 0.001f) continue;
                }
                int voice = _oneShots.Acquire(p.Distance, p.Duration);
                if (voice < 0)
                {
                    OneShotsDropped++;
                    continue;
                }
                _output.PlayOneShot(voice, req);
                OneShotsPlayed++;
            }
            _pending.Clear();
            _maskerDb = masker;
        }

        private void Cleanup()
        {
            _detector.RetainCars(_live);
            _scratchIds.Clear();
            foreach (var id in _brakes.Keys)
                if (!_live.Contains(id)) _scratchIds.Add(id);
            for (int i = 0; i < _scratchIds.Count; i++) _brakes.Remove(_scratchIds[i]);
        }

        /// <summary>
        /// Forgets the axles' joint positions (after a rail length change), so the next frame starts fresh instead of
        /// emitting every joint between the old and the new grid.
        /// </summary>
        public void ResetTracking() => _detector.Clear();

        /// <summary>Stops all loops and forgets all state (world unload).</summary>
        public void Reset()
        {
            for (int slot = 0; slot < _activeBrakeLoop.Length; slot++)
            {
                if (_activeBrakeLoop[slot] != null) _output.StopBrakeLoop(slot);
                _activeBrakeLoop[slot] = null;
            }
            _brakeVoices.Clear();
            _oneShots.Clear();
            _detector.Clear();
            _brakes.Clear();
        }
    }
}
