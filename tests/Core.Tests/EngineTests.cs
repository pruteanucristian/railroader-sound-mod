using System.Collections.Generic;
using System.Linq;
using DynamicTrackAcoustics.Core;

namespace DynamicTrackAcoustics.Tests
{
    internal sealed class FakeTrains : ITrainSource
    {
        public readonly List<CarSnapshot> Cars = new List<CarSnapshot>();
        public IReadOnlyList<CarSnapshot> GetCars() => Cars;
    }

    internal sealed class FakeTrack : ITrackInfo
    {
        public readonly Dictionary<string, int> Classes = new Dictionary<string, int>();
        public readonly Dictionary<string, TrackFeature[]> Features = new Dictionary<string, TrackFeature[]>();
        public StructureKind Structure = StructureKind.None;

        public int GetTrackClass(string segmentId) => Classes.TryGetValue(segmentId, out var c) ? c : 0;
        public float GetSegmentLength(string segmentId) => 1000f;
        public JointGrid GetJointGrid(string segmentId) => JointGrid.Local;
        public IReadOnlyList<TrackFeature> GetFeatures(string segmentId) => Features.TryGetValue(segmentId, out var f) ? f : null;
        public StructureKind GetStructure(string segmentId, float d, Vec3 p) => Structure;
        public float Curvature;
        public float GetCurvatureDegrees(string segmentId, float d) => Curvature;
    }

    internal sealed class FakeCamera : ICameraSource
    {
        public CameraState State = new CameraState { Mode = CameraMode.Orbit, Position = Vec3.Zero };
        public CameraState GetState() => State;
    }

    internal sealed class FakeBank : ISoundBank
    {
        public int Variants = 4;
        public readonly Dictionary<SoundCategory, SampleSet> Sets = new Dictionary<SoundCategory, SampleSet>();
        public readonly Dictionary<SoundCategory, int> Counts = new Dictionary<SoundCategory, int>();
        public int VariantCount(SoundCategory category) => Counts.TryGetValue(category, out var n) ? n : Variants;
        public float GetDurationSeconds(SoundCategory category, int variant) => category == SoundCategory.Squeal ? 1f : 0.3f;
        public SampleSet GetSampleSet(SoundCategory category) =>
            Sets.TryGetValue(category, out var s) ? s : SampleSet.AllSolo(VariantCount(category));
    }

    internal sealed class FakeOutput : IAudioOutput
    {
        public readonly List<(int Voice, SoundRequest Request)> OneShots = new List<(int, SoundRequest)>();
        public readonly Dictionary<int, BrakeLoopCommand> Loops = new Dictionary<int, BrakeLoopCommand>();
        public int Stops;

        public void PlayOneShot(int voice, SoundRequest request) => OneShots.Add((voice, request));
        public readonly List<(int Voice, Vec3 Position)> Moves = new List<(int, Vec3)>();
        public void MoveOneShot(int voice, Vec3 position) => Moves.Add((voice, position));
        public void SetBrakeLoop(int slot, BrakeLoopCommand command) => Loops[slot] = command;
        public void StopBrakeLoop(int slot) { Loops.Remove(slot); Stops++; }
    }

    public static class EngineTests
    {
        private sealed class Rig
        {
            public readonly FakeTrains Trains = new FakeTrains();
            public readonly FakeTrack Track = new FakeTrack();
            public readonly FakeCamera Camera = new FakeCamera();
            public readonly FakeBank Bank = new FakeBank();
            public readonly FakeOutput Output = new FakeOutput();
            public readonly AcousticsEngine Engine;

            public Rig(AcousticsSettings settings = null)
            {
                // The engine tests are laid out on 12 m rails (unknown class -> class 3).
                settings = settings ?? new AcousticsSettings();
                settings.TrackClasses["3"].RailLengthM = 12f;
                Engine = new AcousticsEngine(settings, Trains, Track, Camera, Bank, Output);
            }
        }

