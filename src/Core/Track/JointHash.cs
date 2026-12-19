namespace DynamicTrackAcoustics.Core
{
    /// <summary>Independent random streams derived from one joint hash.</summary>
    public static class HashSalt
    {
        public const uint Variant = 1;
        public const uint Rattle = 2;
        public const uint Pitch = 3;
        public const uint Volume = 4;
        public const uint RattleVariant = 5;
        public const uint Sequence = 6;
        public const uint SequencePick = 7;
        public const uint Squeal = 8;
        public const uint SquealVariant = 9;
        public const uint SquealPitch = 10;
        public const uint SequenceStretch = 11;
        public const uint SequenceHalf = 12;
        public const uint AxleVolume = 13;
        public const uint AxlePitch = 14;
    }

    /// <summary>
    /// Deterministic hash of (TrackSegmentID, JointIndex, Rail). The same physical joint always produces the same
    /// hash, so a "low" joint sounds identical for every axle of the train and on every later run.
    /// Culture- and platform-independent (no string.GetHashCode).
    /// </summary>
    public static class JointHash
    {
        private const uint FnvOffset = 2166136261u;
        private const uint FnvPrime = 16777619u;

        public static uint Compute(string segmentId, int jointIndex, int rail)
        {
            uint h = FnvOffset;
            if (segmentId != null)
            {
                for (int i = 0; i < segmentId.Length; i++)
                {
                    char c = segmentId[i];
                    h = (h ^ (byte)c) * FnvPrime;
                    h = (h ^ (byte)(c >> 8)) * FnvPrime;
                }
            }
            h = MixInt(h, (uint)jointIndex);
            h = MixInt(h, (uint)(rail + 2));
            return Avalanche(h);
        }

        /// <summary>Uniform value in [0, 1) for the given salt.</summary>
        public static float Unit(uint hash, uint salt)
        {
            return (Avalanche(hash ^ (salt * 0x9E3779B9u)) >> 8) / 16777216f;
        }

        /// <summary>Uniform value in [-1, 1) for the given salt.</summary>
        public static float Signed(uint hash, uint salt) => Unit(hash, salt) * 2f - 1f;

        /// <summary>Uniform index in [0, count) for the given salt; 0 if count is not positive.</summary>
        public static int Pick(uint hash, uint salt, int count)
        {
            if (count <= 0) return 0;
            return (int)(Avalanche(hash ^ (salt * 0x9E3779B9u) ^ 0xA5A5A5A5u) % (uint)count);
        }

        private static uint MixInt(uint h, uint v)
        {
            h = (h ^ (v & 0xFF)) * FnvPrime;
            h = (h ^ ((v >> 8) & 0xFF)) * FnvPrime;
            h = (h ^ ((v >> 16) & 0xFF)) * FnvPrime;
            h = (h ^ (v >> 24)) * FnvPrime;
            return h;
        }

        private static uint Avalanche(uint x)
        {
            x ^= x >> 16;
            x *= 0x7FEB352Du;
            x ^= x >> 15;
            x *= 0x846CA68Bu;
            x ^= x >> 16;
            return x;
        }
    }
}
