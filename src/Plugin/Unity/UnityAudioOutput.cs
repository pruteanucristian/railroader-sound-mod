using DynamicTrackAcoustics.Core;
using UnityEngine;

namespace DynamicTrackAcoustics.Unity
{
    /// <summary>
    /// Fixed pools of Unity AudioSources: one per one-shot voice, and per brake voice one
    /// looping source for every <see cref="BrakeLayer"/> (speed bands 15-10, 10-6, 6-3, 3-stop km/h).
    /// Each source carries its own low-pass and reverb filter for tunnel / steel bridge acoustics.
    /// </summary>
    internal sealed class UnityAudioOutput : IAudioOutput
    {
        private sealed class Voice
        {
            public GameObject Go;
            public AudioSource Source;
            public AudioLowPassFilter LowPass;
            public AudioReverbFilter Reverb;
            /// <summary>Distances the custom rolloff curve was built for (rebuilt when the settings change).</summary>
            public float CurveFull = -1f, CurveMax = -1f;
        }

        private const float MinDistance = 2f;

        private readonly UnitySoundBank _bank;
        private readonly Voice[] _oneShots;
        private readonly Voice[][] _brakeLayers; // [slot][layer]

        public UnityAudioOutput(Transform parent, UnitySoundBank bank, int oneShotVoices, int brakeVoices)
        {
            _bank = bank;
            _oneShots = new Voice[oneShotVoices];
            for (int i = 0; i < oneShotVoices; i++) _oneShots[i] = CreateVoice(parent, "OneShot" + i, false);
            _brakeLayers = new Voice[brakeVoices][];
            for (int i = 0; i < brakeVoices; i++)
            {
                _brakeLayers[i] = new Voice[BrakeLayerMix.Count];
                for (int l = 0; l < BrakeLayerMix.Count; l++)
                    _brakeLayers[i][l] = CreateVoice(parent, "Brake" + (BrakeLayer)l + i, true);
            }
        }

        public void PlayOneShot(int voice, SoundRequest r)
        {
            if (voice < 0 || voice >= _oneShots.Length) return;
            var clip = _bank.GetClip(r.Category, r.Variant);
            if (clip == null) return;

            var v = _oneShots[voice];
            v.Source.Stop();
            v.Source.clip = clip;
            v.Go.transform.position = ToUnity(r.Position);
            Apply(v, r.Volume, r.Pitch, r.SpatialBlend, r.Doppler, r.MaxDistance, r.FullVolumeDistance, r.Environment);
            v.Source.Play();
        }

        public void MoveOneShot(int voice, Vec3 position)
        {
            if (voice < 0 || voice >= _oneShots.Length) return;
            _oneShots[voice].Go.transform.position = ToUnity(position);
        }

        public void SetBrakeLoop(int slot, BrakeLoopCommand c)
        {
            if (slot < 0 || slot >= _brakeLayers.Length) return;
            for (int l = 0; l < BrakeLayerMix.Count; l++)
            {
                var layer = (BrakeLayer)l;
                UpdateLoop(_brakeLayers[slot][l], SoundCategories.ForLayer(layer), slot, c.Position, c.Mix.GetVolume(layer),
                    c.Mix.GetPitch(layer), c);
            }
        }

        public void StopBrakeLoop(int slot)
        {
            if (slot < 0 || slot >= _brakeLayers.Length) return;
            for (int l = 0; l < BrakeLayerMix.Count; l++) _brakeLayers[slot][l].Source.Stop();
        }

        private void UpdateLoop(Voice v, SoundCategory category, int slot, Vec3 position, float volume, float pitch, BrakeLoopCommand c)
        {
            if (volume > 0.001f && !v.Source.isPlaying)
            {
                // Each car keeps "its" variant (e.g. its own screech pitch); the slot only decides the start point.
                int count = _bank.VariantCount(category);
                if (count == 0) return;
                v.Source.clip = _bank.GetClip(category, JointHash.Pick(JointHash.Compute(c.CarId, 0, 40), HashSalt.Variant, count));
            }
            if (v.Source.clip == null) return;

            v.Go.transform.position = ToUnity(position);
            Apply(v, volume, pitch, c.SpatialBlend, c.Doppler, c.MaxDistance, c.FullVolumeDistance, c.Environment);
            if (volume > 0.001f)
            {
                if (!v.Source.isPlaying)
                {
                    // Start each loop at a different point so several cars do not phase together.
                    v.Source.timeSamples = (slot * 7919) % Mathf.Max(1, v.Source.clip.samples);
                    v.Source.Play();
                }
            }
            else if (v.Source.isPlaying)
            {
                v.Source.Stop();
            }
        }

