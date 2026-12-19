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

        /// <summary>Joint sequences: how many axles of a group have hit a joint so far.</summary>
        private struct SeqKey : IEquatable<SeqKey>
        {
            public AxleKey Group;
            public uint Joint;
            public bool Equals(SeqKey o) => Joint == o.Joint && Group.Equals(o.Group);
            public override bool Equals(object obj) => obj is SeqKey k && Equals(k);
            public override int GetHashCode() => Group.GetHashCode() * 31 + (int)Joint;
        }

        private struct SeqState
        {
            public int Hits;
            public float Time;
        }

        private sealed class SquealTruck
        {
            public float Travel;
            public long Chunk;
            public float BusyUntil;
        }

        /// <summary>A playing one-shot that rides on a truck (squeal).</summary>
        private struct Follower
        {
            public int Voice;
            public int Generation;
            public string CarId;
            public int Truck;
        }

        /// <summary>Squeal chances are rolled once per this many metres a truck travels.</summary>
        public const float SquealChunkM = 10f;
        /// <summary>A sequence forgets a joint this long after the group's last hit on it.</summary>
        private const float SequenceMemorySeconds = 20f;

        private readonly AxleGroups _groups = new AxleGroups();
        private readonly Dictionary<SeqKey, SeqState> _seq = new Dictionary<SeqKey, SeqState>();
        private readonly List<SeqKey> _seqScratch = new List<SeqKey>();
        private readonly Dictionary<AxleKey, SquealTruck> _squeal = new Dictionary<AxleKey, SquealTruck>();
        private readonly List<AxleKey> _squealScratch = new List<AxleKey>();
        /// <summary>The trucks nearest the camera this frame: only they may start a squeal.</summary>
        private readonly HashSet<AxleKey> _squealCandidates = new HashSet<AxleKey>();
        private readonly List<KeyValuePair<float, AxleKey>> _truckDistances = new List<KeyValuePair<float, AxleKey>>();
        private static readonly Comparison<KeyValuePair<float, AxleKey>> ByDistance = (a, b) => a.Key.CompareTo(b.Key);

        /// <summary>Debug sound log (null = off): one line per one-shot of the trucks nearest the camera.</summary>
        public SoundLog Log { get; set; }
        private readonly HashSet<AxleKey> _logTrucks = new HashSet<AxleKey>();
        private readonly HashSet<string> _logCars = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>What the next TryPlay is (log only): a short description and the truck it comes from (-1 = the car).</summary>
        private string _logDetail;
        private int _logTruck = -1;
        private float _nextLogHeader;
        private string _logSeq;
        private static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
        private readonly List<Follower> _followers = new List<Follower>();
        private float _time;
        private float _nextSeqCleanup;

        /// <summary>Diagnostics: squeals started since start.</summary>
        public int SquealsPlayed { get; private set; }
        /// <summary>Diagnostics: joint impacts that played a sequence sample.</summary>
        public int SequenceHits { get; private set; }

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
            _time += dt;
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
            _groups.Build(cars, _s.Sequences);
            PickNearestTrucks(cars, camera);

            _brakeCandidates.Clear();
            for (int i = 0; i < cars.Count; i++)
            {
                var car = cars[i];
                if (car == null || car.Id == null) continue;
                int offset = InteriorOffset(car, cameraCar);
                ProcessAxles(car, camera, offset, cameraCar);
                ProcessSqueal(car, dt, camera, offset);
                ProcessBrakes(car, dt, camera, offset);
            }

            FlushOneShots(dt);
            UpdateFollowers();
            UpdateBrakeLoops();
            if (Log != null && _time >= _nextLogHeader)
            {
                _nextLogHeader = _time + 0.25f;
                Log.Header = LogHeader();
            }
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
                    PlayImpact(car, i, axle, i == leading, profile, layout, env, _crossings[c], speedKmh, axleLoad, camera, offset,
                        i == _nearA || i == _nearB);
            }
        }

        private void PlayImpact(CarSnapshot car, int axleIndex, AxleSnapshot axle, bool leadingAxle, TrackClassProfile profile,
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

            // Each axle hits the joint a little differently: the sample stays the joint's, level and pitch vary per axle.
            uint axleHash = JointHash.Compute(car.Id, axleIndex, (int)(crossing.Hash & 0x7FFFFFFF));
            float axleVolume = 1f + js.AxleVolumeJitter * JointHash.Signed(axleHash, HashSalt.AxleVolume);
            volume *= axleVolume;
            pitch *= 1f + js.AxlePitchJitter * JointHash.Signed(axleHash, HashSalt.AxlePitch);

            _logSeq = null;
            int variant = crossing.IsSwitch ? -1 : SequenceVariant(category, car.Id, axleIndex, crossing.Hash);
            if (Log != null)
            {
                _logTruck = axle.Truck;
                float kind = crossing.Kind == CrossingKind.Frog ? js.FrogVolume : crossing.Kind == CrossingKind.Heel ? js.HeelVolume : 1f;
                if (layout.Staggered && crossing.Rail >= 0) kind *= js.StaggeredRailVolume;
                _logDetail = crossing.Kind.ToString().ToLowerInvariant() + (_logSeq != null ? ", " + _logSeq : variant < 0 && !crossing.IsSwitch ? ", solo" : "")
                             + (nearEnd ? ", near end" : "") + ", " + F0(speedKmh) + " km/h, " + F0(axleLoadKg / 1000f) + " t/axle"
                             + (axle.Driven ? " driven" : "")
                             + " | class " + F2(profile.JointVolume) + " x load " + F2(loadVolume) + " x speed " + F2(LoadModulation.SpeedVolume(speedKmh, js))
                             + " x joint " + F2(1f + js.VolumeJitter * JointHash.Signed(crossing.Hash, HashSalt.Volume)) + " x axle " + F2(axleVolume)
                             + (kind != 1f ? " x kind " + F2(kind) : "") + (env.VolumeMul != 1f ? " x " + env.Structure + " " + F2(env.VolumeMul) : "");
            }
            TryPlay(category, crossing.Hash, HashSalt.Variant, volume, pitch, axle.WorldPosition, SourceAnchor.TrackFixed,
                car.Id, env, camera, offset, nearEnd ? _s.InteriorMix.AdjacentNearEndCutFraction : 1f, variant);

            // Rigging rattle: once per car per joint (leading axle), decided by the joint's deterministic hash.
            if (!leadingAxle || crossing.Kind == CrossingKind.Heel) return;
            if (JointHash.Unit(crossing.Hash, HashSalt.Rattle) >= profile.RattleChance) return;

            float rattleVolume = volume * js.RattleVolume;
            if (Log != null) _logDetail = "rattle, " + crossing.Kind.ToString().ToLowerInvariant();
            if (crossing.Kind == CrossingKind.Frog && crossing.Reversed) rattleVolume *= 1f + js.ReversedRattleBoost;
            TryPlay(car.IsLoaded ? SoundCategory.RattleLoaded : SoundCategory.RattleEmpty, crossing.Hash,
                HashSalt.RattleVariant, rattleVolume, loadPitch * env.PitchMul, car.Position, SourceAnchor.CarAttached,
                car.Id, env, camera, offset);
        }

        /// <summary>
        /// Sample of a joint impact that is part of a sequence, or -1 for a solo cut. A joint plays a sequence (by its
        /// hash, Sequences.ChanceLow/Mid/High of joints) for groups of two or more axles; the n-th axle of the group to hit the joint
        /// plays the n-th sample, whichever way the train runs.
        /// </summary>
        private int SequenceVariant(SoundCategory category, string carId, int axleIndex, uint jointHash)
        {
            var set = _bank.GetSampleSet(category);
            if (set == null || !set.HasSequences) return -1;
            AxleGroup g;
            if (!_groups.TryGet(new AxleKey(carId, axleIndex), out g)) return -1;
            int main = _groups.Largest(carId);
            if (main < 2) return -1;
            var sq = _s.Sequences;
            float chance = category == SoundCategory.JointLow ? sq.ChanceLow : category == SoundCategory.JointMid ? sq.ChanceMid : sq.ChanceHigh;
            if (JointHash.Unit(jointHash, HashSalt.Sequence) >= chance) return -1;

            // One sequence per vehicle and joint, chosen for its main group (drivers, or a truck pair); its other
            // groups play from the same recording: a single axle plays a, a lone two-axle truck a, b or c, d.
            var seq = set.PickSequence(jointHash, HashSalt.SequencePick, main);
            // A two-sample sequence does not stretch over a longer group (it would play a, a, a, b): the vehicle plays solo.
            if (seq.Length < main && seq.Length < 4) return -1;
            var key = new SeqKey { Group = g.Key, Joint = jointHash };
            SeqState st;
            _seq.TryGetValue(key, out st);
            int pos = st.Hits;
            st.Hits++;
            st.Time = _time;
            _seq[key] = st;
            SequenceHits++;
            int letter;
            if (g.Size == 1) letter = 0;
            else if (g.Size == 2 && seq.Length >= 4)
            {
                // A lone two-axle truck plays a, b or c, d of a four-sample sequence, per joint and truck.
                uint groupHash = JointHash.Compute(g.Key.CarId, g.Key.Axle, (int)(jointHash & 0x7FFFFFFF));
                letter = JointHash.Pick(groupHash, HashSalt.SequenceHalf, 2) * 2 + pos % 2;
            }
            else letter = SampleSet.LetterAt(seq.Length, g.Size, pos, jointHash, HashSalt.SequenceStretch);
            if (Log != null) _logSeq = "seq " + (char)('a' + letter) + ", axle " + (pos % g.Size + 1) + " of " + g.Size;
            return seq[letter];
        }

        /// <summary>
        /// True when a point lies on the diverging route of a switch, between the switch node and the heel (from the
        /// segment's Reversed heel feature).
        /// </summary>
        public static bool OnDivergingRoute(IReadOnlyList<TrackFeature> features, float distanceM, float segmentLengthM)
        {
            if (features == null) return false;
            for (int i = 0; i < features.Count; i++)
            {
                var f = features[i];
                if (f.Kind != TrackFeatureKind.Heel || !f.Reversed) continue;
                float node = f.PositionM < segmentLengthM * 0.5f ? 0f : segmentLengthM;
                float lo = Math.Min(node, f.PositionM), hi = Math.Max(node, f.PositionM);
                if (distanceM >= lo && distanceM <= hi) return true;
            }
            return false;
        }

        /// <summary>
        /// Sorts the trucks by distance to the camera, then takes the Squeal.NearestTrucks nearest as squeal candidates
        /// (each rolls its own chance, so from a trackside camera some trucks of a passing train squeal and others do
        /// not; trucks farther away stay silent and cost no curvature lookups) and, while the sound log is open, the
        /// Log.Sources nearest as the logged sources.
        /// </summary>
        private void PickNearestTrucks(IReadOnlyList<CarSnapshot> cars, CameraState camera)
        {
            _squealCandidates.Clear();
            _logTrucks.Clear();
            _logCars.Clear();
            var q = _s.Squeal;
            int squeal = q.Enabled ? q.NearestTrucks : 0;
            int logged = Log != null ? Log.Sources : 0;
            if (squeal <= 0 && logged <= 0) return;
            _truckDistances.Clear();
            for (int i = 0; i < cars.Count; i++)
            {
                var car = cars[i];
                if (car == null || car.Id == null) continue;
                int maxTruck = -1;
                for (int a = 0; a < car.Axles.Count; a++) if (car.Axles[a].Truck > maxTruck) maxTruck = car.Axles[a].Truck;
                for (int t = 0; t <= maxTruck; t++)
                    _truckDistances.Add(new KeyValuePair<float, AxleKey>(Vec3.Distance(TruckCentre(car, t), camera.Position), new AxleKey(car.Id, t)));
            }
            _truckDistances.Sort(ByDistance);
            for (int i = 0; i < _truckDistances.Count && i < squeal; i++) _squealCandidates.Add(_truckDistances[i].Value);
            for (int i = 0; i < _truckDistances.Count && i < logged; i++)
            {
                _logTrucks.Add(_truckDistances[i].Value);
                _logCars.Add(_truckDistances[i].Value.CarId);
            }
        }

        /// <summary>
        /// Flange squeal: every SquealChunkM a truck travels in the speed band on squealing track (a tight curve, or the
        /// diverging route of a switch), it squeals with chance SquealChunkM / MeanDistanceM (times SteamMultiplier for a
        /// steam locomotive's rigid drivers), unless it is squealing already. The sound rides on the truck.
        /// </summary>
        private void ProcessSqueal(CarSnapshot car, float dt, CameraState camera, int offset)
        {
            var q = _s.Squeal;
            if (!q.Enabled) return;
            int variants = _bank.VariantCount(SoundCategory.Squeal);
            if (variants <= 0) return;

            float speedKmh = Math.Abs(car.SpeedMps) * 3.6f;
            float step = Math.Abs(car.SpeedMps) * dt;
            bool inBand = speedKmh >= q.MinSpeedKmh && speedKmh <= q.MaxSpeedKmh;

            int maxTruck = -1;
            for (int i = 0; i < car.Axles.Count; i++) if (car.Axles[i].Truck > maxTruck) maxTruck = car.Axles[i].Truck;
            for (int t = 0; t <= maxTruck; t++)
            {
                int first = -1;
                for (int i = 0; i < car.Axles.Count; i++)
                    if (car.Axles[i].Truck == t) { first = i; break; }
                if (first < 0) continue;

                var key = new AxleKey(car.Id, t);
                SquealTruck st;
                if (!_squeal.TryGetValue(key, out st))
                {
                    st = new SquealTruck();
                    _squeal[key] = st;
                }
                if (step > AxleCrossingDetector.TeleportThresholdM) { st.Travel = 0f; continue; }
                st.Travel += step;
                while (st.Travel >= SquealChunkM)
                {
                    st.Travel -= SquealChunkM;
                    st.Chunk++;
                    if (!inBand || _time < st.BusyUntil || !_squealCandidates.Contains(key)) continue;

                    var axle = car.Axles[first];
                    if (axle.SegmentId == null || !Squeals(axle, q)) continue;

                    float chance = SquealChunkM / q.MeanDistanceM * (car.RigidDrivers && t == 0 ? q.SteamMultiplier : 1f);
                    uint h = JointHash.Compute(car.Id, (int)(st.Chunk * 8 + t), 30);
                    if (JointHash.Unit(h, HashSalt.Squeal) >= chance) continue;

                    int variant = PickSolo(SoundCategory.Squeal, h, HashSalt.SquealVariant, variants);
                    st.BusyUntil = _time + _bank.GetDurationSeconds(SoundCategory.Squeal, variant);
                    var env = StructureAcoustics.For(
                        _track.GetStructure(axle.SegmentId, axle.DistanceAlongSegmentM, axle.WorldPosition), _s.Structures);
                    float pitch = (1f + q.PitchJitter * JointHash.Signed(h, HashSalt.SquealPitch)) * env.PitchMul;
                    if (Log != null)
                    {
                        float curve = _track.GetCurvatureDegrees(axle.SegmentId, axle.DistanceAlongSegmentM);
                        _logDetail = (curve >= q.MinCurveDegrees ? "curve " + curve.ToString("0.0", Inv) + "°" : "diverging route")
                                     + ", chance " + (chance * 100f).ToString("0.0", Inv) + "% per 10 m, " + F0(speedKmh) + " km/h";
                    }
                    TryPlay(SoundCategory.Squeal, h, HashSalt.SquealVariant, q.Volume * env.VolumeMul, pitch,
                        TruckCentre(car, t), SourceAnchor.CarAttached, car.Id, env, camera, offset, 1f, variant, t);
                    SquealsPlayed++;
                    break;
                }
            }
        }

        private bool Squeals(AxleSnapshot axle, SquealSettings q)
        {
            if (_track.GetCurvatureDegrees(axle.SegmentId, axle.DistanceAlongSegmentM) >= q.MinCurveDegrees) return true;
            return q.DivergingSwitches && OnDivergingRoute(_track.GetFeatures(axle.SegmentId), axle.DistanceAlongSegmentM,
                _track.GetSegmentLength(axle.SegmentId));
        }

        private static Vec3 TruckCentre(CarSnapshot car, int truck)
        {
            float x = 0f, y = 0f, z = 0f;
            int n = 0;
            for (int i = 0; i < car.Axles.Count; i++)
            {
                if (car.Axles[i].Truck != truck) continue;
                var p = car.Axles[i].WorldPosition;
                x += p.X; y += p.Y; z += p.Z;
                n++;
            }
            return n > 0 ? new Vec3(x / n, y / n, z / n) : car.Position;
        }

        /// <summary>Keeps squeals on their trucks while they play; drops those whose voice was taken.</summary>
        private void UpdateFollowers()
        {
            for (int i = _followers.Count - 1; i >= 0; i--)
            {
                var f = _followers[i];
                CarSnapshot car;
                if (!_oneShots.IsBusy(f.Voice) || _oneShots.Generation(f.Voice) != f.Generation ||
                    !_byId.TryGetValue(f.CarId, out car))
                {
                    _followers.RemoveAt(i);
                    continue;
                }
                _output.MoveOneShot(f.Voice, TruckCentre(car, f.Truck));
            }
        }

        private int PickSolo(SoundCategory category, uint hash, uint salt, int variants)
        {
            var set = _bank.GetSampleSet(category);
            if (set != null && set.Solos.Length > 0) return set.Solos[JointHash.Pick(hash, salt, set.Solos.Length)];
            return JointHash.Pick(hash, salt, variants);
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
            bt.State = bt.Model.Update(dt, speedKmh, BrakeInputPsi(car, _s.LowSpeedBrakes), car.WheelDiameterM);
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

        /// <summary>
        /// Pressure the brake model hears: the cylinder, or the hand brake turned into the cylinder pressure of the same
        /// brake force (the game counts 64 psi as force 1), whichever is stronger.
        /// </summary>
        public static float BrakeInputPsi(CarSnapshot car, LowSpeedBrakeSettings b)
        {
            float hand = car.HandbrakeForce * 64f * b.HandbrakeWeight;
            return Math.Max(car.BrakeCylinderPsi, hand);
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
            SourceAnchor anchor, string carId, EnvironmentEffect env, CameraState camera, int offset, float cutFraction = 1f,
            int variant = -1, int followTruck = -1)
        {
            string detail = _logDetail;
            int logTruck = followTruck >= 0 ? followTruck : _logTruck;
            _logDetail = null;
            _logTruck = -1;
            int variants = _bank.VariantCount(category);
            if (variants <= 0) return;

            if (variant < 0 || variant >= variants) variant = PickSolo(category, hash, variantSalt, variants);
            var routing = CameraRouter.Route(camera, anchor, position, offset, _s);
            if (camera.Mode == CameraMode.Interior && cutFraction != 1f) routing.Gain = CameraRouter.PartialCut(routing.Gain, cutFraction);
            float finalVolume = volume * routing.Gain;
            string logLine = Logged(carId, logTruck)
                ? LogLine(category, variant, carId, logTruck, finalVolume, pitch, routing.Distance, env,
                    detail != null && detail.IndexOf(" | ", StringComparison.Ordinal) >= 0 ? detail + " x mix " + F2(routing.Gain) : detail)
                : null;
            if (!routing.Audible || finalVolume < 0.001f)
            {
                if (logLine != null) Log.Add(logLine + "  -> silent (" + (routing.Audible ? "cab mix" : "out of range") + ")");
                return;
            }

            _pending.Add(new PendingShot
            {
                LogLine = logLine,
                FollowTruck = followTruck,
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

        private bool Logged(string carId, int truck) =>
            Log != null && carId != null && (truck >= 0 ? _logTrucks.Contains(new AxleKey(carId, truck)) : _logCars.Contains(carId));

        private string CarName(string carId)
        {
            CarSnapshot car;
            return _byId.TryGetValue(carId, out car) && !string.IsNullOrEmpty(car.Name) ? car.Name : carId;
        }

        private static string F0(float v) => v.ToString("0", Inv);
        private static string F2(float v) => v.ToString("0.00", Inv);

        private string LogLine(SoundCategory category, int variant, string carId, int truck, float volume, float pitch,
            float distance, EnvironmentEffect env, string detail)
        {
            var set = _bank.GetSampleSet(category);
            string db = volume > 0.0001f ? (20.0 * Math.Log10(volume)).ToString("0.0", Inv) + " dB" : "-inf";
            string where = env.Structure != StructureKind.None ? ", " + env.Structure : "";
            return _time.ToString("0.00", Inv) + "s  " + CarName(carId) + (truck >= 0 ? " T" + truck : "") + "  "
                   + category + "/" + (set != null ? set.Name(variant) : "#" + variant)
                   + "  vol " + volume.ToString("0.00", Inv) + " (" + db + (volume > 1f ? ", CLIPPED to 1.00" : "") + ")  pitch " + pitch.ToString("0.00", Inv)
                   + "  " + distance.ToString("0", Inv) + " m" + where + (detail != null ? "  [" + detail + "]" : "");
        }

        /// <summary>The logged trucks (nearest first) and the brake loops playing on their cars.</summary>
        private string LogHeader()
        {
            var sb = new System.Text.StringBuilder();
            int n = Math.Min(Log.Sources, _truckDistances.Count);
            for (int i = 0; i < n; i++)
            {
                var key = _truckDistances[i].Value;
                CarSnapshot car;
                if (!_byId.TryGetValue(key.CarId, out car)) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(i + 1).Append(". ").Append(CarName(key.CarId)).Append(" T").Append(key.Axle)
                  .Append("  ").Append(_truckDistances[i].Key.ToString("0", Inv)).Append(" m  ")
                  .Append(F0(Math.Abs(car.SpeedMps) * 3.6f)).Append(" km/h");
                for (int a = 0; a < car.Axles.Count; a++)
                {
                    var axle = car.Axles[a];
                    if (axle.Truck != key.Axle || axle.SegmentId == null) continue;
                    sb.Append("  curve ").Append(_track.GetCurvatureDegrees(axle.SegmentId, axle.DistanceAlongSegmentM).ToString("0.0", Inv)).Append('°');
                    break;
                }
                if (car.BrakeCylinderPsi > 0.05f || car.HandbrakeForce > 0.001f)
                    sb.Append("  brake ").Append(car.BrakeCylinderPsi.ToString("0", Inv)).Append(" psi")
                      .Append(car.HandbrakeForce > 0.001f ? ", hand brake " + (car.HandbrakeForce * 100f).ToString("0", Inv) + "%" : "");
            }
            for (int slot = 0; slot < _brakeVoices.Capacity; slot++)
            {
                string id = _activeBrakeLoop[slot];
                BrakeTrack bt;
                if (id == null || !_logCars.Contains(id) || !_brakes.TryGetValue(id, out bt)) continue;
                var mix = bt.State.Mix;
                if (mix.TotalVolume <= 0.001f) continue;
                sb.Append('\n').Append("   brake loop ").Append(CarName(id)).Append(": ").Append(bt.State.Phase);
                for (int l = 0; l < BrakeLayerMix.Count; l++)
                {
                    float v = mix.GetVolume((BrakeLayer)l);
                    if (v > 0.001f) sb.Append("  ").Append((BrakeLayer)l).Append(' ').Append(v.ToString("0.00", Inv));
                }
            }
            return sb.ToString();
        }

        private struct PendingShot
        {
            public SoundRequest Request;
            public float Distance, Duration, LevelDb;
            /// <summary>Truck of Request.CarId the sound rides on, or -1.</summary>
            public int FollowTruck;
            /// <summary>Sound log line (without the outcome), or null when the source is not logged.</summary>
            public string LogLine;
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
                    if (req.Volume < 0.001f)
                    {
                        if (p.LogLine != null && Log != null) Log.Add(p.LogLine + "  -> masked out");
                        continue;
                    }
                }
                int voice = _oneShots.Acquire(p.Distance, p.Duration);
                if (voice < 0)
                {
                    OneShotsDropped++;
                    if (p.LogLine != null && Log != null) Log.Add(p.LogLine + "  -> DROPPED (no free voice)");
                    continue;
                }
                if (p.LogLine != null && Log != null)
                    Log.Add(p.LogLine + (cut > 0f ? "  -> played, masked -" + cut.ToString("0.0", Inv) + " dB" : "  -> played"));
                _output.PlayOneShot(voice, req);
                OneShotsPlayed++;
                if (p.FollowTruck >= 0 && req.CarId != null)
                    _followers.Add(new Follower { Voice = voice, Generation = _oneShots.Generation(voice), CarId = req.CarId, Truck = p.FollowTruck });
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

            _squealScratch.Clear();
            foreach (var key in _squeal.Keys)
                if (!_live.Contains(key.CarId)) _squealScratch.Add(key);
            for (int i = 0; i < _squealScratch.Count; i++) _squeal.Remove(_squealScratch[i]);

            if (_time >= _nextSeqCleanup)
            {
                _nextSeqCleanup = _time + 5f;
                _seqScratch.Clear();
                foreach (var kv in _seq)
                    if (_time - kv.Value.Time > SequenceMemorySeconds) _seqScratch.Add(kv.Key);
                for (int i = 0; i < _seqScratch.Count; i++) _seq.Remove(_seqScratch[i]);
            }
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
            _seq.Clear();
            _squeal.Clear();
            _followers.Clear();
        }
    }
}