        /// <summary>A 4-axle car on segment "S" with axles at front-relative offsets 0, -1.5, -10, -11.5 m.</summary>
        private static CarSnapshot Car(string id, float frontM, float speedMps, float lateral = 0f, string train = "T", int index = 0)
        {
            var c = new CarSnapshot { Id = id, TrainId = train, IndexInTrain = index, SpeedMps = speedMps, MassKg = 60000f, WheelDiameterM = 0.84f };
            Place(c, frontM, lateral);
            return c;
        }

        private static void Place(CarSnapshot c, float frontM, float lateral = 0f)
        {
            c.Axles.Clear();
            foreach (var off in new[] { 0f, -1.5f, -10f, -11.5f })
                c.Axles.Add(new AxleSnapshot { SegmentId = "S", DistanceAlongSegmentM = frontM + off, WorldPosition = new Vec3(frontM + off, 0f, lateral) });
            c.Position = new Vec3(frontM - 5.75f, 0f, lateral);
        }

        private static void Run(Rig rig, CarSnapshot car, float frontStart, float metres, float speedMps)
        {
            const float dt = 0.02f;
            int steps = (int)(metres / (speedMps * dt));
            Place(car, frontStart, car.Position.Z);
            rig.Engine.Update(dt);
            for (int i = 1; i <= steps; i++)
            {
                Place(car, frontStart + i * speedMps * dt, car.Position.Z);
                rig.Engine.Update(dt);
            }
        }

        private static readonly SoundCategory[] Impacts = { SoundCategory.JointLow, SoundCategory.JointMid, SoundCategory.JointHigh };

        [Fact]
        public static void Every_axle_clacks_on_every_joint()
        {
            var rig = new Rig();
            var car = Car("c", 20f, 10f);
            rig.Trains.Cars.Add(car);
            Run(rig, car, 20f, 20f, 10f); // axles cover [20,40] [18.5,38.5] [10,30] [8.5,28.5] on 12 m rails
            var impacts = rig.Output.OneShots.Where(o => Impacts.Contains(o.Request.Category)).ToList();
            Assert.Equal(8, impacts.Count);
            Assert.True(impacts.All(o => o.Request.Category == SoundCategory.JointMid), "36 km/h uses the mid bank");
            Assert.True(impacts.All(o => o.Request.Anchor == SourceAnchor.TrackFixed));
            Assert.True(impacts.All(o => o.Request.Doppler == 0.25f), "orbit camera hears joints with doppler 0.25");
        }

        [Fact]
        public static void Debug_log_measures_joint_spacing_and_stops_after_the_limit()
        {
            var rig = new Rig(new AcousticsSettings { DebugJoints = true, DebugJointCount = 3 });
            var lines = new List<string>();
            rig.Engine.DebugLog = lines.Add;
            rig.Engine.DebugExtra = () => "extra";
            var car = Car("c", 1f, 10f);
            rig.Trains.Cars.Add(car);
            Run(rig, car, 1f, 60f, 10f); // class 0 -> default class 3, 12 m rails: axle 0 crosses 12, 24, 36, 48, 60
            Assert.Equal(3, lines.Count);
            Assert.True(lines[0].Contains("since previous first") && lines[0].Contains("rail 12.0 m"), lines[0]);
            for (int i = 1; i < 3; i++)
            {
                const string tag = "since previous ";
                int at = lines[i].IndexOf(tag);
                Assert.True(at >= 0, lines[i]);
                string num = lines[i].Substring(at + tag.Length).Split(' ')[0];
                Assert.Near(12f, float.Parse(num, System.Globalization.CultureInfo.InvariantCulture), 0.25f, lines[i]);
            }
            Assert.True(lines[2].EndsWith("; extra"), lines[2]);
            // Between two joints of axle 0 the other three axles each hit one joint (offsets 1.5, 10, 11.5 m).
            Assert.True(lines[2].Contains("other clacks of this car since: 3 [a1@1."), lines[2]);
            Assert.True(lines[2].Contains(" s x 36.0 km/h = 12."), lines[2]);
        }

        private static List<float> PitchSteps(JointSettings js, float from, float to)
        {
            var seen = new List<float>();
            for (float v = from; v < to; v += 0.05f)
            {
                float p = AcousticsEngine.JointBankPitch(v, js);
                if (seen.Count == 0 || System.Math.Abs(p - seen[seen.Count - 1]) > 1e-6f) seen.Add(p);
            }
            return seen;
        }

