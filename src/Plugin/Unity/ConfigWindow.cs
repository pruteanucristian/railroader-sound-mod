using System;
using System.Globalization;
using DynamicTrackAcoustics.Core;
using UnityEngine;

namespace DynamicTrackAcoustics.Unity
{
    /// <summary>
    /// In-game tuning window (IMGUI), toggled with Ctrl+Shift+A. Sliders change the live settings object, so the
    /// engine hears the change on the next joint. "Save" writes TrackAcoustics.settings.json in the mod folder;
    /// "Reload" and "Defaults" replace the settings and rebuild the engine.
    /// </summary>
    internal sealed class ConfigWindow : MonoBehaviour
    {
        private const int WindowId = 0x7A3C01;
        private const float LabelWidth = 230f;
        private const float SliderWidth = 210f;
        private const float ValueWidth = 130f;

        private Rect _rect = new Rect(60f, 60f, 620f, 760f);
        private Vector2 _scroll;
        private bool _visible;
        private string _status = "";
        private bool _railsChanged;

        private bool _showJoints = true, _showClasses = true, _showMix = true, _showStructures, _showBrakes, _showDebug;

        /// <summary>Called when the rail lengths change: forget the axles' joint positions (no burst of clacks).</summary>
        public Action ResetTracking;
        public Func<string> Save;
        public Func<string> Reload;
        public Func<string> Defaults;

        private static AcousticsSettings S => TrackAcousticsMod.Settings;

