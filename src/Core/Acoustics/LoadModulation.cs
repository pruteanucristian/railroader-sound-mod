using System;

namespace DynamicTrackAcoustics.Core
{
    /// <summary>
    /// Axle load and speed shaping of a joint impact: heavy (loaded / driven) axles sound louder and deeper,
    /// light (empty) axles drier and higher.
    /// </summary>
    public static class LoadModulation
    {
        public static void ForAxle(float axleLoadKg, bool driven, JointSettings s, out float volume, out float pitch)
        {
            float r = Math.Max(axleLoadKg, 500f) / s.ReferenceAxleLoadKg;
            volume = AcousticsSettings.Clamp(0.55f + 0.45f * (float)Math.Sqrt(r), 0.5f, 1.35f);
            pitch = AcousticsSettings.Clamp(1f - 0.06f * (float)(Math.Log(r) / Math.Log(2.0)), 0.88f, 1.12f);
            if (driven)
            {
                volume *= 1f + s.DrivenAxleVolumeBoost;
                pitch *= 0.97f;
            }
        }

        /// <summary>Impacts grow with speed: ~0.45 at 1 km/h, 1.0 at 40 km/h, capped at 1.25.</summary>
        public static float SpeedVolume(float speedKmh)
        {
            if (speedKmh <= 0f) return 0f;
            return AcousticsSettings.Clamp(0.35f + 0.65f * (float)Math.Sqrt(speedKmh / 40f), 0.35f, 1.25f);
        }

        /// <summary>
        /// Impact level over speed: grows up to SpeedAttenuationStartKmh (<see cref="SpeedVolume(float)"/>), then drops
        /// linearly in dB by SpeedAttenuationDb until SpeedAttenuationEndKmh, and stays there (20 to 35 mph: -9 dB).
        /// </summary>
        public static float SpeedVolume(float speedKmh, JointSettings s)
        {
            float start = s.SpeedAttenuationStartKmh;
            float v = SpeedVolume(Math.Min(speedKmh, start));
            if (speedKmh <= start || s.SpeedAttenuationDb <= 0f) return v;
            float t = AcousticsSettings.Clamp((speedKmh - start) / (s.SpeedAttenuationEndKmh - start), 0f, 1f);
            return v * (float)Math.Pow(10.0, -s.SpeedAttenuationDb * t / 20.0);
        }
    }
}
