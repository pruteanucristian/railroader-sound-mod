using System;
using System.Globalization;
using DynamicTrackAcoustics.Core;
using UI.Builder;
using UnityEngine;

namespace DynamicTrackAcoustics.Unity
{
    /// <summary>
    /// Every tuning control, built with the game's own UI builder: used by the tuning window. Sliders change the live
    /// settings object, so the engine hears a change on the next joint. "Save" writes TrackAcoustics.settings.json;
    /// "Reload" and "Defaults" replace the settings and rebuild the engine.
    /// </summary>
    internal static class SettingsPanel
    {
        /// <summary>Called when the rail lengths change: forget the axles' joint positions (no burst of clacks).</summary>
        public static Action ResetTracking;
        public static Func<string> Save;
        public static Func<string> Reload;
        public static Func<string> Defaults;

        private static string _status = "";

        private static readonly UIState<bool> ShowJoints = new UIState<bool>(true);
        private static readonly UIState<bool> ShowSequences = new UIState<bool>(true);
        private static readonly UIState<bool> ShowSqueal = new UIState<bool>(true);
        private static readonly UIState<bool> ShowClasses = new UIState<bool>(false);
        private static readonly UIState<bool> ShowMix = new UIState<bool>(false);
        private static readonly UIState<bool> ShowMasking = new UIState<bool>(false);
        private static readonly UIState<bool> ShowStructures = new UIState<bool>(false);
        private static readonly UIState<bool> ShowBrakes = new UIState<bool>(false);
        private static readonly UIState<bool> ShowDebug = new UIState<bool>(false);

        private static AcousticsSettings S => TrackAcousticsMod.Settings;

        public static void Build(UIPanelBuilder builder)
        {
            builder.VScrollView(b =>
            {
                b.ConfigureLayout(null, new RectOffset(0, 8, 0, 0));
                if (S == null)
                {
                    b.AddLabel("Settings not loaded.");
                    return;
                }
                Content(b);
            });
            builder.ButtonStrip(strip =>
            {
                strip.AddButton("Save", () => Run(Save, builder));
                strip.AddButton("Reload file", () => Run(Reload, builder));
                strip.AddButton("Defaults", () => Run(Defaults, builder));
            });
            builder.AddLabel(() => _status, UIPanelBuilder.Frequency.Periodic);
        }

        private static readonly UIState<bool> ShowModsSection = new UIState<bool>(true);

        /// <summary>Our section in Preferences &gt; Mods: opens the tuning window.</summary>
        public static void BuildModsSection(UIPanelBuilder builder)
        {
            builder.AddExpandable("Dynamic Track & Brake Acoustics", ShowModsSection, b =>
            {
                string key = S?.Ui?.Hotkey ?? "Ctrl+Shift+X";
                b.AddField("Tuning window", b.AddButton("Open (" + key + ")", TuningWindow.Open))
                    .Tooltip("Tuning window", "Every sound setting of the mod, live. Also opens with " + key + ".");
            }, ExpandableStyle.SectionHeader);
        }

