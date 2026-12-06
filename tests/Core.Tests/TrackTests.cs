using System.Collections.Generic;
using System.Linq;
using DynamicTrackAcoustics.Core;

namespace DynamicTrackAcoustics.Tests
{
    public static class TrackTests
    {
        private static readonly JointLayout Eu12 = new JointLayout(12f, false);

        private static List<Crossing> Drive(AxleCrossingDetector d, string seg, float from, float to, float step,
            float segLen, JointLayout layout, IReadOnlyList<TrackFeature> features = null, string car = "car", int axle = 0)
        {
            var output = new List<Crossing>();
            var key = new AxleKey(car, axle);
            d.Update(key, seg, from, segLen, layout, features, true, output);
            float dir = to > from ? 1f : -1f;
            float pos = from;
            while ((to - pos) * dir > 1e-4f)
            {
                pos += dir * step;
                if ((pos - to) * dir > 0f) pos = to;
                d.Update(key, seg, pos, segLen, layout, features, true, output);
            }
            return output;
        }

        [Fact]
        public static void Eu_forward_crosses_each_joint_once()
        {
            var c = Drive(new AxleCrossingDetector(new JointSettings()), "S", 0.5f, 30f, 0.5f, 100f, Eu12);
            Assert.Equal(2, c.Count);
            Assert.Equal(1, c[0].Index);
            Assert.Equal(2, c[1].Index);
            Assert.True(c.All(x => x.Kind == CrossingKind.Joint && x.Rail == -1));
        }

        [Fact]
        public static void Eu_backward_crosses_same_joints_in_reverse_order()
        {
            var c = Drive(new AxleCrossingDetector(new JointSettings()), "S", 30f, 0.5f, 0.5f, 100f, Eu12);
            Assert.Equal(2, c.Count);
            Assert.Equal(2, c[0].Index);
            Assert.Equal(1, c[1].Index);
        }

        [Fact]
        public static void Large_step_reports_all_crossed_joints()
        {
            var c = Drive(new AxleCrossingDetector(new JointSettings()), "S", 0.5f, 30f, 40f, 100f, Eu12);
            Assert.Equal(2, c.Count);
        }

        [Fact]
        public static void Crossings_per_frame_are_capped()
        {
            var c = Drive(new AxleCrossingDetector(new JointSettings { MaxCrossingsPerFrame = 2 }), "S", 0.5f, 45f, 45f,
                100f, new JointLayout(9f, false));
            Assert.Equal(2, c.Count);
        }

        [Fact]
        public static void Us_staggered_joints_hit_both_rails_half_a_rail_apart()
        {
            var c = Drive(new AxleCrossingDetector(new JointSettings()), "S", 0.5f, 30f, 0.5f, 100f,
                new JointLayout(11.8872f, true));
            Assert.Equal(5, c.Count);
            Assert.Equal(2, c.Count(x => x.Rail == 0));
            Assert.Equal(3, c.Count(x => x.Rail == 1));
            Assert.Equal(1, c[0].Rail, "first impact is the half-offset rail at 5.94 m");
        }

        [Fact]
        public static void Joint_too_close_to_segment_end_is_left_to_the_boundary()
        {
            var c = Drive(new AxleCrossingDetector(new JointSettings { JointAtSegmentBoundaries = true }), "S", 0.5f, 24.4f,
                0.5f, 24.5f, Eu12);
            Assert.Equal(1, c.Count);
            Assert.Equal(1, c[0].Index);
        }

        [Fact]
        public static void Segment_boundary_is_a_joint_with_direction_independent_hash()
        {
            var a = new AxleCrossingDetector(new JointSettings { JointAtSegmentBoundaries = true });
            var outA = new List<Crossing>();
            a.Update(new AxleKey("c", 0), "A", 99f, 100f, Eu12, null, true, outA);
            a.Update(new AxleKey("c", 0), "B", 0.2f, 100f, Eu12, null, true, outA);

            var b = new AxleCrossingDetector(new JointSettings { JointAtSegmentBoundaries = true });
            var outB = new List<Crossing>();
            b.Update(new AxleKey("c", 0), "B", 0.2f, 100f, Eu12, null, true, outB);
            b.Update(new AxleKey("c", 0), "A", 99f, 100f, Eu12, null, true, outB);

            Assert.Equal(1, outA.Count);
            Assert.Equal(CrossingKind.SegmentBoundary, outA[0].Kind);
            Assert.Equal(outA[0].Hash, outB[0].Hash);
        }

