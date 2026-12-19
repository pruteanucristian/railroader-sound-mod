using System;
using System.Collections.Generic;

namespace DynamicTrackAcoustics.Core
{
    public enum RegionPreset
    {
        /// <summary>Parallel joints (both rails joined at the same point).</summary>
        EU,
        /// <summary>Staggered joints: the second rail is offset by half a rail length; rail length 39 ft.</summary>
        US
    }

    /// <summary>Acoustic profile of one MOW track class (1-5).</summary>
    public sealed class TrackClassProfile
    {
        public float RailLengthM { get; set; }
        public float JointVolume { get; set; }
        public float RattleChance { get; set; }
        public float PitchJitter { get; set; }

        public TrackClassProfile() { }

        public TrackClassProfile(float railLengthM, float jointVolume, float rattleChance, float pitchJitter)
        {
            RailLengthM = railLengthM;
            JointVolume = jointVolume;
            RattleChance = rattleChance;
            PitchJitter = pitchJitter;
        }

        public TrackClassProfile Clone() => new TrackClassProfile(RailLengthM, JointVolume, RattleChance, PitchJitter);
    }

    public sealed class InteriorMixSettings
    {
        public float CurrentCarVolume { get; set; } = 1.0f;
        /// <summary>Next car in the cab mix: 0.15 = -16.5 dB.</summary>
        public float AdjacentCar1Volume { get; set; } = 0.15f;
        /// <summary>Second car away: 0.04 = -28 dB. Cars farther away are silent.</summary>
        public float AdjacentCar2Volume { get; set; } = 0.04f;
        /// <summary>
        /// The next car's near truck (or its two nearest axles) gets only this fraction of the next car's cut, in dB:
        /// 1/3 turns -9 dB into -3 dB. 1 = same as the rest of the car.
        /// </summary>
        public float AdjacentNearEndCutFraction { get; set; } = 1f / 3f;
    }

    /// <summary>
    /// One brake layer: a speed band (trapezoid TopKmh &gt; FullHighKmh &gt;= FullLowKmh &gt;= BottomKmh, silent outside
    /// Top..Bottom, full between FullHigh and FullLow, linear ramps in between) plus its character.
    /// With ObjectCreationHandling.Replace a layer given in the JSON file must list all of its fields.
    /// </summary>
    public sealed class BrakeLayerSettings
    {
        public float TopKmh { get; set; }
        public float FullHighKmh { get; set; }
        public float FullLowKmh { get; set; }
        public float BottomKmh { get; set; }
        public float Volume { get; set; } = 1f;
        /// <summary>Share of full cylinder pressure needed (0 = any application).</summary>
        public float MinPressureFraction { get; set; }
        /// <summary>Share of applications that produce this layer (one roll per car and application, shared by all layers).</summary>
        public float Chance { get; set; } = 1f;
        /// <summary>Depth of the stick-slip pulsation (0 = steady, 0.5 = volume dips to half once per pulse).</summary>
        public float PulseDepth { get; set; }
        /// <summary>Total pitch change across the band (0.02 = +1% at the top, -1% at the bottom).</summary>
        public float PitchDrift { get; set; }

        public BrakeLayerSettings() { }

        public BrakeLayerSettings(float top, float fullHigh, float fullLow, float bottom, float volume,
            float minPressure, float chance, float pulseDepth, float pitchDrift)
        {
            TopKmh = top; FullHighKmh = fullHigh; FullLowKmh = fullLow; BottomKmh = bottom; Volume = volume;
            MinPressureFraction = minPressure; Chance = chance; PulseDepth = pulseDepth; PitchDrift = pitchDrift;
        }
    }

    /// <summary>
    /// One layer per speed band. Defaults: bands 15-10, 10-6, 6-3 and 3-stop km/h with a +-0.5 km/h crossfade at
    /// each border (+-0.3 at 3 km/h). Volumes are equal because the loops of one recording keep their natural levels.
    /// </summary>
    public sealed class BrakeLayersSettings
    {
        public BrakeLayerSettings Band15To10 { get; set; } = DefaultFor(BrakeLayer.Band15To10);
        public BrakeLayerSettings Band10To6 { get; set; } = DefaultFor(BrakeLayer.Band10To6);
        public BrakeLayerSettings Band6To3 { get; set; } = DefaultFor(BrakeLayer.Band6To3);
        public BrakeLayerSettings Band3ToStop { get; set; } = DefaultFor(BrakeLayer.Band3ToStop);

