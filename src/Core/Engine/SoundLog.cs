using System.Text;

namespace DynamicTrackAcoustics.Core
{
    /// <summary>
    /// Debug log of the sounds played for the sources nearest the camera: the engine adds one line per one-shot and
    /// keeps a header (the nearest trucks and their brake loops). Only filled while the engine's Log is set.
    /// </summary>
    public sealed class SoundLog
    {
        private readonly string[] _lines;
        private int _next;
        private int _count;

        public SoundLog(int capacity = 300)
        {
            _lines = new string[capacity < 1 ? 1 : capacity];
        }

        /// <summary>How many trucks nearest the camera are logged.</summary>
        public int Sources { get; set; } = 4;
        /// <summary>No new lines while paused (the header still updates).</summary>
        public bool Paused { get; set; }
        /// <summary>The nearest trucks and the brake loops playing on their cars, refreshed by the engine.</summary>
        public string Header { get; set; } = "";
        /// <summary>Changes whenever a line is added or the log is cleared.</summary>
        public int Version { get; private set; }
        public int Count => _count;

        public void Add(string line)
        {
            if (Paused) return;
            _lines[_next] = line;
            _next = (_next + 1) % _lines.Length;
            if (_count < _lines.Length) _count++;
            Version++;
        }

        public void Clear()
        {
            for (int i = 0; i < _lines.Length; i++) _lines[i] = null;
            _next = 0;
            _count = 0;
            Version++;
        }

        /// <summary>The newest lines first, at most max of them, one per line.</summary>
        public string Text(int max)
        {
            var sb = new StringBuilder();
            int n = max < _count ? max : _count;
            for (int k = 0; k < n; k++)
            {
                int i = (_next - 1 - k + _lines.Length * 2) % _lines.Length;
                if (k > 0) sb.Append('\n');
                sb.Append(_lines[i]);
            }
            return sb.ToString();
        }
    }
}
