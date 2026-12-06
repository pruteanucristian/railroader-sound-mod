namespace DynamicTrackAcoustics.Core
{
    public enum TrackFeatureKind
    {
        /// <summary>Switch frog (crossing nose): pronounced metallic impact.</summary>
        Frog,
        /// <summary>Switch heel: exit joints of the turnout.</summary>
        Heel
    }

    /// <summary>A point feature on a track segment, at a distance from the segment start.</summary>
    public readonly struct TrackFeature
    {
        public readonly TrackFeatureKind Kind;
        public readonly float PositionM;
        /// <summary>Stable id of the feature within its segment (used for the deterministic hash).</summary>
        public readonly int Key;
        /// <summary>Switch thrown to the diverging route.</summary>
        public readonly bool Reversed;

        public TrackFeature(TrackFeatureKind kind, float positionM, int key, bool reversed)
        {
            Kind = kind;
            PositionM = positionM;
            Key = key;
            Reversed = reversed;
        }
    }

    public enum CrossingKind
    {
        Joint,
        SegmentBoundary,
        Frog,
        Heel
    }

    /// <summary>An axle passed over something that should make a sound.</summary>
    public readonly struct Crossing
    {
        public readonly CrossingKind Kind;
        /// <summary>Segment id, or "a|b" for a boundary between two segments.</summary>
        public readonly string SegmentKey;
        public readonly int Index;
        /// <summary>-1 = both rails (parallel joints), 0/1 = single rail (staggered joints).</summary>
        public readonly int Rail;
        public readonly bool Reversed;
        public readonly uint Hash;

        public Crossing(CrossingKind kind, string segmentKey, int index, int rail, bool reversed, uint hash)
        {
            Kind = kind;
            SegmentKey = segmentKey;
            Index = index;
            Rail = rail;
            Reversed = reversed;
            Hash = hash;
        }

        public bool IsSwitch => Kind == CrossingKind.Frog || Kind == CrossingKind.Heel;
    }
}