        public BrakeLayerSettings Get(BrakeLayer l)
        {
            switch (l)
            {
                case BrakeLayer.Band15To10: return Band15To10;
                case BrakeLayer.Band10To6: return Band10To6;
                case BrakeLayer.Band6To3: return Band6To3;
                default: return Band3ToStop;
            }
        }

        public void SetLayer(BrakeLayer l, BrakeLayerSettings value)
        {
            switch (l)
            {
                case BrakeLayer.Band15To10: Band15To10 = value; break;
                case BrakeLayer.Band10To6: Band10To6 = value; break;
                case BrakeLayer.Band6To3: Band6To3 = value; break;
                default: Band3ToStop = value; break;
            }
        }

        public static BrakeLayerSettings DefaultFor(BrakeLayer l)
        {
            switch (l)
            {
                //                                                  top    fullHi fullLo bottom vol  minP chance pulse drift
                case BrakeLayer.Band15To10: return new BrakeLayerSettings(15.5f, 14.5f, 10.5f, 9.5f, 1f, 0f, 1f, 0.05f, 0.01f);
                case BrakeLayer.Band10To6: return new BrakeLayerSettings(10.5f, 9.5f, 6.5f, 5.5f, 1f, 0f, 1f, 0.08f, 0.01f);
                case BrakeLayer.Band6To3: return new BrakeLayerSettings(6.5f, 5.5f, 3.3f, 2.7f, 1f, 0f, 1f, 0.12f, 0.01f);
                default: return new BrakeLayerSettings(3.3f, 2.7f, 0f, 0f, 1f, 0f, 1f, 0.15f, 0.01f);
            }
        }
    }

    public sealed class LowSpeedBrakeSettings
    {
        public float StopThresholdKmh { get; set; } = 0.15f;
        public BrakeLayersSettings Layers { get; set; } = new BrakeLayersSettings();
        /// <summary>Brake cylinder pressure below which the shoes are considered released.</summary>
        public float MinCylinderPressurePsi { get; set; } = 0.5f;
        /// <summary>Brake cylinder pressure mapped to full loop volume.</summary>
        public float FullCylinderPressurePsi { get; set; } = 50f;
        /// <summary>
        /// Hand brakes sound like an air application of the same brake force (the game counts a 64 psi application as
        /// force 1), times this weight. 0 = hand brakes are silent.
        /// </summary>
        public float HandbrakeWeight { get; set; } = 1f;
        public float StickSlipPulsesPerWheelRev { get; set; } = 4f;
        public float MinPulseHz { get; set; } = 2f;
        public float MaxPulseHz { get; set; } = 12f;
        /// <summary>A Settle_Clunk plays only if the brakes were working within this window before the stop.</summary>
        public float SettleClunkWindowSeconds { get; set; } = 1.0f;
        public float AttackSeconds { get; set; } = 0.04f;
        public float ReleaseSeconds { get; set; } = 0.08f;
        /// <summary>
        /// The brake sound fades to silence over the last StopFadeDistanceM metres before the stop. The distance still
        /// to go is predicted from speed and deceleration (v^2 / 2a).
        /// </summary>
        public float StopFadeDistanceM { get; set; } = 1.0f;
        /// <summary>If the car stops sooner than predicted, what is left of the fade runs out over this time.</summary>
        public float StopReleaseSeconds { get; set; } = 0.12f;
        /// <summary>
        /// The first band fades in over this many km/h above its TopKmh (3 mph). Being a speed ramp, it lasts longer
        /// at a gentle deceleration and shorter at a hard one.
        /// </summary>
        public float FadeInKmh { get; set; } = 4.828f;
        /// <summary>Per-voice pitch offsets for the brake pool (-4% / 0% / +5%).</summary>
        public float[] VoicePitchOffsets { get; set; } = { -0.04f, 0.0f, 0.05f };
    }

