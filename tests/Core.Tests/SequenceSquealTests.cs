using System.Collections.Generic;
using System.Linq;
using DynamicTrackAcoustics.Core;

namespace DynamicTrackAcoustics.Tests
{
    /// <summary>Joint sequences, flange squeal and hand brakes (0.3.0).</summary>
    public static class SequenceSquealTests
    {
        private sealed class Rig
        {
            public readonly FakeTrains Trains = new FakeTrains();
            public readonly FakeTrack Track = new FakeTrack();
            public readonly FakeCamera Camera = new FakeCamera();
            public readonly FakeBank Bank = new FakeBank();
            public readonly FakeOutput Output = new FakeOutput();
            public readonly AcousticsSettings Settings;
            public AcousticsEngine Engine;

            public Rig(AcousticsSettings settings = null)
            {
                Settings = settings ?? new AcousticsSettings();
                Settings.TrackClasses["3"].RailLengthM = 12f;
                Settings.Normalize();
            }

            public AcousticsEngine Start() => Engine = new AcousticsEngine(Settings, Trains, Track, Camera, Bank, Output);
        }

        /// <summary>
        /// A 4-axle car, 13 m over the couplers: trucks of two axles 1.5 m apart, outer axles 0.75 m from the ends, so
        /// the facing axles of two coupled cars are 1.5 m apart. Place() lays it out, reversed or not.
        /// </summary>
        private static CarSnapshot Car(string id, int index) =>
            new CarSnapshot { Id = id, TrainId = "T", IndexInTrain = index, MassKg = 60000f, WheelDiameterM = 0.84f };

        private static readonly float[] Offsets = { -0.75f, -2.25f, -10.75f, -12.25f };

        /// <summary>Puts car k of a train whose front coupler is at headM; every car runs at speed.</summary>
        private static void Place(CarSnapshot c, float headM, float speedMps, bool reversed)
        {
            float front = headM - c.IndexInTrain * 13f;
            c.Axles.Clear();
            for (int i = 0; i < 4; i++)
            {
                float off = Offsets[reversed ? 3 - i : i];
                c.Axles.Add(new AxleSnapshot
                {
                    SegmentId = "S", DistanceAlongSegmentM = front + off, WorldPosition = new Vec3(front + off, 0f, 0f),
                    Truck = (reversed ? 3 - i : i) < 2 ? 0 : 1
                });
            }
            c.Position = new Vec3(front - 6.5f, 0f, 0f);
            c.SpeedMps = reversed ? -speedMps : speedMps;
        }

        private static void Run(Rig rig, float headStart, float metres, float speedMps, params bool[] reversed)
        {
            const float dt = 0.02f;
            int steps = (int)(metres / (System.Math.Abs(speedMps) * dt));
            for (int i = 0; i <= steps; i++)
            {
                float head = headStart + i * speedMps * dt;
                for (int c = 0; c < rig.Trains.Cars.Count; c++) Place(rig.Trains.Cars[c], head, System.Math.Abs(speedMps), reversed.Length > c && reversed[c]);
                rig.Engine.Update(dt);
            }
        }

        [Fact]
        public static void Sample_names_make_sequences_and_solos()
        {
            var set = SampleSet.FromNames(new[] { "low_clank", "x_a", "x_b", "y_a", "y_b", "y_c", "y_d", "solo_spd2", "z_b" });
            Assert.Equal(2, set.Sequences.Count);
            Assert.Equal("1,2", string.Join(",", set.Sequences[0]));
            Assert.Equal("3,4,5,6", string.Join(",", set.Sequences[1]));
            Assert.Equal("0,7,8", string.Join(",", set.Solos), "z_b without z_a stays solo");
            Assert.Equal(4, set.PickSequence(123u, 7u, 4).Length, "a group of four gets the four-sample sequence");
            Assert.Equal(2, set.PickSequence(123u, 7u, 2).Length);
            Assert.True(set.PickSequence(123u, 7u, 3) != null, "no exact match: any sequence");
            Assert.True(SampleSet.AllSolo(3).PickSequence(1u, 7u, 4) == null, "no sequences: none");
        }

