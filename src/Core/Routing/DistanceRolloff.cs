using System;

namespace DynamicTrackAcoustics.Core
{
    /// <summary>
    /// Distance falloff of the outside-camera sounds: full volume up to FullVolumeDistanceM, then inverse distance
    /// (-6 dB per doubling, as for a point source in the open), faded smoothly to silence over the last
    /// FadeFraction of the audible cutoff so the cull at the cutoff is not heard.
    /// </summary>
    public static class DistanceRolloff
    {
        public const float FadeFraction = 0.2f;

        public static float Gain(float distanceM, float fullVolumeDistanceM, float cutoffM)
        {
            if (cutoffM <= 0f || distanceM >= cutoffM) return 0f;
            float full = Math.Max(0.1f, fullVolumeDistanceM);
            float g = distanceM <= full ? 1f : full / distanceM;
            float fadeStart = cutoffM * (1f - FadeFraction);
            if (distanceM > fadeStart)
            {
                float t = (cutoffM - distanceM) / (cutoffM - fadeStart); // 1 at fade start, 0 at the cutoff
                g *= t * t * (3f - 2f * t);
            }
            return g;
        }
    }
}