    public sealed class JointSettings
    {
        /// <summary>Below this speed no joint impacts are emitted.</summary>
        public float MinSpeedKmh { get; set; } = 1.0f;
        /// <summary>At and above this speed Joint_Mid replaces Joint_Low (15 mph).</summary>
        public float MidBankSpeedKmh { get; set; } = 24.14f;
        /// <summary>At and above this speed the *_High banks are used (Joint_High, Switch_High).</summary>
        public float HighBankSpeedKmh { get; set; } = 49.646f;
        /// <summary>
        /// Auto-pitch of the Joint_Low samples: steady at LowBankPitch up to this speed, then rising in
        /// AutoPitchSteps equal steps until it reaches AutoPitchMax at the mid crossover (MidBankSpeedKmh).
        /// </summary>
        public float AutoPitchStartKmh { get; set; } = 6.229f;
        /// <summary>Pitch of the low samples in the last step before the mid crossover.</summary>
        public float AutoPitchMax { get; set; } = 1.12f;
        /// <summary>Number of pitch steps between AutoPitchStartKmh and the mid crossover.</summary>
        public int AutoPitchSteps { get; set; } = 6;
        public float LowBankPitch { get; set; } = 1.0f;
        /// <summary>
        /// Joint_Mid starts at MidBankPitch at the mid crossover and rises in MidAutoPitchSteps equal steps (first one
        /// at MidBankPitch) to MidAutoPitchMax in the last step before the high crossover.
        /// </summary>
        public float MidBankPitch { get; set; } = 1.1f;
        public float MidAutoPitchMax { get; set; } = 1.249f;
        public int MidAutoPitchSteps { get; set; } = 6;
        public float HighBankPitch { get; set; } = 0.917f;
        /// <summary>
        /// Treat track segment boundaries (graph nodes) as rail joints. Off by default: the joint grid runs on across
        /// segments (JointGrid), and the game's segments are not rail lengths.
        /// </summary>
        public bool JointAtSegmentBoundaries { get; set; } = false;
        /// <summary>Per-joint level variation, ± this fraction (0.15 ≈ ±1.3 dB), fixed per joint by its hash.</summary>
        public float VolumeJitter { get; set; } = 0.15f;
        /// <summary>Extra level variation per axle at one joint, ± this fraction (0.12 ≈ ±1 dB), fixed per axle and joint.</summary>
        public float AxleVolumeJitter { get; set; } = 0.12f;
        /// <summary>Extra pitch variation per axle at one joint, ± this fraction, fixed per axle and joint.</summary>
        public float AxlePitchJitter { get; set; } = 0.02f;
        /// <summary>Above this speed the impacts get quieter (20 mph)...</summary>
        public float SpeedAttenuationStartKmh { get; set; } = 32.187f;
        /// <summary>...reaching the full attenuation at this speed (35 mph) and staying there.</summary>
        public float SpeedAttenuationEndKmh { get; set; } = 56.327f;
        /// <summary>Level drop between SpeedAttenuationStartKmh and SpeedAttenuationEndKmh, in dB.</summary>
        public float SpeedAttenuationDb { get; set; } = 4f;
        /// <summary>Joints closer than this to a segment boundary are dropped (the boundary joint covers them).</summary>
        public float MinBarLengthM { get; set; } = 1.0f;
        public float ReferenceAxleLoadKg { get; set; } = 15000f;
        public float DrivenAxleVolumeBoost { get; set; } = 0.10f;
        /// <summary>Volume of a single-rail impact on staggered (US) track.</summary>
        public float StaggeredRailVolume { get; set; } = 0.75f;
        public float USRailLengthM { get; set; } = 11.8872f;
        public float FrogVolume { get; set; } = 1.30f;
        public float HeelVolume { get; set; } = 1.00f;
        public float RattleVolume { get; set; } = 0.70f;
        /// <summary>Extra rattle volume when crossing a frog on the diverging (Reversed) route.</summary>
        public float ReversedRattleBoost { get; set; } = 0.25f;
        /// <summary>Safety cap for crossings emitted per axle per frame (low FPS at high speed).</summary>
        public int MaxCrossingsPerFrame { get; set; } = 8;
    }