        [Fact]
        public static void Coupled_ends_pair_up_and_lone_trucks_stay_alone()
        {
            var s = new SequenceSettings();
            foreach (bool rev in new[] { false, true })
            {
                var a = Car("a", 0);
                var b = Car("b", 1);
                Place(a, 100f, 0f, false);
                Place(b, 100f, 0f, rev);
                var groups = new AxleGroups();
                groups.Build(new[] { a, b }, s);
                Assert.True(groups.TryGet(new AxleKey("a", 0), out var g0));
                Assert.Equal(2, g0.Size, "front truck of the first car is alone");
                Assert.True(groups.TryGet(new AxleKey("a", 2), out var g1));
                Assert.True(groups.TryGet(new AxleKey("b", rev ? 3 : 0), out var g2));
                Assert.Equal(4, g1.Size, "coupled ends pair up (reversed " + rev + ")");
                Assert.True(g1.Key.Equals(g2.Key), "both trucks of the coupled ends are one group");
                Assert.True(groups.TryGet(new AxleKey("b", rev ? 0 : 3), out var g3));
                Assert.Equal(2, g3.Size);
            }
        }

        /// <summary>Steam locomotive: a 2-axle pony truck, a rigid group of drivers 1.9 m apart, a 1-axle trailing truck.</summary>
        private static CarSnapshot Steam(string id, int drivers, float x = 100f)
        {
            var c = new CarSnapshot { Id = id, TrainId = id, RigidDrivers = true, MassKg = 100000f, WheelDiameterM = 1.5f,
                SpeedMps = 10f, Position = new Vec3(x - 8f, 0f, 0f) };
            void Add(float back, int truck) => c.Axles.Add(new AxleSnapshot
                { SegmentId = "S", DistanceAlongSegmentM = x - back, WorldPosition = new Vec3(x - back, 0f, 0f), Truck = truck });
            Add(0f, -1);
            Add(2f, -1);
            for (int k = 0; k < drivers; k++) Add(4.6f + 1.9f * k, 0);
            Add(4.6f + 1.9f * drivers + 1.2f, -1);
            return c;
        }

        [Fact]
        public static void Steam_drivers_are_one_group_and_the_pony_truck_another()
        {
            for (int drivers = 3; drivers <= 5; drivers++)
            {
                var groups = new AxleGroups();
                groups.Build(new[] { Steam("loco", drivers) }, new SequenceSettings { PairMaxGapM = 6f });
                Assert.True(groups.TryGet(new AxleKey("loco", 2), out var d));
                Assert.Equal(drivers, d.Size, "all drivers form one group, never paired with the pony truck");
                Assert.True(groups.TryGet(new AxleKey("loco", 0), out var pony));
                Assert.Equal(2, pony.Size, "pony truck alone");
                Assert.True(groups.TryGet(new AxleKey("loco", 2 + drivers), out var trailing));
                Assert.Equal(1, trailing.Size, "single trailing axle plays solo");
            }
        }

        [Fact]
        public static void Long_groups_stretch_the_sequence_in_the_middle()
        {
            string Letters(int length, int size, uint hash)
            {
                var sb = new System.Text.StringBuilder();
                for (int p = 0; p < size; p++) sb.Append((char)('a' + SampleSet.LetterAt(length, size, p, hash, HashSalt.SequenceStretch)));
                return sb.ToString();
            }
            Assert.Equal("abc", Letters(4, 3, 1u));
            Assert.Equal("abcd", Letters(4, 4, 1u));
            var seen = new HashSet<string>();
            for (uint h = 0; h < 200; h++)
            {
                string five = Letters(4, 5, h);
                Assert.True(five == "abbcd" || five == "abccd", "five axles: " + five);
                seen.Add(five);
            }
            Assert.Equal(2, seen.Count, "both stretches occur");

            var set = SampleSet.FromNames(new[] { "x_a", "x_b", "y_a", "y_b", "y_c", "y_d" });
            Assert.Equal(4, set.PickSequence(5u, 1u, 3).Length, "three axles take a four-sample sequence, cut short");
            Assert.Equal(4, set.PickSequence(5u, 1u, 5).Length, "five axles stretch the longest sequence");
            for (uint h = 0; h < 50; h++)
                Assert.True(set.PickSequence(h, 1u, 2).Length != 3, "two axles take a two- or four-sample sequence");
            var onlyPairs = SampleSet.FromNames(new[] { "p_a", "p_b", "q_a", "q_b" });
            Assert.True(onlyPairs.PickSequence(5u, 1u, 5).Length == 2, "only two-sample sequences: the engine plays solo then");
        }

