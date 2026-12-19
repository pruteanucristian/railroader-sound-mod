using System;
using System.Collections.Generic;

namespace DynamicTrackAcoustics.Core
{
    /// <summary>
    /// The variants of one category split into solo cuts and sequences. A sequence is two or more files named
    /// &lt;stem&gt;_a, &lt;stem&gt;_b, ... (consecutive letters from a) in one folder: consecutive impacts of a recording,
    /// played on consecutive axles. Any other name is a solo cut.
    /// </summary>
    public sealed class SampleSet
    {
        public static readonly SampleSet Empty = new SampleSet(new int[0], new List<int[]>());

        /// <summary>Variant indices of the solo cuts.</summary>
        public readonly int[] Solos;
        /// <summary>Variant indices of every sequence, in order a, b, c, ...</summary>
        public readonly IReadOnlyList<int[]> Sequences;

        private readonly IReadOnlyList<string> _names;

        private SampleSet(int[] solos, List<int[]> sequences, IReadOnlyList<string> names = null)
        {
            Solos = solos;
            Sequences = sequences;
            _names = names;
        }

        /// <summary>File name of a variant (without extension), or "#n" when the bank knows no names.</summary>
        public string Name(int variant) =>
            _names != null && variant >= 0 && variant < _names.Count ? _names[variant] : "#" + variant;

        /// <summary>All variants solo (a bank that knows no names).</summary>
        public static SampleSet AllSolo(int count)
        {
            var solos = new int[Math.Max(0, count)];
            for (int i = 0; i < solos.Length; i++) solos[i] = i;
            return new SampleSet(solos, new List<int[]>());
        }

        /// <param name="names">File names without extension, in variant order.</param>
        public static SampleSet FromNames(IReadOnlyList<string> names)
        {
            var byStem = new Dictionary<string, SortedDictionary<char, int>>(StringComparer.OrdinalIgnoreCase);
            var stemOrder = new List<string>();
            for (int i = 0; i < names.Count; i++)
            {
                string stem;
                char letter;
                if (!TrySplit(names[i], out stem, out letter)) continue;
                SortedDictionary<char, int> letters;
                if (!byStem.TryGetValue(stem, out letters))
                {
                    letters = new SortedDictionary<char, int>();
                    byStem[stem] = letters;
                    stemOrder.Add(stem);
                }
                letters[letter] = i;
            }

            var inSequence = new HashSet<int>();
            var sequences = new List<int[]>();
            foreach (var stem in stemOrder)
            {
                var letters = byStem[stem];
                // Consecutive letters from 'a'; a gap ends the sequence, the rest stay solo.
                var seq = new List<int>();
                for (char c = 'a'; letters.ContainsKey(c); c++) seq.Add(letters[c]);
                if (seq.Count < 2) continue;
                sequences.Add(seq.ToArray());
                foreach (int v in seq) inSequence.Add(v);
            }

            var solos = new List<int>();
            for (int i = 0; i < names.Count; i++)
                if (!inSequence.Contains(i)) solos.Add(i);
            return new SampleSet(solos.ToArray(), sequences, new List<string>(names));
        }

        /// <summary>"stem_b" gives stem "stem" and letter 'b'.</summary>
        public static bool TrySplit(string name, out string stem, out char letter)
        {
            stem = null;
            letter = '\0';
            if (name == null || name.Length < 3 || name[name.Length - 2] != '_') return false;
            char c = char.ToLowerInvariant(name[name.Length - 1]);
            if (c < 'a' || c > 'z') return false;
            stem = name.Substring(0, name.Length - 2);
            letter = c;
            return true;
        }

        public bool HasSequences => Sequences.Count > 0;

        /// <summary>
        /// A sequence for a group of groupSize axles: one of exactly that length when there is one, else any.
        /// Null when the category has none.
        /// </summary>
        public int[] PickSequence(uint hash, uint salt, int groupSize)
        {
            if (Sequences.Count == 0) return null;
            // Exact length first; else the shortest sequences longer than the group (cut short); else the longest
            // (stretched, see LetterAt).
            if (groupSize == 2)
            {
                // Two axles: a two-sample sequence, or half (a, b or c, d) of a four-sample one.
                int pairs = 0;
                for (int i = 0; i < Sequences.Count; i++) if (Sequences[i].Length == 2 || Sequences[i].Length >= 4) pairs++;
                if (pairs > 0)
                {
                    int p = JointHash.Pick(hash, salt, pairs);
                    for (int i = 0; i < Sequences.Count; i++)
                        if ((Sequences[i].Length == 2 || Sequences[i].Length >= 4) && p-- == 0) return Sequences[i];
                }
            }
            int want = -1;
            for (int i = 0; i < Sequences.Count; i++) if (Sequences[i].Length == groupSize) want = groupSize;
            if (want < 0)
                for (int i = 0; i < Sequences.Count; i++)
                {
                    int len = Sequences[i].Length;
                    if (len > groupSize && (want < 0 || len < want)) want = len;
                }
            if (want < 0)
                for (int i = 0; i < Sequences.Count; i++) if (Sequences[i].Length > want) want = Sequences[i].Length;

            int matching = 0;
            for (int i = 0; i < Sequences.Count; i++) if (Sequences[i].Length == want) matching++;
            int k = JointHash.Pick(hash, salt, matching);
            for (int i = 0; i < Sequences.Count; i++)
            {
                if (Sequences[i].Length != want) continue;
                if (k-- == 0) return Sequences[i];
            }
            return Sequences[0];
        }

        /// <summary>
        /// Letter (index into a sequence of the given length) played by the axle at position pos of a group of
        /// groupSize axles. A group no longer than the sequence plays its first letters (three axles: a, b, c). A longer
        /// group repeats middle letters, chosen by the hash: five axles on a, b, c, d play a, b, b, c, d or a, b, c, c, d.
        /// </summary>
        public static int LetterAt(int length, int groupSize, int pos, uint hash, uint salt)
        {
            if (length <= 0) return 0;
            if (groupSize <= length) return pos % length;
            pos %= groupSize;
            int extra = groupSize - length;
            int middle = length > 2 ? length - 2 : length;
            int first = length > 2 ? 1 : 0;
            int end = 0;
            for (int letter = 0; letter < length; letter++)
            {
                int count = 1;
                for (int e = 0; e < extra; e++)
                    if (first + JointHash.Pick(hash, salt + (uint)e * 7919u, middle) == letter) count++;
                end += count;
                if (pos < end) return letter;
            }
            return length - 1;
        }
    }
}