        [Fact]
        public static void Masking_cuts_only_sounds_well_below_the_masker()
        {
            var m = new MaskingSettings { ThresholdDb = 10f, ReductionDb = 12f };
            Assert.Near(0f, AcousticsEngine.MaskingReductionDb(-5f, 0f, m), 1e-6f, "5 dB below: untouched");
            Assert.Near(0f, AcousticsEngine.MaskingReductionDb(-10f, 0f, m), 1e-6f, "at the threshold: untouched");
            Assert.Near(6f, AcousticsEngine.MaskingReductionDb(-13f, 0f, m), 1e-5f, "halfway into the 6 dB ramp");
            Assert.Near(12f, AcousticsEngine.MaskingReductionDb(-30f, 0f, m), 1e-6f, "full reduction");
            Assert.Near(0f, AcousticsEngine.MaskingReductionDb(-30f, float.NegativeInfinity, m), 1e-6f, "no masker");
            m.Enabled = false;
            Assert.Near(0f, AcousticsEngine.MaskingReductionDb(-30f, 0f, m), 1e-6f, "disabled");
        }

        [Fact]
        public static void Loud_joint_masks_a_quiet_one_in_the_same_frame_and_shortly_after()
        {
            var settings = new AcousticsSettings();
            settings.Masking.ReleaseSeconds = 0.1f;
            var rig = new Rig(settings);
            var near = Car("near", 23.9f, 10f, 3f, "A");
            var far = Car("far", 23.9f, 10f, 95f, "B");
            rig.Trains.Cars.Add(far); // the quiet one is processed first: masking still applies within the frame
            rig.Trains.Cars.Add(near);
            rig.Engine.Update(0.02f);
            Place(near, 24.1f, 3f);
            Place(far, 24.1f, 95f);
            rig.Engine.Update(0.02f);
            var farShots = rig.Output.OneShots.Where(o => o.Request.Position.Z == 95f && Impacts.Contains(o.Request.Category)).ToList();
            var nearShots = rig.Output.OneShots.Where(o => o.Request.Position.Z == 3f && Impacts.Contains(o.Request.Category)).ToList();
            Assert.True(farShots.Count > 0 && nearShots.Count > 0);
            Assert.True(rig.Engine.OneShotsMasked >= farShots.Count, "the distant joint is masked");
            float farMasked = farShots.Average(o => o.Request.Volume);

            // Long after the loud joint the same distant joint is heard at its full level.
            var rig2 = new Rig(settings);
            var alone = Car("far", 23.9f, 10f, 95f, "B");
            rig2.Trains.Cars.Add(alone);
            rig2.Engine.Update(0.02f);
            Place(alone, 24.1f, 95f);
            rig2.Engine.Update(0.02f);
            float farAlone = rig2.Output.OneShots.Where(o => Impacts.Contains(o.Request.Category)).Average(o => o.Request.Volume);
            Assert.Near(farAlone * 0.251f, farMasked, farAlone * 0.01f, "masked 12 dB");
            Assert.Equal(0, rig2.Engine.OneShotsMasked);
        }

        [Fact]
        public static void Three_joint_bands_switch_at_the_two_crossovers()
        {
            var js = new JointSettings { MidBankSpeedKmh = 24f, HighBankSpeedKmh = 50f };
            Assert.True(AcousticsEngine.JointBank(23.9f, js) == SoundCategory.JointLow, "below mid crossover");
            Assert.True(AcousticsEngine.JointBank(24f, js) == SoundCategory.JointMid, "at mid crossover");
            Assert.True(AcousticsEngine.JointBank(49.9f, js) == SoundCategory.JointMid, "below high crossover");
            Assert.True(AcousticsEngine.JointBank(50f, js) == SoundCategory.JointHigh, "at high crossover");
            js.MidBankSpeedKmh = 50f;
            Assert.True(AcousticsEngine.JointBank(40f, js) == SoundCategory.JointLow, "mid band can be closed");
        }