    /// <summary>
    /// Joint sequences: files named &lt;stem&gt;_a, _b, ... are consecutive impacts of one recording and play on
    /// consecutive axles of a group (a truck, or two trucks close together), mixed with the solo cuts.
    /// </summary>
    public sealed class SequenceSettings
    {
        /// <summary>
        /// Share of joints that play a sequence instead of solo cuts, per speed band (fixed per joint by its hash):
        /// 2:1 in the low band, 3:1 in the mid band.
        /// </summary>
        public float ChanceLow { get; set; } = 0.667f;
        public float ChanceMid { get; set; } = 0.75f;
        public float ChanceHigh { get; set; } = 0.5f;
        /// <summary>Axles of one car closer than this belong to one truck.</summary>
        public float BogieMaxGapM { get; set; } = 2.6f;
        /// <summary>Two neighbouring trucks whose facing axles are closer than this play one a-b-c-d sequence.</summary>
        public float PairMaxGapM { get; set; } = 4.5f;
    }

    /// <summary>
    /// Flange squeal: a truck in a tight curve or on the diverging route of a switch squeals now and then, on average
    /// once every MeanDistanceM of such track. A steam locomotive's rigid drivers squeal SteamMultiplier times as often.
    /// </summary>
    public sealed class SquealSettings
    {
        public bool Enabled { get; set; } = true;
        /// <summary>15 mph.</summary>
        public float MinSpeedKmh { get; set; } = 24.14f;
        /// <summary>30 mph.</summary>
        public float MaxSpeedKmh { get; set; } = 48.28f;
        /// <summary>Curves of at least this degree of curve squeal (8 degrees = about 220 m radius).</summary>
        public float MinCurveDegrees { get; set; } = 8f;
        /// <summary>The diverging route of a switch squeals too (from the points to the heel).</summary>
        public bool DivergingSwitches { get; set; } = true;
        /// <summary>One squeal per truck on average every this many metres of squealing track.</summary>
        public float MeanDistanceM { get; set; } = 400f;
        public float SteamMultiplier { get; set; } = 2f;
        /// <summary>Only this many trucks nearest the camera may squeal; each rolls its own chance.</summary>
        public int NearestTrucks { get; set; } = 4;
        public float Volume { get; set; } = 0.6f;
        /// <summary>± pitch variation per squeal.</summary>
        public float PitchJitter { get; set; } = 0.05f;
    }

    /// <summary>The tuning window.</summary>
    public sealed class UiSettings
    {
        /// <summary>Key combination that opens the window, e.g. "Ctrl+Shift+X".</summary>
        public string Hotkey { get; set; } = "Ctrl+Shift+X";
    }

    /// <summary>
    /// Masking: a loud one-shot buries quieter ones played at the same time or shortly after it. A sound more than
    /// ThresholdDb below the masker loses up to ReductionDb (reached 6 dB further down); the masker's level falls
    /// 20 dB over ReleaseSeconds.
    /// </summary>
    public sealed class MaskingSettings
    {
        public bool Enabled { get; set; } = true;
        public float ThresholdDb { get; set; } = 10f;
        public float ReductionDb { get; set; } = 12f;
        public float ReleaseSeconds { get; set; } = 0.12f;
    }

    public sealed class StructureSettings
    {
        public float TunnelLowPassHz { get; set; } = 3800f;
        public float TunnelReverbDecaySeconds { get; set; } = 1.05f;
        /// <summary>Approximates the low-frequency build-up of a tunnel (highs are removed by the low-pass).</summary>
        public float TunnelVolume { get; set; } = 1.10f;
        /// <summary>Joint level on any bridge (steel or wooden trestle): +3 dB.</summary>
        public float BridgeVolume { get; set; } = 1.413f;
        /// <summary>Pitch on steel bridges only.</summary>
        public float BridgePitch { get; set; } = 0.95f;
        public float BridgeReverbDecaySeconds { get; set; } = 0.40f;
        /// <summary>Wet level of the bridge reverb in millibels (0 = full, -10000 = off); small by default.</summary>
        public float BridgeReverbLevelMb { get; set; } = -1200f;
    }

