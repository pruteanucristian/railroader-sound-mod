namespace DynamicTrackAcoustics.Core
{
    public enum StructureKind
    {
        None,
        Tunnel,
        SteelBridge,
        /// <summary>Any other bridge (wooden trestle, stone/concrete): louder and a small reverb, no pitch change.</summary>
        Bridge
    }

    /// <summary>Per-voice environment effect, applied by the audio backend.</summary>
    public readonly struct EnvironmentEffect
    {
        public readonly StructureKind Structure;
        public readonly float VolumeMul;
        public readonly float PitchMul;
        /// <summary>Low-pass cutoff in Hz, 0 = no filter.</summary>
        public readonly float LowPassHz;
        /// <summary>Reverb decay in seconds, 0 = no reverb.</summary>
        public readonly float ReverbDecaySeconds;
        /// <summary>Short metallic reverb with emphasised highs (steel bridge).</summary>
        public readonly bool ReverbHighEmphasis;
        /// <summary>Reverb wet level in millibels (0 = full).</summary>
        public readonly float ReverbLevelMb;

        public EnvironmentEffect(StructureKind structure, float volumeMul, float pitchMul, float lowPassHz,
            float reverbDecaySeconds, bool reverbHighEmphasis, float reverbLevelMb = -600f)
        {
            Structure = structure;
            VolumeMul = volumeMul;
            PitchMul = pitchMul;
            LowPassHz = lowPassHz;
            ReverbDecaySeconds = reverbDecaySeconds;
            ReverbHighEmphasis = reverbHighEmphasis;
            ReverbLevelMb = reverbLevelMb;
        }

        public static readonly EnvironmentEffect None = new EnvironmentEffect(StructureKind.None, 1f, 1f, 0f, 0f, false);
    }

    public static class StructureAcoustics
    {
        public static EnvironmentEffect For(StructureKind kind, StructureSettings s)
        {
            switch (kind)
            {
                case StructureKind.Tunnel:
                    return new EnvironmentEffect(kind, s.TunnelVolume, 1f, s.TunnelLowPassHz, s.TunnelReverbDecaySeconds, false);
                case StructureKind.SteelBridge:
                    return new EnvironmentEffect(kind, s.BridgeVolume, s.BridgePitch, 0f, s.BridgeReverbDecaySeconds, true,
                        s.BridgeReverbLevelMb);
                case StructureKind.Bridge:
                    return new EnvironmentEffect(kind, s.BridgeVolume, 1f, 0f, s.BridgeReverbDecaySeconds, false,
                        s.BridgeReverbLevelMb);
                default:
                    return EnvironmentEffect.None;
            }
        }
    }
}
