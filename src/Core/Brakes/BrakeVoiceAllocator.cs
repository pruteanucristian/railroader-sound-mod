using System.Collections.Generic;

namespace DynamicTrackAcoustics.Core
{
    public readonly struct BrakeCandidate
    {
        public readonly string CarId;
        public readonly float Distance;

        public BrakeCandidate(string carId, float distance)
        {
            CarId = carId;
            Distance = distance;
        }
    }

    /// <summary>
    /// Fixed pool of brake voices (default 3) given to the nearest braking cars. A car keeps its slot (and so its
    /// pitch offset, -4% / 0% / +5%) for as long as it stays among the nearest, so the pitch never jumps when the
    /// distance ranking reshuffles.
    /// </summary>
    public sealed class BrakeVoiceAllocator
    {
        private readonly string[] _slots;
        private readonly float[] _pitchOffsets;
        private readonly List<BrakeCandidate> _sorted = new List<BrakeCandidate>();
        private readonly HashSet<string> _desired = new HashSet<string>();

        public BrakeVoiceAllocator(int capacity, float[] pitchOffsets)
        {
            _slots = new string[capacity < 0 ? 0 : capacity];
            _pitchOffsets = new float[_slots.Length];
            for (int i = 0; i < _slots.Length; i++)
                _pitchOffsets[i] = pitchOffsets != null && i < pitchOffsets.Length ? pitchOffsets[i] : 0f;
        }

        public int Capacity => _slots.Length;
        public string GetOccupant(int slot) => _slots[slot];
        public float GetPitchOffset(int slot) => _pitchOffsets[slot];

        public void Allocate(IReadOnlyList<BrakeCandidate> candidates)
        {
            _sorted.Clear();
            for (int i = 0; i < candidates.Count; i++) _sorted.Add(candidates[i]);
            _sorted.Sort((a, b) => a.Distance.CompareTo(b.Distance));

            _desired.Clear();
            for (int i = 0; i < _sorted.Count && _desired.Count < _slots.Length; i++) _desired.Add(_sorted[i].CarId);

            for (int s = 0; s < _slots.Length; s++)
                if (_slots[s] != null && !_desired.Contains(_slots[s])) _slots[s] = null;

            for (int i = 0; i < _sorted.Count && i < _slots.Length; i++)
            {
                string id = _sorted[i].CarId;
                if (IndexOf(id) >= 0) continue;
                for (int s = 0; s < _slots.Length; s++)
                {
                    if (_slots[s] != null) continue;
                    _slots[s] = id;
                    break;
                }
            }
        }

        public void Clear()
        {
            for (int s = 0; s < _slots.Length; s++) _slots[s] = null;
        }

        private int IndexOf(string id)
        {
            for (int s = 0; s < _slots.Length; s++)
                if (_slots[s] == id) return s;
            return -1;
        }
    }
}