        [Fact]
        public static void Boundary_joints_can_be_disabled()
        {
            var d = new AxleCrossingDetector(new JointSettings { JointAtSegmentBoundaries = false });
            var output = new List<Crossing>();
            d.Update(new AxleKey("c", 0), "A", 99f, 100f, Eu12, null, true, output);
            d.Update(new AxleKey("c", 0), "B", 0.2f, 100f, Eu12, null, true, output);
            Assert.Equal(0, output.Count);
        }

        /// <summary>Drives one axle over consecutive short segments and returns the chainage of every joint heard.</summary>
        private static List<double> JointsOverSegments(float railLength, params (string id, float len, JointGrid grid)[] segs)
        {
            var d = new AxleCrossingDetector(new JointSettings());
            var layout = new JointLayout(railLength, false);
            var key = new AxleKey("c", 0);
            var heard = new List<double>();
            var output = new List<Crossing>();
            foreach (var s in segs)
            {
                // Travel direction along the line = increasing chainage; along the segment it depends on the grid.
                for (float x = 0.05f; x < s.len; x += 0.1f)
                {
                    float dist = s.grid.Direction > 0 ? x : s.len - x;
                    output.Clear();
                    d.Update(key, s.id, dist, s.len, layout, s.grid, null, true, output);
                    foreach (var c in output) heard.Add(s.grid.ChainageAt(dist));
                }
            }
            return heard;
        }

        [Fact]
        public static void Joint_spacing_follows_rail_length_over_short_segments()
        {
            // 7 m segments, two of them laid end to end the other way round: joints must still come every rail length.
            var segs = new[]
            {
                ("A", 7f, new JointGrid(0, 1)), ("B", 7f, new JointGrid(14, -1)), ("C", 7f, new JointGrid(14, 1)),
                ("D", 7f, new JointGrid(28, -1)), ("E", 7f, new JointGrid(28, 1)), ("F", 7f, new JointGrid(42, -1))
            };
            foreach (float rail in new[] { 10.5f, 18f })
            {
                var heard = JointsOverSegments(rail, segs);
                int expected = (int)(41.9f / rail); // the axle stops just short of 42 m
                Assert.Equal(expected, heard.Count, rail + " m rails over 42 m");
                for (int i = 0; i < heard.Count; i++)
                    Assert.Near((float)((i + 1) * rail), (float)heard[i], 0.15f, "joint " + i + " for " + rail + " m rails");
            }
        }

        [Fact]
        public static void Teleport_makes_no_sound()
        {
            var c = Drive(new AxleCrossingDetector(new JointSettings()), "S", 0.5f, 80f, 80f, 100f, Eu12);
            Assert.Equal(0, c.Count);
        }

        [Fact]
        public static void Not_emitting_still_tracks_position()
        {
            var d = new AxleCrossingDetector(new JointSettings());
            var output = new List<Crossing>();
            var key = new AxleKey("c", 0);
            d.Update(key, "S", 0.5f, 100f, Eu12, null, false, output);
            d.Update(key, "S", 13f, 100f, Eu12, null, false, output); // crosses 12 silently
            d.Update(key, "S", 25f, 100f, Eu12, null, true, output);  // crosses 24 only
            Assert.Equal(1, output.Count);
            Assert.Equal(2, output[0].Index);
        }

