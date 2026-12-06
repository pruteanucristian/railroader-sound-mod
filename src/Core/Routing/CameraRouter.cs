namespace DynamicTrackAcoustics.Core
{
    public enum CameraMode
    {
        /// <summary>Inside a cab / car / caboose: fixed per-car mix (100% / 30% / 8% / 0%).</summary>
        Interior,
        /// <summary>Orbit / exterior camera attached to the train: 3D per axle, 100 m cutoff.</summary>
        Orbit,
        /// <summary>Static camera on the ground: joints sit at fixed rail coordinates.</summary>
        Trackside
    }

    public struct CameraState
    {
        public CameraMode Mode;
        public Vec3 Position;
        /// <summary>Car the camera is inside (Interior mode); null otherwise.</summary>
        public string CurrentCarId;
    }

    public struct Routing
    {
        public bool Audible;
        public float Gain;
        public float Doppler;
        public float SpatialBlend;
        public float Distance;
        public float MaxDistance;
        /// <summary>Full-volume distance of the outside-camera rolloff (DistanceRolloff).</summary>
        public float FullVolumeDistance;
    }

    public static class CameraRouter
    {
        /// <summary>Interior mix by distance, in cars, from the car the camera is in.</summary>
        public static float InteriorGain(int carOffset, InteriorMixSettings m)
        {
            switch (carOffset)
            {
                case 0: return m.CurrentCarVolume;
                case 1: return m.AdjacentCar1Volume;
                case 2: return m.AdjacentCar2Volume;
                default: return 0f;
            }
        }

        /// <summary>
        /// Doppler is inverted between joints and brakes: a joint is still relative to a trackside camera but moves
        /// relative to a cab/orbit camera; a brake shoe is the other way round.
        /// </summary>
        public static float Doppler(CameraMode mode, SourceAnchor anchor, RoutingSettings r)
        {
            bool cameraMoves = mode != CameraMode.Trackside;
            if (anchor == SourceAnchor.TrackFixed) return cameraMoves ? r.DopplerTrackFixedMovingCamera : 0f;
            return cameraMoves ? 0f : r.DopplerCarAttachedTrackside;
        }

        /// <summary>
        /// Applies only a fraction of a gain's cut, in dB: PartialCut(0.355 (-9 dB), 1/3) = 0.708 (-3 dB).
        /// </summary>
        public static float PartialCut(float gain, float fraction)
        {
            if (gain <= 0f) return 0f;
            return (float)System.Math.Pow(gain, fraction < 0f ? 0f : fraction);
        }

        /// <param name="interiorCarOffset">Absolute index difference to the camera's car within the camera's train,
        /// or -1 if the source car is not in that train. Only used in Interior mode.</param>
        public static Routing Route(CameraState camera, SourceAnchor anchor, Vec3 sourcePosition, int interiorCarOffset,
            AcousticsSettings s)
        {
            var r = new Routing
            {
                Distance = Vec3.Distance(camera.Position, sourcePosition),
                MaxDistance = s.Routing.AudibleCutoffM,
                FullVolumeDistance = s.Routing.FullVolumeDistanceM,
                Doppler = Doppler(camera.Mode, anchor, s.Routing)
            };

            if (camera.Mode == CameraMode.Interior)
            {
                r.Gain = interiorCarOffset >= 0 ? InteriorGain(interiorCarOffset, s.InteriorMix) : 0f;
                r.SpatialBlend = 0f;
                r.Audible = r.Gain > 0f;
                return r;
            }

            // Orbit / trackside: the backend's 3D rolloff attenuates up to MaxDistance; we cull beyond it.
            r.Gain = 1f;
            r.SpatialBlend = 1f;
            r.Audible = r.Distance <= s.Routing.AudibleCutoffM;
            return r;
        }
    }
}
