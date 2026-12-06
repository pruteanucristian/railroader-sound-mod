using System;

namespace DynamicTrackAcoustics.Core
{
    /// <summary>
    /// Brake sound layers, one per speed band, in the order they are heard while braking to a stop. Each band plays
    /// its own loop, cut from the matching stretch of a recording of a train braking from ~15 km/h to a standstill;
    /// neighbouring bands overlap a little and crossfade. Real brake noise does not glide in pitch (it rings at fixed
    /// resonances), so the change of sound comes from the band loops, not from pitch-shifting one loop.
    /// </summary>
    public enum BrakeLayer
    {
        /// <summary>15 to 10 km/h.</summary>
        Band15To10 = 0,
        /// <summary>10 to 6 km/h.</summary>
        Band10To6 = 1,
        /// <summary>6 to 3 km/h.</summary>
        Band6To3 = 2,
        /// <summary>3 km/h to the stop.</summary>
        Band3ToStop = 3
    }

    public enum BrakePhase
    {
        Silent,
        Band15To10,
        Band10To6,
        Band6To3,
        Band3ToStop
    }

    /// <summary>Volume and pitch of every brake layer (fixed size, no allocations).</summary>
    public struct BrakeLayerMix
    {
        public const int Count = 4;

        public float Volume0, Volume1, Volume2, Volume3;
        public float Pitch0, Pitch1, Pitch2, Pitch3;

        public float GetVolume(BrakeLayer l)
        {
            switch (l)
            {
                case BrakeLayer.Band15To10: return Volume0;
                case BrakeLayer.Band10To6: return Volume1;
                case BrakeLayer.Band6To3: return Volume2;
                default: return Volume3;
            }
        }

        public float GetPitch(BrakeLayer l)
        {
            switch (l)
            {
                case BrakeLayer.Band15To10: return Pitch0;
                case BrakeLayer.Band10To6: return Pitch1;
                case BrakeLayer.Band6To3: return Pitch2;
                default: return Pitch3;
            }
        }

        public void Set(BrakeLayer l, float volume, float pitch)
        {
            switch (l)
            {
                case BrakeLayer.Band15To10: Volume0 = volume; Pitch0 = pitch; break;
                case BrakeLayer.Band10To6: Volume1 = volume; Pitch1 = pitch; break;
                case BrakeLayer.Band6To3: Volume2 = volume; Pitch2 = pitch; break;
                default: Volume3 = volume; Pitch3 = pitch; break;
            }
        }

        public float TotalVolume => Volume0 + Volume1 + Volume2 + Volume3;

        /// <summary>Loudest layer, or null when everything is silent.</summary>
        public BrakeLayer? Dominant
        {
            get
            {
                BrakeLayer? best = null;
                float max = 0.001f;
                for (int i = 0; i < Count; i++)
                {
                    float v = GetVolume((BrakeLayer)i);
                    if (v > max) { max = v; best = (BrakeLayer)i; }
                }
                return best;
            }
        }

        /// <summary>Same mix with every volume multiplied by gain and every pitch by pitchMul.</summary>
        public BrakeLayerMix Scaled(float gain, float pitchMul)
        {
            var r = new BrakeLayerMix();
            for (int i = 0; i < Count; i++)
                r.Set((BrakeLayer)i, GetVolume((BrakeLayer)i) * gain, GetPitch((BrakeLayer)i) * pitchMul);
            return r;
        }
    }

    public struct BrakeAudioState
    {
        public BrakePhase Phase;
        /// <summary>Volumes already include the stick-slip pulsation.</summary>
        public BrakeLayerMix Mix;
        public bool ClunkTriggered;
        public float ClunkVolume;

        public bool IsAudible => Mix.TotalVolume > 0.001f;
    }

