namespace DynamicTrackAcoustics.Core
{
    /// <summary>
    /// Continuous joint grid across segments: chainage (running distance along the line) at the segment's start and
    /// whether it grows (+1) or shrinks (-1) along the segment. Joints sit where the chainage is a multiple of the rail
    /// length, so rails run on over segment boundaries instead of restarting at every graph node.
    /// </summary>
    public readonly struct JointGrid
    {
        public readonly double ChainageAtStartM;
        public readonly int Direction;

        public JointGrid(double chainageAtStartM, int direction)
        {
            ChainageAtStartM = chainageAtStartM;
            Direction = direction < 0 ? -1 : 1;
        }

        /// <summary>Joints counted from the segment start (no continuity with neighbours).</summary>
        public static JointGrid Local => new JointGrid(0.0, 1);

        public double ChainageAt(float distanceM) => ChainageAtStartM + Direction * (double)distanceM;
        public float DistanceAt(double chainageM) => (float)((chainageM - ChainageAtStartM) * Direction);
    }

    /// <summary>Where rail joints sit along a segment, for a given region and track class.</summary>
    public readonly struct JointLayout
    {
        public readonly float RailLengthM;
        /// <summary>US practice: the second rail's joints are offset by half a rail length.</summary>
        public readonly bool Staggered;

        public JointLayout(float railLengthM, bool staggered)
        {
            RailLengthM = railLengthM;
            Staggered = staggered;
        }

        /// <summary>
        /// EU: parallel joints, rail length from the MOW class profile (9-18 m).
        /// US: staggered joints, fixed 39 ft rail; the MOW class still sets volume, rattle and pitch jitter.
        /// </summary>
        public static JointLayout For(RegionPreset region, TrackClassProfile profile, JointSettings joints)
        {
            if (region == RegionPreset.US) return new JointLayout(joints.USRailLengthM, true);
            return new JointLayout(profile.RailLengthM, false);
        }
    }
}