        private static void Apply(Voice v, float volume, float pitch, float spatialBlend, float doppler, float maxDistance,
            float fullVolumeDistance, EnvironmentEffect env)
        {
            var s = v.Source;
            s.volume = Mathf.Clamp01(volume);
            s.pitch = Mathf.Clamp(pitch, 0.1f, 3f);
            s.spatialBlend = spatialBlend;
            s.dopplerLevel = doppler;
            s.maxDistance = Mathf.Max(MinDistance + 1f, maxDistance);
            if (v.CurveFull != fullVolumeDistance || v.CurveMax != s.maxDistance)
            {
                s.SetCustomCurve(AudioSourceCurveType.CustomRolloff, RolloffCurve(fullVolumeDistance, s.maxDistance));
                v.CurveFull = fullVolumeDistance;
                v.CurveMax = s.maxDistance;
            }

            v.LowPass.enabled = env.LowPassHz > 0f;
            if (v.LowPass.enabled) v.LowPass.cutoffFrequency = env.LowPassHz;

            v.Reverb.enabled = env.ReverbDecaySeconds > 0f;
            if (v.Reverb.enabled)
            {
                v.Reverb.reverbPreset = AudioReverbPreset.User;
                v.Reverb.decayTime = env.ReverbDecaySeconds;
                // Steel bridge: short, bright, metallic. Tunnel: longer, darker.
                v.Reverb.decayHFRatio = env.ReverbHighEmphasis ? 1.6f : 0.5f;
                v.Reverb.room = env.ReverbLevelMb;
                v.Reverb.dryLevel = 0f;
            }
        }

        /// <summary>
        /// DistanceRolloff sampled on a curve over distance / maxDistance (Unity's custom rolloff axis). Keys are spaced
        /// logarithmically so the knee at the full-volume distance stays sharp; linear tangents between them.
        /// </summary>
        private static AnimationCurve RolloffCurve(float full, float max)
        {
            const int n = 48;
            var keys = new Keyframe[n + 1];
            float first = Mathf.Max(0.05f, Mathf.Min(full, max) * 0.5f);
            for (int i = 0; i < n; i++)
            {
                float d = i == 0 ? 0f : first * Mathf.Pow(max / first, (i - 1) / (float)(n - 1));
                d = Mathf.Min(d, max * 0.999f);
                keys[i] = new Keyframe(d / max, DistanceRolloff.Gain(d, full, max));
            }
            keys[n] = new Keyframe(1f, 0f);
            for (int i = 0; i <= n; i++)
            {
                float inT = i > 0 ? (keys[i].value - keys[i - 1].value) / Mathf.Max(1e-6f, keys[i].time - keys[i - 1].time) : 0f;
                float outT = i < n ? (keys[i + 1].value - keys[i].value) / Mathf.Max(1e-6f, keys[i + 1].time - keys[i].time) : 0f;
                keys[i].inTangent = inT;
                keys[i].outTangent = outT;
            }
            return new AnimationCurve(keys);
        }

        private static Voice CreateVoice(Transform parent, string name, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            // Custom curve from DistanceRolloff: -6 dB per doubling past the full-volume distance, faded out at the cutoff.
            source.rolloffMode = AudioRolloffMode.Custom;
            source.minDistance = MinDistance;
            // Route through the game's Wheels mixer groups so the in-game "Wheels" volume slider applies.
            try { source.outputAudioMixerGroup = loop ? global::Audio.AudioController.Group.WheelsSqueal : global::Audio.AudioController.Group.WheelsClack; }
            catch { }
            var lowPass = go.AddComponent<AudioLowPassFilter>();
            lowPass.enabled = false;
            var reverb = go.AddComponent<AudioReverbFilter>();
            reverb.enabled = false;
            return new Voice { Go = go, Source = source, LowPass = lowPass, Reverb = reverb };
        }

        private static Vector3 ToUnity(Vec3 v) => new Vector3(v.X, v.Y, v.Z);
    }
}