    public sealed class RoutingSettings
    {
        public float AudibleCutoffM { get; set; } = 100f;
        /// <summary>Outside cameras: full volume up to this distance, then -6 dB per doubling (DistanceRolloff).</summary>
        public float FullVolumeDistanceM { get; set; } = 10f;
        /// <summary>Doppler for track-fixed sources (joints, switches) heard from a moving camera (cab / orbit).</summary>
        public float DopplerTrackFixedMovingCamera { get; set; } = 0.25f;
        /// <summary>Doppler for car-attached sources (brakes, rattle) heard from the static trackside camera.</summary>
        public float DopplerCarAttachedTrackside { get; set; } = 0.50f;
    }

    /// <summary>Root of TrackAcoustics.settings.json.</summary>
    public sealed class AcousticsSettings
    {
        public const int DefaultTrackClass = 3;

        public RegionPreset RegionPreset { get; set; } = RegionPreset.EU;
        public bool MuteStockJoints { get; set; } = true;
        public bool MuteStockLowSpeedBrakes { get; set; } = true;
        public int MaxJointVoices { get; set; } = 16;
        public int MaxBrakeVoices { get; set; } = 3;
        /// <summary>Log the joint crossings of the car nearest the camera (axle 0) and the measured spacing.</summary>
        public bool DebugJoints { get; set; } = false;
        /// <summary>How many joint crossings DebugJoints logs per world load.</summary>
        public int DebugJointCount { get; set; } = 30;
        public InteriorMixSettings InteriorMix { get; set; } = new InteriorMixSettings();
        public LowSpeedBrakeSettings LowSpeedBrakes { get; set; } = new LowSpeedBrakeSettings();
        public JointSettings Joints { get; set; } = new JointSettings();
        public StructureSettings Structures { get; set; } = new StructureSettings();
        public MaskingSettings Masking { get; set; } = new MaskingSettings();
        public RoutingSettings Routing { get; set; } = new RoutingSettings();
        public SequenceSettings Sequences { get; set; } = new SequenceSettings();
        public SquealSettings Squeal { get; set; } = new SquealSettings();
        public UiSettings Ui { get; set; } = new UiSettings();
        public Dictionary<string, TrackClassProfile> TrackClasses { get; set; } = DefaultTrackClasses();

        public static Dictionary<string, TrackClassProfile> DefaultTrackClasses()
        {
            return new Dictionary<string, TrackClassProfile>
            {
                // Standard European jointed rail lengths: 12.5 / 15 / 18 / 25 / 30 m.
                { "1", new TrackClassProfile(12.5f, 1.15f, 0.85f, 0.12f) },
                { "2", new TrackClassProfile(15.0f, 1.00f, 0.60f, 0.08f) },
                { "3", new TrackClassProfile(18.0f, 0.85f, 0.35f, 0.05f) },
                { "4", new TrackClassProfile(25.0f, 0.70f, 0.15f, 0.03f) },
                { "5", new TrackClassProfile(30.0f, 0.55f, 0.05f, 0.02f) },
            };
        }

        /// <summary>
        /// Profile for a MOW track class. Classes outside 1-5 (including 0 = unknown) fall back to class 3.
        /// </summary>
        public TrackClassProfile GetTrackClass(int trackClass)
        {
            if (trackClass < 1 || trackClass > 5) trackClass = DefaultTrackClass;
            TrackClassProfile p;
            if (TrackClasses != null && TrackClasses.TryGetValue(trackClass.ToString(), out p) && p != null) return p;
            return DefaultTrackClasses()[trackClass.ToString()];
        }

