using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DynamicTrackAcoustics.Core;

namespace DynamicTrackAcoustics.Tests
{
    public static class SettingsTests
    {
        [Fact]
        public static void Defaults_match_the_design_table()
        {
            var s = new AcousticsSettings();
            var expected = new[,]
            {
                { 12.5f, 1.15f, 0.85f, 0.12f }, { 15.0f, 1.00f, 0.60f, 0.08f }, { 18.0f, 0.85f, 0.35f, 0.05f },
                { 25.0f, 0.70f, 0.15f, 0.03f }, { 30.0f, 0.55f, 0.05f, 0.02f }
            };
            for (int c = 1; c <= 5; c++)
            {
                var p = s.GetTrackClass(c);
                Assert.Near(expected[c - 1, 0], p.RailLengthM, 1e-5f, "class " + c + " rail");
                Assert.Near(expected[c - 1, 1], p.JointVolume, 1e-5f, "class " + c + " volume");
                Assert.Near(expected[c - 1, 2], p.RattleChance, 1e-5f, "class " + c + " rattle");
                Assert.Near(expected[c - 1, 3], p.PitchJitter, 1e-5f, "class " + c + " jitter");
            }
            Assert.Equal(16, s.MaxJointVoices);
            Assert.Equal(3, s.MaxBrakeVoices);
            Assert.Near(0.15f, s.InteriorMix.AdjacentCar1Volume, 1e-5f);
            Assert.Near(0.04f, s.InteriorMix.AdjacentCar2Volume, 1e-5f);
        }

        [Fact]
        public static void Unknown_track_class_falls_back_to_class_3()
        {
            var s = new AcousticsSettings();
            Assert.Near(18f, s.GetTrackClass(0).RailLengthM, 1e-5f);
            Assert.Near(18f, s.GetTrackClass(9).RailLengthM, 1e-5f);
        }

        [Fact]
        public static void Normalize_repairs_partial_and_invalid_files()
        {
            var s = new AcousticsSettings
            {
                InteriorMix = null,
                LowSpeedBrakes = new LowSpeedBrakeSettings
                {
                    VoicePitchOffsets = null,
                    Layers = new BrakeLayersSettings { Band15To10 = null, Band10To6 = new BrakeLayerSettings { Chance = 0.3f }, Band3ToStop = new BrakeLayerSettings(1f, 3f, 2f, -1f, 9f, 2f, 1f, 0.5f, 0f) }
                },
                TrackClasses = new Dictionary<string, TrackClassProfile> { { "2", new TrackClassProfile(0.5f, 9f, 2f, -1f) } },
                MaxJointVoices = 500
            }.Normalize();

            Assert.True(s.InteriorMix != null);
            Assert.Equal(5, s.TrackClasses.Count);
            var c2 = s.GetTrackClass(2);
            Assert.Near(2f, c2.RailLengthM, 1e-5f);
            Assert.Near(1f, c2.RattleChance, 1e-5f);
            Assert.Near(0f, c2.PitchJitter, 1e-5f);
            Assert.Equal(64, s.MaxJointVoices);
            var layers = s.LowSpeedBrakes.Layers;
            Assert.Near(15.5f, layers.Band15To10.TopKmh, 1e-5f, "missing layer takes defaults");
            Assert.Near(10.5f, layers.Band10To6.TopKmh, 1e-5f, "layer without a band takes defaults");
            var gl = layers.Band3ToStop;
            Assert.True(gl.BottomKmh >= 0f && gl.FullLowKmh >= gl.BottomKmh && gl.FullHighKmh >= gl.FullLowKmh && gl.TopKmh > gl.FullHighKmh,
                "band repaired into order");
            Assert.Near(4f, gl.Volume, 1e-5f);
            Assert.Near(1f, gl.MinPressureFraction, 1e-5f);
            Assert.True(s.LowSpeedBrakes.VoicePitchOffsets != null);
        }
    }

