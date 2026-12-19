namespace DynamicTrackAcoustics.Core
{
    /// <summary>
    /// Strict one-shot voice budget (default 16 for joints / switches / rattle). When full, a new sound steals the
    /// voice farthest from the camera, but only if the new sound is closer.
    /// </summary>
    public sealed class VoicePool
    {
        private readonly float[] _remaining;
        private readonly float[] _distance;
        private readonly bool[] _busy;
        private readonly int[] _generation;

        public VoicePool(int capacity)
        {
            if (capacity < 1) capacity = 1;
            _remaining = new float[capacity];
            _distance = new float[capacity];
            _busy = new bool[capacity];
            _generation = new int[capacity];
        }

        public int Capacity => _busy.Length;

        public int ActiveCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _busy.Length; i++) if (_busy[i]) n++;
                return n;
            }
        }

        public bool IsBusy(int voice) => _busy[voice];

        /// <summary>Counts the sounds started on a voice, so a sound that was stolen can be told apart from its successor.</summary>
        public int Generation(int voice) => _generation[voice];

        /// <returns>Voice index to play on (any sound on it must be replaced), or -1 if the request loses.</returns>
        public int Acquire(float distance, float durationSeconds)
        {
            int victim = -1;
            float farthest = float.MinValue;
            for (int i = 0; i < _busy.Length; i++)
            {
                if (!_busy[i]) { victim = i; break; }
                if (_distance[i] > farthest) { farthest = _distance[i]; victim = i; }
            }
            if (victim < 0) return -1;
            if (_busy[victim] && !(farthest > distance)) return -1;

            _busy[victim] = true;
            _generation[victim]++;
            _distance[victim] = distance;
            _remaining[victim] = durationSeconds > 0f ? durationSeconds : 0.5f;
            return victim;
        }

        public void Update(float dt)
        {
            for (int i = 0; i < _busy.Length; i++)
            {
                if (!_busy[i]) continue;
                _remaining[i] -= dt;
                if (_remaining[i] <= 0f) _busy[i] = false;
            }
        }

        public void Clear()
        {
            for (int i = 0; i < _busy.Length; i++) _busy[i] = false;
        }
    }
}