        [Fact]
        public static void Frog_and_heel_are_detected_in_both_directions()
        {
            var features = new[]
            {
                new TrackFeature(TrackFeatureKind.Frog, 40f, 1, true),
                new TrackFeature(TrackFeatureKind.Heel, 45f, 2, true)
            };
            var fwd = Drive(new AxleCrossingDetector(new JointSettings()), "S", 37f, 47f, 0.5f, 100f, Eu12, features);
            var frog = fwd.Single(x => x.Kind == CrossingKind.Frog);
            Assert.True(frog.Reversed);
            Assert.Equal(1, fwd.Count(x => x.Kind == CrossingKind.Heel));

            var back = Drive(new AxleCrossingDetector(new JointSettings()), "S", 47f, 37f, 0.5f, 100f, Eu12, features);
            Assert.Equal(1, back.Count(x => x.Kind == CrossingKind.Frog));
            Assert.Equal(frog.Hash, back.Single(x => x.Kind == CrossingKind.Frog).Hash);
        }

        [Fact]
        public static void Every_axle_gets_the_same_hash_for_the_same_joint()
        {
            var d = new AxleCrossingDetector(new JointSettings());
            var a0 = Drive(d, "S", 10f, 14f, 0.5f, 100f, Eu12, null, "car", 0);
            var a1 = Drive(d, "S", 10f, 14f, 0.5f, 100f, Eu12, null, "car", 1);
            var other = Drive(d, "S", 10f, 14f, 0.5f, 100f, Eu12, null, "other", 0);
            Assert.Equal(a0[0].Hash, a1[0].Hash);
            Assert.Equal(a0[0].Hash, other[0].Hash);
        }

        [Fact]
        public static void Retain_cars_forgets_removed_cars()
        {
            var d = new AxleCrossingDetector(new JointSettings());
            Drive(d, "S", 1f, 2f, 1f, 100f, Eu12, null, "a");
            Drive(d, "S", 1f, 2f, 1f, 100f, Eu12, null, "b");
            d.RetainCars(new HashSet<string> { "a" });
            Assert.Equal(1, d.TrackedAxles);
        }

        [Fact]
        public static void Layout_eu_uses_class_rail_length_us_uses_39ft_staggered()
        {
            var s = new AcousticsSettings();
            var eu = JointLayout.For(RegionPreset.EU, s.GetTrackClass(1), s.Joints);
            Assert.Near(12.5f, eu.RailLengthM, 1e-4f);
            Assert.False(eu.Staggered);
            var us = JointLayout.For(RegionPreset.US, s.GetTrackClass(1), s.Joints);
            Assert.Near(11.8872f, us.RailLengthM, 1e-4f);
            Assert.True(us.Staggered);
        }
    }

    public static class HashTests
    {
        [Fact]
        public static void Hash_is_deterministic_and_sensitive_to_every_input()
        {
            uint h = JointHash.Compute("seg-17", 4, -1);
            Assert.Equal(h, JointHash.Compute("seg-17", 4, -1));
            Assert.True(h != JointHash.Compute("seg-17", 5, -1));
            Assert.True(h != JointHash.Compute("seg-18", 4, -1));
            Assert.True(h != JointHash.Compute("seg-17", 4, 0));
        }

        [Fact]
        public static void Derived_values_stay_in_range()
        {
            for (int i = 0; i < 2000; i++)
            {
                uint h = JointHash.Compute("s", i, -1);
                Assert.InRange(JointHash.Unit(h, HashSalt.Rattle), 0f, 0.99999994f);
                Assert.InRange(JointHash.Signed(h, HashSalt.Pitch), -1f, 1f);
                int p = JointHash.Pick(h, HashSalt.Variant, 5);
                Assert.True(p >= 0 && p < 5);
            }
            Assert.Equal(0, JointHash.Pick(123u, HashSalt.Variant, 0));
        }

        [Fact]
        public static void Rattle_frequency_matches_class_chance()
        {
            int hits = 0, n = 20000;
            for (int i = 0; i < n; i++)
                if (JointHash.Unit(JointHash.Compute("track-" + (i / 100), i % 100, -1), HashSalt.Rattle) < 0.35f) hits++;
            Assert.Near(0.35f, hits / (float)n, 0.02f);
        }

        [Fact]
        public static void Variants_are_evenly_used()
        {
            var counts = new int[4];
            int n = 20000;
            for (int i = 0; i < n; i++) counts[JointHash.Pick(JointHash.Compute("t", i, -1), HashSalt.Variant, 4)]++;
            foreach (var c in counts) Assert.Near(0.25f, c / (float)n, 0.02f);
        }
    }
}