    public static class LoadTests
    {
        [Fact]
        public static void Heavy_axles_are_louder_and_deeper()
        {
            var js = new JointSettings();
            float vEmpty, pEmpty, vLoaded, pLoaded;
            LoadModulation.ForAxle(4000f, false, js, out vEmpty, out pEmpty);
            LoadModulation.ForAxle(30000f, false, js, out vLoaded, out pLoaded);
            Assert.True(vLoaded > vEmpty, "volume");
            Assert.True(pLoaded < pEmpty, "pitch");
        }

        [Fact]
        public static void Driven_axles_are_boosted()
        {
            var js = new JointSettings();
            float v0, p0, v1, p1;
            LoadModulation.ForAxle(20000f, false, js, out v0, out p0);
            LoadModulation.ForAxle(20000f, true, js, out v1, out p1);
            Assert.Near(v0 * 1.1f, v1, 1e-4f);
            Assert.True(p1 < p0);
        }

        [Fact]
        public static void Speed_volume_rises_with_speed()
        {
            Assert.Equal(0f, LoadModulation.SpeedVolume(0f));
            Assert.True(LoadModulation.SpeedVolume(5f) < LoadModulation.SpeedVolume(30f));
            Assert.Near(1f, LoadModulation.SpeedVolume(40f), 1e-4f);
            Assert.Near(1.25f, LoadModulation.SpeedVolume(200f), 1e-4f);
        }

        [Fact]
        public static void Impacts_drop_4_db_between_20_and_35_mph()
        {
            var s = new JointSettings();
            float Db(float a, float b) => 20f * (float)Math.Log10(a / b);
            float at20 = LoadModulation.SpeedVolume(32.187f, s);
            Assert.True(LoadModulation.SpeedVolume(5f, s) < LoadModulation.SpeedVolume(25f, s), "still rises below 20 mph");
            Assert.Near(-4f, Db(LoadModulation.SpeedVolume(56.327f, s), at20), 0.05f, "35 mph vs 20 mph");
            Assert.Near(-2f, Db(LoadModulation.SpeedVolume(44.257f, s), at20), 0.05f, "linear in dB half way");
            Assert.Near(-4f, Db(LoadModulation.SpeedVolume(90f, s), at20), 0.05f, "stays at -4 dB above 35 mph");
        }

        [Fact]
        public static void Structures_apply_the_designed_effects()
        {
            var s = new StructureSettings();
            var tunnel = StructureAcoustics.For(StructureKind.Tunnel, s);
            Assert.Near(3800f, tunnel.LowPassHz, 1e-3f);
            Assert.InRange(tunnel.ReverbDecaySeconds, 0.9f, 1.2f);
            var bridge = StructureAcoustics.For(StructureKind.SteelBridge, s);
            Assert.Near(3f, 20f * (float)System.Math.Log10(bridge.VolumeMul), 0.02f, "bridges are +3 dB");
            Assert.Near(0.95f, bridge.PitchMul, 1e-5f);
            Assert.Near(0.4f, bridge.ReverbDecaySeconds, 1e-5f);
            Assert.True(bridge.ReverbHighEmphasis);
            Assert.Near(-1200f, bridge.ReverbLevelMb, 1e-3f);
            var trestle = StructureAcoustics.For(StructureKind.Bridge, s);
            Assert.Near(bridge.VolumeMul, trestle.VolumeMul, 1e-5f);
            Assert.Near(1f, trestle.PitchMul, 1e-5f);
            Assert.Near(0.4f, trestle.ReverbDecaySeconds, 1e-5f, "wooden bridges get the small reverb too");
            Assert.Equal(0f, StructureAcoustics.For(StructureKind.None, s).LowPassHz);
        }
    }

    public static class BrakeTests
    {
        private const float Dt = 0.02f;