        private void Update()
        {
            if (!_visible) return;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void OnGUI()
        {
            var e = Event.current;
            if (e != null && e.type == EventType.KeyDown && e.control && e.shift && e.keyCode == KeyCode.A)
            {
                _visible = !_visible;
                e.Use();
            }
            if (!_visible || S == null) return;
            _rect = GUILayout.Window(WindowId, _rect, Draw, "Dynamic Track Acoustics  (Ctrl+Shift+A)");
        }

        private void Draw(int id)
        {
            var s = S;
            _railsChanged = false;
            _scroll = GUILayout.BeginScrollView(_scroll);

            s.MuteStockJoints = GUILayout.Toggle(s.MuteStockJoints, " Mute the game's own joint clacks");

            if (Section("Joints", ref _showJoints))
            {
                var j = s.Joints;
                j.VolumeJitter = Slider("Per-joint level variation", j.VolumeJitter, 0f, 0.9f, Pm(j.VolumeJitter));
                j.SpeedAttenuationDb = Slider("Level drop with speed", j.SpeedAttenuationDb, 0f, 20f, F(j.SpeedAttenuationDb, "0.0") + " dB");
                j.SpeedAttenuationStartKmh = Slider("  drop starts at", j.SpeedAttenuationStartKmh, 0f, 100f, Speed(j.SpeedAttenuationStartKmh));
                j.SpeedAttenuationEndKmh = Slider("  full drop at", j.SpeedAttenuationEndKmh, 0f, 140f, Speed(j.SpeedAttenuationEndKmh));
                j.HighBankSpeedKmh = Slider("Crossover to Joint_High", j.HighBankSpeedKmh, 0f, 80f, Speed(j.HighBankSpeedKmh));
                j.AutoPitchStartKmh = Slider("Auto-pitch starts at", j.AutoPitchStartKmh, 0f, 60f, Speed(j.AutoPitchStartKmh));
                j.LowBankPitch = Slider("Low samples pitch (steady)", j.LowBankPitch, 0.5f, 2f, Pitch(j.LowBankPitch));
                j.AutoPitchMax = Slider("Max pitch (at crossover)", j.AutoPitchMax, 0.5f, 2f, Pitch(j.AutoPitchMax));
                j.AutoPitchSteps = (int)Math.Round(Slider("Pitch steps", j.AutoPitchSteps, 1f, 16f, j.AutoPitchSteps.ToString(CultureInfo.InvariantCulture)));
                j.HighBankPitch = Slider("Joint_High pitch", j.HighBankPitch, 0.5f, 2f, Pitch(j.HighBankPitch));
                if (j.AutoPitchStartKmh >= j.HighBankSpeedKmh)
                    GUILayout.Label("  (auto-pitch start is at or above the crossover: no pitch steps)");
                j.DrivenAxleVolumeBoost = Slider("Driven axle boost", j.DrivenAxleVolumeBoost, 0f, 1f, "+" + F(j.DrivenAxleVolumeBoost * 100f, "0") + "%");
                j.FrogVolume = Slider("Frog volume", j.FrogVolume, 0f, 3f, Gain(j.FrogVolume));
                j.HeelVolume = Slider("Heel volume", j.HeelVolume, 0f, 3f, Gain(j.HeelVolume));
                j.RattleVolume = Slider("Rattle volume", j.RattleVolume, 0f, 3f, Gain(j.RattleVolume));
                j.ReversedRattleBoost = Slider("Rattle boost, diverging route", j.ReversedRattleBoost, 0f, 2f, "+" + F(j.ReversedRattleBoost * 100f, "0") + "%");
                j.MinSpeedKmh = Slider("No joints below", j.MinSpeedKmh, 0f, 10f, Speed(j.MinSpeedKmh));
            }

            if (Section("Track classes (editor class, else MOW class)", ref _showClasses))
            {
                for (int c = 1; c <= 5; c++)
                {
                    TrackClassProfile p;
                    if (!s.TrackClasses.TryGetValue(c.ToString(CultureInfo.InvariantCulture), out p) || p == null) continue;
                    GUILayout.Label("Class " + c);
                    float rail = Slider("  rail length", p.RailLengthM, 5f, 60f, F(p.RailLengthM, "0.0") + " m");
                    if (Math.Abs(rail - p.RailLengthM) > 1e-4f) { p.RailLengthM = rail; _railsChanged = true; }
                    p.JointVolume = Slider("  joint volume", p.JointVolume, 0f, 2f, Gain(p.JointVolume));
                    p.PitchJitter = Slider("  pitch variation", p.PitchJitter, 0f, 0.5f, Pm(p.PitchJitter));
                    p.RattleChance = Slider("  rattle chance", p.RattleChance, 0f, 1f, F(p.RattleChance * 100f, "0") + "%");
                }
            }

            if (Section("Cab mix (camera in a car)", ref _showMix))
            {
                var m = s.InteriorMix;
                m.CurrentCarVolume = Slider("Own car / loco", m.CurrentCarVolume, 0f, 1f, Gain(m.CurrentCarVolume));
                m.AdjacentCar1Volume = Slider("Next car", m.AdjacentCar1Volume, 0f, 1f, Gain(m.AdjacentCar1Volume));
                m.AdjacentCar2Volume = Slider("Second car away", m.AdjacentCar2Volume, 0f, 1f, Gain(m.AdjacentCar2Volume));
                s.Routing.AudibleCutoffM = Slider("Outside cameras: audible up to", s.Routing.AudibleCutoffM, 20f, 300f, F(s.Routing.AudibleCutoffM, "0") + " m");
            }

            if (Section("Bridges and tunnels", ref _showStructures))
            {
                var t = s.Structures;
                t.BridgeVolume = Slider("Bridge volume", t.BridgeVolume, 0.5f, 3f, Gain(t.BridgeVolume));
                t.BridgePitch = Slider("Steel bridge pitch", t.BridgePitch, 0.7f, 1.3f, Pitch(t.BridgePitch));
                t.BridgeReverbDecaySeconds = Slider("Bridge reverb length", t.BridgeReverbDecaySeconds, 0.1f, 3f, F(t.BridgeReverbDecaySeconds, "0.00") + " s");
                t.BridgeReverbLevelMb = Slider("Bridge reverb level", t.BridgeReverbLevelMb, -4000f, 0f, F(t.BridgeReverbLevelMb / 100f, "0.0") + " dB");
                t.TunnelVolume = Slider("Tunnel volume", t.TunnelVolume, 0.5f, 3f, Gain(t.TunnelVolume));
                t.TunnelLowPassHz = Slider("Tunnel low-pass", t.TunnelLowPassHz, 500f, 22000f, F(t.TunnelLowPassHz, "0") + " Hz");
                t.TunnelReverbDecaySeconds = Slider("Tunnel reverb length", t.TunnelReverbDecaySeconds, 0.1f, 5f, F(t.TunnelReverbDecaySeconds, "0.00") + " s");
            }

            if (Section("Low-speed brakes", ref _showBrakes))
            {
                var b = s.LowSpeedBrakes;
                b.StopFadeDistanceM = Slider("Fade out over the last", b.StopFadeDistanceM, 0f, 10f, F(b.StopFadeDistanceM, "0.00") + " m");
                b.StopReleaseSeconds = Slider("Sudden stop release", b.StopReleaseSeconds, 0.01f, 1f, F(b.StopReleaseSeconds, "0.00") + " s");
                b.FadeInKmh = Slider("Fade in over", b.FadeInKmh, 0f, 20f, Speed(b.FadeInKmh));
                b.FullCylinderPressurePsi = Slider("Full volume at cylinder", b.FullCylinderPressurePsi, 1f, 80f, F(b.FullCylinderPressurePsi, "0") + " psi");
                for (int l = 0; l < BrakeLayerMix.Count; l++)
                {
                    var layer = b.Layers.Get((BrakeLayer)l);
                    if (layer == null) continue;
                    layer.Volume = Slider("  " + (BrakeLayer)l + " volume", layer.Volume, 0f, 2f, Gain(layer.Volume));
                }
            }

            if (Section("Debug", ref _showDebug))
            {
                GUILayout.Label("Joint log (Player.log): " + (s.DebugJoints ? "on, " + s.DebugJointCount + " joints per world load" : "off") +
                                ". Takes effect on the next world load.");
                s.DebugJoints = GUILayout.Toggle(s.DebugJoints, " DebugJoints");
            }

            GUILayout.EndScrollView();

            if (GUI.changed) s.Normalize();
            if (_railsChanged) ResetTracking?.Invoke();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Save to settings file")) _status = Run(Save);
            if (GUILayout.Button("Reload file")) _status = Run(Reload);
            if (GUILayout.Button("Defaults")) _status = Run(Defaults);
            if (GUILayout.Button("Close")) _visible = false;
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(_status)) GUILayout.Label(_status);

            GUI.DragWindow();
        }