        [Fact]
        public static void Low_band_auto_pitch_rises_in_steps_up_to_the_mid_crossover()
        {
            var js = new JointSettings { AutoPitchStartKmh = 8f, MidBankSpeedKmh = 24f, HighBankSpeedKmh = 50f,
                AutoPitchSteps = 8, AutoPitchMax = 1.12f, LowBankPitch = 1f, MidBankPitch = 1.05f };
            Assert.Near(1f, AcousticsEngine.JointBankPitch(0f, js), 1e-6f);
            Assert.Near(1f, AcousticsEngine.JointBankPitch(8f, js), 1e-6f, "steady up to the auto-pitch start");
            var seen = PitchSteps(js, 8.01f, 24f);
            Assert.Equal(8, seen.Count);
            for (int i = 1; i < seen.Count; i++) Assert.True(seen[i] > seen[i - 1], "each step is higher");
            Assert.Near(1.12f, seen[7], 1e-5f, "last step reaches the max pitch");
            Assert.Near(1.05f, AcousticsEngine.JointBankPitch(24f, js), 1e-6f, "Joint_Mid starts at its own pitch");

            js.MidBankSpeedKmh = 40f; // the steps follow the crossover slider
            Assert.True(AcousticsEngine.JointBankPitch(30f, js) < 1.12f - 1e-4f);
            Assert.Near(1.12f, AcousticsEngine.JointBankPitch(39.9f, js), 1e-5f);
        }

        [Fact]
        public static void Mid_band_starts_at_its_pitch_and_rises_to_its_max_at_the_high_crossover()
        {
            var js = new JointSettings { MidBankSpeedKmh = 24f, HighBankSpeedKmh = 50f, MidBankPitch = 1.1f,
                MidAutoPitchMax = 1.25f, MidAutoPitchSteps = 6, HighBankPitch = 0.92f };
            var seen = PitchSteps(js, 24f, 50f);
            Assert.Equal(6, seen.Count);
            Assert.Near(1.1f, seen[0], 1e-6f, "first step at the mid pitch");
            for (int i = 1; i < seen.Count; i++) Assert.True(seen[i] > seen[i - 1], "each step is higher");
            Assert.Near(1.25f, seen[5], 1e-5f, "last step at the mid max");
            Assert.Near(0.92f, AcousticsEngine.JointBankPitch(50f, js), 1e-6f, "Joint_High at its own pitch");
        }
        [Fact]
        public static void Low_samples_are_pitched_up_below_the_crossover()
        {
            var rig = new Rig();
            var car = Car("c", 20f, 20f / 3.6f);
            rig.Trains.Cars.Add(car);
            Run(rig, car, 20f, 20f, 20f / 3.6f);
            var impacts = rig.Output.OneShots.Where(o => Impacts.Contains(o.Request.Category)).ToList();
            Assert.True(impacts.Count > 0);
            Assert.True(impacts.All(o => o.Request.Category == SoundCategory.JointLow), "20 km/h uses the low samples");
            Assert.True(impacts.Average(o => o.Request.Pitch) > 1.07f, "mid band is pitched up");
        }

        [Fact]
        public static void Same_joint_sounds_the_same_for_every_axle()
        {
            var rig = new Rig();
            var car = Car("c", 20f, 2f);
            rig.Trains.Cars.Add(car);
            Run(rig, car, 20f, 6f, 2f); // all four axles cross only the 24 m joint... and the 12 m joint for the rear pair
            var at24 = rig.Output.OneShots.Where(o => Vec3.Distance(o.Request.Position, new Vec3(24f, 0f, 0f)) < 0.2f).ToList();
            Assert.Equal(2, at24.Count);
            Assert.Equal(at24[0].Request.Variant, at24[1].Request.Variant);
        }

        [Fact]
        public static void Nothing_is_heard_beyond_the_cutoff()
        {
            var rig = new Rig();
            rig.Camera.State = new CameraState { Mode = CameraMode.Trackside, Position = new Vec3(0f, 0f, 500f) };
            var car = Car("c", 20f, 10f);
            rig.Trains.Cars.Add(car);
            Run(rig, car, 20f, 20f, 10f);
            Assert.Equal(0, rig.Output.OneShots.Count);
        }