        private static BrakeAudioState Hold(LowSpeedBrakeModel m, float speedKmh, float psi, float seconds)
        {
            var st = default(BrakeAudioState);
            for (float t = 0f; t < seconds; t += Dt) st = m.Update(Dt, speedKmh, psi, 0.84f);
            return st;
        }

        private static LowSpeedBrakeModel Model(LowSpeedBrakeSettings s = null, string carId = "car") =>
            new LowSpeedBrakeModel(s ?? new LowSpeedBrakeSettings(), carId);

        [Fact]
        public static void Silent_above_the_fade_in()
        {
            Assert.False(Hold(Model(), 21f, 50f, 0.5f).IsAudible);
        }

        [Fact]
        public static void Fades_in_over_3_mph_above_the_first_band()
        {
            float full = Hold(Model(), 14f, 40f, 0.5f).Mix.Volume0;
            float at20 = Hold(Model(), 20f, 40f, 0.5f).Mix.Volume0;
            float at18 = Hold(Model(), 18f, 40f, 0.5f).Mix.Volume0;
            float at16 = Hold(Model(), 16f, 40f, 0.5f).Mix.Volume0;
            Assert.True(at20 > 0.001f && at20 < full * 0.15f, "barely audible at 20 km/h: " + at20 / full);
            Assert.True(at18 > at20 && at16 > at18 && at16 < full, "rises towards the band: " + at18 / full + ", " + at16 / full);
            Assert.Near(0.5f, (at18 / full), 0.12f, "linear ramp from 20.3 to 14.5 km/h");
        }

        [Fact]
        public static void Silent_without_cylinder_pressure()
        {
            Assert.False(Hold(Model(), 8f, 0f, 0.5f).IsAudible);
        }

        [Fact]
        public static void Each_speed_band_plays_its_own_loop()
        {
            var cases = new[]
            {
                (12f, BrakePhase.Band15To10), (8f, BrakePhase.Band10To6), (4.5f, BrakePhase.Band6To3), (1.5f, BrakePhase.Band3ToStop)
            };
            foreach (var (v, phase) in cases)
            {
                var st = Hold(Model(), v, 40f, 0.5f);
                Assert.Equal(phase, st.Phase);
                var only = (BrakeLayer)((int)phase - 1);
                for (int i = 0; i < BrakeLayerMix.Count; i++)
                    if ((BrakeLayer)i != only)
                        Assert.True(st.Mix.GetVolume((BrakeLayer)i) < 0.001f, v + " km/h: " + (BrakeLayer)i + " must be silent");
            }
        }

        [Fact]
        public static void Neighbouring_bands_crossfade_at_the_border()
        {
            var at10 = Hold(Model(), 10f, 40f, 0.5f).Mix;
            Assert.True(at10.Volume0 > 0.1f && at10.Volume1 > 0.1f, "both bands around 10 km/h");
            var at6 = Hold(Model(), 6f, 40f, 0.5f).Mix;
            Assert.True(at6.Volume1 > 0.1f && at6.Volume2 > 0.1f, "both bands around 6 km/h");
            var at3 = Hold(Model(), 3f, 40f, 0.5f).Mix;
            Assert.True(at3.Volume2 > 0.1f && at3.Volume3 > 0.1f, "both bands around 3 km/h");
            Assert.Near(at10.Volume0 + at10.Volume1, Hold(Model(), 12f, 40f, 0.5f).Mix.Volume0, 0.08f, "constant power through the fade");
        }

        [Fact]
        public static void Full_stop_walks_through_the_bands_in_order()
        {
            var m = Model();
            var seen = new List<BrakePhase>();
            for (float v = 15f; v > 0f; v -= 2f * Dt) // 2 km/h per second
            {
                var p = m.Update(Dt, v, 50f, 0.84f).Phase;
                if (p != BrakePhase.Silent && (seen.Count == 0 || seen[seen.Count - 1] != p)) seen.Add(p);
            }
            var expected = new[] { BrakePhase.Band15To10, BrakePhase.Band10To6, BrakePhase.Band6To3, BrakePhase.Band3ToStop };
            Assert.True(seen.SequenceEqual(expected), "phases " + string.Join(", ", seen));
        }