        private static string Run(Func<string> action)
        {
            try { return action != null ? action() : ""; }
            catch (Exception ex) { return "Error: " + ex.Message; }
        }

        private static bool Section(string title, ref bool open)
        {
            GUILayout.Space(6f);
            open = GUILayout.Toggle(open, (open ? "▼ " : "► ") + title, GUI.skin.button);
            return open;
        }

        private static float Slider(string label, float value, float min, float max, string shown)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(LabelWidth));
            float v = GUILayout.HorizontalSlider(value, min, max, GUILayout.Width(SliderWidth));
            GUILayout.Label(shown, GUILayout.Width(ValueWidth));
            GUILayout.EndHorizontal();
            return v;
        }

        private static string F(float v, string fmt) => v.ToString(fmt, CultureInfo.InvariantCulture);
        private static string Speed(float kmh) => F(kmh, "0.0") + " km/h (" + F(kmh / 1.609344f, "0.0") + " mph)";
        private static string Pm(float fraction) => "±" + F(fraction * 100f, "0") + "%";

        private static string Gain(float g)
        {
            if (g <= 0.0001f) return F(g, "0.00") + " (off)";
            return F(g, "0.00") + " (" + F(20f * (float)Math.Log10(g), "+0.0;-0.0") + " dB)";
        }

        private static string Pitch(float p) => F(p, "0.00") + " (" + F(12f * (float)(Math.Log(p) / Math.Log(2.0)), "+0.0;-0.0") + " st)";
    }
}