        [Fact]
        public static void Interior_hears_only_its_own_train()
        {
            var rig = new Rig();
            var mine = Car("mine", 20f, 10f, 0f, "A", 0);
            var other = Car("other", 20f, 10f, 4f, "B", 0);
            rig.Trains.Cars.Add(mine);
            rig.Trains.Cars.Add(other);
            rig.Camera.State = new CameraState { Mode = CameraMode.Interior, Position = Vec3.Zero, CurrentCarId = "mine" };
            const float dt = 0.02f;
            for (int i = 0; i <= 100; i++)
            {
                Place(mine, 20f + i * 0.2f, 0f);
                Place(other, 20f + i * 0.2f, 4f);
                rig.Engine.Update(dt);
            }
            Assert.True(rig.Output.OneShots.Count > 0);
            Assert.True(rig.Output.OneShots.All(o => o.Request.CarId == "mine"));
            Assert.True(rig.Output.OneShots.All(o => o.Request.SpatialBlend == 0f), "interior mix is 2D");
        }

        [Fact]
        public static void Next_cars_near_truck_gets_a_third_of_its_cut()
        {
            Assert.Near(-3f, 20f * (float)System.Math.Log10(CameraRouter.PartialCut(0.3548f, 1f / 3f)), 0.01f, "-9 dB -> -3 dB");

            var settings = new AcousticsSettings();
            settings.Masking.Enabled = false;
            settings.Joints.AxleVolumeJitter = 0f; // compare axles at one joint level
            settings.InteriorMix.AdjacentCar1Volume = 0.3548f; // -9 dB
            var rig = new Rig(settings);
            var mine = Car("mine", 40f, 10f, 0f, "A", 0);
            var next = Car("next", 26f, 10f, 0f, "A", 1); // coupled behind: its axles 0 and 1 face my car
            rig.Trains.Cars.Add(mine);
            rig.Trains.Cars.Add(next);
            rig.Camera.State = new CameraState { Mode = CameraMode.Interior, Position = new Vec3(34f, 0f, 0f), CurrentCarId = "mine" };
            for (int i = 0; i <= 200; i++)
            {
                Place(mine, 40f + i * 0.2f, 0f);
                Place(next, 26f + i * 0.2f, 0f);
                rig.Engine.Update(0.02f);
            }
            // Joint at 48 m: every axle of the next car crosses it.
            var at48 = rig.Output.OneShots.Where(o => o.Request.CarId == "next" && Impacts.Contains(o.Request.Category)
                                                     && System.Math.Abs(o.Request.Position.X - 48f) < 0.3f).ToList();
            Assert.Equal(4, at48.Count);
            // Order of crossing: near truck (axles 0, 1) first, then the far truck.
            float near = (at48[0].Request.Volume + at48[1].Request.Volume) / 2f;
            float far = (at48[2].Request.Volume + at48[3].Request.Volume) / 2f;
            Assert.Near(6f, 20f * (float)System.Math.Log10(near / far), 0.05f, "near truck is 6 dB louder (-3 dB instead of -9 dB)");
        }