        [Fact]
        public static void Volume_follows_cylinder_pressure()
        {
            var low = Hold(Model(), 8f, 10f, 0.5f);
            var high = Hold(Model(), 8f, 50f, 0.5f);
            Assert.True(high.Mix.Volume1 > low.Mix.Volume1 * 3f);
        }

        [Fact]
        public static void Chance_and_pressure_limits_work_per_application()
        {
            var s = new LowSpeedBrakeSettings();
            s.Layers.Band15To10.Chance = 0.5f;
            int playing = 0;
            for (int i = 0; i < 100; i++)
                if (Hold(Model(s, "car" + i), 12f, 50f, 0.3f).Mix.Volume0 > 0.1f) playing++;
            Assert.True(playing > 30 && playing < 70, "cars playing " + playing + "/100 (chance 0.5)");

            var hard = new LowSpeedBrakeSettings();
            hard.Layers.Band15To10.MinPressureFraction = 0.6f;
            Assert.True(Hold(Model(hard), 12f, 15f, 0.3f).Mix.Volume0 < 0.001f, "light application stays silent");
            Assert.True(Hold(Model(hard), 12f, 50f, 0.3f).Mix.Volume0 > 0.1f, "hard application plays");
        }

        [Fact]
        public static void Pitch_only_drifts_a_little_inside_a_band()
        {
            var a = Hold(Model(), 2.6f, 40f, 0.3f).Mix.Pitch3;
            var b = Hold(Model(), 0.3f, 40f, 0.3f).Mix.Pitch3;
            Assert.True(b < a, "pitch falls with speed");
            Assert.True(a - b <= 0.011f, "drift " + (a - b));
        }

        [Fact]
        public static void Pulsation_follows_wheel_rotation()
        {
            var m = Model();
            Hold(m, 2f, 40f, 0.5f);
            var vols = new List<float>();
            for (int i = 0; i < 50; i++) vols.Add(m.Update(Dt, 2f, 40f, 0.84f).Mix.Volume3);
            Assert.True(vols.Max() - vols.Min() > 0.02f);
        }

        [Fact]
        public static void Release_is_heard_immediately()
        {
            var m = Model();
            Hold(m, 8f, 40f, 0.5f);
            var st = Hold(m, 8f, 0f, 0.3f);
            Assert.True(st.Mix.Volume1 < 0.05f, "after release " + st.Mix.Volume1);
            st = Hold(m, 8f, 40f, 0.15f);
            Assert.True(st.Mix.Volume1 > 0.3f, "after re-application " + st.Mix.Volume1);
        }

        [Fact]
        public static void Braked_stop_settles_with_one_clunk()
        {
            var m = Model();
            int clunks = 0;
            float v = 6f;
            while (v > 0f)
            {
                v = Math.Max(0f, v - 2f * Dt); // 2 km/h per second
                if (m.Update(Dt, v, 40f, 0.84f).ClunkTriggered) clunks++;
            }
            float fade = new LowSpeedBrakeSettings().StopReleaseSeconds;
            for (int i = 0; i < 100; i++)
            {
                var st = m.Update(Dt, 0f, 40f, 0.84f);
                if (st.ClunkTriggered) clunks++;
                if ((i + 1) * Dt > fade + Dt) Assert.False(st.IsAudible, "loops must stop once the stop fade has run out");
            }
            Assert.Equal(1, clunks);
        }

