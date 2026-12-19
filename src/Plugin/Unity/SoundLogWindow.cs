using DynamicTrackAcoustics.Core;
using TMPro;
using UI.Builder;
using UI.Windows;
using UnityEngine;

namespace DynamicTrackAcoustics.Unity
{
    /// <summary>
    /// Debug window: the sounds played for the trucks nearest the camera, newest first, in a scroll view. The engine
    /// fills the log only while this window is open (see <see cref="Active"/>).
    /// </summary>
    internal sealed class SoundLogWindow : BuilderWindowBase
    {
        public const string Id = "cristian.pruteanu.dynamic-track-acoustics.sound-log";
        private const int ShownLines = 300;

        public static readonly SoundLog Log = new SoundLog(ShownLines);

        public override string Identifier => Id;

        protected override string Title => "Sound log: nearest trucks";

        public override WindowConfig Config =>
            WindowConfig.Resizable(new Vector2Int(900, 520), new Vector2Int(500, 250), new Vector2Int(1800, 1400), Window.Position.LowerLeft);

        private static SoundLogWindow _instance;

        private bool IsShown => Window != null && Window.IsShown;

        /// <summary>The log while the window is open, otherwise null (the engine then logs nothing).</summary>
        public static SoundLog Active => _instance != null && _instance.IsShown ? Log : null;

        public static void Open()
        {
            var manager = WindowManager.Shared;
            if (manager == null) return;
            if (_instance == null) _instance = manager.CreateWindowWithComponent<SoundLogWindow>();
            _instance.Show();
            _instance.Window.OrderFront();
        }

        protected override void BuildContent(UIPanelBuilder builder)
        {
            builder.ButtonStrip(b =>
            {
                b.AddButton(Log.Paused ? "Resume" : "Pause", () =>
                {
                    Log.Paused = !Log.Paused;
                    builder.Rebuild();
                });
                b.AddButton("Clear", Log.Clear);
                b.AddButton("Copy to clipboard", () => GUIUtility.systemCopyBuffer = Log.Header + "\n\n" + Log.Text(ShownLines));
            });
            builder.AddSlider(() => Log.Sources, () => "Trucks logged: " + Log.Sources, v => Log.Sources = Mathf.RoundToInt(v), 1f, 12f, true);
            var header = builder.AddLabel("", t => Style(t, 13f)).GetComponent<TMP_Text>();
            TMP_Text lines = null;
            builder.VScrollView(s => lines = s.AddLabel("", t => Style(t, 12f)).GetComponent<TMP_Text>());
            header.gameObject.AddComponent<SoundLogUpdater>().Configure(header, lines);
        }

        private static void Style(TMP_Text t, float size)
        {
            t.fontSize = size;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.richText = false;
        }
    }

    /// <summary>Copies the log into the window's labels a few times a second, only when something changed.</summary>
    internal sealed class SoundLogUpdater : MonoBehaviour
    {
        private TMP_Text _header, _lines;
        private int _version = -1;
        private string _headerText;
        private float _next;

        public void Configure(TMP_Text header, TMP_Text lines)
        {
            _header = header;
            _lines = lines;
        }

        private void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.2f;
            var log = SoundLogWindow.Log;
            if (_header != null && _headerText != log.Header)
            {
                _headerText = log.Header;
                _header.text = string.IsNullOrEmpty(_headerText) ? "(no trucks near the camera)" : _headerText;
            }
            if (_lines != null && _version != log.Version)
            {
                _version = log.Version;
                _lines.text = log.Count == 0 ? "(nothing played yet)" : log.Text(300);
            }
        }
    }
}
