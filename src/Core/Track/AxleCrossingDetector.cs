using System;
using System.Collections.Generic;

namespace DynamicTrackAcoustics.Core
{
    public readonly struct AxleKey : IEquatable<AxleKey>
    {
        public readonly string CarId;
        public readonly int Axle;

        public AxleKey(string carId, int axle)
        {
            CarId = carId;
            Axle = axle;
        }

        public bool Equals(AxleKey other) => Axle == other.Axle && string.Equals(CarId, other.CarId, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is AxleKey k && Equals(k);
        public override int GetHashCode() => ((CarId != null ? StringComparer.Ordinal.GetHashCode(CarId) : 0) * 397) ^ Axle;
    }

    /// <summary>
    /// Tracks each axle's position along its current track segment and reports every joint, segment boundary,
    /// frog and heel it rolls over between two updates.
    ///
    /// Joints on rail r sit at (k + offset_r) * RailLength from the segment start (offset 0 for the first rail,
    /// 0.5 for the second rail on staggered track). A joint is crossed when
    /// FloorToInt(distance / RailLength - offset) changes, so both directions of travel and several joints per
    /// frame are handled.
    /// </summary>
    public sealed class AxleCrossingDetector
    {
        /// <summary>A jump larger than this in one update is treated as a teleport/rerail: no sounds.</summary>
        public const float TeleportThresholdM = 50f;

        private struct State
        {
            public string SegmentId;
            public float Distance;
            public float Length;
            public JointLayout Layout;
            public JointGrid Grid;
        }

        /// <summary>On a segment change the old range is run this far past the node, so a joint on the node is heard once.</summary>
        private const float NodeOverrunM = 0.005f;

        private readonly Dictionary<AxleKey, State> _states = new Dictionary<AxleKey, State>();
        private readonly List<AxleKey> _scratch = new List<AxleKey>();
        private readonly JointSettings _settings;

        public AxleCrossingDetector(JointSettings settings)
        {
            _settings = settings ?? new JointSettings();
        }

        public int TrackedAxles => _states.Count;

        /// <param name="segmentLengthM">Length of the segment, or 0 if unknown.</param>
        /// <param name="features">Frogs/heels on the segment, or null.</param>
        /// <param name="emit">False keeps positions up to date without producing crossings (e.g. below min speed).</param>
        public void Update(AxleKey key, string segmentId, float distanceM, float segmentLengthM, JointLayout layout,
            IReadOnlyList<TrackFeature> features, bool emit, List<Crossing> output)
        {
            Update(key, segmentId, distanceM, segmentLengthM, layout, JointGrid.Local, features, emit, output);
        }

        /// <param name="grid">Where the joint grid sits on this segment (continuous chainage across segments).</param>
        public void Update(AxleKey key, string segmentId, float distanceM, float segmentLengthM, JointLayout layout,
            JointGrid grid, IReadOnlyList<TrackFeature> features, bool emit, List<Crossing> output)
        {
            State prev;
            bool known = _states.TryGetValue(key, out prev);
            _states[key] = new State { SegmentId = segmentId, Distance = distanceM, Length = segmentLengthM, Layout = layout, Grid = grid };
            if (!known || prev.SegmentId == null || segmentId == null) return;

            int budget = _settings.MaxCrossingsPerFrame;
            if (!string.Equals(prev.SegmentId, segmentId, StringComparison.Ordinal))
            {
                if (!emit) return;
                if (_settings.JointAtSegmentBoundaries)
                {
                    string boundary = BoundaryKey(prev.SegmentId, segmentId);
                    output.Add(new Crossing(CrossingKind.SegmentBoundary, boundary, 0, -1, false,
                        JointHash.Compute(boundary, 0, -1)));
                    return;
                }
                // The axle left the old segment by its nearer end and entered the new one by its nearer end: finish
                // the old range up to (just past) the node and start the new one just after it.
                if (prev.Length <= 0f || segmentLengthM <= 0f) return;
                bool leftAtEnd = prev.Distance > prev.Length * 0.5f;
                float exit = leftAtEnd ? prev.Length + NodeOverrunM : -NodeOverrunM;
                bool enteredAtStart = distanceM < segmentLengthM * 0.5f;
                float entry = enteredAtStart ? NodeOverrunM : segmentLengthM - NodeOverrunM;
                if (Math.Abs(exit - prev.Distance) + Math.Abs(distanceM - entry) > TeleportThresholdM) return;
                EmitRails(prev.SegmentId, prev.Grid, prev.Distance, exit, prev.Layout, prev.Length, output, ref budget);
                EmitRails(segmentId, grid, entry, distanceM, layout, segmentLengthM, output, ref budget);
                return;
            }

            float from = prev.Distance;
            float to = distanceM;
            if (from == to || Math.Abs(to - from) > TeleportThresholdM || !emit) return;

            EmitRails(segmentId, grid, from, to, layout, segmentLengthM, output, ref budget);

            if (features != null)
            {
                for (int i = 0; i < features.Count && budget > 0; i++)
                {
                    var f = features[i];
                    float p = f.PositionM;
                    bool crossed = (from < p && to >= p) || (from > p && to <= p);
                    if (!crossed) continue;
                    var kind = f.Kind == TrackFeatureKind.Frog ? CrossingKind.Frog : CrossingKind.Heel;
                    int salt = f.Kind == TrackFeatureKind.Frog ? 10 : 11;
                    output.Add(new Crossing(kind, segmentId, f.Key, -1, f.Reversed, JointHash.Compute(segmentId, f.Key, salt)));
                    budget--;
                }
            }
        }

        private void EmitRails(string segmentId, JointGrid grid, float from, float to, JointLayout layout,
            float segmentLength, List<Crossing> output, ref int budget)
        {
            if (from == to) return;
            float railLength = layout.RailLengthM > 0.5f ? layout.RailLengthM : 12f;
            if (layout.Staggered)
            {
                EmitRail(segmentId, grid, from, to, railLength, 0f, 0, segmentLength, output, ref budget);
                EmitRail(segmentId, grid, from, to, railLength, 0.5f, 1, segmentLength, output, ref budget);
            }
            else
            {
                EmitRail(segmentId, grid, from, to, railLength, 0f, -1, segmentLength, output, ref budget);
            }
        }

        private void EmitRail(string segmentId, JointGrid grid, float from, float to, float railLength, float offset,
            int rail, float segmentLength, List<Crossing> output, ref int budget)
        {
            // Bar index along the chainage; with a reversed grid the order along the segment is reversed too, which
            // the a/b logic below handles like driving backwards.
            long a = (long)Math.Floor(grid.ChainageAt(from) / railLength - offset);
            long b = (long)Math.Floor(grid.ChainageAt(to) / railLength - offset);
            if (a == b) return;

            long step = b > a ? 1 : -1;
            // Moving forward from bar a to bar b crosses joints a+1..b; moving backward crosses joints a..b+1.
            long first = b > a ? a + 1 : a;
            long last = b > a ? b : b + 1;
            for (long k = first; budget > 0; k += step)
            {
                float p = grid.DistanceAt((k + offset) * (double)railLength);
                // With boundary joints the node itself is the joint; otherwise a joint on the node belongs to the
                // range that runs over it (see NodeOverrunM).
                bool inside = _settings.JointAtSegmentBoundaries
                    ? p > 0f && (segmentLength <= 0f || p < segmentLength)
                    : p >= -2f * NodeOverrunM && (segmentLength <= 0f || p <= segmentLength + 2f * NodeOverrunM);
                bool nearBoundary = _settings.JointAtSegmentBoundaries &&
                                    (p < _settings.MinBarLengthM ||
                                     (segmentLength > 0f && segmentLength - p < _settings.MinBarLengthM));
                if (inside && !nearBoundary)
                {
                    int index = (int)k;
                    output.Add(new Crossing(CrossingKind.Joint, segmentId, index, rail, false, JointHash.Compute(segmentId, index, rail)));
                    budget--;
                }
                if (k == last) break;
            }
        }

        /// <summary>Drops state for cars that no longer exist.</summary>
        public void RetainCars(HashSet<string> liveCarIds)
        {
            _scratch.Clear();
            foreach (var key in _states.Keys)
                if (key.CarId == null || !liveCarIds.Contains(key.CarId)) _scratch.Add(key);
            for (int i = 0; i < _scratch.Count; i++) _states.Remove(_scratch[i]);
        }

        public void Clear() => _states.Clear();

        /// <summary>Order-independent key, so a boundary hashes the same in both directions of travel.</summary>
        public static string BoundaryKey(string a, string b)
        {
            return string.CompareOrdinal(a, b) <= 0 ? a + "|" + b : b + "|" + a;
        }

        private static int FloorToInt(float v) => (int)Math.Floor(v);
    }
}