        [Fact]
        public static void Stop_fades_out_over_the_last_metre()
        {
            const float dt = 0.005f, decel = 0.5f;
            var m = Model();
            float v = 8f; // km/h
            var gainAt = new Dictionary<float, float>();
            float lastVolume = 0f;
            while (v > 0f)
            {
                v = Math.Max(0f, v - decel * 3.6f * dt);
                lastVolume = m.Update(dt, v, 40f, 0.84f).Mix.TotalVolume;
                float mps = v / 3.6f;
                float toGo = mps * mps / (2f * decel);
                foreach (float mark in new[] { 2f, 1.5f, 0.5f, 0.1f })
                    if (!gainAt.ContainsKey(mark) && toGo <= mark) gainAt[mark] = m.StopGain;
            }
            Assert.True(gainAt[2f] > 0.95f && gainAt[1.5f] > 0.95f, "no fade before the last metre");
            Assert.Near(0.5f, gainAt[0.5f], 0.15f, "half way 0.5 m before the stop");
            Assert.True(gainAt[0.1f] < 0.25f, "almost silent 10 cm before the stop: " + gainAt[0.1f]);
            for (int i = 0; i < 20; i++) lastVolume = m.Update(dt, 0f, 40f, 0.84f).Mix.TotalVolume;
            Assert.True(lastVolume < 0.001f, "silent after the stop");
        }

        [Fact]
        public static void Sudden_stop_still_fades_instead_of_cutting()
        {
            var m = Model();
            Hold(m, 1.5f, 40f, 0.5f);
            float before = m.Update(Dt, 1.5f, 40f, 0.84f).Mix.TotalVolume;
            var vols = new List<float>();
            for (int i = 0; i < 12; i++) vols.Add(m.Update(Dt, 0f, 40f, 0.84f).Mix.TotalVolume);
            Assert.True(vols[0] > before * 0.6f, "no hard cut at an unexpected stop: " + vols[0] / before);
            for (int i = 1; i < vols.Count; i++) Assert.True(vols[i] <= vols[i - 1] + 0.02f, "fade only goes down");
            Assert.True(vols[(int)Math.Ceiling(new LowSpeedBrakeSettings().StopReleaseSeconds / Dt)] < 0.001f,
                "silent once the release time has passed");
        }

        [Fact]
        public static void Coasting_stop_has_no_clunk()
        {
            var m = Model();
            int clunks = 0;
            for (float v = 6f; v >= 0f; v -= 2f * Dt)
                if (m.Update(Dt, Math.Max(v, 0f), 0f, 0.84f).ClunkTriggered) clunks++;
            if (m.Update(Dt, 0f, 0f, 0.84f).ClunkTriggered) clunks++;
            Assert.Equal(0, clunks);
        }
    }

    public static class VoiceTests
    {
        [Fact]
        public static void Brake_pool_takes_the_three_nearest_and_keeps_their_slots()
        {
            var a = new BrakeVoiceAllocator(3, new[] { -0.04f, 0f, 0.05f });
            a.Allocate(new[]
            {
                new BrakeCandidate("c50", 50f), new BrakeCandidate("c10", 10f), new BrakeCandidate("c30", 30f),
                new BrakeCandidate("c20", 20f), new BrakeCandidate("c40", 40f)
            });
            var occupants = Enumerable.Range(0, 3).Select(a.GetOccupant).ToList();
            Assert.True(occupants.OrderBy(x => x).SequenceEqual(new[] { "c10", "c20", "c30" }));

            int slotOf20 = occupants.IndexOf("c20");
            int slotOf30 = occupants.IndexOf("c30");
            a.Allocate(new[]
            {
                new BrakeCandidate("c20", 5f), new BrakeCandidate("c10", 10f), new BrakeCandidate("c30", 30f),
                new BrakeCandidate("new", 1f)
            });
            Assert.Equal("c20", a.GetOccupant(slotOf20), "c20 keeps its slot (and pitch)");
            Assert.Equal("new", a.GetOccupant(slotOf30), "the farthest car lost its voice");
            Assert.Near(-0.04f, a.GetPitchOffset(0), 1e-6f);
            Assert.Near(0.05f, a.GetPitchOffset(2), 1e-6f);
        }

