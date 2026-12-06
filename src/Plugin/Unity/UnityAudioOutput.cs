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
            Apply(v, r.Volume, r.Pitch, r.SpatialBlend, r.Doppler, r.MaxDistance, r.Environment);
            v.Source.Play();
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
            Apply(v, volume, pitch, c.SpatialBlend, c.Doppler, c.MaxDistance, c.Environment);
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
            EnvironmentEffect env)
        {
            var s = v.Source;
            s.volume = Mathf.Clamp01(volume);
            s.pitch = Mathf.Clamp(pitch, 0.1f, 3f);
            s.spatialBlend = spatialBlend;
            s.dopplerLevel = doppler;
            s.maxDistance = Mathf.Max(MinDistance + 1f, maxDistance);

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

        private static Voice CreateVoice(Transform parent, string name, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.rolloffMode = AudioRolloffMode.Linear;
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