        [Fact]
        public static void Lone_truck_plays_one_half_of_a_four_sample_sequence()
        {
            var rig = SequenceRig(1f);
            rig.Settings.Sequences.PairMaxGapM = 0f; // no pairs: every truck alone
            Run(rig, 60f, 40f, 10f);
            var hits = rig.Output.OneShots.Where(o => o.Request.Category == SoundCategory.JointMid).Select(o => o.Request.Variant).ToList();
            Assert.True(hits.Count > 0, "joints played");
            Assert.True(hits.All(v => v >= 2), "only sequence samples");
            Assert.True(hits.Contains(2) || hits.Contains(4), "a or c leads a truck");
        }

        [Fact]
        public static void Two_sample_sequences_do_not_stretch_over_steam_drivers()
        {
            var rig = new Rig(new AcousticsSettings { Sequences = new SequenceSettings { ChanceLow = 1f, ChanceMid = 1f } });
            rig.Bank.Variants = 3;
            rig.Bank.Sets[SoundCategory.JointMid] = SampleSet.FromNames(new[] { "solo1", "s_a", "s_b" });
            rig.Start();
            var loco = Steam("loco", 5);
            rig.Trains.Cars.Add(loco);
            for (int i = 0; i < 200; i++)
            {
                var moved = Steam("loco", 5, 100f + i * 0.2f);
                loco.Axles.Clear();
                loco.Axles.AddRange(moved.Axles);
                loco.Position = moved.Position;
                rig.Engine.Update(0.02f);
            }
            var drivers = rig.Output.OneShots.Where(o => o.Request.Category == SoundCategory.JointMid).ToList();
            Assert.True(drivers.Count > 0, "joints played");
            Assert.True(drivers.All(o => o.Request.Variant == 0), "a 5-axle group with only a two-sample sequence plays solo");
        }

        [Fact]
        public static void Every_axle_of_a_vehicle_plays_from_its_one_sequence()
        {
            var rig = new Rig(new AcousticsSettings { Sequences = new SequenceSettings { ChanceMid = 1f } });
            rig.Bank.Variants = 8;
            rig.Bank.Sets[SoundCategory.JointMid] = SampleSet.FromNames(new[] { "solo1", "solo2", "s_a", "s_b", "s_c", "s_d", "t_a", "t_b" });
            rig.Start();
            var loco = Steam("loco", 4); // 2-axle pony truck, 4 drivers, 1 trailing axle
            rig.Trains.Cars.Add(loco);
            for (int i = 0; i < 1000; i++)
            {
                var moved = Steam("loco", 4, 20f + i * 0.1f);
                loco.Axles.Clear();
                loco.Axles.AddRange(moved.Axles);
                loco.Position = moved.Position;
                rig.Engine.Update(0.02f);
            }
            var hits = rig.Output.OneShots.Where(o => o.Request.Category == SoundCategory.JointMid).Select(o => o.Request.Variant).ToList();
            Assert.True(hits.Count >= 7, "a joint crossed by all seven axles: " + hits.Count);
            Assert.True(hits.All(v => v >= 2 && v <= 5), "pony, drivers and trailing axle all play the drivers' four-sample sequence: "
                + string.Join(",", hits));
            Assert.True(hits.Count(v => v == 2) > hits.Count(v => v == 5), "a is played by drivers, pony truck halves and the single axle");
        }

        private static Rig SequenceRig(float chance)
        {
            var rig = new Rig(new AcousticsSettings { Sequences = new SequenceSettings { ChanceMid = chance } });
            rig.Bank.Variants = 6;
            // variants 0, 1 solo; 2-5 one four-sample sequence (JointMid at 36 km/h)
            rig.Bank.Sets[SoundCategory.JointMid] = SampleSet.FromNames(new[] { "solo1", "solo2", "s_a", "s_b", "s_c", "s_d" });
            rig.Start();
            rig.Trains.Cars.Add(Car("a", 0));
            rig.Trains.Cars.Add(Car("b", 1));
            return rig;
        }

