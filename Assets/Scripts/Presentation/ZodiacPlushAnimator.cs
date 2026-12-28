using System;
using UnityEngine;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>
    /// Expressive full-body articulated poses for the 12 Con Giáp plush characters.
    /// Every pose drives independent Body, Head, Ears, Eyes, Arms, Legs, and Tail targets
    /// smoothed through spring/damped interpolation so movements look organic and plush!
    /// </summary>
    public enum ZodiacPose
    {
        Idle = 0,
        PanicFuse2 = 1,
        PanicFuse1 = 2,
        LookLeft = 3,
        LookRight = 4,
        PeaceSign = 5,
        Pointing = 6,
        FanningSelf = 7,
        FanningBehind = 8,
        WetShiver = 9,
        WetDogShake = 10,
        Running = 11,
        CowerFear = 12,
        BlownBack = 13,
        Coughing = 14,
        ElectricSpasm = 15,
        Begging = 16,
        CastingMagic = 17,
        SnapGauntlet = 18,
        PhoneWhistle = 19,
        BellyAche = 20,
        GoofyDance = 21,
        HoldUmbrella = 22,
        ParachuteFloat = 23,
        ButtThudDizzy = 24,
        HappyJump = 25,
        LookUpAtSky = 26,
        AngryScowl = 27
    }

    /// <summary>
    /// Articulated plush character animation controller attached to every built Zodiac character.
    /// Provides:
    ///   - Organic chest breathing + volume-preserving squash & stretch
    ///   - Natural randomized eye blinking & emotional eye shapes (wide shock / happy squint)
    ///   - Spring-damped secondary motion on Head, Ears, and Tail (follow-through & overlap!)
    ///   - Expressive full-body poses for all 22 card animations, idle table life, and parachute rescue
    ///   - World-space gaze target (characters naturally glance toward the active player or sky!)
    ///   - LeftHandMount / RightHandMount sockets so props (fan, phone, bowl, gauntlet, umbrella)
    ///     are actually HELD by the character's plush paws instead of floating in mid-air!
    /// </summary>
    public sealed class ZodiacPlushAnimator : MonoBehaviour
    {
        public Transform BodyPivot;
        public Transform HeadPivot;
        public Transform EarLPivot;
        public Transform EarRPivot;
        public Transform ArmLPivot;
        public Transform ArmRPivot;
        public Transform LegLPivot;
        public Transform LegRPivot;
        public Transform TailPivot;
        public Transform EyeL;
        public Transform EyeR;
        public Transform LeftHandMount;
        public Transform RightHandMount;

        private Vector3 _bodyRestPos;
        private Vector3 _headRestPos;
        private Vector3 _eyeLRestScale = Vector3.one;
        private Vector3 _eyeRRestScale = Vector3.one;
        private bool _initialized;

        private ZodiacPose _pose = ZodiacPose.Idle;
        private float _poseTime;
        private float _poseIntensity = 1f;
        private float _timeOffset;
        private float _simTime;

        // Blink state
        private float _nextBlinkTime = 2.4f;
        private float _blinkTimer = -1f;
        private bool _doubleBlink;

        // Gaze tracking (world point to look at during Idle or LookUpAtSky)
        private bool _hasLookTarget;
        private Vector3 _lookTargetWorld;
        private float _lookWeight;

        // Current spring-smoothed Euler angles & squash-stretch
        private Vector3 _curBodyEuler;
        private Vector3 _curBodyPos;
        private Vector3 _curBodyScale = Vector3.one;
        private Vector3 _curHeadEuler;
        private Vector3 _curHeadVel;
        private Vector3 _curEarLEuler;
        private Vector3 _curEarREuler;
        private Vector3 _curEarLVel;
        private Vector3 _curEarRVel;
        private Vector3 _curArmLEuler;
        private Vector3 _curArmREuler;
        private Vector3 _curLegLEuler;
        private Vector3 _curLegREuler;
        private Vector3 _curTailEuler;

        // Impulse squash-and-stretch (e.g. jump anticipation, landing bounce, shock pop!)
        private float _squashImpulse;
        private float _squashVel;

        public ZodiacPose CurrentPose => _pose;

        public void InitializeRig()
        {
            if (_initialized) return;
            _initialized = true;
            _bodyRestPos = BodyPivot != null ? BodyPivot.localPosition : Vector3.zero;
            _headRestPos = HeadPivot != null ? HeadPivot.localPosition : Vector3.zero;
            if (EyeL != null) _eyeLRestScale = EyeL.localScale;
            if (EyeR != null) _eyeRRestScale = EyeR.localScale;

            // Give every instance a unique organic phase so 4 players never breathe/blink in robotic sync!
            int hash = Mathf.Abs(GetHashCode() * 31 + gameObject.name.GetHashCode());
            _timeOffset = (hash % 1000) * 0.017f;
            _nextBlinkTime = 1.6f + (hash % 23) * 0.14f;
        }

        public void SetPose(ZodiacPose pose, float intensity = 1f, bool resetPoseTime = false)
        {
            InitializeRig();
            if (_pose != pose || resetPoseTime)
                _poseTime = 0f;
            _pose = pose;
            _poseIntensity = Mathf.Clamp(intensity, 0f, 2f);
        }

        public void ClearPoseToIdle()
        {
            SetPose(ZodiacPose.Idle, 1f, false);
        }

        /// <summary>Triggers a volume-preserving plush squash/stretch impulse (+ = stretch tall, - = squash wide).</summary>
        public void TriggerSquashImpulse(float amount)
        {
            InitializeRig();
            _squashImpulse = Mathf.Clamp(_squashImpulse + amount, -0.35f, 0.35f);
        }

        public void SetLookTarget(Vector3 worldPos, float weight = 0.75f)
        {
            _hasLookTarget = true;
            _lookTargetWorld = worldPos;
            _lookWeight = Mathf.Clamp01(weight);
        }

        public void ClearLookTarget()
        {
            _hasLookTarget = false;
            _lookWeight = 0f;
        }

        /// <summary>Resets all joints smoothly or instantly to neutral rest pose.</summary>
        public void ResetInstant()
        {
            InitializeRig();
            _pose = ZodiacPose.Idle;
            _poseTime = 0f;
            _squashImpulse = 0f;
            _squashVel = 0f;
            _curBodyEuler = _curBodyPos = _curHeadEuler = _curHeadVel = Vector3.zero;
            _curEarLEuler = _curEarREuler = _curEarLVel = _curEarRVel = Vector3.zero;
            _curArmLEuler = _curArmREuler = _curLegLEuler = _curLegREuler = _curTailEuler = Vector3.zero;
            _curBodyScale = Vector3.one;
            ApplyTransforms(1f);
        }

        private void Awake() => InitializeRig();

        private void Update()
        {
            float dt = RocketCardVfx3D.OverrideDeltaTime > 0f
                ? RocketCardVfx3D.OverrideDeltaTime
                : (RocketLaunchCinematic.OverrideDeltaTime > 0f ? RocketLaunchCinematic.OverrideDeltaTime : Time.deltaTime);
            if (dt <= 0f) return;
            Step(Mathf.Min(dt, 0.05f));
        }

        /// <summary>Deterministic animation step (also callable from EditMode preview renders!).</summary>
        public void Step(float dt)
        {
            InitializeRig();
            if (dt <= 0f) return;

            _simTime += dt;
            _poseTime += dt;
            float t = _simTime + _timeOffset;
            float pt = _poseTime;
            float amp = _poseIntensity;

            // Default organic breathing baseline
            float breath = Mathf.Sin(t * 2.35f);
            float breathSlow = Mathf.Sin(t * 1.15f + 0.8f);

            Vector3 tBodyPos = new Vector3(0f, breath * 0.012f, 0f);
            Vector3 tBodyEuler = new Vector3(breath * 1.6f, breathSlow * 2.4f, Mathf.Sin(t * 1.45f) * 1.5f);
            Vector3 tBodyScale = new Vector3(1f - breath * 0.018f, 1f + breath * 0.024f, 1f - breath * 0.018f);

            Vector3 tHeadEuler = new Vector3(Mathf.Sin(t * 1.9f + 0.4f) * 2.8f, Mathf.Sin(t * 0.85f) * 8.5f, Mathf.Sin(t * 1.25f + 1.1f) * 3.8f);
            Vector3 tEarLEuler = new Vector3(Mathf.Sin(t * 2.6f) * 3.5f, 0f, Mathf.Sin(t * 2.1f) * 4.5f);
            Vector3 tEarREuler = new Vector3(Mathf.Sin(t * 2.6f + 0.5f) * 3.5f, 0f, -Mathf.Sin(t * 2.1f + 0.3f) * 4.5f);
            Vector3 tArmLEuler = new Vector3(Mathf.Sin(t * 2.35f - 0.5f) * 4.5f, 0f, Mathf.Sin(t * 1.6f) * 3.5f);
            Vector3 tArmREuler = new Vector3(Mathf.Sin(t * 2.35f + 0.3f) * 4.5f, 0f, -Mathf.Sin(t * 1.6f) * 3.5f);
            Vector3 tLegLEuler = new Vector3(Mathf.Sin(t * 1.8f) * 3.5f, 0f, 0f);
            Vector3 tLegREuler = new Vector3(Mathf.Sin(t * 1.8f + Mathf.PI) * 3.5f, 0f, 0f);
            Vector3 tTailEuler = new Vector3(Mathf.Sin(t * 2.2f) * 5f, Mathf.Sin(t * 3.8f) * 16f, 0f);

            float eyeScaleY = 1f;
            float headSpringFreq = 11f;
            float headDamp = 0.72f;
            float limbBlendSpeed = 12f;

            // Occasional cute idle ear twitch!
            float twitchCycle = t % 4.7f;
            if (_pose == ZodiacPose.Idle && twitchCycle < 0.22f)
            {
                float tw = Mathf.Sin((twitchCycle / 0.22f) * Mathf.PI * 2f) * 14f;
                tEarREuler.z += tw;
            }

            // World gaze offset during Idle or LookUpAtSky
            if (_hasLookTarget && (_pose == ZodiacPose.Idle || _pose == ZodiacPose.LookUpAtSky) && HeadPivot != null)
            {
                Vector3 localDir = transform.InverseTransformPoint(_lookTargetWorld) - HeadPivot.localPosition;
                if (localDir.sqrMagnitude > 0.01f)
                {
                    localDir.Normalize();
                    float yaw = Mathf.Clamp(Mathf.Atan2(localDir.x, Mathf.Max(0.05f, localDir.z)) * Mathf.Rad2Deg, -48f, 48f);
                    float pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(localDir.y, -0.95f, 0.95f)) * Mathf.Rad2Deg, -42f, 26f);
                    tHeadEuler.y = Mathf.Lerp(tHeadEuler.y, yaw, _lookWeight);
                    tHeadEuler.x = Mathf.Lerp(tHeadEuler.x, pitch, _lookWeight);
                    tBodyEuler.y += yaw * 0.16f * _lookWeight;
                }
            }

            // Pose overrides
            switch (_pose)
            {
                case ZodiacPose.PanicFuse2:
                {
                    // Nervous glances back over shoulder at burning fuse, sweating, ears pinned slightly
                    float glance = Mathf.Sin(t * 1.9f);
                    float shiver = Mathf.Sin(t * 26f) * 2.4f;
                    tBodyEuler = new Vector3(4f + Mathf.Sin(t * 6f) * 3f, glance * 14f, shiver);
                    tHeadEuler = new Vector3(-6f, glance > 0.2f ? 38f * glance : -18f, shiver * 1.6f);
                    tEarLEuler = new Vector3(-14f, 0f, 18f + shiver);
                    tEarREuler = new Vector3(-14f, 0f, -18f - shiver);
                    tArmLEuler = new Vector3(-28f + Mathf.Sin(t * 9f) * 10f, 0f, 14f);
                    tArmREuler = new Vector3(-28f + Mathf.Cos(t * 9f) * 10f, 0f, -14f);
                    tLegLEuler = new Vector3(Mathf.Sin(t * 11f) * 10f, 0f, 0f);
                    tLegREuler = new Vector3(-Mathf.Sin(t * 11f) * 10f, 0f, 0f);
                    tTailEuler = new Vector3(-12f, Mathf.Sin(t * 18f) * 12f, 0f);
                    eyeScaleY = 1.14f;
                    break;
                }
                case ZodiacPose.PanicFuse1:
                {
                    // Full cartoon panic! Flailing paws, kicking feet, ears pinned flat, frantic head shakes!
                    float flail = Mathf.Sin(t * 18f);
                    float shake = Mathf.Sin(t * 38f);
                    tBodyPos = new Vector3(shake * 0.022f, Mathf.Abs(flail) * 0.045f, 0f);
                    tBodyEuler = new Vector3(-6f + Mathf.Cos(t * 16f) * 6f, Mathf.Sin(t * 9f) * 16f, shake * 7f);
                    tBodyScale = new Vector3(1f - Mathf.Abs(flail) * 0.04f, 1f + Mathf.Abs(flail) * 0.05f, 1f);
                    tHeadEuler = new Vector3(-12f, Mathf.Sin(t * 14f) * 26f, shake * 10f);
                    tEarLEuler = new Vector3(-26f, 0f, 34f + shake * 10f);
                    tEarREuler = new Vector3(-26f, 0f, -34f - shake * 10f);
                    tArmLEuler = new Vector3(-125f + flail * 28f, 0f, 30f + flail * 16f);
                    tArmREuler = new Vector3(-125f - flail * 28f, 0f, -30f - flail * 16f);
                    tLegLEuler = new Vector3(flail * 24f, 0f, 0f);
                    tLegREuler = new Vector3(-flail * 24f, 0f, 0f);
                    tTailEuler = new Vector3(-22f, shake * 24f, 0f);
                    eyeScaleY = 1.24f;
                    headSpringFreq = 18f;
                    break;
                }
                case ZodiacPose.LookLeft:
                {
                    // Cheeky glance left: HEAD leads strongly (-48°), shoulders follow gently (-14°), ears lag!
                    tBodyEuler = new Vector3(2f, -14f * amp, 4f * amp);
                    tHeadEuler = new Vector3(-4f, -46f * amp, 7f * amp);
                    tEarLEuler = new Vector3(6f, 0f, -8f);
                    tEarREuler = new Vector3(-4f, 0f, 12f);
                    tArmLEuler = new Vector3(-14f, 0f, 8f);
                    tArmREuler = new Vector3(-10f, 0f, -6f);
                    headSpringFreq = 13f;
                    break;
                }
                case ZodiacPose.LookRight:
                {
                    tBodyEuler = new Vector3(2f, 14f * amp, -4f * amp);
                    tHeadEuler = new Vector3(-4f, 46f * amp, -7f * amp);
                    tEarLEuler = new Vector3(-4f, 0f, -12f);
                    tEarREuler = new Vector3(6f, 0f, 8f);
                    tArmLEuler = new Vector3(-10f, 0f, 6f);
                    tArmREuler = new Vector3(-14f, 0f, -8f);
                    headSpringFreq = 13f;
                    break;
                }
                case ZodiacPose.PeaceSign:
                {
                    // Cool smug tilt, RIGHT plush arm raised smoothly up to shoulder/cheek height!
                    float sway = Mathf.Sin(pt * 4.5f);
                    tBodyEuler = new Vector3(-5f, -10f, 6f + sway * 2f);
                    tHeadEuler = new Vector3(-6f, 10f, -10f + sway * 3f);
                    tEarLEuler = new Vector3(8f, 0f, -10f);
                    tEarREuler = new Vector3(8f, 0f, 10f);
                    tArmLEuler = new Vector3(12f, 0f, 18f);
                    tArmREuler = new Vector3(-128f + sway * 6f, -16f, -22f);
                    tTailEuler = new Vector3(8f, Mathf.Sin(pt * 6f) * 22f, 0f);
                    eyeScaleY = 0.78f; // confident smug squint!
                    limbBlendSpeed = 14f;
                    break;
                }
                case ZodiacPose.Pointing:
                {
                    // Lean forward decisively, thrust RIGHT arm straight out pointing, left arm counter-balances back!
                    float jab = Mathf.Sin(Mathf.Clamp01(pt / 0.35f) * Mathf.PI);
                    tBodyPos = new Vector3(0f, -0.02f * jab, 0.08f * amp);
                    tBodyEuler = new Vector3(14f * amp, -16f * amp, -4f);
                    tHeadEuler = new Vector3(-8f, 16f * amp, -5f);
                    tEarLEuler = new Vector3(-12f, 0f, 10f);
                    tEarREuler = new Vector3(-12f, 0f, -10f);
                    tArmREuler = new Vector3(-92f - jab * 14f, 12f, -6f);
                    tArmLEuler = new Vector3(26f, 0f, 22f);
                    limbBlendSpeed = 18f;
                    break;
                }
                case ZodiacPose.FanningSelf:
                {
                    // Relaxed fanning own face: right paw swings briskly in front, head bobs enjoying breeze!
                    float flap = Mathf.Sin(pt * 22f);
                    tBodyEuler = new Vector3(-3f, -6f + flap * 3f, flap * 2.5f);
                    tHeadEuler = new Vector3(-6f + Mathf.Sin(pt * 7f) * 4f, 6f + flap * 4f, Mathf.Sin(pt * 6f) * 5f);
                    tEarLEuler = new Vector3(6f + flap * 6f, 0f, -6f);
                    tEarREuler = new Vector3(6f - flap * 6f, 0f, 6f);
                    tArmREuler = new Vector3(-96f + flap * 24f, -26f + flap * 18f, -14f + flap * 14f);
                    tArmLEuler = new Vector3(-16f, 0f, 12f);
                    eyeScaleY = 0.72f; // happy relieved squint!
                    limbBlendSpeed = 24f;
                    break;
                }
                case ZodiacPose.FanningBehind:
                {
                    // Twists torso & head back over right shoulder, arm reaches behind to fan the rocket dry (clean of backrest!)
                    float flap = Mathf.Sin(pt * 24f);
                    tBodyEuler = new Vector3(4f, 28f, -5f);
                    tHeadEuler = new Vector3(6f, 38f, -7f);
                    tArmREuler = new Vector3(-56f + flap * 24f, 44f + flap * 16f, -40f + flap * 14f);
                    tArmLEuler = new Vector3(-28f, 20f, 16f);
                    tTailEuler = new Vector3(12f, Mathf.Sin(pt * 10f) * 26f, 0f);
                    limbBlendSpeed = 22f;
                    break;
                }
                case ZodiacPose.WetShiver:
                {
                    // Drenched plush squish! Hunched shoulders, trembling head, drooping wet ears!
                    float sh = Mathf.Sin(pt * 44f);
                    tBodyPos = new Vector3(sh * 0.015f, -0.025f, 0f);
                    tBodyScale = new Vector3(1.06f, 0.91f, 1.05f);
                    tBodyEuler = new Vector3(10f, sh * 3.5f, sh * 3f);
                    tHeadEuler = new Vector3(15f, sh * 6f, sh * 4f);
                    tEarLEuler = new Vector3(28f, 0f, 38f);
                    tEarREuler = new Vector3(28f, 0f, -38f);
                    tArmLEuler = new Vector3(-36f, 28f, -12f);
                    tArmREuler = new Vector3(-36f, -28f, 12f);
                    eyeScaleY = 0.55f;
                    break;
                }
                case ZodiacPose.WetDogShake:
                {
                    // Classic Pixar wet-dog shake: HEAD leads whip-rotation, BODY lags by ~0.4 rad, EARS whip wildly!
                    float env = Mathf.Clamp01(amp);
                    float wHead = Mathf.Sin(pt * 44f) * env;
                    float wBody = Mathf.Sin(pt * 44f - 0.55f) * env;
                    float wEar = Mathf.Sin(pt * 44f - 1.15f) * env;
                    tBodyScale = new Vector3(1f + wBody * 0.08f, 1f - wBody * 0.06f, 1f + wBody * 0.05f);
                    tBodyEuler = new Vector3(6f, wBody * 32f, wBody * 14f);
                    tHeadEuler = new Vector3(4f, wHead * 52f, wHead * 24f);
                    tEarLEuler = new Vector3(10f, 0f, 38f * wEar);
                    tEarREuler = new Vector3(10f, 0f, 38f * wEar);
                    tArmLEuler = new Vector3(-42f, 0f, 32f + wBody * 26f);
                    tArmREuler = new Vector3(-42f, 0f, -32f + wBody * 26f);
                    eyeScaleY = 0.28f; // squeezed shut!
                    headSpringFreq = 26f;
                    limbBlendSpeed = 28f;
                    break;
                }
                case ZodiacPose.Running:
                {
                    // Energetic cartoon waddle-sprint: alternating arms & legs, forward lean, bouncy squash-stretch!
                    float stride = Mathf.Sin(pt * 18f);
                    float bounce = Mathf.Abs(Mathf.Sin(pt * 18f));
                    tBodyPos = new Vector3(0f, bounce * 0.14f, 0f);
                    tBodyScale = new Vector3(1f + (1f - bounce) * 0.07f - bounce * 0.04f,
                                             1f - (1f - bounce) * 0.07f + bounce * 0.08f,
                                             1f + (1f - bounce) * 0.06f);
                    tBodyEuler = new Vector3(16f, stride * 12f, -stride * 10f);
                    tHeadEuler = new Vector3(-10f + bounce * 6f, -stride * 8f, stride * 8f);
                    tEarLEuler = new Vector3(-18f - bounce * 16f, 0f, 10f + stride * 14f);
                    tEarREuler = new Vector3(-18f - bounce * 16f, 0f, -10f + stride * 14f);
                    tArmLEuler = new Vector3(-25f + stride * 68f, 0f, 18f);
                    tArmREuler = new Vector3(-25f - stride * 68f, 0f, -18f);
                    tLegLEuler = new Vector3(-stride * 52f, 0f, 0f);
                    tLegREuler = new Vector3(stride * 52f, 0f, 0f);
                    tTailEuler = new Vector3(16f, -stride * 28f, 0f);
                    limbBlendSpeed = 24f;
                    break;
                }
                case ZodiacPose.CowerFear:
                {
                    // Both plush paws shielding face, body pulled tightly in seat (clear of backrest!), wide terrified eyes!
                    float sh = Mathf.Sin(pt * 52f) * amp;
                    tBodyPos = new Vector3(sh * 0.022f, -0.02f, -0.01f);
                    tBodyScale = new Vector3(1.04f, 0.93f, 1.03f);
                    tBodyEuler = new Vector3(-6f * amp, sh * 4f, sh * 3f);
                    tHeadEuler = new Vector3(-12f * amp, sh * 7f, sh * 5f);
                    tEarLEuler = new Vector3(-28f, 0f, 36f);
                    tEarREuler = new Vector3(-28f, 0f, -36f);
                    tArmLEuler = new Vector3(-118f, 36f, -16f);
                    tArmREuler = new Vector3(-118f, -36f, 16f);
                    eyeScaleY = 1.32f;
                    limbBlendSpeed = 18f;
                    break;
                }
                case ZodiacPose.BlownBack:
                {
                    // Explosive knockback recoil: head snaps back, arms flung wide, legs kick up (clear of chair backrest!)
                    float k = Mathf.Clamp01(amp);
                    tBodyPos = new Vector3(0f, 0.06f * k, -0.02f * k);
                    tBodyScale = new Vector3(1f + 0.07f * k, 1f - 0.06f * k, 1f + 0.05f * k);
                    tBodyEuler = new Vector3(-16f * k, Mathf.Sin(pt * 34f) * 8f * k, Mathf.Cos(pt * 28f) * 8f * k);
                    tHeadEuler = new Vector3(-26f * k, Mathf.Sin(pt * 30f) * 12f * k, 0f);
                    tEarLEuler = new Vector3(-38f * k, 0f, 28f * k);
                    tEarREuler = new Vector3(-38f * k, 0f, -28f * k);
                    tArmLEuler = new Vector3(-90f * k, -35f * k, 58f * k);
                    tArmREuler = new Vector3(-90f * k, 35f * k, -58f * k);
                    tLegLEuler = new Vector3(-32f * k, 0f, 12f * k);
                    tLegREuler = new Vector3(-32f * k, 0f, -12f * k);
                    eyeScaleY = 1.30f;
                    headSpringFreq = 22f;
                    limbBlendSpeed = 24f;
                    break;
                }
                case ZodiacPose.Coughing:
                {
                    // Two comedic cough jolts: torso hunches forward, head bobs down, right paw covers mouth!
                    float c = Mathf.Max(0f, Mathf.Sin(pt * 11f));
                    tBodyPos = new Vector3(0f, -0.04f * c, 0.03f * c);
                    tBodyScale = new Vector3(1f + 0.06f * c, 1f - 0.07f * c, 1f + 0.04f * c);
                    tBodyEuler = new Vector3(14f + 12f * c, 0f, Mathf.Sin(pt * 14f) * 4f);
                    tHeadEuler = new Vector3(18f + 16f * c, 0f, Mathf.Sin(pt * 9f) * 5f);
                    tEarLEuler = new Vector3(20f, 0f, 26f);
                    tEarREuler = new Vector3(20f, 0f, -26f);
                    tArmREuler = new Vector3(-95f - c * 15f, -34f, 10f);
                    tArmLEuler = new Vector3(-35f, 14f, 10f);
                    eyeScaleY = 0.40f;
                    break;
                }
                case ZodiacPose.ElectricSpasm:
                {
                    // Violent high-voltage convulsion: limbs jittering out, head thrown back, rapid ear/tail buzz!
                    float s1 = Mathf.Sin(pt * 88f);
                    float s2 = Mathf.Cos(pt * 76f);
                    tBodyPos = new Vector3(s1 * 0.042f, Mathf.Abs(s2) * 0.05f, s2 * 0.02f);
                    tBodyEuler = new Vector3(-8f + s1 * 8f, s2 * 14f, s1 * 12f);
                    tHeadEuler = new Vector3(-22f + s2 * 14f, s1 * 22f, s2 * 16f);
                    tEarLEuler = new Vector3(-34f, 0f, -28f + s1 * 24f);
                    tEarREuler = new Vector3(-34f, 0f, 28f - s1 * 24f);
                    tArmLEuler = new Vector3(-115f + s1 * 34f, -24f, 54f + s2 * 22f);
                    tArmREuler = new Vector3(-115f - s1 * 34f, 24f, -54f - s2 * 22f);
                    tLegLEuler = new Vector3(-28f + s1 * 28f, 0f, 14f);
                    tLegREuler = new Vector3(-28f - s1 * 28f, 0f, -14f);
                    eyeScaleY = 1.38f;
                    headSpringFreq = 32f;
                    limbBlendSpeed = 34f;
                    break;
                }
                case ZodiacPose.Begging:
                {
                    // Adorable puppy-eyes beg: both paws extended forward holding the begging dish, head tilted up!
                    float bob = Mathf.Abs(Mathf.Sin(pt * 8.5f));
                    tBodyPos = new Vector3(0f, bob * 0.07f, 0.06f);
                    tBodyScale = new Vector3(1f + (1f - bob) * 0.04f, 1f + bob * 0.05f, 1f);
                    tBodyEuler = new Vector3(10f, Mathf.Sin(pt * 4.5f) * 6f, Mathf.Sin(pt * 5f) * 5f);
                    tHeadEuler = new Vector3(-14f, Mathf.Sin(pt * 4f) * 8f, 12f * Mathf.Sin(pt * 3.2f));
                    tEarLEuler = new Vector3(10f, 0f, 16f);
                    tEarREuler = new Vector3(10f, 0f, -16f);
                    tArmLEuler = new Vector3(-82f - bob * 10f, 22f, -8f);
                    tArmREuler = new Vector3(-82f - bob * 10f, -22f, 8f);
                    tTailEuler = new Vector3(14f, Mathf.Sin(pt * 22f) * 32f, 0f); // fast happy tail wag!
                    eyeScaleY = 1.22f;
                    break;
                }
                case ZodiacPose.CastingMagic:
                {
                    // Mystical upward arm sweep: both paws rise & spread casting spells, head lifted proudly!
                    float pulse = Mathf.Sin(pt * 6f);
                    tBodyPos = new Vector3(0f, 0.04f + pulse * 0.02f, 0f);
                    tBodyEuler = new Vector3(-8f, Mathf.Sin(pt * 3f) * 8f, 0f);
                    tHeadEuler = new Vector3(-12f, Mathf.Sin(pt * 3.5f) * 10f, pulse * 4f);
                    tEarLEuler = new Vector3(-8f, 0f, -10f);
                    tEarREuler = new Vector3(-8f, 0f, 10f);
                    tArmLEuler = new Vector3(-128f + pulse * 14f, -18f, 28f + pulse * 10f);
                    tArmREuler = new Vector3(-128f - pulse * 14f, 18f, -28f - pulse * 10f);
                    break;
                }
                case ZodiacPose.SnapGauntlet:
                {
                    // Heroic Infinity Gauntlet lift: right arm held high & proud, left arm back!
                    float pulse = Mathf.Sin(pt * 7f);
                    tBodyEuler = new Vector3(-6f, -18f, 5f);
                    tHeadEuler = new Vector3(-10f, 18f, -6f);
                    tArmREuler = new Vector3(-132f + pulse * 8f, -10f, -24f);
                    tArmLEuler = new Vector3(18f, 0f, 22f);
                    eyeScaleY = 0.85f;
                    limbBlendSpeed = 16f;
                    break;
                }
                case ZodiacPose.PhoneWhistle:
                {
                    // Casual fake phone call: right arm lifts phone to ear while head looks innocently away bobbing to whistle!
                    float whistle = Mathf.Sin(pt * 6.5f);
                    tBodyEuler = new Vector3(-4f, 18f, -5f + whistle * 3f);
                    tHeadEuler = new Vector3(-10f + whistle * 6f, 44f, -8f + Mathf.Cos(pt * 5f) * 5f);
                    tArmREuler = new Vector3(-126f, -38f, 12f);
                    tArmLEuler = new Vector3(-12f, 0f, 14f);
                    tLegLEuler = new Vector3(Mathf.Sin(pt * 5f) * 12f, 0f, 0f);
                    tLegREuler = new Vector3(-Mathf.Sin(pt * 5f) * 12f, 0f, 0f);
                    eyeScaleY = 0.76f;
                    break;
                }
                case ZodiacPose.BellyAche:
                {
                    // Clutching belly tightly with both paws, doubled over trembling!
                    float cramp = Mathf.Sin(pt * 28f);
                    tBodyPos = new Vector3(0f, -0.02f, 0.02f);
                    tBodyScale = new Vector3(1.05f, 0.92f, 1.04f);
                    tBodyEuler = new Vector3(19f, cramp * 5f, cramp * 4f);
                    tHeadEuler = new Vector3(16f, cramp * 8f, 8f);
                    tEarLEuler = new Vector3(24f, 0f, 30f);
                    tEarREuler = new Vector3(24f, 0f, -30f);
                    tArmLEuler = new Vector3(-64f, 42f, -20f);
                    tArmREuler = new Vector3(-64f, -42f, 20f);
                    eyeScaleY = 0.35f;
                    break;
                }
                case ZodiacPose.GoofyDance:
                {
                    // Silly carefree arm-flailing & head-bobbing dance!
                    float s = Mathf.Sin(pt * 11f);
                    float c = Mathf.Cos(pt * 11f);
                    float bounce = Mathf.Abs(s);
                    tBodyPos = new Vector3(0f, bounce * 0.14f, 0f);
                    tBodyScale = new Vector3(1f + (1f - bounce) * 0.09f, 1f + bounce * 0.10f, 1f + (1f - bounce) * 0.08f);
                    tBodyEuler = new Vector3(c * 12f, s * 28f, c * 16f);
                    tHeadEuler = new Vector3(s * 14f, -s * 20f, -c * 22f);
                    tEarLEuler = new Vector3(s * 18f, 0f, c * 28f);
                    tEarREuler = new Vector3(-s * 18f, 0f, c * 28f);
                    tArmLEuler = new Vector3(-105f + s * 48f, 0f, 44f + c * 22f);
                    tArmREuler = new Vector3(-105f - s * 48f, 0f, -44f + c * 22f);
                    tLegLEuler = new Vector3(s * 24f, 0f, 0f);
                    tLegREuler = new Vector3(-s * 24f, 0f, 0f);
                    tTailEuler = new Vector3(12f, s * 36f, 0f);
                    eyeScaleY = 0.72f;
                    limbBlendSpeed = 20f;
                    break;
                }
                case ZodiacPose.HoldUmbrella:
                {
                    // Right arm holds umbrella overhead while glancing nervously up at storm clouds!
                    tBodyEuler = new Vector3(-4f, -6f, 3f);
                    tHeadEuler = new Vector3(-22f, Mathf.Sin(pt * 2.6f) * 18f, Mathf.Sin(pt * 2f) * 5f);
                    tEarLEuler = new Vector3(-10f, 0f, 12f);
                    tEarREuler = new Vector3(-10f, 0f, -12f);
                    tArmREuler = new Vector3(-148f, -12f, -14f);
                    tArmLEuler = new Vector3(-24f, 16f, 12f);
                    break;
                }
                case ZodiacPose.ParachuteFloat:
                {
                    // Gripping parachute risers overhead, cute plush feet kicking & dangling happily in the breeze!
                    float sway = Mathf.Sin(pt * 4.2f);
                    tBodyEuler = new Vector3(-6f, sway * 8f, sway * 6f);
                    tHeadEuler = new Vector3(14f, sway * 16f, -sway * 8f); // looking down at friends!
                    tEarLEuler = new Vector3(-18f, 0f, -14f + sway * 10f);
                    tEarREuler = new Vector3(-18f, 0f, 14f + sway * 10f);
                    tArmLEuler = new Vector3(-156f, 14f, 22f);
                    tArmREuler = new Vector3(-156f, -14f, -22f);
                    tLegLEuler = new Vector3(Mathf.Sin(pt * 8.5f) * 26f, 0f, 0f);
                    tLegREuler = new Vector3(-Mathf.Sin(pt * 8.5f) * 26f, 0f, 0f);
                    tTailEuler = new Vector3(18f, sway * 24f, 0f);
                    break;
                }
                case ZodiacPose.ButtThudDizzy:
                {
                    // Wobbly dazed recovery after falling on butt! Head circles slowly, one paw rubbing head!
                    float wob = Mathf.Sin(pt * 6.2f);
                    float wob2 = Mathf.Cos(pt * 6.2f);
                    tBodyPos = new Vector3(0f, -0.05f, 0f);
                    tBodyEuler = new Vector3(6f + wob * 6f, wob2 * 10f, wob * 12f);
                    tHeadEuler = new Vector3(10f + wob2 * 12f, wob * 18f, wob2 * 16f);
                    tEarLEuler = new Vector3(22f, 0f, 34f + wob * 12f);
                    tEarREuler = new Vector3(22f, 0f, -34f + wob * 12f);
                    tArmREuler = new Vector3(-135f, -30f, 14f);
                    tArmLEuler = new Vector3(18f, 0f, 34f);
                    tLegLEuler = new Vector3(-28f, -16f, 18f);
                    tLegREuler = new Vector3(-28f, 16f, -18f);
                    eyeScaleY = 0.45f;
                    break;
                }
                case ZodiacPose.HappyJump:
                {
                    // Joyful stretch leap & double-arm cheer!
                    float cheer = Mathf.Sin(pt * 14f);
                    tBodyPos = new Vector3(0f, 0.06f, 0f);
                    tBodyScale = new Vector3(0.92f, 1.12f, 0.92f);
                    tBodyEuler = new Vector3(-8f, 0f, cheer * 6f);
                    tHeadEuler = new Vector3(-14f, 0f, -cheer * 8f);
                    tEarLEuler = new Vector3(-18f, 0f, -16f);
                    tEarREuler = new Vector3(-18f, 0f, 16f);
                    tArmLEuler = new Vector3(-150f + cheer * 14f, 0f, 28f);
                    tArmREuler = new Vector3(-150f - cheer * 14f, 0f, -28f);
                    tLegLEuler = new Vector3(24f, 0f, 8f);
                    tLegREuler = new Vector3(24f, 0f, -8f);
                    tTailEuler = new Vector3(16f, Mathf.Sin(pt * 24f) * 34f, 0f);
                    eyeScaleY = 0.65f;
                    break;
                }
                case ZodiacPose.LookUpAtSky:
                {
                    // Natural sky-watching pose: HEAD tilts back up cleanly (-40°), torso leans back slightly (-8°), paws perked!
                    if (!_hasLookTarget)
                        tHeadEuler = new Vector3(-38f, Mathf.Sin(pt * 2.2f) * 14f, Mathf.Sin(pt * 1.8f) * 5f);
                    else
                        tHeadEuler.x = Mathf.Min(tHeadEuler.x, -26f);
                    tBodyEuler = new Vector3(-10f, tHeadEuler.y * 0.25f, 0f);
                    tEarLEuler = new Vector3(-16f, 0f, -8f);
                    tEarREuler = new Vector3(-16f, 0f, 8f);
                    tArmLEuler = new Vector3(-42f, 0f, 16f);
                    tArmREuler = new Vector3(-42f, 0f, -16f);
                    eyeScaleY = 1.18f;
                    break;
                }
                case ZodiacPose.AngryScowl:
                {
                    // Indignant stomp/shake (e.g. victim forced to give a card in Ăn Mày!)
                    float sh = Mathf.Sin(pt * 24f);
                    tBodyEuler = new Vector3(10f, sh * 8f, sh * 5f);
                    tHeadEuler = new Vector3(10f, -sh * 10f, sh * 6f);
                    tEarLEuler = new Vector3(-22f, 0f, 26f);
                    tEarREuler = new Vector3(-22f, 0f, -26f);
                    tArmLEuler = new Vector3(-65f + sh * 18f, 0f, 34f);
                    tArmREuler = new Vector3(-110f - sh * 14f, 0f, -20f);
                    eyeScaleY = 0.68f;
                    break;
                }
            }

            // Natural blinking overlay (only when eyes aren't already squeezed shut!)
            float blinkMul = 1f;
            if (eyeScaleY > 0.60f && _pose != ZodiacPose.ElectricSpasm)
            {
                if (_blinkTimer >= 0f)
                {
                    _blinkTimer += dt;
                    float dur = _doubleBlink ? 0.30f : 0.14f;
                    if (_blinkTimer >= dur)
                    {
                        _blinkTimer = -1f;
                        _nextBlinkTime = _simTime + 2.4f + (Mathf.Abs(Mathf.Sin(t * 7.13f)) * 2.9f);
                    }
                    else
                    {
                        float bu = _blinkTimer / dur;
                        float wave = _doubleBlink ? Mathf.Abs(Mathf.Sin(bu * Mathf.PI * 2f)) : Mathf.Sin(bu * Mathf.PI);
                        blinkMul = Mathf.Lerp(1f, 0.08f, wave);
                    }
                }
                else if (_simTime >= _nextBlinkTime)
                {
                    _blinkTimer = 0f;
                    _doubleBlink = (Mathf.FloorToInt(_simTime * 13f) % 4 == 0);
                }
            }

            // Update volume-preserving squash-and-stretch impulse spring!
            SpringScalar(ref _squashImpulse, ref _squashVel, 0f, 16f, 0.52f, dt);
            float sy = Mathf.Clamp(1f + _squashImpulse, 0.68f, 1.35f);
            float sxz = 1f / Mathf.Sqrt(sy);
            tBodyScale = new Vector3(tBodyScale.x * sxz, tBodyScale.y * sy, tBodyScale.z * sxz);

            // Smooth exponential / under-damped spring interpolation for genuine plush secondary motion!
            float bodyAlpha = 1f - Mathf.Exp(-10f * dt);
            float limbAlpha = 1f - Mathf.Exp(-limbBlendSpeed * dt);
            _curBodyPos = Vector3.Lerp(_curBodyPos, tBodyPos, bodyAlpha);
            _curBodyEuler = Vector3.Lerp(_curBodyEuler, tBodyEuler, bodyAlpha);
            _curBodyScale = Vector3.Lerp(_curBodyScale, tBodyScale, bodyAlpha);

            // Head & Ears use real 2nd-order underdamped springs so they overshoot & jiggle softly like stuffed velvet!
            SpringVector3(ref _curHeadEuler, ref _curHeadVel, tHeadEuler, headSpringFreq, headDamp, dt);
            // Add slight inertial ear drag from head angular velocity!
            Vector3 earDragL = new Vector3(-_curHeadVel.x * 0.045f, 0f, -_curHeadVel.z * 0.055f - _curHeadVel.y * 0.025f);
            Vector3 earDragR = new Vector3(-_curHeadVel.x * 0.045f, 0f, -_curHeadVel.z * 0.055f + _curHeadVel.y * 0.025f);
            SpringVector3(ref _curEarLEuler, ref _curEarLVel, tEarLEuler + earDragL, 14f, 0.48f, dt);
            SpringVector3(ref _curEarREuler, ref _curEarRVel, tEarREuler + earDragR, 14f, 0.48f, dt);

            _curArmLEuler = Vector3.Lerp(_curArmLEuler, tArmLEuler, limbAlpha);
            _curArmREuler = Vector3.Lerp(_curArmREuler, tArmREuler, limbAlpha);
            _curLegLEuler = Vector3.Lerp(_curLegLEuler, tLegLEuler, limbAlpha);
            _curLegREuler = Vector3.Lerp(_curLegREuler, tLegREuler, limbAlpha);
            _curTailEuler = Vector3.Lerp(_curTailEuler, tTailEuler, 1f - Mathf.Exp(-9f * dt));

            ApplyTransforms(eyeScaleY * blinkMul);
        }

        private void ApplyTransforms(float finalEyeScaleY)
        {
            if (BodyPivot != null)
            {
                BodyPivot.localPosition = _bodyRestPos + _curBodyPos;
                BodyPivot.localRotation = Quaternion.Euler(_curBodyEuler);
                BodyPivot.localScale = _curBodyScale;
            }
            if (HeadPivot != null)
            {
                HeadPivot.localPosition = _headRestPos;
                HeadPivot.localRotation = Quaternion.Euler(_curHeadEuler);
            }
            if (EarLPivot != null) EarLPivot.localRotation = Quaternion.Euler(_curEarLEuler);
            if (EarRPivot != null) EarRPivot.localRotation = Quaternion.Euler(_curEarREuler);
            if (ArmLPivot != null) ArmLPivot.localRotation = Quaternion.Euler(_curArmLEuler);
            if (ArmRPivot != null) ArmRPivot.localRotation = Quaternion.Euler(_curArmREuler);
            if (LegLPivot != null) LegLPivot.localRotation = Quaternion.Euler(_curLegLEuler);
            if (LegRPivot != null) LegRPivot.localRotation = Quaternion.Euler(_curLegREuler);
            if (TailPivot != null) TailPivot.localRotation = Quaternion.Euler(_curTailEuler);

            if (EyeL != null)
                EyeL.localScale = new Vector3(_eyeLRestScale.x, _eyeLRestScale.y * finalEyeScaleY, _eyeLRestScale.z);
            if (EyeR != null)
                EyeR.localScale = new Vector3(_eyeRRestScale.x, _eyeRRestScale.y * finalEyeScaleY, _eyeRRestScale.z);
        }

        private static void SpringScalar(ref float val, ref float vel, float target, float omega, float zeta, float dt)
        {
            float f = 1f + 2f * dt * zeta * omega;
            float oo = omega * omega;
            float hoo = dt * oo;
            float hhoo = dt * hoo;
            float detInv = 1f / (f + hhoo);
            float detX = f * val + dt * vel + hhoo * target;
            float detV = vel + hoo * (target - val);
            val = detX * detInv;
            vel = detV * detInv;
        }

        private static void SpringVector3(ref Vector3 val, ref Vector3 vel, Vector3 target, float omega, float zeta, float dt)
        {
            SpringScalar(ref val.x, ref vel.x, target.x, omega, zeta, dt);
            SpringScalar(ref val.y, ref vel.y, target.y, omega, zeta, dt);
            SpringScalar(ref val.z, ref vel.z, target.z, omega, zeta, dt);
        }

        /// <summary>Helper to find a ZodiacPlushAnimator on a RocketChair3D or arbitrary character root.</summary>
        public static ZodiacPlushAnimator FindOn(Transform root)
        {
            return root != null ? root.GetComponentInChildren<ZodiacPlushAnimator>(true) : null;
        }
    }
}
