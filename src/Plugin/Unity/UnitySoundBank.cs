using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DynamicTrackAcoustics.Core;
using UnityEngine;

namespace DynamicTrackAcoustics.Unity
{
    /// <summary>Loads Sounds/&lt;category folder&gt;/*.wav into AudioClips (downmixed to mono).</summary>
    internal sealed class UnitySoundBank : ISoundBank
    {
        private readonly Dictionary<SoundCategory, List<AudioClip>> _clips = new Dictionary<SoundCategory, List<AudioClip>>();
        private readonly Dictionary<SoundCategory, SampleSet> _sets = new Dictionary<SoundCategory, SampleSet>();

        public static UnitySoundBank Load(string soundsDir, Action<string> warn)
        {
            var bank = new UnitySoundBank();
            foreach (var category in SoundCategories.All)
            {
                var list = new List<AudioClip>();
                bank._clips[category] = list;
                string dir = Path.Combine(soundsDir, SoundCategories.Folder(category).Replace('/', Path.DirectorySeparatorChar));
                if (!Directory.Exists(dir)) continue;

                var files = Directory.GetFiles(dir, "*.wav");
                Array.Sort(files, StringComparer.Ordinal); // stable variant order => stable hash -> sample mapping
                foreach (var file in files)
                {
                    try
                    {
                        var wav = WavReader.Read(File.ReadAllBytes(file)).ToMono();
                        var clip = AudioClip.Create(Path.GetFileNameWithoutExtension(file), wav.FrameCount, 1, wav.SampleRate, false);
                        clip.SetData(wav.Samples, 0);
                        list.Add(clip);
                    }
                    catch (Exception e)
                    {
                        warn("skipping " + file + ": " + e.Message);
                    }
                }
                var names = new List<string>();
                foreach (var clip in list) names.Add(clip.name);
                bank._sets[category] = SampleSet.FromNames(names);
            }
            return bank;
        }

        public int VariantCount(SoundCategory category)
        {
            List<AudioClip> list;
            return _clips.TryGetValue(category, out list) ? list.Count : 0;
        }

        public SampleSet GetSampleSet(SoundCategory category)
        {
            SampleSet set;
            return _sets.TryGetValue(category, out set) ? set : SampleSet.AllSolo(VariantCount(category));
        }

        public float GetDurationSeconds(SoundCategory category, int variant)
        {
            var clip = GetClip(category, variant);
            return clip != null ? clip.length : 0f;
        }

        public AudioClip GetClip(SoundCategory category, int variant)
        {
            List<AudioClip> list;
            if (!_clips.TryGetValue(category, out list) || list.Count == 0) return null;
            return list[((variant % list.Count) + list.Count) % list.Count];
        }

        public string Summary()
        {
            var sb = new StringBuilder();
            foreach (var category in SoundCategories.All)
            {
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(category).Append('=').Append(VariantCount(category));
                SampleSet set;
                if (_sets.TryGetValue(category, out set) && set.HasSequences) sb.Append(" (").Append(set.Sequences.Count).Append(" seq)");
            }
            return sb.ToString();
        }
    }
}