        [Fact]
        public static void A_pair_plays_a_to_d_in_the_order_its_axles_hit_the_joint()
        {
            foreach (float dir in new[] { 1f, -1f })
            {
                var rig = SequenceRig(1f);
                // Joint at 36 m (12 m rails): the train crosses it head first, or tail first when backing.
                Run(rig, dir > 0 ? 30f : 70f, 40f, 10f * dir);
                var mid = rig.Output.OneShots.Where(o => o.Request.Category == SoundCategory.JointMid).ToList();
                Assert.True(mid.Count > 0, "joints played");
                Assert.True(mid.All(o => o.Request.Variant >= 2), "a chance of 1 plays only sequences for trucks and pairs");
                // The pair (a's rear truck + b's front truck) hits joint 36 m: its four impacts in time order.
                var pair = rig.Output.OneShots
                    .Where(o => o.Request.Category == SoundCategory.JointMid && System.Math.Abs(o.Request.Position.X - 36f) < 0.3f)
                    .Select(o => o.Request.Variant).ToList();
                Assert.Equal(8, pair.Count, "eight axles cross the joint at 36 m");
                string order = string.Join(",", pair);
                Assert.True(order.Contains("2,3,4,5"), "the pair plays a, b, c, d (dir " + dir + "): " + order);
            }
        }

        [Fact]
        public static void Sequence_chance_zero_plays_only_solos()
        {
            var rig = SequenceRig(0f);
            Run(rig, 30f, 40f, 10f);
            var mid = rig.Output.OneShots.Where(o => o.Request.Category == SoundCategory.JointMid).ToList();
            Assert.True(mid.Count > 0);
            Assert.True(mid.All(o => o.Request.Variant < 2), "solos only");
        }

        private static Rig SquealRig(float curvature, float meanDistance = 10f)
        {
            var rig = new Rig(new AcousticsSettings { Squeal = new SquealSettings { MeanDistanceM = meanDistance } });
            rig.Track.Curvature = curvature;
            rig.Start();
            rig.Trains.Cars.Add(Car("a", 0));
            return rig;
        }

        [Fact]
        public static void Trucks_squeal_in_tight_curves_and_the_sound_rides_on_the_truck()
        {
            var rig = SquealRig(10f);
            Run(rig, 30f, 15f, 10f); // 36 km/h, inside 15-30 mph: one 10 m chunk
            var sq = rig.Output.OneShots.Where(o => o.Request.Category == SoundCategory.Squeal).ToList();
            Assert.Equal(2, sq.Count, "each truck squeals once in its first 10 m (chance 1)");
            Assert.True(sq.All(o => o.Request.Anchor == SourceAnchor.CarAttached));
            Assert.True(rig.Output.Moves.Count > 0, "playing squeals follow their truck");
            Assert.Equal(2, rig.Engine.SquealsPlayed);
        }

        [Fact]
        public static void Only_the_trucks_nearest_the_camera_squeal()
        {
            var rig = new Rig(new AcousticsSettings { Squeal = new SquealSettings { MeanDistanceM = 10f } });
            rig.Track.Curvature = 10f;
            rig.Start();
            for (int i = 0; i < 4; i++) rig.Trains.Cars.Add(Car("c" + i, i)); // 8 trucks; camera at x = 0, behind the train
            Run(rig, 60f, 15f, 10f);
            var sq = rig.Output.OneShots.Where(o => o.Request.Category == SoundCategory.Squeal).ToList();
            Assert.Equal(4, sq.Count, "chance 1: exactly the four nearest trucks squeal");
            Assert.Equal("c2,c3", string.Join(",", sq.Select(o => o.Request.CarId).Distinct().OrderBy(id => id)),
                "the two rear cars are nearest the camera");
        }

        [Fact]
        public static void Sound_log_names_the_files_of_the_nearest_trucks_only()
        {
            var rig = new Rig(new AcousticsSettings { Squeal = new SquealSettings { MeanDistanceM = 10f } });
            rig.Track.Curvature = 10f;
            rig.Start();
            for (int i = 0; i < 4; i++) rig.Trains.Cars.Add(Car("c" + i, i));
            var log = new SoundLog { Sources = 2 };
            rig.Engine.Log = log;
            Run(rig, 60f, 15f, 10f);
            string text = log.Text(1000);
            Assert.True(log.Count > 0, "lines were logged");
            Assert.True(text.Contains("Squeal/") && text.Contains("curve 10.0"), "squeal lines name the file and the reason: " + text);
            Assert.True(text.Contains("c3 T") && !text.Contains("c0 T") && !text.Contains("c1 T"), "only the two nearest trucks (the rear car) are logged");
            Assert.True(log.Header.StartsWith("1. c3"), "header lists the nearest truck first: " + log.Header);

            int before = log.Count;
            rig.Engine.Log = null;
            Run(rig, 120f, 15f, 10f);
            Assert.Equal(before, log.Count, "nothing is logged while the log is off");
        }