        [Fact]
        public static void Brake_pool_empties_when_nothing_brakes()
        {
            var a = new BrakeVoiceAllocator(3, null);
            a.Allocate(new[] { new BrakeCandidate("x", 1f) });
            a.Allocate(new BrakeCandidate[0]);
            Assert.True(a.GetOccupant(0) == null && a.GetOccupant(1) == null && a.GetOccupant(2) == null);
        }

        [Fact]
        public static void One_shot_pool_steals_only_for_closer_sounds()
        {
            var p = new VoicePool(2);
            Assert.Equal(0, p.Acquire(10f, 0.3f));
            Assert.Equal(1, p.Acquire(20f, 0.3f));
            Assert.Equal(-1, p.Acquire(30f, 0.3f));
            Assert.Equal(-1, p.Acquire(20f, 0.3f));
            Assert.Equal(1, p.Acquire(5f, 0.3f));
            p.Update(0.31f);
            Assert.Equal(0, p.ActiveCount);
        }
    }

    public static class RoutingTests
    {
        private static readonly AcousticsSettings S = new AcousticsSettings();

        [Fact]
        public static void Interior_mix_is_100_15_4_0()
        {
            var cam = new CameraState { Mode = CameraMode.Interior, Position = Vec3.Zero, CurrentCarId = "x" };
            Assert.Near(1f, CameraRouter.Route(cam, SourceAnchor.TrackFixed, Vec3.Zero, 0, S).Gain, 1e-6f);
            Assert.Near(0.15f, CameraRouter.Route(cam, SourceAnchor.TrackFixed, Vec3.Zero, 1, S).Gain, 1e-6f);
            Assert.Near(0.04f, CameraRouter.Route(cam, SourceAnchor.TrackFixed, Vec3.Zero, 2, S).Gain, 1e-6f);
            Assert.False(CameraRouter.Route(cam, SourceAnchor.TrackFixed, Vec3.Zero, 3, S).Audible);
            Assert.False(CameraRouter.Route(cam, SourceAnchor.TrackFixed, Vec3.Zero, -1, S).Audible, "other train");
        }

        [Fact]
        public static void Doppler_is_inverted_between_joints_and_brakes()
        {
            var r = S.Routing;
            Assert.Equal(0f, CameraRouter.Doppler(CameraMode.Trackside, SourceAnchor.TrackFixed, r));
            Assert.Equal(0.25f, CameraRouter.Doppler(CameraMode.Orbit, SourceAnchor.TrackFixed, r));
            Assert.Equal(0.25f, CameraRouter.Doppler(CameraMode.Interior, SourceAnchor.TrackFixed, r));
            Assert.Equal(0.5f, CameraRouter.Doppler(CameraMode.Trackside, SourceAnchor.CarAttached, r));
            Assert.Equal(0f, CameraRouter.Doppler(CameraMode.Orbit, SourceAnchor.CarAttached, r));
        }

        [Fact]
        public static void Exterior_cameras_cut_off_at_100_m()
        {
            var cam = new CameraState { Mode = CameraMode.Trackside, Position = Vec3.Zero };
            var near = CameraRouter.Route(cam, SourceAnchor.TrackFixed, new Vec3(99f, 0f, 0f), -1, S);
            var far = CameraRouter.Route(cam, SourceAnchor.TrackFixed, new Vec3(101f, 0f, 0f), -1, S);
            Assert.True(near.Audible);
            Assert.Equal(1f, near.SpatialBlend);
            Assert.False(far.Audible);
        }

        private static float Db(float g) => 20f * (float)System.Math.Log10(g);