        /// <summary>
        /// Fills sections missing from a partial JSON file and clamps values to safe ranges.
        /// Call after deserialising.
        /// </summary>
        public AcousticsSettings Normalize()
        {
            if (InteriorMix == null) InteriorMix = new InteriorMixSettings();
            if (LowSpeedBrakes == null) LowSpeedBrakes = new LowSpeedBrakeSettings();
            if (Joints == null) Joints = new JointSettings();
            if (Structures == null) Structures = new StructureSettings();
            if (Routing == null) Routing = new RoutingSettings();
            if (TrackClasses == null) TrackClasses = new Dictionary<string, TrackClassProfile>();

            var defaults = DefaultTrackClasses();
            foreach (var kv in defaults)
            {
                TrackClassProfile p;
                if (!TrackClasses.TryGetValue(kv.Key, out p) || p == null) TrackClasses[kv.Key] = kv.Value;
            }
            foreach (var p in TrackClasses.Values)
            {
                if (p.RailLengthM < 2f) p.RailLengthM = 2f;
                p.JointVolume = Clamp(p.JointVolume, 0f, 4f);
                p.RattleChance = Clamp(p.RattleChance, 0f, 1f);
                p.PitchJitter = Clamp(p.PitchJitter, 0f, 0.5f);
            }

            MaxJointVoices = Math.Max(1, Math.Min(64, MaxJointVoices));
            MaxBrakeVoices = Math.Max(0, Math.Min(8, MaxBrakeVoices));
            DebugJointCount = Math.Max(0, Math.Min(1000, DebugJointCount));

            var b = LowSpeedBrakes;
            if (b.StopThresholdKmh < 0.01f) b.StopThresholdKmh = 0.01f;
            if (b.Layers == null) b.Layers = new BrakeLayersSettings();
            for (int i = 0; i < BrakeLayerMix.Count; i++)
            {
                var id = (BrakeLayer)i;
                var l = b.Layers.Get(id);
                // A missing layer, or one without a speed band (fields left out of the JSON), takes the defaults.
                if (l == null || l.TopKmh <= 0f) { b.Layers.SetLayer(id, BrakeLayersSettings.DefaultFor(id)); continue; }
                if (l.BottomKmh < 0f) l.BottomKmh = 0f;
                if (l.FullLowKmh < l.BottomKmh) l.FullLowKmh = l.BottomKmh;
                if (l.FullHighKmh < l.FullLowKmh) l.FullHighKmh = l.FullLowKmh;
                if (l.TopKmh <= l.FullHighKmh) l.TopKmh = l.FullHighKmh + 0.01f;
                l.Volume = Clamp(l.Volume, 0f, 4f);
                l.MinPressureFraction = Clamp(l.MinPressureFraction, 0f, 1f);
                l.Chance = Clamp(l.Chance, 0f, 1f);
                l.PulseDepth = Clamp(l.PulseDepth, 0f, 1f);
                l.PitchDrift = Clamp(l.PitchDrift, 0f, 0.5f);
            }
            if (b.FullCylinderPressurePsi < 1f) b.FullCylinderPressurePsi = 1f;
            if (b.AttackSeconds < 0.001f) b.AttackSeconds = 0.001f;
            if (b.ReleaseSeconds < 0.001f) b.ReleaseSeconds = 0.001f;
            b.StopFadeDistanceM = Clamp(b.StopFadeDistanceM, 0f, 10f);
            b.StopReleaseSeconds = Clamp(b.StopReleaseSeconds, 0.01f, 1f);
            b.FadeInKmh = Clamp(b.FadeInKmh, 0f, 20f);
            if (b.MaxPulseHz < b.MinPulseHz) b.MaxPulseHz = b.MinPulseHz;
            if (b.VoicePitchOffsets == null) b.VoicePitchOffsets = new float[0];

            if (Joints.MaxCrossingsPerFrame < 1) Joints.MaxCrossingsPerFrame = 1;
            Joints.VolumeJitter = Clamp(Joints.VolumeJitter, 0f, 0.9f);
            Joints.AxleVolumeJitter = Clamp(Joints.AxleVolumeJitter, 0f, 0.9f);
            Joints.AxlePitchJitter = Clamp(Joints.AxlePitchJitter, 0f, 0.3f);
            Joints.LowBankPitch = Clamp(Joints.LowBankPitch, 0.5f, 2f);
            Joints.AutoPitchMax = Clamp(Joints.AutoPitchMax, 0.5f, 2f);
            Joints.HighBankPitch = Clamp(Joints.HighBankPitch, 0.5f, 2f);
            if (Joints.AutoPitchStartKmh < 0f) Joints.AutoPitchStartKmh = 0f;
            Joints.AutoPitchSteps = Math.Max(1, Math.Min(32, Joints.AutoPitchSteps));
            Joints.MidBankPitch = Clamp(Joints.MidBankPitch, 0.5f, 2f);
            Joints.MidAutoPitchMax = Clamp(Joints.MidAutoPitchMax, 0.5f, 2f);
            Joints.MidAutoPitchSteps = Math.Max(1, Math.Min(32, Joints.MidAutoPitchSteps));
            if (Joints.HighBankSpeedKmh < 0f) Joints.HighBankSpeedKmh = 0f;
            Joints.MidBankSpeedKmh = Clamp(Joints.MidBankSpeedKmh, 0f, Joints.HighBankSpeedKmh);
            if (Masking == null) Masking = new MaskingSettings();
            Masking.ThresholdDb = Clamp(Masking.ThresholdDb, 0f, 40f);
            Masking.ReductionDb = Clamp(Masking.ReductionDb, 0f, 60f);
            Masking.ReleaseSeconds = Clamp(Masking.ReleaseSeconds, 0.01f, 1f);
            Structures.BridgeReverbLevelMb = Clamp(Structures.BridgeReverbLevelMb, -10000f, 0f);
            Joints.SpeedAttenuationDb = Clamp(Joints.SpeedAttenuationDb, 0f, 40f);
            if (Joints.SpeedAttenuationStartKmh < 0f) Joints.SpeedAttenuationStartKmh = 0f;
            if (Joints.SpeedAttenuationEndKmh <= Joints.SpeedAttenuationStartKmh)
                Joints.SpeedAttenuationEndKmh = Joints.SpeedAttenuationStartKmh + 0.1f;
            if (Joints.USRailLengthM < 2f) Joints.USRailLengthM = 11.8872f;
            if (Joints.ReferenceAxleLoadKg < 100f) Joints.ReferenceAxleLoadKg = 15000f;
            if (Routing.AudibleCutoffM < 1f) Routing.AudibleCutoffM = 1f;
            InteriorMix.AdjacentNearEndCutFraction = Clamp(InteriorMix.AdjacentNearEndCutFraction, 0f, 1f);
            Routing.FullVolumeDistanceM = Clamp(Routing.FullVolumeDistanceM, 0.5f, 100f);
            b.HandbrakeWeight = Clamp(b.HandbrakeWeight, 0f, 4f);

            if (Sequences == null) Sequences = new SequenceSettings();
            Sequences.ChanceLow = Clamp(Sequences.ChanceLow, 0f, 1f);
            Sequences.ChanceMid = Clamp(Sequences.ChanceMid, 0f, 1f);
            Sequences.ChanceHigh = Clamp(Sequences.ChanceHigh, 0f, 1f);
            Sequences.BogieMaxGapM = Clamp(Sequences.BogieMaxGapM, 0.5f, 5f);
            Sequences.PairMaxGapM = Clamp(Sequences.PairMaxGapM, 0f, 20f);

            if (Squeal == null) Squeal = new SquealSettings();
            Squeal.MinSpeedKmh = Clamp(Squeal.MinSpeedKmh, 0f, 200f);
            if (Squeal.MaxSpeedKmh < Squeal.MinSpeedKmh) Squeal.MaxSpeedKmh = Squeal.MinSpeedKmh;
            Squeal.MinCurveDegrees = Clamp(Squeal.MinCurveDegrees, 0f, 60f);
            Squeal.MeanDistanceM = Clamp(Squeal.MeanDistanceM, 10f, 100000f);
            Squeal.SteamMultiplier = Clamp(Squeal.SteamMultiplier, 0f, 10f);
            Squeal.NearestTrucks = Math.Max(0, Math.Min(32, Squeal.NearestTrucks));
            Squeal.Volume = Clamp(Squeal.Volume, 0f, 4f);
            Squeal.PitchJitter = Clamp(Squeal.PitchJitter, 0f, 0.5f);

            if (Ui == null) Ui = new UiSettings();
            if (string.IsNullOrWhiteSpace(Ui.Hotkey)) Ui.Hotkey = "Ctrl+Shift+X";
            return this;
        }

        internal static float Clamp(float v, float lo, float hi) => v < lo ? lo : (v > hi ? hi : v);
    }
}