        [Fact]
        public static void No_squeal_on_gentle_curves_or_outside_the_speed_band()
        {
            var rig = SquealRig(5f);
            Run(rig, 30f, 40f, 10f);
            Assert.Equal(0, rig.Output.OneShots.Count(o => o.Request.Category == SoundCategory.Squeal), "5 degrees < 8");

            rig = SquealRig(10f);
            Run(rig, 30f, 40f, 5f); // 18 km/h
            Assert.Equal(0, rig.Output.OneShots.Count(o => o.Request.Category == SoundCategory.Squeal), "below 15 mph");
        }

        [Fact]
        public static void Steam_drivers_use_the_steam_multiplier()
        {
            var rig = new Rig(new AcousticsSettings { Squeal = new SquealSettings { MeanDistanceM = 10f, SteamMultiplier = 0f } });
            rig.Track.Curvature = 12f;
            rig.Start();
            var loco = Car("loco", 0);
            loco.RigidDrivers = true;
            rig.Trains.Cars.Add(loco);
            Run(rig, 30f, 15f, 10f);
            var sq = rig.Output.OneShots.Where(o => o.Request.Category == SoundCategory.Squeal).ToList();
            Assert.Equal(1, sq.Count, "multiplier 0 silences the drivers (truck 0); the other truck still squeals");
        }

        [Fact]
        public static void Diverging_route_runs_from_the_node_to_the_heel()
        {
            var f = new[]
            {
                new TrackFeature(TrackFeatureKind.Frog, 20f, 0, true),
                new TrackFeature(TrackFeatureKind.Heel, 21.5f, 1, true)
            };
            Assert.True(AcousticsEngine.OnDivergingRoute(f, 5f, 100f));
            Assert.True(AcousticsEngine.OnDivergingRoute(f, 21.5f, 100f));
            Assert.False(AcousticsEngine.OnDivergingRoute(f, 30f, 100f));
            var normal = new[] { new TrackFeature(TrackFeatureKind.Heel, 21.5f, 1, false) };
            Assert.False(AcousticsEngine.OnDivergingRoute(normal, 5f, 100f), "the straight route does not squeal");
            var atEnd = new[] { new TrackFeature(TrackFeatureKind.Heel, 78.5f, 3, true) };
            Assert.True(AcousticsEngine.OnDivergingRoute(atEnd, 90f, 100f), "switch at the B end");
        }

        [Fact]
        public static void Hand_brake_counts_as_the_cylinder_pressure_of_the_same_force()
        {
            var b = new LowSpeedBrakeSettings();
            var car = new CarSnapshot { BrakeCylinderPsi = 10f, HandbrakeForce = 0.5f };
            Assert.Near(32f, AcousticsEngine.BrakeInputPsi(car, b), 0.001f);
            car.HandbrakeForce = 0.1f;
            Assert.Near(10f, AcousticsEngine.BrakeInputPsi(car, b), 0.001f, "the stronger of the two");
            b.HandbrakeWeight = 0f;
            car.HandbrakeForce = 2f;
            Assert.Near(10f, AcousticsEngine.BrakeInputPsi(car, b), 0.001f, "weight 0 silences hand brakes");
        }

        [Fact]
        public static void A_car_dragged_with_its_hand_brake_on_plays_the_brake_loops()
        {
            foreach (float hand in new[] { 0f, 2f })
            {
                var rig = new Rig();
                rig.Start();
                var car = Car("a", 0);
                car.HandbrakeForce = hand;
                rig.Trains.Cars.Add(car);
                Run(rig, 10f, 6f, 2f); // 7.2 km/h for 3 s
                Assert.Equal(hand > 0f, rig.Output.Loops.Count > 0, "hand brake " + hand);
            }
        }
    }
}