        [Fact]
        public static void Joint_budget_keeps_the_nearest_sixteen()
        {
            var rig = new Rig();
            // 30 cars side by side, far to near, all crossing the 24 m joint in the same frame.
            for (int i = 0; i < 30; i++) rig.Trains.Cars.Add(Car("c" + i, 23.9f, 10f, 90f - i * 3f, "T" + i));
            rig.Engine.Update(0.02f);
            foreach (var c in rig.Trains.Cars) Place(c, 24.1f, c.Position.Z);
            rig.Engine.Update(0.02f);

            Assert.True(rig.Output.OneShots.All(o => o.Voice >= 0 && o.Voice < 16));
            var finalPerVoice = rig.Output.OneShots.GroupBy(o => o.Voice).Select(g => g.Last().Request).ToList();
            Assert.Equal(16, finalPerVoice.Count);
            float farthestKept = finalPerVoice.Max(r => r.Position.Z);
            Assert.True(farthestKept <= 90f - 14 * 3f + 0.01f, "only the 16 nearest cars keep a voice, farthest kept z=" + farthestKept);
            // Arriving far-to-near, every nearer sound steals the farthest voice instead of being dropped.
            Assert.True(rig.Output.OneShots.Count > 16, "voices were stolen by nearer sounds");
            Assert.True(rig.Engine.ActiveOneShotVoices == 16);

            // Near-to-far: once the pool is full, farther sounds lose and are dropped.
            var rig2 = new Rig();
            for (int i = 29; i >= 0; i--) rig2.Trains.Cars.Add(Car("c" + i, 23.9f, 10f, 90f - i * 3f, "T" + i));
            rig2.Engine.Update(0.02f);
            foreach (var c in rig2.Trains.Cars) Place(c, 24.1f, c.Position.Z);
            rig2.Engine.Update(0.02f);
            Assert.Equal(16, rig2.Output.OneShots.Count);
            Assert.True(rig2.Engine.OneShotsDropped > 0, "farther sounds dropped");
        }

        [Fact]
        public static void Brake_loops_go_to_the_three_nearest_braking_cars()
        {
            var rig = new Rig();
            for (int i = 0; i < 5; i++)
            {
                var c = Car("b" + i, 50f, 2f / 3.6f, 10f + i * 10f, "T" + i);
                c.BrakeCylinderPsi = 40f;
                rig.Trains.Cars.Add(c);
            }
            for (int i = 0; i < 25; i++) rig.Engine.Update(0.02f);

            Assert.Equal(3, rig.Output.Loops.Count);
            var heard = rig.Output.Loops.Values.Select(l => l.CarId).OrderBy(x => x).ToList();
            Assert.True(heard.SequenceEqual(new[] { "b0", "b1", "b2" }));
            Assert.True(rig.Output.Loops.Values.All(l => l.Mix.TotalVolume > 0f));

            foreach (var c in rig.Trains.Cars) c.BrakeCylinderPsi = 0f;
            for (int i = 0; i < 25; i++) rig.Engine.Update(0.02f);
            Assert.Equal(0, rig.Output.Loops.Count);
            Assert.Equal(3, rig.Output.Stops);
        }

        [Fact]
        public static void Tunnel_effect_reaches_the_output()
        {
            var rig = new Rig();
            rig.Track.Structure = StructureKind.Tunnel;
            var car = Car("c", 20f, 10f);
            rig.Trains.Cars.Add(car);
            Run(rig, car, 20f, 20f, 10f);
            Assert.True(rig.Output.OneShots.Count > 0);
            Assert.True(rig.Output.OneShots.All(o => o.Request.Environment.LowPassHz == 3800f));
        }

        [Fact]
        public static void Light_track_is_louder_than_high_speed_track()
        {
            float Average(int trackClass)
            {
                var rig = new Rig();
                rig.Track.Classes["S"] = trackClass;
                var car = Car("c", 20f, 10f);
                rig.Trains.Cars.Add(car);
                Run(rig, car, 20f, 200f, 10f);
                return rig.Output.OneShots.Where(o => Impacts.Contains(o.Request.Category)).Average(o => o.Request.Volume);
            }
            Assert.True(Average(1) > Average(5) * 1.5f);
        }

        [Fact]
        public static void Frog_on_reversed_route_uses_switch_bank()
        {
            var rig = new Rig();
            rig.Track.Features["S"] = new[] { new TrackFeature(TrackFeatureKind.Frog, 30f, 1, true) };
            var car = Car("c", 25f, 3f);
            rig.Trains.Cars.Add(car);
            Run(rig, car, 25f, 6f, 3f);
            Assert.Equal(1, rig.Output.OneShots.Count(o => o.Request.Category == SoundCategory.SwitchLow));
        }

        [Fact]
        public static void No_samples_means_silence_not_errors()
        {
            var rig = new Rig();
            rig.Bank.Variants = 0;
            var car = Car("c", 20f, 10f);
            rig.Trains.Cars.Add(car);
            Run(rig, car, 20f, 20f, 10f);
            Assert.Equal(0, rig.Output.OneShots.Count);
        }
    }
}
