using System;
using DynamicTrackAcoustics.Core;
using UI.Builder;
using UI.Windows;
using UnityEngine;

namespace DynamicTrackAcoustics.Unity
{
    /// <summary>
    /// The tuning window: a native game window (opaque, takes the mouse, remembers its place), holding
    /// <see cref="SettingsPanel"/>. Opened with the hotkey (default Ctrl+Shift+X) or from Preferences &gt; Mods.
    /// </summary>
    internal sealed class TuningWindow : BuilderWindowBase
    {
        public const string Id = "cristian.pruteanu.dynamic-track-acoustics";

        public override string Identifier => Id;

        protected override string Title => "Dynamic Track & Brake Acoustics";

        public override WindowConfig Config =>
            WindowConfig.Resizable(new Vector2Int(560, 720), new Vector2Int(420, 300), new Vector2Int(900, 1400), Window.Position.CenterRight);

        protected override void BuildContent(UIPanelBuilder builder) => SettingsPanel.Build(builder);

        private static TuningWindow _instance;

        private bool IsShown => Window != null && Window.IsShown;

        /// <summary>The window of the current scene's window manager, created on first use; null outside the game UI.</summary>
        private static TuningWindow Instance()
        {
            var manager = WindowManager.Shared;
            if (manager == null) return null;
            if (_instance == null) _instance = manager.CreateWindowWithComponent<TuningWindow>();
            return _instance;
        }

        public static void Toggle()
        {
            var w = Instance();
            if (w == null) return;
            if (w.IsShown) w.Window.CloseWindow();
            else Open();
        }

        public static void Open()
        {
            var w = Instance();
            if (w == null) return;
            w.Show();
            w.Window.OrderFront();
        }

        /// <summary>Redraws the controls after the settings object was replaced (reload, defaults).</summary>
        public static void RebuildIfOpen()
        {
            if (_instance != null && _instance.IsShown) _instance.RebuildPanel();
        }
    }

    /// <summary>Opens the tuning window on its key combination (Ui.Hotkey, e.g. "Ctrl+Shift+X").</summary>
    internal sealed class ConfigHotkey : MonoBehaviour
    {
        private Hotkey _key;
        private string _parsed;
        public Action<string> Warn;

        private void OnGUI()
        {
            var e = Event.current;
            if (e == null || e.type != EventType.KeyDown || e.keyCode == KeyCode.None) return;
            var settings = TrackAcousticsMod.Settings;
            string text = settings?.Ui?.Hotkey ?? "Ctrl+Shift+X";
            if (_parsed != text)
            {
                _parsed = text;
                if (!Hotkey.TryParse(text, out _key))
                {
                    Warn?.Invoke("Ui.Hotkey \"" + text + "\" is not a key combination, using Ctrl+Shift+X");
                    Hotkey.TryParse("Ctrl+Shift+X", out _key);
                }
            }
            if (!_key.Matches(e)) return;
            e.Use();
            try { TuningWindow.Toggle(); }
            catch (Exception ex) { Warn?.Invoke("tuning window: " + ex.Message); }
        }
    }

    /// <summary>A key with modifiers, parsed from "Ctrl+Shift+X" (Ctrl, Shift, Alt; the key is a Unity KeyCode name).</summary>
    internal struct Hotkey
    {
        public KeyCode Key;
        public bool Ctrl, Shift, Alt;

        public static bool TryParse(string text, out Hotkey key)
        {
            key = default(Hotkey);
            if (string.IsNullOrWhiteSpace(text)) return false;
            foreach (var raw in text.Split('+'))
            {
                string part = raw.Trim();
                if (part.Length == 0) return false;
                switch (part.ToLowerInvariant())
                {
                    case "ctrl": case "control": key.Ctrl = true; continue;
                    case "shift": key.Shift = true; continue;
                    case "alt": key.Alt = true; continue;
                }
                if (key.Key != KeyCode.None) return false;
                try { key.Key = (KeyCode)Enum.Parse(typeof(KeyCode), part, true); }
                catch { return false; }
            }
            return key.Key != KeyCode.None;
        }

        public bool Matches(Event e) => e.keyCode == Key && e.control == Ctrl && e.shift == Shift && e.alt == Alt;
    }
}