        private static void Content(UIPanelBuilder b)
        {
            Toggle(b, "Mute the game's joint clacks", () => S.MuteStockJoints, v => S.MuteStockJoints = v);

            Section(b, "Joints", ShowJoints, x =>
            {
                Slider(x, "Per-joint level variation", () => S.Joints.VolumeJitter, v => S.Joints.VolumeJitter = v, 0f, 0.9f, Pm);
                Slider(x, "Per-axle level variation", () => S.Joints.AxleVolumeJitter, v => S.Joints.AxleVolumeJitter = v, 0f, 0.5f, Pm,
                    tip: "Every axle hits the same joint a little louder or softer; the joint keeps its sample.");
                Slider(x, "Per-axle pitch variation", () => S.Joints.AxlePitchJitter, v => S.Joints.AxlePitchJitter = v, 0f, 0.1f, Pm);
                Slider(x, "Level drop with speed", () => S.Joints.SpeedAttenuationDb, v => S.Joints.SpeedAttenuationDb = v, 0f, 20f, v => F(v, "0.0") + " dB");
                Slider(x, "  drop starts at", () => S.Joints.SpeedAttenuationStartKmh, v => S.Joints.SpeedAttenuationStartKmh = v, 0f, 100f, Speed);
                Slider(x, "  full drop at", () => S.Joints.SpeedAttenuationEndKmh, v => S.Joints.SpeedAttenuationEndKmh = v, 0f, 140f, Speed);
                x.AddSection("Low band (Joint_Low)");
                Slider(x, "Auto-pitch starts at", () => S.Joints.AutoPitchStartKmh, v => S.Joints.AutoPitchStartKmh = v, 0f, 60f, Speed);
                Slider(x, "Pitch (steady)", () => S.Joints.LowBankPitch, v => S.Joints.LowBankPitch = v, 0.5f, 2f, Pitch);
                Slider(x, "Max pitch (at mid crossover)", () => S.Joints.AutoPitchMax, v => S.Joints.AutoPitchMax = v, 0.5f, 2f, Pitch);
                Slider(x, "Pitch steps", () => S.Joints.AutoPitchSteps, v => S.Joints.AutoPitchSteps = (int)Math.Round(v), 1f, 16f, Whole, true);
                x.AddSection("Mid band (Joint_Mid)");
                Slider(x, "Crossover to Joint_Mid", () => S.Joints.MidBankSpeedKmh, v => S.Joints.MidBankSpeedKmh = v, 0f, 80f, Speed);
                Slider(x, "Pitch at crossover", () => S.Joints.MidBankPitch, v => S.Joints.MidBankPitch = v, 0.5f, 2f, Pitch);
                Slider(x, "Max pitch (at high crossover)", () => S.Joints.MidAutoPitchMax, v => S.Joints.MidAutoPitchMax = v, 0.5f, 2f, Pitch);
                Slider(x, "Pitch steps", () => S.Joints.MidAutoPitchSteps, v => S.Joints.MidAutoPitchSteps = (int)Math.Round(v), 1f, 16f, Whole, true);
                x.AddSection("High band (Joint_High)");
                Slider(x, "Crossover to Joint_High", () => S.Joints.HighBankSpeedKmh, v => S.Joints.HighBankSpeedKmh = v, 0f, 120f, Speed);
                Slider(x, "Pitch", () => S.Joints.HighBankPitch, v => S.Joints.HighBankPitch = v, 0.5f, 2f, Pitch);
                x.AddSection("Impacts");
                Slider(x, "Driven axle boost", () => S.Joints.DrivenAxleVolumeBoost, v => S.Joints.DrivenAxleVolumeBoost = v, 0f, 1f, v => "+" + F(v * 100f, "0") + "%");
                Slider(x, "Frog volume", () => S.Joints.FrogVolume, v => S.Joints.FrogVolume = v, 0f, 3f, Gain);
                Slider(x, "Heel volume", () => S.Joints.HeelVolume, v => S.Joints.HeelVolume = v, 0f, 3f, Gain);
                Slider(x, "Rattle volume", () => S.Joints.RattleVolume, v => S.Joints.RattleVolume = v, 0f, 3f, Gain);
                Slider(x, "Rattle boost, diverging route", () => S.Joints.ReversedRattleBoost, v => S.Joints.ReversedRattleBoost = v, 0f, 2f, v => "+" + F(v * 100f, "0") + "%");
                Slider(x, "No joints below", () => S.Joints.MinSpeedKmh, v => S.Joints.MinSpeedKmh = v, 0f, 10f, Speed);
            });

            Section(b, "Joint sequences (a, b, c, d)", ShowSequences, x =>
            {
                const string chanceTip = "Share of joints where a truck, or two trucks close together, plays a recorded sequence " +
                                         "a, b, c, d on its axles instead of solo cuts.";
                Slider(x, "Sequence joints, low band", () => S.Sequences.ChanceLow, v => S.Sequences.ChanceLow = v, 0f, 1f, Percent, tip: chanceTip);
                Slider(x, "Sequence joints, mid band", () => S.Sequences.ChanceMid, v => S.Sequences.ChanceMid = v, 0f, 1f, Percent, tip: chanceTip);
                Slider(x, "Sequence joints, high band", () => S.Sequences.ChanceHigh, v => S.Sequences.ChanceHigh = v, 0f, 1f, Percent,
                    tip: chanceTip + " The high band has no sequences yet.");
                Slider(x, "Trucks close together within", () => S.Sequences.PairMaxGapM, v => S.Sequences.PairMaxGapM = v, 0f, 12f, Metres,
                    tip: "Two neighbouring trucks whose facing axles are this close play one four-sample sequence: the coupled ends " +
                         "of two cars, or both trucks of a short car.");
            });

            Section(b, "Flange squeal", ShowSqueal, x =>
            {
                Toggle(x, "Flange squeal", () => S.Squeal.Enabled, v => S.Squeal.Enabled = v);
                Slider(x, "From", () => S.Squeal.MinSpeedKmh, v => S.Squeal.MinSpeedKmh = v, 0f, 100f, Speed);
                Slider(x, "Up to", () => S.Squeal.MaxSpeedKmh, v => S.Squeal.MaxSpeedKmh = v, 0f, 120f, Speed);
                Slider(x, "Curves from", () => S.Squeal.MinCurveDegrees, v => S.Squeal.MinCurveDegrees = v, 0f, 30f,
                    v => F(v, "0.0") + "° (radius " + F(v > 0.1f ? 1746.4f / v : 99999f, "0") + " m)");
                Toggle(x, "Diverging route of switches", () => S.Squeal.DivergingSwitches, v => S.Squeal.DivergingSwitches = v);
                Slider(x, "Nearest trucks to the camera", () => S.Squeal.NearestTrucks, v => S.Squeal.NearestTrucks = (int)Math.Round(v), 0f, 16f, Whole, true,
                    tip: "Only this many trucks nearest the camera can squeal, each with its own chance: some squeal, some do not.");
                Slider(x, "Once per truck every", () => S.Squeal.MeanDistanceM, v => S.Squeal.MeanDistanceM = v, 50f, 2000f, v => F(v, "0") + " m");
                Slider(x, "Steam drivers: as often x", () => S.Squeal.SteamMultiplier, v => S.Squeal.SteamMultiplier = v, 0f, 5f, v => "x" + F(v, "0.0"));
                Slider(x, "Volume", () => S.Squeal.Volume, v => S.Squeal.Volume = v, 0f, 2f, Gain);
                Slider(x, "Pitch variation", () => S.Squeal.PitchJitter, v => S.Squeal.PitchJitter = v, 0f, 0.3f, Pm);
            });

            Section(b, "Track classes (editor class, else MOW class)", ShowClasses, x =>
            {
                for (int c = 1; c <= 5; c++)
                {
                    TrackClassProfile p;
                    if (!S.TrackClasses.TryGetValue(c.ToString(CultureInfo.InvariantCulture), out p) || p == null) continue;
                    var profile = p;
                    x.AddSection("Class " + c);
                    Slider(x, "Rail length", () => profile.RailLengthM, v =>
                    {
                        if (Math.Abs(v - profile.RailLengthM) < 1e-4f) return;
                        profile.RailLengthM = v;
                        ResetTracking?.Invoke();
                    }, 5f, 60f, Metres);
                    Slider(x, "Joint volume", () => profile.JointVolume, v => profile.JointVolume = v, 0f, 2f, Gain);
                    Slider(x, "Pitch variation", () => profile.PitchJitter, v => profile.PitchJitter = v, 0f, 0.5f, Pm);
                    Slider(x, "Rattle chance", () => profile.RattleChance, v => profile.RattleChance = v, 0f, 1f, Percent);
                }
            });

            Section(b, "Cab mix and distance", ShowMix, x =>
            {
                Slider(x, "Own car / loco", () => S.InteriorMix.CurrentCarVolume, v => S.InteriorMix.CurrentCarVolume = v, 0f, 1f, Gain);
                Slider(x, "Next car", () => S.InteriorMix.AdjacentCar1Volume, v => S.InteriorMix.AdjacentCar1Volume = v, 0f, 1f, Gain);
                Slider(x, "  its near truck: share of the cut", () => S.InteriorMix.AdjacentNearEndCutFraction,
                    v => S.InteriorMix.AdjacentNearEndCutFraction = v, 0f, 1f,
                    v => F(v * 100f, "0") + "% = " + F(20f * (float)Math.Log10(Math.Max(1e-4f, CameraRouter.PartialCut(S.InteriorMix.AdjacentCar1Volume, v))), "0.0") + " dB");
                Slider(x, "Second car away", () => S.InteriorMix.AdjacentCar2Volume, v => S.InteriorMix.AdjacentCar2Volume = v, 0f, 1f, Gain);
                Slider(x, "Outside: audible up to", () => S.Routing.AudibleCutoffM, v => S.Routing.AudibleCutoffM = v, 20f, 300f, v => F(v, "0") + " m");
                Slider(x, "Outside: full volume up to", () => S.Routing.FullVolumeDistanceM, v => S.Routing.FullVolumeDistanceM = v, 0.5f, 40f,
                    v => F(v, "0.0") + " m, then -6 dB per doubling");
            });

            Section(b, "Masking (loud sounds bury quieter ones)", ShowMasking, x =>
            {
                Toggle(x, "Masking", () => S.Masking.Enabled, v => S.Masking.Enabled = v);
                Slider(x, "Masked when quieter by", () => S.Masking.ThresholdDb, v => S.Masking.ThresholdDb = v, 0f, 30f, v => F(v, "0.0") + " dB");
                Slider(x, "Masked sounds lose up to", () => S.Masking.ReductionDb, v => S.Masking.ReductionDb = v, 0f, 40f, v => F(v, "0.0") + " dB");
                Slider(x, "Masking lasts (20 dB fall)", () => S.Masking.ReleaseSeconds, v => S.Masking.ReleaseSeconds = v, 0.01f, 0.5f, v => F(v * 1000f, "0") + " ms");
            });

            Section(b, "Bridges and tunnels", ShowStructures, x =>
            {
                Slider(x, "Bridge volume", () => S.Structures.BridgeVolume, v => S.Structures.BridgeVolume = v, 0.5f, 3f, Gain);
                Slider(x, "Steel bridge pitch", () => S.Structures.BridgePitch, v => S.Structures.BridgePitch = v, 0.7f, 1.3f, Pitch);
                Slider(x, "Bridge reverb length", () => S.Structures.BridgeReverbDecaySeconds, v => S.Structures.BridgeReverbDecaySeconds = v, 0.1f, 3f, Seconds);
                Slider(x, "Bridge reverb level", () => S.Structures.BridgeReverbLevelMb, v => S.Structures.BridgeReverbLevelMb = v, -4000f, 0f, v => F(v / 100f, "0.0") + " dB");
                Slider(x, "Tunnel volume", () => S.Structures.TunnelVolume, v => S.Structures.TunnelVolume = v, 0.5f, 3f, Gain);
                Slider(x, "Tunnel low-pass", () => S.Structures.TunnelLowPassHz, v => S.Structures.TunnelLowPassHz = v, 500f, 22000f, v => F(v, "0") + " Hz");
                Slider(x, "Tunnel reverb length", () => S.Structures.TunnelReverbDecaySeconds, v => S.Structures.TunnelReverbDecaySeconds = v, 0.1f, 5f, Seconds);
            });

            Section(b, "Low-speed brakes", ShowBrakes, x =>
            {
                Slider(x, "Hand brakes count as", () => S.LowSpeedBrakes.HandbrakeWeight, v => S.LowSpeedBrakes.HandbrakeWeight = v, 0f, 2f,
                    v => F(v * 100f, "0") + "% of an air application",
                    tip: "A car moving with its hand brake on sounds like an air application of the same brake force. 0 = silent.");
                Slider(x, "Fade out over the last", () => S.LowSpeedBrakes.StopFadeDistanceM, v => S.LowSpeedBrakes.StopFadeDistanceM = v, 0f, 10f, v => F(v, "0.00") + " m");
                Slider(x, "Sudden stop release", () => S.LowSpeedBrakes.StopReleaseSeconds, v => S.LowSpeedBrakes.StopReleaseSeconds = v, 0.01f, 1f, Seconds);
                Slider(x, "Fade in over", () => S.LowSpeedBrakes.FadeInKmh, v => S.LowSpeedBrakes.FadeInKmh = v, 0f, 20f, Speed);
                Slider(x, "Full volume at cylinder", () => S.LowSpeedBrakes.FullCylinderPressurePsi, v => S.LowSpeedBrakes.FullCylinderPressurePsi = v, 1f, 80f, v => F(v, "0") + " psi");
                for (int l = 0; l < BrakeLayerMix.Count; l++)
                {
                    var id = (BrakeLayer)l;
                    Slider(x, id + " volume", () => S.LowSpeedBrakes.Layers.Get(id).Volume, v => S.LowSpeedBrakes.Layers.Get(id).Volume = v, 0f, 2f, Gain);
                }
            });

            Section(b, "Debug", ShowDebug, x =>
            {
                x.AddButton("Open sound log (nearest trucks)", SoundLogWindow.Open)
                    .Tooltip("Sound log", "Every sound of the trucks nearest the camera: file, volume, pitch, distance, why it played and whether it was masked. Logs only while the window is open.");
                Toggle(x, "Joint log in Player.log (next world load)", () => S.DebugJoints, v => S.DebugJoints = v);
                x.AddLabel("Window key: " + S.Ui.Hotkey + " (Ui.Hotkey in the settings file, after a restart).");
            });
        }