        [Fact]
        public static void Distance_rolloff_is_minus_6_db_per_doubling_and_fades_out_at_the_cutoff()
        {
            Assert.Near(1f, DistanceRolloff.Gain(0f, 10f, 100f), 1e-6f, "full volume at the source");
            Assert.Near(1f, DistanceRolloff.Gain(10f, 10f, 100f), 1e-6f, "full volume up to the full-volume distance");
            Assert.Near(-6.02f, Db(DistanceRolloff.Gain(20f, 10f, 100f)), 0.01f, "one doubling");
            Assert.Near(-12.04f, Db(DistanceRolloff.Gain(40f, 10f, 100f)), 0.01f, "two doublings");
            Assert.Near(-18.06f, Db(DistanceRolloff.Gain(80f, 10f, 100f)), 0.01f, "fade starts at 80% of the cutoff");
            float prev = DistanceRolloff.Gain(80f, 10f, 100f);
            for (float d = 81f; d < 100f; d += 1f)
            {
                float g = DistanceRolloff.Gain(d, 10f, 100f);
                Assert.True(g < prev, "keeps falling inside the fade");
                prev = g;
            }
            Assert.True(DistanceRolloff.Gain(99.9f, 10f, 100f) < 1e-4f, "nearly silent just before the cutoff");
            Assert.Equal(0f, DistanceRolloff.Gain(100f, 10f, 100f));
        }
    }

    public static class WavTests
    {
        private static byte[] Wav(int format, int channels, int rate, int bits, byte[] pcm, bool oddChunkFirst = false)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write("RIFF".ToCharArray()); w.Write(0); w.Write("WAVE".ToCharArray());
            if (oddChunkFirst) { w.Write("LIST".ToCharArray()); w.Write(3); w.Write(new byte[] { 1, 2, 3, 0 }); }
            w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)format); w.Write((short)channels);
            w.Write(rate); w.Write(rate * channels * bits / 8); w.Write((short)(channels * bits / 8)); w.Write((short)bits);
            w.Write("data".ToCharArray()); w.Write(pcm.Length); w.Write(pcm);
            w.Flush();
            return ms.ToArray();
        }

        private static byte[] Pcm16(params short[] s) => s.SelectMany(BitConverter.GetBytes).ToArray();

        [Fact]
        public static void Reads_pcm16_mono()
        {
            var wav = WavReader.Read(Wav(1, 1, 44100, 16, Pcm16(0, 16384, -32768), oddChunkFirst: true));
            Assert.Equal(1, wav.Channels);
            Assert.Equal(44100, wav.SampleRate);
            Assert.Equal(3, wav.FrameCount);
            Assert.Near(0.5f, wav.Samples[1], 1e-6f);
            Assert.Near(-1f, wav.Samples[2], 1e-6f);
        }

        [Fact]
        public static void Stereo_is_downmixed_to_mono()
        {
            var wav = WavReader.Read(Wav(1, 2, 48000, 16, Pcm16(16384, 0, -16384, -16384))).ToMono();
            Assert.Equal(1, wav.Channels);
            Assert.Equal(2, wav.FrameCount);
            Assert.Near(0.25f, wav.Samples[0], 1e-6f);
            Assert.Near(-0.5f, wav.Samples[1], 1e-6f);
        }

        [Fact]
        public static void Reads_float32()
        {
            var pcm = new[] { 0.25f, -0.75f }.SelectMany(BitConverter.GetBytes).ToArray();
            var wav = WavReader.Read(Wav(3, 1, 44100, 32, pcm));
            Assert.Near(-0.75f, wav.Samples[1], 1e-6f);
        }

        [Fact]
        public static void Reads_pcm24()
        {
            var wav = WavReader.Read(Wav(1, 1, 44100, 24, new byte[] { 0x00, 0x00, 0x40, 0x00, 0x00, 0xC0 }));
            Assert.Near(0.5f, wav.Samples[0], 1e-6f);
            Assert.Near(-0.5f, wav.Samples[1], 1e-6f);
        }

        [Fact]
        public static void Rejects_non_wave_data()
        {
            Assert.Throws<InvalidDataException>(() => WavReader.Read(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }));
        }
    }
}
