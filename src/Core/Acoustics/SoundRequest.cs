namespace DynamicTrackAcoustics.Core
{
    /// <summary>Where a source lives: fixed on the rail, or riding on the car.</summary>
    public enum SourceAnchor
    {
        /// <summary>Joints and switches: placed at the rail coordinates and left there.</summary>
        TrackFixed,
        /// <summary>Brake shoes, rattling rigging: follows the car.</summary>
        CarAttached
    }

    /// <summary>A one-shot to play on a given voice of the joint pool. Volume already includes camera routing.</summary>
    public struct SoundRequest
    {
        public SoundCategory Category;
        public int Variant;
        public float Volume;
        public float Pitch;
        public Vec3 Position;
        public SourceAnchor Anchor;
        public string CarId;
        public EnvironmentEffect Environment;
        public float Doppler;
        /// <summary>0 = 2D (interior mix), 1 = fully 3D.</summary>
        public float SpatialBlend;
        public float MaxDistance;
        public float FullVolumeDistance;
    }

    /// <summary>State of one brake voice: one loop per <see cref="BrakeLayer"/> on the same car.</summary>
    public struct BrakeLoopCommand
    {
        public string CarId;
        public Vec3 Position;
        /// <summary>Final volume (camera routing and structure included) and pitch of every layer.</summary>
        public BrakeLayerMix Mix;
        public EnvironmentEffect Environment;
        public float Doppler;
        public float SpatialBlend;
        public float MaxDistance;
        public float FullVolumeDistance;
    }
}
