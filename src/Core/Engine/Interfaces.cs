using System.Collections.Generic;

namespace DynamicTrackAcoustics.Core
{
    // The adapters below are the ONLY contact surface with Railroader. Everything else in Core is
    // game-independent and unit-tested. The plugin implements them against Railroader.dll once the game
    // API has been inspected (see info.md, section 8).

    public struct AxleSnapshot
    {
        /// <summary>Stable id of the track segment under the axle (must persist across sessions).</summary>
        public string SegmentId;
        /// <summary>Distance of the axle from the segment start, in metres.</summary>
        public float DistanceAlongSegmentM;
        public Vec3 WorldPosition;
        /// <summary>Powered axle (locomotive driver).</summary>
        public bool Driven;
        /// <summary>
        /// Truck (bogie) of the axle within its car, 0 = front; -1 = not on a truck (a steam locomotive's leading or
        /// trailing wheels). A steam locomotive's drivers are truck 0, with <see cref="CarSnapshot.RigidDrivers"/>.
        /// </summary>
        public int Truck;
    }

    public sealed class CarSnapshot
    {
        public string Id;
        /// <summary>Name shown in the debug sound log (the game's car name); Id when null.</summary>
        public string Name;
        /// <summary>Id of the coupled consist (cars with the same TrainId are coupled together).</summary>
        public string TrainId;
        /// <summary>Position of the car within its consist (0 = first).</summary>
        public int IndexInTrain;
        /// <summary>Signed speed along the car, m/s (positive = towards axle 0).</summary>
        public float SpeedMps;
        public float MassKg;
        public bool IsLoaded;
        public float BrakeCylinderPsi;
        /// <summary>
        /// Hand brake as the game counts brake force: hand brake percent x the game's hand brake force multiplier, on
        /// the same scale as cylinder pressure / 64 psi (1 = a 64 psi application). 0 = released.
        /// </summary>
        public float HandbrakeForce;
        /// <summary>Truck 0 is a steam locomotive's rigid driver group (no truck to steer it through curves).</summary>
        public bool RigidDrivers;
        public float WheelDiameterM;
        public Vec3 Position;
        /// <summary>Axles ordered from the car's front (axle 0) to its rear.</summary>
        public readonly List<AxleSnapshot> Axles = new List<AxleSnapshot>();
    }

    public interface ITrainSource
    {
        /// <summary>All cars that should be heard this frame.</summary>
        IReadOnlyList<CarSnapshot> GetCars();
    }

    public interface ITrackInfo
    {
        /// <summary>MOW track class 1-5, or 0 if unknown (class 3 is used).</summary>
        int GetTrackClass(string segmentId);
        /// <summary>Segment length in metres, or 0 if unknown.</summary>
        float GetSegmentLength(string segmentId);
        /// <summary>Joint grid of the segment (continuous chainage); JointGrid.Local counts joints from the segment start.</summary>
        JointGrid GetJointGrid(string segmentId);
        /// <summary>Frogs and heels on the segment; null or empty if none.</summary>
        IReadOnlyList<TrackFeature> GetFeatures(string segmentId);
        StructureKind GetStructure(string segmentId, float distanceAlongSegmentM, Vec3 worldPosition);
        /// <summary>Degree of curve at a point (0 = straight), as the game measures it.</summary>
        float GetCurvatureDegrees(string segmentId, float distanceAlongSegmentM);
    }

    public interface ICameraSource
    {
        CameraState GetState();
    }

    public interface ISoundBank
    {
        /// <summary>Number of loaded variants in a category (0 = nothing to play).</summary>
        int VariantCount(SoundCategory category);
        float GetDurationSeconds(SoundCategory category, int variant);
        /// <summary>Solo cuts and sequences of a category (from the file names).</summary>
        SampleSet GetSampleSet(SoundCategory category);
    }

    public interface IAudioOutput
    {
        /// <summary>Play a one-shot on a voice of the joint pool, replacing whatever that voice was playing.</summary>
        void PlayOneShot(int voice, SoundRequest request);
        /// <summary>Moves a playing one-shot (a squeal riding on its truck).</summary>
        void MoveOneShot(int voice, Vec3 position);
        /// <summary>Start or update the layer loops of a brake voice (a layer at volume 0 stops).</summary>
        void SetBrakeLoop(int slot, BrakeLoopCommand command);
        void StopBrakeLoop(int slot);
    }
}