        private static void Section(UIPanelBuilder b, string title, UIState<bool> state, Action<UIPanelBuilder> content)
        {
            b.AddExpandable(title, state, content, ExpandableStyle.SectionHeader);
        }

        private static void Slider(UIPanelBuilder b, string label, Func<float> get, Action<float> set, float min, float max,
            Func<float, string> shown, bool whole = false, string tip = null)
        {
            var field = b.AddField(label, b.AddSlider(get, () => shown(get()), v => Changed(() => set(v)), min, max, whole));
            if (tip != null) field.Tooltip(label, tip);
        }

        private static void Toggle(UIPanelBuilder b, string label, Func<bool> get, Action<bool> set)
        {
            b.AddField(label, b.AddToggle(get, v => Changed(() => set(v))));
        }

        private static void Changed(Action apply)
        {
            try
            {
                apply();
                S?.Normalize();
            }
            catch (Exception e)
            {
                _status = "Error: " + e.Message;
            }
        }

        private static void Run(Func<string> action, UIPanelBuilder builder)
        {
            try { _status = action != null ? action() : ""; }
            catch (Exception ex) { _status = "Error: " + ex.Message; }
            // Reload and Defaults replace the settings object: redraw every control from it.
            builder.Rebuild();
        }

        private static string F(float v, string fmt) => v.ToString(fmt, CultureInfo.InvariantCulture);
        private static string Speed(float kmh) => F(kmh, "0.0") + " km/h (" + F(kmh / 1.609344f, "0.0") + " mph)";
        private static string Pm(float fraction) => "±" + F(fraction * 100f, "0") + "%";
        private static string Percent(float fraction) => F(fraction * 100f, "0") + "%";
        private static string Metres(float m) => F(m, "0.0") + " m";
        private static string Seconds(float s) => F(s, "0.00") + " s";
        private static string Whole(float v) => F((float)Math.Round(v), "0");

        private static string Gain(float g)
        {
            if (g <= 0.0001f) return F(g, "0.00") + " (off)";
            return F(g, "0.00") + " (" + F(20f * (float)Math.Log10(g), "+0.0;-0.0") + " dB)";
        }

        private static string Pitch(float p) => F(p, "0.00") + " (" + F(12f * (float)(Math.Log(p) / Math.Log(2.0)), "+0.0;-0.0") + " st)";
    }
}