    /// <summary>
    /// Brake sound of one car while braking to a stop: one loop per speed band (see <see cref="BrakeLayer"/>), with
    /// bands and character from the settings. Volumes follow cylinder pressure and deceleration with fast
    /// attack/release, so repeated applications and releases while switching are heard immediately. A layer can be
    /// limited to hard applications (MinPressureFraction) and to a share of applications (Chance, rolled
    /// deterministically per car and per application).
    /// </summary>
    public sealed class LowSpeedBrakeModel
    {
        private const float DefaultWheelDiameterM = 0.84f; // 33 in freight wheel
        private const float DecelTimeConstant = 0.25f;
        private const float ResettleHysteresisKmh = 0.3f;
        private const float PressureGateWidth = 0.15f;
        private const uint ApplicationSalt = 11;
        /// <summary>Below this deceleration (m/s^2) the time to the stop is not predicted (coasting, holding speed).</summary>
        private const float MinPredictDecel = 0.05f;

        private readonly LowSpeedBrakeSettings _s;
        private readonly string _carId;
        private readonly float[] _level = new float[BrakeLayerMix.Count];
        private float _pulsePhase;
        private float _prevSpeedKmh = -1f;
        private float _decel; // m/s^2, smoothed, >= 0
        private float _timeSinceBraking = float.MaxValue;
        private bool _settled = true;
        private bool _wasEngaged;
        private int _applications;
        private float _applicationRoll;
        private float _stopGain = 1f;

        public LowSpeedBrakeModel(LowSpeedBrakeSettings settings, string carId = null)
        {
            _s = settings ?? new LowSpeedBrakeSettings();
            if (_s.Layers == null) _s.Layers = new BrakeLayersSettings();
            _carId = carId ?? string.Empty;
        }

        /// <summary>Smoothed deceleration in m/s^2 (diagnostics/tests).</summary>
        public float Deceleration => _decel;

        /// <summary>Roll in [0, 1) of the current (or last) application; a layer plays when it is below its Chance.</summary>
        public float ApplicationRoll => _applicationRoll;

        /// <summary>Gain of the end-of-stop fade, 1 = no fade (diagnostics/tests).</summary>
        public float StopGain => _stopGain;

        public BrakeAudioState Update(float dt, float speedKmh, float brakeCylinderPsi, float wheelDiameterM)
        {
            var result = new BrakeAudioState();
            if (dt <= 0f) return result;

            float v = Math.Abs(speedKmh);
            if (_prevSpeedKmh < 0f) _prevSpeedKmh = v;
            float rawDecel = (_prevSpeedKmh - v) / 3.6f / dt;
            _prevSpeedKmh = v;
            if (rawDecel < 0f) rawDecel = 0f;
            _decel += (rawDecel - _decel) * (1f - (float)Math.Exp(-dt / DecelTimeConstant));

            bool engaged = brakeCylinderPsi > _s.MinCylinderPressurePsi;
            if (engaged && !_wasEngaged)
            {
                _applications++;
                _applicationRoll = JointHash.Unit(JointHash.Compute(_carId, _applications, 30), ApplicationSalt);
            }
            _wasEngaged = engaged;

            bool rolling = v > _s.StopThresholdKmh;
            float pressure = AcousticsSettings.Clamp(brakeCylinderPsi / _s.FullCylinderPressurePsi, 0f, 1f);
            float decelTerm = AcousticsSettings.Clamp(_decel / 0.6f, 0f, 1f);
            float drive = pressure * (0.7f + 0.3f * decelTerm);

            // Stick-slip pulsation synchronised with wheel rotation; each layer applies its own depth.
            float d = wheelDiameterM > 0.1f ? wheelDiameterM : DefaultWheelDiameterM;
            float wheelRevHz = (v / 3.6f) / (float)(Math.PI * d);
            float pulseHz = AcousticsSettings.Clamp(wheelRevHz * _s.StickSlipPulsesPerWheelRev, _s.MinPulseHz, _s.MaxPulseHz);
            _pulsePhase += pulseHz * dt;
            _pulsePhase -= (float)Math.Floor(_pulsePhase);
            float pulse01 = 0.5f * (1f + (float)Math.Sin(2.0 * Math.PI * _pulsePhase));

            // End-of-stop fade over the last StopFadeDistanceM metres. While rolling, the distance still to go is
            // predicted from speed and deceleration (v^2 / 2a); once stopped, whatever is left of the fade runs out as a
            // linear release, so a stop that comes sooner than predicted never cuts hard.
            if (rolling)
            {
                float predicted = 1f;
                if (engaged && _decel > MinPredictDecel && _s.StopFadeDistanceM > 0f)
                {
                    float mps = v / 3.6f;
                    predicted = AcousticsSettings.Clamp(mps * mps / (2f * _decel) / _s.StopFadeDistanceM, 0f, 1f);
                }
                _stopGain = predicted;
            }
            else
            {
                _stopGain = Math.Max(0f, _stopGain - dt / _s.StopReleaseSeconds);
            }

            bool any = false;
            for (int i = 0; i < BrakeLayerMix.Count; i++)
            {
                var layer = (BrakeLayer)i;
                var ls = _s.Layers.Get(layer);
                float target = 0f;
                if (engaged && rolling && _applicationRoll < ls.Chance)
                {
                    float gate = ls.MinPressureFraction <= 0f
                        ? 1f
                        : AcousticsSettings.Clamp((pressure - ls.MinPressureFraction) / PressureGateWidth + 1f, 0f, 1f);
                    float band = i == 0 ? BandWithFadeIn(ls, v, _s.FadeInKmh) : Band(ls, v);
                    target = drive * ls.Volume * band * gate;
                }
                if (target > 0f) any = true;
                // At standstill the layers hold their last level while the stop fade runs out, then stop.
                if (rolling) _level[i] = Smooth(_level[i], target, dt);
                else if (_stopGain <= 0f) _level[i] = 0f;

                float vol = _level[i] * _stopGain * (1f - ls.PulseDepth * pulse01);
                float span = ls.TopKmh - ls.BottomKmh;
                float pos = span > 0.01f ? AcousticsSettings.Clamp((v - ls.BottomKmh) / span, 0f, 1f) : 0.5f;
                result.Mix.Set(layer, vol, 1f + ls.PitchDrift * (pos - 0.5f));
            }

            if (any) _timeSinceBraking = 0f;
            else if (_timeSinceBraking < float.MaxValue) _timeSinceBraking += dt;

            if (!rolling)
            {
                // Loops stop at standstill; settle the suspension/shoes once if the brakes were working.
                if (!_settled && _timeSinceBraking <= _s.SettleClunkWindowSeconds)
                {
                    result.ClunkTriggered = true;
                    result.ClunkVolume = AcousticsSettings.Clamp(0.3f + 0.7f * (_decel / 1.0f), 0.3f, 1f);
                }
                _settled = true;
            }
            else if (v > _s.StopThresholdKmh + ResettleHysteresisKmh)
            {
                _settled = false;
            }

            var dominant = result.Mix.Dominant;
            result.Phase = dominant.HasValue ? (BrakePhase)((int)dominant.Value + 1) : BrakePhase.Silent;
            return result;
        }

        /// <summary>Trapezoid over speed: 0 above Top, ramps to 1 at FullHigh, 1 down to FullLow, 0 at Bottom.</summary>
        public static float Band(BrakeLayerSettings l, float v)
        {
            if (v >= l.TopKmh) return 0f;
            if (v > l.FullHighKmh) return (l.TopKmh - v) / Math.Max(0.01f, l.TopKmh - l.FullHighKmh);
            if (v >= l.FullLowKmh) return 1f;
            if (v <= l.BottomKmh) return 0f;
            return (v - l.BottomKmh) / Math.Max(0.01f, l.FullLowKmh - l.BottomKmh);
        }

        /// <summary>
        /// The first band with its entry ramp widened by <paramref name="fadeInKmh"/>: 0 at TopKmh + fadeInKmh, rising
        /// linearly to 1 at FullHighKmh, then as <see cref="Band"/>.
        /// </summary>
        public static float BandWithFadeIn(BrakeLayerSettings l, float v, float fadeInKmh)
        {
            if (fadeInKmh <= 0f || v <= l.FullHighKmh) return Band(l, v);
            float top = l.TopKmh + fadeInKmh;
            if (v >= top) return 0f;
            return (top - v) / Math.Max(0.01f, top - l.FullHighKmh);
        }

        private float Smooth(float current, float target, float dt)
        {
            float tau = target > current ? _s.AttackSeconds : _s.ReleaseSeconds;
            float next = current + (target - current) * (1f - (float)Math.Exp(-dt / tau));
            return next < 0.0005f && target == 0f ? 0f : next;
        }
    }
}
