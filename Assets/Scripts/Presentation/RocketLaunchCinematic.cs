using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>
    /// Directs the full 4-shot cinematic Rocket Launch elimination sequence (5.6s):
    ///   Shot 1 (0.00 - 1.35s): Hero liftoff from the ground table with flame & smoke pillar.
    ///   Shot 2 (1.35 - 2.65s): Over-the-shoulder POV of another player watching the victim soar away & twinkle *PING*!
    ///   Shot 3 (2.65 - 4.00s): Chair-mounted camera looking DOWN past the victim toward shrinking Planet Earth in space!
    ///   Shot 4 (4.00 - 5.60s): Wide ground shot showing ALL remaining players looking up as the victim bursts into
    ///                          a giant glowing firework shaped like THAT EXACT ZODIAC ANIMAL — leaving an empty seat!
    /// </summary>
    public sealed class RocketLaunchCinematic : MonoBehaviour
    {
        public const float Shot1End = 1.35f;
        public const float Shot2End = 2.55f;
        public const float Shot3End = 4.00f;
        public const float TotalDuration = 5.60f;
        public const float ParachuteTotalDuration = 9.80f;

        /// <summary>When > 0, allows deterministic EditMode frame-by-frame stepping for MP4 preview capture.</summary>
        public static float OverrideDeltaTime = -1f;
        private static float Dt => OverrideDeltaTime > 0f ? OverrideDeltaTime : Time.deltaTime;

        private static readonly Vector3 SpaceOrigin = new Vector3(0f, 140f, 0f);

        private Transform _vfxRoot;
        private Transform _spaceStage;
        private Transform _earthGroup;
        private Transform _spaceChairPivot;
        private RocketChair3D _spaceChair;
        private Transform _skyStarGroup;
        private Transform _fireworkGroup;
        private readonly List<Material> _materials = new List<Material>();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private Shader _litShader;
        private Shader _unlitShader;
        private Coroutine _activeRoutine;
        private RocketAudioManager _audio;
        public bool IsPlaying => _activeRoutine != null;

        private Camera _cam;
        private RocketChair3D _victim;
        private Vector3 _victimBaseWorld;
        private RocketChair3D _watcher;
        private RocketChair3D[] _survivors;
        private int _victimZodiacId;

        private Vector3 _savedCamPos;
        private Quaternion _savedCamRot;
        private float _savedCamFov;
        private Color _savedCamBg;

        public void Initialize(Camera targetCamera, RocketAudioManager audio = null)
        {
            _cam = targetCamera;
            if (audio != null) _audio = audio;
            _litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? _litShader;

            if (_vfxRoot == null)
            {
                _vfxRoot = new GameObject("RocketCinematicVFX").transform;
                _vfxRoot.SetParent(transform, false);
            }
        }

        public Coroutine Play(RocketChair3D victim, Vector3 victimBaseWorld, RocketChair3D watcher,
            RocketChair3D[] survivors, Action onFinished = null, bool isOilCombo = false, bool isOilAndPersonFire = false)
        {
            Stop();
            PrepareContext(victim, victimBaseWorld, watcher, survivors);
            if (isOilCombo && victim != null) victim.SetOilFireEngulfed(true, isOilAndPersonFire);
            if (isOilCombo && _spaceChair != null) _spaceChair.SetOilFireEngulfed(true, isOilAndPersonFire);
            _activeRoutine = StartCoroutine(PlayRoutine(onFinished));
            return _activeRoutine;
        }

        /// <summary>
        /// Plays the upgraded "Dù Cứu Sinh" Parachute Rescue cinematic (9.8s):
        ///   Shot 1-2 (0.00-2.55s): Normal roaring liftoff + watcher looking up to *PING* twinkle.
        ///   Shot 3 (2.55-4.85s): Above Earth — seatbelt snaps, victim somersault-leaps off the chair while empty rocket shoots away,
        ///                        pulls ripcord & deploys sculpted 12-panel dome parachute above spinning Planet Earth!
        ///   Shot 4 (4.85-9.80s): Wide panoramic ground shot — ALL 3 other players look up watching victim glide down ->
        ///                        unclips parachute (canopy drifts away on wind!) -> drops "BỊCH!" onto butt with squash, dust & dizzy stars ->
        ///                        hops aside as floor hatch delivers a brand-new reset Rocket Chair -> leaps joyfully back into seat!
        /// </summary>
        public Coroutine PlayParachuteRescue(RocketChair3D victim, Vector3 victimBaseWorld, RocketChair3D watcher,
            RocketChair3D[] survivors, Action onFinished = null, bool isOilCombo = false, bool isOilAndPersonFire = false)
        {
            Stop();
            PrepareContext(victim, victimBaseWorld, watcher, survivors);
            if (isOilCombo && victim != null) victim.SetOilFireEngulfed(true, isOilAndPersonFire);
            if (isOilCombo && _spaceChair != null) _spaceChair.SetOilFireEngulfed(true, isOilAndPersonFire);
            _activeRoutine = StartCoroutine(PlayParachuteRoutine(onFinished));
            return _activeRoutine;
        }

        public IEnumerator CreateParachuteEnumerator(RocketChair3D victim, Vector3 victimBaseWorld, RocketChair3D watcher,
            RocketChair3D[] survivors)
        {
            Stop();
            PrepareContext(victim, victimBaseWorld, watcher, survivors);
            return PlayParachuteRoutine(null);
        }

        private IEnumerator PlayParachuteRoutine(Action onFinished)
        {
            const float shot3End = 4.85f;
            const float glideEnd = 6.65f;
            const float thudTime = 7.05f;
            const float dazedEnd = 7.70f;
            const float chairDone = 8.85f;

            float elapsed = 0f;
            bool s1Ignite = false, s1Launch = false, s2Ping = false;
            bool s3Snap = false, s3Chute = false;
            bool s4Unclip = false, s4Thud = false, s4Hatch = false, s4Hop = false, s4Sit = false;

            // Build detached parachuting Zodiac character + backpack harness + sculpted 12-gore parachute canopy!
            var charBuilder = new ZodiacCharacter3DBuilder();
            Transform chuteRig = new GameObject("ParachuteRescueRig").transform;
            chuteRig.SetParent(_vfxRoot, false);
            Transform riderPivot = new GameObject("RiderPivot").transform;
            riderPivot.SetParent(chuteRig, false);
            GameObject rider = charBuilder.BuildCharacter(_victimZodiacId, riderPivot);
            rider.transform.localScale = Vector3.one * 0.90f;
            ZodiacPlushAnimator riderAnim = rider.GetComponent<ZodiacPlushAnimator>();
            BuildRescueHarness(riderPivot);

            Transform canopy = BuildParachuteCanopy(chuteRig);
            Transform detachedCanopy = BuildParachuteCanopy(_vfxRoot);
            detachedCanopy.gameObject.SetActive(false);

            Transform dizzyStars = BuildDizzyStars(_vfxRoot);
            dizzyStars.gameObject.SetActive(false);

            Transform hatchRing = BuildDeliveryHatch(_vfxRoot, _victimBaseWorld);
            hatchRing.gameObject.SetActive(false);

            GameObject spacePopText = null;
            GameObject bichPopText = null;
            GameObject resetPopText = null;
            bool canopyDetached = false;
            Vector3 detachWorldPos = Vector3.zero;
            Quaternion detachWorldRot = Quaternion.identity;

            // Track all surviving chairs so their articulated HEADS naturally look UP tracking the parachutist!
            var watchingSurvivors = new List<RocketChair3D>();
            if (_survivors != null)
            {
                foreach (RocketChair3D s in _survivors)
                {
                    if (s == null || s == _victim) continue;
                    watchingSurvivors.Add(s);
                }
            }

            Quaternion victimBaseRot = _victim != null ? _victim.transform.rotation : Quaternion.identity;
            Vector3 victimFwd = victimBaseRot * Vector3.forward;
            Vector3 victimRight = victimBaseRot * Vector3.right;
            // Safe side spot where victim hops aside while brand-new reset chair rises from floor hatch!
            Vector3 hopAsideSpot = _victimBaseWorld + victimRight * 1.45f + victimFwd * 0.35f;
            if (hopAsideSpot.magnitude < 3.1f) hopAsideSpot = _victimBaseWorld + victimRight * 1.55f - victimFwd * 0.35f;
            hopAsideSpot.y = 0f;

            chuteRig.gameObject.SetActive(false);

            while (elapsed < ParachuteTotalDuration)
            {
                if (_audio != null)
                {
                    if (!s1Ignite && elapsed >= 0.02f) { s1Ignite = true; _audio.Play("rocket_ignite", 0.92f, 1f, true); }
                    if (!s1Launch && elapsed >= 0.48f) { s1Launch = true; _audio.Play("rocket_launch", 0.95f); }
                    if (!s2Ping && elapsed >= 2.18f) { s2Ping = true; _audio.Play("twinkle_ping", 0.90f, 1f, true); }
                    if (!s3Snap && elapsed >= Shot2End + 0.20f) { s3Snap = true; _audio.PlayMicro("brake_snap", 0.96f); }
                    if (!s3Chute && elapsed >= Shot2End + 0.60f) { s3Chute = true; _audio.Play("parachute_open", 1.0f, 1f, true); }
                    if (!s4Unclip && elapsed >= glideEnd)
                    {
                        s4Unclip = true;
                        _audio.PlayMicro("brake_snap", 0.95f);
                        _audio.PlayMicro("parachute_fall_whistle", 0.96f);
                    }
                    if (!s4Thud && elapsed >= thudTime) { s4Thud = true; _audio.Play("butt_thud_bich", 1.0f); }
                    if (!s4Hatch && elapsed >= dazedEnd + 0.12f) { s4Hatch = true; _audio.PlayMicro("hatch_hydraulic_open", 0.96f); }
                    if (!s4Hop && elapsed >= chairDone) { s4Hop = true; _audio.PlayMicro("goofy_boing", 0.95f); }
                    if (!s4Sit && elapsed >= 9.35f) { s4Sit = true; _audio.PlayMicro("twinkle_ping", 0.95f); }
                }

                if (elapsed < Shot2End)
                {
                    chuteRig.gameObject.SetActive(false);
                    detachedCanopy.gameObject.SetActive(false);
                    dizzyStars.gameObject.SetActive(false);
                    hatchRing.gameObject.SetActive(false);
                    EvaluateAt(elapsed);
                }
                else if (elapsed < shot3End)
                {
                    // ============================================================
                    // SHOT 3: Above Planet Earth — Seatbelt snaps, victim somersault-leaps off rocket chair,
                    //         empty chair shoots away into deep space, sculpted 12-panel parachute EXPLODES OPEN!
                    // ============================================================
                    float st = elapsed - Shot2End; // 0 .. 2.30s
                    float u = st / (shot3End - Shot2End);
                    ClearTransientObjects();
                    SetSpaceVisible(true);
                    if (_victim != null) _victim.gameObject.SetActive(false);
                    detachedCanopy.gameObject.SetActive(false);
                    dizzyStars.gameObject.SetActive(false);
                    hatchRing.gameObject.SetActive(false);

                    Vector3 chairBase = _spaceChair != null
                        ? _spaceChair.transform.TransformPoint(_spaceChair.AssemblyLocalPosition)
                        : SpaceOrigin;

                    if (st < 0.22f)
                    {
                        // Still blasting upward in the roaring chair right before jumping!
                        if (_spaceChair != null)
                        {
                            _spaceChair.SetSequenceProgress(1.38f);
                            _spaceChair.SetCharacterVisible(true);
                        }
                        _spaceChairPivot.localPosition = new Vector3(Mathf.Sin(elapsed * 52f) * 0.05f, st * 1.2f, 0f);
                        _spaceChairPivot.localRotation = Quaternion.Euler(0f, st * 28f, Mathf.Cos(elapsed * 44f) * 3f);
                        chuteRig.gameObject.SetActive(false);

                        chairBase = _spaceChair != null
                            ? _spaceChair.transform.TransformPoint(_spaceChair.AssemblyLocalPosition)
                            : SpaceOrigin;
                        _earthGroup.position = chairBase + new Vector3(0f, -7.2f, -1.8f);
                        _earthGroup.localRotation = Quaternion.Euler(18f, u * 48f, 12f);

                        _cam.backgroundColor = new Color(0.014f, 0.020f, 0.052f);
                        _cam.fieldOfView = 60f;
                        _cam.transform.position = chairBase + new Vector3(1.8f, 1.8f, 7.0f);
                        _cam.transform.LookAt(chairBase + new Vector3(0f, -1.25f, -0.4f));
                    }
                    else if (st < 0.62f)
                    {
                        // Seatbelt snaps -> Rider somersault-leaps off chair into open space while empty chair blasts upward!
                        float ju = (st - 0.22f) / 0.40f;
                        if (_spaceChair != null)
                        {
                            _spaceChair.SetSequenceProgress(1.38f);
                            _spaceChair.SetCharacterVisible(false);
                        }
                        _spaceChairPivot.localPosition = new Vector3(-ju * 2.4f, 0.26f + ju * 5.8f, -ju * 1.1f);
                        _spaceChairPivot.localRotation = Quaternion.Euler(-ju * 18f, 6f + ju * 35f, ju * 22f);

                        Vector3 jumpOrigin = SpaceOrigin + Vector3.up * 4.2f;
                        // Golden seatbelt snap sparks at chair exit!
                        if (ju < 0.48f)
                        {
                            EnsureTransientGroups();
                            for (int sp = 0; sp < 6; sp++)
                            {
                                float a = (sp / 6f) * Mathf.PI * 2f;
                                AddSphere(_skyStarGroup, "BuckleSpark_" + sp,
                                    jumpOrigin + new Vector3(Mathf.Cos(a) * ju * 2.4f, 0.7f + Mathf.Sin(a) * ju * 1.8f, 0.4f),
                                    Vector3.one * (0.16f * (1f - ju * 1.8f)), new Color(1f, 0.88f, 0.28f), true);
                            }
                        }

                        chuteRig.gameObject.SetActive(true);
                        canopy.gameObject.SetActive(false);
                        if (riderAnim != null) { riderAnim.SetPose(ZodiacPose.HappyJump, 1f); if (OverrideDeltaTime > 0f) riderAnim.Step(Dt); }
                        chuteRig.position = jumpOrigin + new Vector3(Mathf.Lerp(0.15f, 1.55f, ju), 0.4f + Mathf.Sin(ju * Mathf.PI) * 0.95f - ju * 0.8f, 0.35f);
                        chuteRig.rotation = Quaternion.Euler(ju * 360f, 180f, ju * 120f);
                        riderPivot.localRotation = Quaternion.identity;
                        riderPivot.localScale = Vector3.one;

                        _earthGroup.position = chuteRig.position + new Vector3(-0.4f, -Mathf.Lerp(7.4f, 8.6f, ju), -2.2f);
                        _earthGroup.localRotation = Quaternion.Euler(18f, u * 48f, 12f);

                        _cam.backgroundColor = new Color(0.014f, 0.020f, 0.052f);
                        _cam.fieldOfView = 60f;
                        _cam.transform.position = chuteRig.position + new Vector3(1.6f, 1.6f, 7.6f);
                        _cam.transform.LookAt(chuteRig.position + new Vector3(0f, -1.1f, -0.4f));
                    }
                    else
                    {
                        // Ripcord pulled -> Giant sculpted 12-panel parachute EXPLODES OPEN above Planet Earth!
                        float pu = (st - 0.62f) / (shot3End - Shot2End - 0.62f); // 0 .. 1
                        if (_spaceChair != null)
                        {
                            _spaceChair.SetSequenceProgress(1.38f);
                            _spaceChair.SetCharacterVisible(false);
                        }
                        // Empty chair flies far up and shrinks to a distant spark
                        _spaceChairPivot.localPosition = new Vector3(-2.4f - pu * 4.5f, 6.2f + pu * 14f, -1.1f - pu * 3f);

                        chuteRig.gameObject.SetActive(true);
                        canopy.gameObject.SetActive(true);

                        // Snappy overshoot bloom when canopy inflates + upward deceleration jerk!
                        float popT = Mathf.Clamp01(pu / 0.24f);
                        float canopySc = popT < 0.68f
                            ? Mathf.Lerp(0.08f, 1.22f, Mathf.Pow(popT / 0.68f, 0.65f))
                            : Mathf.Lerp(1.22f, 1.02f, (popT - 0.68f) / 0.32f);
                        canopy.localScale = new Vector3(canopySc, canopySc * (0.85f + 0.15f * popT), canopySc);

                        // Upward tug when chute catches air, then gentle swinging float toward Earth
                        float tugY = Mathf.Sin(Mathf.Clamp01(pu / 0.35f) * Mathf.PI) * 0.75f;
                        float sway = Mathf.Sin(pu * Mathf.PI * 3.0f) * 14f;
                        Vector3 jumpOrigin = SpaceOrigin + Vector3.up * 4.2f;
                        chuteRig.position = jumpOrigin + new Vector3(1.55f + Mathf.Sin(pu * Mathf.PI * 2f) * 0.45f, -0.35f + tugY - pu * 1.1f, 0.35f);
                        chuteRig.rotation = Quaternion.Euler(0f, 180f + Mathf.Sin(pu * 4f) * 12f, sway);
                        riderPivot.localRotation = Quaternion.Euler(Mathf.Sin(elapsed * 9f) * 6f, 0f, 0f);
                        if (riderAnim != null) { riderAnim.SetPose(ZodiacPose.ParachuteFloat, 1f); if (OverrideDeltaTime > 0f) riderAnim.Step(Dt); }

                        _earthGroup.position = chuteRig.position + new Vector3(0f, -Mathf.Lerp(8.2f, 9.8f, pu), -3.2f);
                        _earthGroup.localRotation = Quaternion.Euler(18f, u * 48f, 12f);

                        // White air-burst ring right as chute opens
                        if (pu < 0.30f)
                        {
                            EnsureTransientGroups();
                            float bu = pu / 0.30f;
                            for (int bp = 0; bp < 10; bp++)
                            {
                                float a = (bp / 10f) * Mathf.PI * 2f;
                                float rad = Mathf.Lerp(0.4f, 2.6f, bu);
                                AddSphere(_skyStarGroup, "ChutePoof_" + bp,
                                    chuteRig.position + new Vector3(Mathf.Cos(a) * rad, 2.15f, Mathf.Sin(a) * rad),
                                    Vector3.one * (0.28f * (1f - bu)), Color.white, true);
                            }
                        }

                        // Wide hero space camera framing FULL 12-panel canopy + label + happy rider + glowing Planet Earth below!
                        _cam.backgroundColor = new Color(0.014f, 0.020f, 0.052f);
                        _cam.fieldOfView = 60f;
                        float orbitA = Mathf.Lerp(-12f, 20f, pu) * Mathf.Deg2Rad;
                        Vector3 camOff = new Vector3(Mathf.Sin(orbitA) * 9.0f, Mathf.Lerp(1.6f, 2.3f, pu), Mathf.Cos(orbitA) * 9.0f);
                        _cam.transform.position = chuteRig.position + camOff;
                        _cam.transform.LookAt(chuteRig.position + new Vector3(0f, 0.45f, -0.35f));

                        if (spacePopText == null && pu > 0.14f)
                            spacePopText = SpawnPopText(_vfxRoot, "DÙ CỨU SINH!", chuteRig.position + Vector3.up * 4.18f, new Color(0.42f, 0.95f, 1f), 0.075f);
                        if (spacePopText != null)
                        {
                            spacePopText.transform.position = chuteRig.position + Vector3.up * 4.18f;
                            FaceCamera(spacePopText.transform);
                        }
                    }

                    Transform halo = _earthGroup.Find("AtmosphereHalo");
                    if (halo != null)
                        halo.rotation = Quaternion.LookRotation(_cam.transform.position - _earthGroup.position) * Quaternion.Euler(90f, 0f, 0f);
                }
                else
                {
                    // ============================================================
                    // SHOT 4: Panoramic Wide Ground View — ALL 3 surviving players look up watching
                    //         victim glide down -> unclip chute -> drop "BỊCH!" on butt ->
                    //         new reset Rocket Chair rises from hatch -> victim hops back into seat!
                    // ============================================================
                    if (spacePopText != null) { SafeDestroy(spacePopText); spacePopText = null; }
                    ClearTransientObjects();
                    SetSpaceVisible(false);
                    SetSurvivorsVisible(true);

                    // Frame ALL 3 surviving players around the table + the empty seat + high sky cleanly!
                    Vector3 tableCenter = new Vector3(0f, 0f, -0.15f);
                    float panProgress = Mathf.Clamp01((elapsed - shot3End) / (thudTime - shot3End));
                    float lookY = Mathf.Lerp(4.6f, 1.55f, panProgress * panProgress * (3f - 2f * panProgress));
                    Vector3 camShake = Vector3.zero;
                    if (elapsed >= thudTime && elapsed < thudTime + 0.32f)
                    {
                        float sh = 1f - (elapsed - thudTime) / 0.32f;
                        camShake = new Vector3(Mathf.Sin(elapsed * 75f) * 0.16f, Mathf.Cos(elapsed * 88f) * 0.22f, 0f) * sh;
                    }
                    _cam.backgroundColor = new Color(0.055f, 0.075f, 0.135f);
                    bool largeTable = watchingSurvivors.Count >= 4;
                    _cam.fieldOfView = largeTable ? 54f : 48f;
                    _cam.transform.position = tableCenter + (largeTable ? new Vector3(0f, 5.4f, -16.4f) : new Vector3(0f, 4.35f, -13.2f)) + camShake;
                    _cam.transform.LookAt(tableCenter + new Vector3(0f, lookY, 0.35f));

                    // Make all 3 other players naturally crane their HEADS up tracking the parachutist across the sky!
                    float lookUpWeight = elapsed < dazedEnd
                        ? 1f
                        : Mathf.Clamp01(1f - (elapsed - dazedEnd) / 0.45f);
                    for (int si = 0; si < watchingSurvivors.Count; si++)
                    {
                        RocketChair3D sv = watchingSurvivors[si];
                        if (sv == null) continue;
                        if (lookUpWeight > 0.05f)
                        {
                            sv.SetPoseOverride(ZodiacPose.LookUpAtSky, lookUpWeight, false);
                            sv.SetGazeTarget(chuteRig.position + Vector3.up * 0.8f, lookUpWeight);
                        }
                        else
                        {
                            sv.ClearPoseOverride();
                            sv.ClearGazeTarget();
                        }
                        if (OverrideDeltaTime > 0f) sv.StepPlushAnimator(Dt);
                    }

                    if (elapsed < glideEnd)
                    {
                        // 4A: Graceful parachute descent from the sky into view above all 3 friends!
                        float gu = (elapsed - shot3End) / (glideEnd - shot3End);
                        _victim?.gameObject.SetActive(false);
                        chuteRig.gameObject.SetActive(true);
                        canopy.gameObject.SetActive(true);
                        canopy.localScale = Vector3.one * 1.04f;
                        detachedCanopy.gameObject.SetActive(false);
                        dizzyStars.gameObject.SetActive(false);
                        hatchRing.gameObject.SetActive(false);

                        float swingAmp = Mathf.Lerp(1.35f, 0.30f, gu);
                        float swingX = Mathf.Sin(gu * Mathf.PI * 3.0f) * swingAmp;
                        float swingZ = Mathf.Cos(gu * Mathf.PI * 1.5f) * (swingAmp * 0.35f);
                        float y = Mathf.Lerp(8.8f, 2.55f, gu);
                        chuteRig.position = _victimBaseWorld + new Vector3(swingX, y, swingZ);
                        chuteRig.rotation = victimBaseRot * Quaternion.Euler(0f, 0f, Mathf.Cos(gu * Mathf.PI * 3.0f) * 16f);
                        riderPivot.localRotation = Quaternion.identity;
                        riderPivot.localScale = Vector3.one;
                        if (riderAnim != null) { riderAnim.SetPose(ZodiacPose.ParachuteFloat, 1f); if (OverrideDeltaTime > 0f) riderAnim.Step(Dt); }
                    }
                    else if (elapsed < dazedEnd)
                    {
                        // 4B: Unclip harness -> Parachute drifts lazily away on wind -> Fall & drop "BỊCH!" onto butt!
                        if (!canopyDetached)
                        {
                            canopyDetached = true;
                            detachWorldPos = canopy.position;
                            detachWorldRot = canopy.rotation;
                        }

                        _victim?.gameObject.SetActive(false);
                        chuteRig.gameObject.SetActive(true);
                        canopy.gameObject.SetActive(false);

                        // Detached 12-panel canopy floats & tumbles away gracefully to the side on the breeze!
                        float driftT = elapsed - glideEnd;
                        detachedCanopy.gameObject.SetActive(true);
                        detachedCanopy.position = detachWorldPos + new Vector3(driftT * 2.55f, Mathf.Sin(driftT * 3.2f) * 0.35f - driftT * 0.45f, driftT * 0.85f);
                        detachedCanopy.rotation = detachWorldRot * Quaternion.Euler(driftT * 28f, driftT * 45f, -driftT * 52f);
                        detachedCanopy.localScale = Vector3.one * Mathf.Lerp(1.04f, 0.55f, Mathf.Clamp01(driftT / 1.8f));

                        if (elapsed < thudTime)
                        {
                            // Freefall flailing arms & legs straight down!
                            float fu = (elapsed - glideEnd) / (thudTime - glideEnd);
                            float y = Mathf.Lerp(2.55f, 0.04f, fu * fu);
                            chuteRig.position = _victimBaseWorld + new Vector3(0f, y, 0f);
                            chuteRig.rotation = victimBaseRot * Quaternion.Euler(-28f * fu, 0f, Mathf.Sin(elapsed * 42f) * 14f);
                            riderPivot.localScale = new Vector3(0.94f, 1.08f, 0.94f);
                            if (riderAnim != null) { riderAnim.SetPose(ZodiacPose.PanicFuse1, 1f); if (OverrideDeltaTime > 0f) riderAnim.Step(Dt); }
                        }
                        else
                        {
                            // "BỊCH!" Butt impact: comic flat squash -> elastic butt bounce -> dazed plush rubbing head!
                            float bu = (elapsed - thudTime) / (dazedEnd - thudTime); // 0 .. 1
                            if (riderAnim != null)
                            {
                                if (riderAnim.CurrentPose != ZodiacPose.ButtThudDizzy)
                                    riderAnim.TriggerSquashImpulse(-0.32f);
                                riderAnim.SetPose(ZodiacPose.ButtThudDizzy, 1f);
                                if (OverrideDeltaTime > 0f) riderAnim.Step(Dt);
                            }
                            float bounceY = bu < 0.22f
                                ? 0.02f
                                : (bu < 0.58f ? Mathf.Sin(((bu - 0.22f) / 0.36f) * Mathf.PI) * 0.52f : 0.02f);
                            chuteRig.position = _victimBaseWorld + new Vector3(0f, bounceY, 0f);
                            chuteRig.rotation = victimBaseRot * Quaternion.Euler(-22f * (1f - bu * 0.35f), 0f, Mathf.Sin(elapsed * 18f) * 6f * (1f - bu));

                            if (bu < 0.22f)
                            {
                                float sq = Mathf.Sin((bu / 0.22f) * Mathf.PI);
                                riderPivot.localScale = new Vector3(1f + 0.38f * sq, 1f - 0.42f * sq, 1f + 0.38f * sq);
                            }
                            else
                            {
                                riderPivot.localScale = Vector3.one;
                            }

                            // Expanding 12-puff floor dust ring + shockwave disc!
                            EnsureTransientGroups();
                            float dustU = Mathf.Clamp01(bu / 0.72f);
                            for (int dp = 0; dp < 12; dp++)
                            {
                                float a = (dp / 12f) * Mathf.PI * 2f;
                                float rad = Mathf.Lerp(0.28f, 1.95f, dustU);
                                AddSphere(_skyStarGroup, "BichDust_" + dp,
                                    _victimBaseWorld + new Vector3(Mathf.Cos(a) * rad, 0.16f + Mathf.Sin(dustU * Mathf.PI) * 0.25f, Mathf.Sin(a) * rad),
                                    Vector3.one * Mathf.Lerp(0.42f, 0.06f, dustU),
                                    new Color(0.90f, 0.87f, 0.80f), false);
                            }

                            // 3 golden cartoon dizzy stars orbiting above head!
                            dizzyStars.gameObject.SetActive(true);
                            dizzyStars.position = chuteRig.position + Vector3.up * 1.65f;
                            dizzyStars.Rotate(0f, Dt * 280f, 0f);

                            if (bichPopText == null)
                                bichPopText = SpawnPopText(_vfxRoot, "BỊCH!", _victimBaseWorld + Vector3.up * 2.55f, new Color(1f, 0.88f, 0.22f), 0.085f);
                            if (bichPopText != null)
                            {
                                float popSc = bu < 0.25f ? Mathf.Lerp(0.3f, 1.25f, bu / 0.25f) : 1.0f;
                                bichPopText.transform.localScale = Vector3.one * popSc;
                                FaceCamera(bichPopText.transform);
                            }
                        }
                    }
                    else if (elapsed < chairDone)
                    {
                        // 4C: Rider hops aside -> Floor hatch glows open -> Brand-new shiny RESET Rocket Chair rises smoothly!
                        float cu = (elapsed - dazedEnd) / (chairDone - dazedEnd); // 0 .. 1
                        if (bichPopText != null) { SafeDestroy(bichPopText); bichPopText = null; }
                        dizzyStars.gameObject.SetActive(false);

                        // Detached canopy continues fading out far away
                        if (detachedCanopy.gameObject.activeSelf)
                        {
                            float dt2 = elapsed - glideEnd;
                            detachedCanopy.position = detachWorldPos + new Vector3(dt2 * 2.55f, -dt2 * 0.55f, dt2 * 0.85f);
                            if (dt2 > 2.1f) detachedCanopy.gameObject.SetActive(false);
                        }

                        // Rider hops briskly to the side spot & turns to look at their brand-new chair!
                        float hopU = Mathf.Clamp01(cu / 0.32f);
                        Vector3 rPos = Vector3.Lerp(_victimBaseWorld, hopAsideSpot, hopU * hopU * (3f - 2f * hopU));
                        rPos.y = Mathf.Sin(hopU * Mathf.PI) * 0.72f;
                        chuteRig.gameObject.SetActive(true);
                        canopy.gameObject.SetActive(false);
                        chuteRig.position = rPos;
                        Vector3 lookChair = _victimBaseWorld - rPos;
                        lookChair.y = 0f;
                        if (lookChair.sqrMagnitude > 0.01f) chuteRig.rotation = Quaternion.LookRotation(lookChair.normalized);
                        riderPivot.localRotation = Quaternion.identity;
                        riderPivot.localScale = Vector3.one;
                        if (riderAnim != null)
                        {
                            riderAnim.SetPose(hopU < 0.95f ? ZodiacPose.Running : ZodiacPose.Idle, 1f);
                            if (OverrideDeltaTime > 0f) riderAnim.Step(Dt);
                        }

                        // Glowing floor delivery hatch opens under the seat spot!
                        hatchRing.gameObject.SetActive(true);
                        float hSc = cu < 0.18f ? Mathf.Lerp(0.1f, 1.15f, cu / 0.18f) : (cu > 0.85f ? Mathf.Lerp(1.15f, 0.05f, (cu - 0.85f) / 0.15f) : 1.05f);
                        hatchRing.localScale = new Vector3(hSc, 1f, hSc);
                        hatchRing.Rotate(0f, Dt * 140f, 0f);

                        // Brand-new empty Reset Rocket Chair rises up out of the glowing floor hatch!
                        float riseU = Mathf.Clamp01((cu - 0.16f) / 0.68f);
                        float smoothRise = riseU < 0.80f
                            ? Mathf.SmoothStep(0f, 1.08f, riseU / 0.80f)
                            : Mathf.Lerp(1.08f, 1.0f, (riseU - 0.80f) / 0.20f);
                        if (_victim != null)
                        {
                            _victim.gameObject.SetActive(riseU > 0.01f);
                            _victim.transform.localScale = Vector3.one;
                            _victim.transform.position = _victimBaseWorld + Vector3.up * Mathf.Lerp(-2.55f, 0f, smoothRise);
                            _victim.ApplyGameplayStatus(fuseTurns: 0, maxFuseMemory: 2, isOiled: false);
                            _victim.SetCharacterVisible(false); // Chair arrives EMPTY so rider visibly jumps onto it next!
                        }

                        // Sparkles celebrating the brand-new reset chair!
                        if (riseU > 0.55f)
                        {
                            EnsureTransientGroups();
                            for (int sp = 0; sp < 8; sp++)
                            {
                                float a = (sp / 8f) * Mathf.PI * 2f + elapsed * 3.5f;
                                AddSphere(_skyStarGroup, "NewChairSpark_" + sp,
                                    _victimBaseWorld + new Vector3(Mathf.Cos(a) * 1.15f, 0.6f + ((elapsed * 1.6f + sp * 0.22f) % 1.8f), Mathf.Sin(a) * 1.15f),
                                    Vector3.one * 0.13f, sp % 2 == 0 ? new Color(0.38f, 0.94f, 1f) : new Color(1f, 0.90f, 0.35f), true);
                            }
                            if (resetPopText == null)
                                resetPopText = SpawnPopText(_vfxRoot, "GHẾ MỚI RESET!", _victimBaseWorld + Vector3.up * 3.55f, new Color(0.45f, 0.96f, 0.65f), 0.062f);
                            if (resetPopText != null) FaceCamera(resetPopText.transform);
                        }
                    }
                    else
                    {
                        // 4D: Rescued rider leaps joyfully onto the new Rocket Chair & sits back at the table!
                        float lu = (elapsed - chairDone) / (ParachuteTotalDuration - chairDone); // 0 .. 1
                        hatchRing.gameObject.SetActive(false);
                        detachedCanopy.gameObject.SetActive(false);
                        if (_victim != null)
                        {
                            _victim.gameObject.SetActive(true);
                            _victim.transform.position = _victimBaseWorld;
                            _victim.transform.localScale = Vector3.one;
                            _victim.ApplyGameplayStatus(fuseTurns: 0, maxFuseMemory: 2, isOiled: false);
                        }

                        if (lu < 0.52f)
                        {
                            // High cheerful jump arc right into the new chair seat!
                            float ju = lu / 0.52f;
                            if (_victim != null) _victim.SetCharacterVisible(false);
                            chuteRig.gameObject.SetActive(true);
                            canopy.gameObject.SetActive(false);
                            Vector3 seatTarget = _victimBaseWorld + Vector3.up * 0.68f;
                            Vector3 jp = Vector3.Lerp(hopAsideSpot, seatTarget, ju);
                            jp.y += Mathf.Sin(ju * Mathf.PI) * 1.55f;
                            chuteRig.position = jp;
                            chuteRig.rotation = Quaternion.Slerp(chuteRig.rotation, victimBaseRot, ju);
                            riderPivot.localScale = new Vector3(0.92f, 1.12f, 0.92f);
                            if (riderAnim != null) { riderAnim.SetPose(ZodiacPose.HappyJump, 1f); if (OverrideDeltaTime > 0f) riderAnim.Step(Dt); }
                        }
                        else
                        {
                            // Landed cleanly in the new chair with a cheerful squash-settle & celebratory arm cheer!
                            float su = (lu - 0.52f) / 0.48f;
                            chuteRig.gameObject.SetActive(false);
                            if (_victim != null)
                            {
                                _victim.SetCharacterVisible(true);
                                if (su < 0.65f)
                                {
                                    _victim.SetPoseOverride(ZodiacPose.HappyJump, 1f, false);
                                    if (su < 0.08f) _victim.TriggerSquash(-0.22f);
                                }
                                else
                                {
                                    _victim.ClearPoseOverride();
                                }
                                if (OverrideDeltaTime > 0f) _victim.StepPlushAnimator(Dt);
                            }
                            if (su > 0.65f && resetPopText != null) { SafeDestroy(resetPopText); resetPopText = null; }
                        }
                        if (resetPopText != null) FaceCamera(resetPopText.transform);
                    }
                }

                elapsed += Dt;
                yield return null;
            }

            // Restore all survivor head gazes & victim pose cleanly!
            foreach (RocketChair3D sv in watchingSurvivors)
                if (sv != null) { sv.ClearPoseOverride(); sv.ClearGazeTarget(); }
            if (_victim != null)
            {
                _victim.ClearPoseOverride();
                if (_victim.CharacterHolder != null)
                    _victim.CharacterHolder.localScale = Vector3.one * RocketChair3D.DefaultCharacterScale;
            }

            if (spacePopText != null) SafeDestroy(spacePopText);
            if (bichPopText != null) SafeDestroy(bichPopText);
            if (resetPopText != null) SafeDestroy(resetPopText);
            SafeDestroy(chuteRig.gameObject);
            SafeDestroy(detachedCanopy.gameObject);
            SafeDestroy(dizzyStars.gameObject);
            SafeDestroy(hatchRing.gameObject);
            charBuilder.Dispose();

            SetSpaceVisible(false);
            SetSurvivorsVisible(true);
            if (_victim != null)
            {
                _victim.gameObject.SetActive(true);
                _victim.SetCharacterVisible(true);
                _victim.transform.localScale = Vector3.one;
                _victim.transform.position = _victimBaseWorld;
                _victim.ApplyGameplayStatus(0, 2, false);
            }
            RestoreCamera();
            _activeRoutine = null;
            onFinished?.Invoke();
        }

        private void BuildRescueHarness(Transform parent)
        {
            Color packCol = new Color(0.95f, 0.45f, 0.14f);
            Color strapCol = new Color(0.22f, 0.25f, 0.30f);
            Color buckleGold = new Color(1f, 0.84f, 0.22f);
            AddBox(parent, "ChutePack", new Vector3(0f, 0.68f, -0.42f), new Vector3(0.44f, 0.50f, 0.20f), packCol, false);
            AddBox(parent, "StrapL", new Vector3(-0.27f, 0.72f, 0.00f), new Vector3(0.08f, 0.52f, 0.74f), strapCol, false);
            AddBox(parent, "StrapR", new Vector3(0.27f, 0.72f, 0.00f), new Vector3(0.08f, 0.52f, 0.74f), strapCol, false);
            AddBox(parent, "ChestBuckle", new Vector3(0f, 0.72f, 0.40f), new Vector3(0.18f, 0.14f, 0.07f), buckleGold, true);
        }

        private Transform BuildParachuteCanopy(Transform parent)
        {
            Transform canopy = new GameObject("ParachuteCanopy").transform;
            canopy.SetParent(parent, false);
            canopy.localPosition = new Vector3(0f, 2.38f, 0f);

            // Real sculpted hollow 12-gore dome parachute mesh!
            const int gores = 12;
            const float radius = 1.85f;
            const float domeHeight = 1.15f;
            Color[] palette =
            {
                new Color(0.96f, 0.24f, 0.22f), // vibrant rescue crimson
                new Color(0.98f, 0.96f, 0.92f), // crisp cream white
                new Color(1.00f, 0.82f, 0.18f), // sunny gold
                new Color(0.20f, 0.82f, 0.92f)  // sky cyan
            };

            for (int i = 0; i < gores; i++)
            {
                Mesh goreMesh = CreateParachuteGoreMesh(i, gores, radius, domeHeight);
                _meshes.Add(goreMesh);
                GameObject go = new GameObject("Gore_" + i);
                go.transform.SetParent(canopy, false);
                go.AddComponent<MeshFilter>().sharedMesh = goreMesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = GetMat(palette[i % palette.Length], false, 0.18f);
            }

            // Apex air-vent golden ring & white cap
            AddSphere(canopy, "ApexVent", new Vector3(0f, domeHeight + 0.02f, 0f), new Vector3(0.50f, 0.14f, 0.50f), new Color(1f, 0.86f, 0.26f), false, 0.35f);

            // 12 crisp taut shroud lines converging from each gore skirt tip cleanly down to left & right harness risers!
            for (int i = 0; i < gores; i++)
            {
                float a = (i / (float)gores) * Mathf.PI * 2f;
                Vector3 topPt = new Vector3(Mathf.Cos(a) * radius, 0.04f, Mathf.Sin(a) * radius);
                Vector3 botPt = new Vector3(Mathf.Cos(a) >= 0f ? 0.22f : -0.22f, -1.55f, 0f);
                Vector3 diff = topPt - botPt;
                GameObject cord = AddBox(canopy, "Shroud_" + i, (topPt + botPt) * 0.5f,
                    new Vector3(0.022f, 0.022f, diff.magnitude), new Color(0.94f, 0.96f, 1f), true,
                    Quaternion.LookRotation(diff.normalized));
            }
            return canopy;
        }

        private static Mesh CreateParachuteGoreMesh(int goreIndex, int totalGores, float radius, float domeHeight)
        {
            const int rings = 6;
            const int arcSub = 2;
            float a0 = (goreIndex / (float)totalGores) * Mathf.PI * 2f;
            float a1 = ((goreIndex + 1) / (float)totalGores) * Mathf.PI * 2f;

            var verts = new List<Vector3>();
            var tris = new List<int>();

            // Build outer + inner vertices so the hollow dome renders crisply from both outside & underneath!
            for (int side = 0; side < 2; side++)
            {
                int baseIdx = verts.Count;
                float rOff = side == 0 ? 0f : -0.025f;
                for (int r = 0; r <= rings; r++)
                {
                    float v = r / (float)rings; // 0 = apex, 1 = skirt rim
                    float phi = v * (Mathf.PI * 0.50f);
                    float ringR = Mathf.Sin(phi) * (radius + rOff);
                    float ringY = Mathf.Cos(phi) * (domeHeight + rOff);

                    for (int s = 0; s <= arcSub; s++)
                    {
                        float u = s / (float)arcSub;
                        float a = Mathf.Lerp(a0, a1, u);
                        // Gentle billowing pillow bulge in center of each gore + subtle scalloped skirt!
                        float billow = Mathf.Sin(u * Mathf.PI) * Mathf.Sin(v * Mathf.PI) * 0.14f;
                        float scallop = v > 0.85f ? Mathf.Sin(u * Mathf.PI) * 0.09f * ((v - 0.85f) / 0.15f) : 0f;
                        float rr = ringR + billow;
                        verts.Add(new Vector3(Mathf.Cos(a) * rr, ringY + scallop, Mathf.Sin(a) * rr));
                    }
                }
                int stride = arcSub + 1;
                for (int r = 0; r < rings; r++)
                for (int s = 0; s < arcSub; s++)
                {
                    int i0 = baseIdx + r * stride + s;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride;
                    int i3 = i2 + 1;
                    if (side == 0)
                    {
                        tris.Add(i0); tris.Add(i1); tris.Add(i2);
                        tris.Add(i1); tris.Add(i3); tris.Add(i2);
                    }
                    else
                    {
                        tris.Add(i0); tris.Add(i2); tris.Add(i1);
                        tris.Add(i1); tris.Add(i2); tris.Add(i3);
                    }
                }
            }

            Mesh m = new Mesh { name = "ParachuteGore_" + goreIndex };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private Transform BuildDizzyStars(Transform parent)
        {
            Transform g = new GameObject("DizzyStars").transform;
            g.SetParent(parent, false);
            for (int i = 0; i < 3; i++)
            {
                float a = (i / 3f) * Mathf.PI * 2f;
                Vector3 sp = new Vector3(Mathf.Cos(a) * 0.58f, Mathf.Sin(a * 2f) * 0.08f, Mathf.Sin(a) * 0.58f);
                AddBox(g, "StarA_" + i, sp, new Vector3(0.18f, 0.18f, 0.06f), new Color(1f, 0.92f, 0.25f), true, Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f));
                AddBox(g, "StarB_" + i, sp, new Vector3(0.18f, 0.18f, 0.06f), new Color(1f, 0.92f, 0.25f), true, Quaternion.Euler(0f, a * Mathf.Rad2Deg, 45f));
            }
            return g;
        }

        private Transform BuildDeliveryHatch(Transform parent, Vector3 worldPos)
        {
            Transform g = new GameObject("NewChairHatch").transform;
            g.SetParent(parent, false);
            g.position = new Vector3(worldPos.x, 0.04f, worldPos.z);

            Mesh ringMesh = CreateTorusMesh(1.18f, 0.085f, 24, 8);
            _meshes.Add(ringMesh);
            GameObject ring = new GameObject("HatchGlowRing");
            ring.transform.SetParent(g, false);
            ring.AddComponent<MeshFilter>().sharedMesh = ringMesh;
            ring.AddComponent<MeshRenderer>().sharedMaterial = GetMat(new Color(0.32f, 0.94f, 1f), true);

            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            core.name = "HatchVoid";
            core.transform.SetParent(g, false);
            core.transform.localScale = new Vector3(2.25f, 0.02f, 2.25f);
            core.GetComponent<Renderer>().sharedMaterial = GetMat(new Color(0.06f, 0.14f, 0.24f), true);
            Collider c = core.GetComponent<Collider>();
            if (c != null) SafeDestroy(c);
            return g;
        }

        private GameObject SpawnPopText(Transform parent, string text, Vector3 worldPos, Color color, float charSize = 0.072f)
        {
            GameObject go = new GameObject("CinematicPopText");
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.text = text;
            tm.fontSize = 54;
            tm.characterSize = charSize;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            tm.color = color;
            FaceCamera(go.transform);
            return go;
        }

        private void FaceCamera(Transform tr)
        {
            if (tr == null || _cam == null) return;
            tr.LookAt(_cam.transform.position);
            tr.Rotate(0f, 180f, 0f);
        }

        public void PrepareContext(RocketChair3D victim, Vector3 victimBaseWorld, RocketChair3D watcher,
            RocketChair3D[] survivors)
        {
            if (_cam == null) _cam = Camera.main;
            _victim = victim;
            _victimBaseWorld = victimBaseWorld;
            _watcher = watcher;
            _survivors = survivors ?? Array.Empty<RocketChair3D>();
            _victimZodiacId = victim != null ? victim.ZodiacId : 0;

            if (_cam != null)
            {
                _savedCamPos = _cam.transform.position;
                _savedCamRot = _cam.transform.rotation;
                _savedCamFov = _cam.fieldOfView;
                _savedCamBg = _cam.backgroundColor;
            }

            ClearVfx();
            BuildSpaceSubStage(_victimZodiacId);
            if (_spaceStage != null) _spaceStage.gameObject.SetActive(false);
        }

        /// <summary>Evaluates the exact visual state of all 4 shots at timestamp t in [0, 5.65].</summary>
        public void EvaluateAt(float timeSeconds)
        {
            if (_cam == null || _victim == null) return;
            float t = Mathf.Clamp(timeSeconds, 0f, TotalDuration + 0.05f);

            // Reset transient VFX each evaluation so scrubbing/capturing is 100% deterministic
            ClearTransientObjects();

            if (t < Shot1End)
            {
                // ============================================================
                // SHOT 1: Ground Hero Liftoff!
                // ============================================================
                SetSpaceVisible(false);
                SetSurvivorsVisible(true);
                _victim.gameObject.SetActive(true);
                _victim.transform.position = _victimBaseWorld;

                float u = t / Shot1End;
                float mapped = u < 0.35f
                    ? Mathf.Lerp(0.15f, 0.78f, u / 0.35f)   // tense ignition shake
                    : Mathf.Lerp(0.80f, 1.52f, (u - 0.35f) / 0.65f); // roaring liftoff!
                _victim.SetSequenceProgress(mapped);

                _cam.backgroundColor = new Color(0.055f, 0.075f, 0.14f);
                _cam.fieldOfView = 42f;
                Vector3 camPos = _victimBaseWorld + new Vector3(2.8f, 1.55f + u * 1.4f, 5.6f);
                Vector3 lookTarget = _victimBaseWorld + new Vector3(0f, 1.15f + (u > 0.35f ? (u - 0.35f) * 5.2f : 0f), -0.35f);
                _cam.transform.position = camPos;
                _cam.transform.LookAt(lookTarget);
            }
            else if (t < Shot2End)
            {
                // ============================================================
                // SHOT 2: Over-the-shoulder of another player watching victim soar away & twinkle *PING*!
                // ============================================================
                SetSpaceVisible(false);
                SetSurvivorsVisible(true);
                float u = (t - Shot1End) / (Shot2End - Shot1End);

                // Watcher sits clearly visible in lower-left foreground looking UP toward the shrinking victim!
                Vector3 watcherPos = _watcher != null ? _watcher.transform.position : _victimBaseWorld + new Vector3(3.2f, 0f, 0f);
                Vector3 camForward = (_victimBaseWorld - watcherPos);
                camForward.y = 0f;
                if (camForward.sqrMagnitude < 0.01f) camForward = Vector3.left;
                camForward.Normalize();

                Vector3 skyCenter = watcherPos + camForward * 7.8f + Vector3.up * 9.8f;
                Vector3 startFar = skyCenter + new Vector3(-0.6f, -3.2f, -1.2f);
                Vector3 endFar = skyCenter + new Vector3(0.4f, 4.0f, -3.2f);

                _cam.backgroundColor = new Color(0.04f, 0.06f, 0.13f);
                _cam.fieldOfView = 50f;
                // Positioned behind & slightly right/low of watcher so watcher's head + rocket clearly anchor the foreground!
                _cam.transform.position = watcherPos + (-camForward * 1.45f) + new Vector3(0.75f, 1.35f, 3.35f);
                _cam.transform.LookAt(watcherPos + camForward * 3.8f + Vector3.up * 5.6f);

                // Draw distant twinkling sky stars
                SpawnSkyStars(_cam.transform.position + _cam.transform.forward * 24f, _cam.transform.rotation, 36, 18f);

                if (u < 0.68f)
                {
                    float soarU = u / 0.68f;
                    Vector3 farPos = Vector3.Lerp(startFar, endFar, soarU);
                    _victim.gameObject.SetActive(true);
                    _victim.transform.position = farPos;
                    _victim.transform.localScale = Vector3.one * Mathf.Lerp(0.42f, 0.09f, soarU);
                    _victim.SetSequenceProgress(1.38f);

                    // Faint white rocket contrail ribbon behind shrinking chair
                    SpawnContrail(startFar, farPos, 10, 0.14f);
                }
                else
                {
                    // *PING!* Bright 4-point Team-Rocket twinkle star & victim vanishes!
                    _victim.gameObject.SetActive(false);
                    _victim.transform.localScale = Vector3.one;
                    float twU = (u - 0.68f) / 0.32f;
                    SpawnContrail(startFar, endFar, 12, Mathf.Lerp(0.11f, 0.01f, twU));
                    SpawnTwinkleStar(endFar, Mathf.Sin(twU * Mathf.PI) * 1.65f, twU * 40f);
                }
            }
            else if (t < Shot3End)
            {
                // ============================================================
                // SHOT 3: Chair-mounted camera looking DOWN at shrinking Planet Earth!
                // ============================================================
                float u = (t - Shot2End) / (Shot3End - Shot2End);
                _victim.gameObject.SetActive(false);
                _victim.transform.localScale = Vector3.one;
                SetSpaceVisible(true);

                _cam.backgroundColor = new Color(0.015f, 0.02f, 0.05f);
                _cam.fieldOfView = 58f;

                // Subtle wild wobble as the rocket rockets deeper into orbit!
                _spaceChairPivot.localPosition = new Vector3(
                    Mathf.Sin(t * 48f) * 0.05f,
                    0f,
                    Mathf.Cos(t * 41f) * 0.04f);
                _spaceChairPivot.localRotation = Quaternion.Euler(
                    Mathf.Sin(t * 32f) * 3f,
                    u * 22f,
                    Mathf.Cos(t * 28f) * 3f);
                if (_spaceChair != null) _spaceChair.SetSequenceProgress(1.38f);

                // Track the exact elevated chair assembly (RocketChair3D moves _chairAssembly upward during launch!)
                Vector3 chairWorld = _spaceChair != null
                    ? _spaceChair.transform.TransformPoint(_spaceChair.AssemblyLocalPosition)
                    : SpaceOrigin;

                // Earth rotates slowly and SHRINKS rapidly further beneath the chair!
                float earthDist = Mathf.Lerp(7.8f, 16.5f, Mathf.Pow(u, 1.25f));
                _earthGroup.position = chairWorld + new Vector3(0f, -earthDist, -0.6f);
                _earthGroup.localRotation = Quaternion.Euler(18f, u * 44f, 12f);

                // Chair-mounted high angle looking DOWN past the victim's head & roaring rocket flame at Earth!
                _cam.transform.position = chairWorld + new Vector3(0.95f, 3.65f, 3.25f);
                _cam.transform.LookAt(chairWorld + new Vector3(0f, -3.2f, -0.35f));

                // Keep atmospheric halo facing the camera cleanly
                Transform halo = _earthGroup.Find("AtmosphereHalo");
                if (halo != null)
                    halo.rotation = Quaternion.LookRotation(_cam.transform.position - _earthGroup.position) * Quaternion.Euler(90f, 0f, 0f);
            }
            else if (t < TotalDuration)
            {
                // ============================================================
                // SHOT 4: Wide Ground Angle — ALL remaining players watching + ZODIAC FIREWORK!
                // ============================================================
                SetSpaceVisible(false);
                SetSurvivorsVisible(true);
                // Victim seat is COMPLETELY EMPTY — nothing left behind!
                _victim.gameObject.SetActive(false);
                _victim.transform.localScale = Vector3.one;

                float u = (t - Shot3End) / (TotalDuration - Shot3End);
                _cam.backgroundColor = new Color(0.045f, 0.06f, 0.12f);
                _cam.fieldOfView = 52f;

                // Low wide ground shot: clearly frames ALL remaining players seated around the table (bottom 35%)
                // AND the EMPTY gap where the victim sat, with the giant Zodiac firework blooming overhead (top 60%)!
                Vector3 groupCenter = ComputeGroupCenter();
                _cam.transform.position = groupCenter + new Vector3(0f, 2.35f, 16.2f);
                _cam.transform.LookAt(groupCenter + new Vector3(0f, 5.15f, -0.8f));

                Vector3 burstCenter = new Vector3(groupCenter.x, 7.65f, groupCenter.z - 1.2f);
                SpawnSkyStars(burstCenter + Vector3.back * 6f, Quaternion.identity, 42, 24f);

                // Giant unmistakable Zodiac-shaped firework blooming & shimmering in the night sky!
                SpawnZodiacFirework(burstCenter, _victimZodiacId, u, 3.85f);
            }
            else
            {
                // Finished — restore normal camera & leave victim permanently gone!
                SetSpaceVisible(false);
                SetSurvivorsVisible(true);
                _victim.gameObject.SetActive(false);
                _victim.transform.localScale = Vector3.one;
                RestoreCamera();
            }
        }

        private IEnumerator PlayRoutine(Action onFinished)
        {
            float elapsed = 0f;
            bool s1Ignite = false, s1Launch = false, s2Ping = false, s3Space = false, s4Boom = false;
            while (elapsed < TotalDuration)
            {
                if (_audio != null && UnityEngine.Application.isPlaying)
                {
                    if (!s1Ignite && elapsed >= 0.02f) { s1Ignite = true; _audio.Play("rocket_ignite", 0.95f, 1f, true); }
                    if (!s1Launch && elapsed >= 0.48f) { s1Launch = true; _audio.Play("rocket_launch", 1.0f); }
                    if (!s2Ping && elapsed >= 2.24f) { s2Ping = true; _audio.Play("twinkle_ping", 0.92f, 1f, true); }
                    if (!s3Space && elapsed >= Shot2End) { s3Space = true; _audio.Play("rocket_space", 0.92f, 1f, true); }
                    if (!s4Boom && elapsed >= Shot3End + 0.08f) { s4Boom = true; _audio.Play("firework_explode", 1.0f, 1f, true); }
                }
                EvaluateAt(elapsed);
                elapsed += Time.deltaTime;
                yield return null;
            }
            EvaluateAt(TotalDuration + 0.05f);
            _activeRoutine = null;
            onFinished?.Invoke();
        }

        public void Stop()
        {
            if (_activeRoutine != null)
            {
                StopCoroutine(_activeRoutine);
                _activeRoutine = null;
            }
            if (_audio != null) _audio.StopCinematic();
            ClearTransientObjects();
            SetSpaceVisible(false);
        }

        public void RestoreCamera()
        {
            if (_cam == null) return;
            _cam.transform.position = _savedCamPos;
            _cam.transform.rotation = _savedCamRot;
            _cam.fieldOfView = _savedCamFov;
            _cam.backgroundColor = _savedCamBg;
        }

        private void OnDestroy()
        {
            Stop();
            ClearVfx();
        }

        // ============================================================
        // SPACE SUB-STAGE (Shot 3: Victim + Chair + Shrinking Earth!)
        // ============================================================
        private void BuildSpaceSubStage(int zodiacId)
        {
            if (_spaceStage != null) SafeDestroy(_spaceStage.gameObject);
            _spaceStage = new GameObject("SpaceSubStage").transform;
            _spaceStage.SetParent(_vfxRoot, false);
            _spaceStage.position = SpaceOrigin;

            // Deep star field sphere surrounding space chair
            for (int i = 0; i < 64; i++)
            {
                float phi = Mathf.Acos(1f - 2f * ((i + 0.5f) / 64f));
                float theta = i * 2.39996f;
                Vector3 dir = new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
                float dist = 26f + (i % 5) * 2.5f;
                AddSphere(_spaceStage, "SpaceStar_" + i, dir * dist, Vector3.one * (0.14f + (i % 3) * 0.07f),
                    i % 4 == 0 ? new Color(1f, 0.96f, 0.72f) : Color.white, true);
            }

            // Duplicate Rocket Chair flying straight upward in orbit
            _spaceChairPivot = new GameObject("SpaceChairPivot").transform;
            _spaceChairPivot.SetParent(_spaceStage, false);
            GameObject chairGo = new GameObject("SpaceVictimChair");
            chairGo.transform.SetParent(_spaceChairPivot, false);
            chairGo.transform.localScale = Vector3.one * 0.85f;
            _spaceChair = chairGo.AddComponent<RocketChair3D>();
            _spaceChair.Build(zodiacId, RocketChairState.Launching);

            // Stylized gorgeous Planet Earth below!
            _earthGroup = new GameObject("PlanetEarth").transform;
            _earthGroup.SetParent(_spaceStage, false);
            _earthGroup.localPosition = new Vector3(0f, -6.5f, 0f);

            // Ocean sphere
            AddSphere(_earthGroup, "EarthOcean", Vector3.zero, Vector3.one * 7.8f, new Color(0.10f, 0.38f, 0.82f), false, 0.35f);

            // Stylized green/emerald continents hugging surface
            Color landGreen = new Color(0.24f, 0.68f, 0.34f);
            Color landTan = new Color(0.76f, 0.68f, 0.42f);
            Vector3[] continentDirs =
            {
                new Vector3(0.18f, 0.94f, 0.28f),
                new Vector3(-0.36f, 0.86f, 0.36f),
                new Vector3(0.55f, 0.76f, -0.34f),
                new Vector3(-0.48f, 0.78f, -0.40f),
                new Vector3(0.12f, 0.88f, -0.46f),
                new Vector3(-0.18f, 0.98f, -0.05f),
                new Vector3(0.66f, 0.64f, 0.38f)
            };
            Vector3[] continentScales =
            {
                new Vector3(2.4f, 1.5f, 2.0f),
                new Vector3(2.1f, 1.4f, 1.8f),
                new Vector3(2.6f, 1.6f, 2.2f),
                new Vector3(1.8f, 1.2f, 1.6f),
                new Vector3(2.0f, 1.3f, 1.7f),
                new Vector3(1.5f, 0.9f, 1.5f),
                new Vector3(1.7f, 1.1f, 1.6f)
            };
            for (int i = 0; i < continentDirs.Length; i++)
            {
                Vector3 dir = continentDirs[i].normalized;
                GameObject c = AddSphere(_earthGroup, "Continent_" + i, dir * 3.55f, continentScales[i],
                    i == 3 ? landTan : landGreen, false, 0.14f);
                c.transform.localRotation = Quaternion.FromToRotation(Vector3.up, dir);
            }

            // Swirling white cloud puffs drifting above Earth
            for (int i = 0; i < 10; i++)
            {
                float a = (i / 10f) * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(a) * 0.62f, 0.72f + (i % 2) * 0.15f, Mathf.Sin(a) * 0.62f).normalized;
                GameObject cl = AddSphere(_earthGroup, "Cloud_" + i, dir * 4.18f,
                    new Vector3(1.5f + (i % 3) * 0.35f, 0.30f, 0.85f), new Color(0.97f, 0.98f, 1f), false, 0.08f);
                cl.transform.localRotation = Quaternion.FromToRotation(Vector3.up, dir);
            }

            // Soft cyan atmospheric halo ring around silhouette
            Mesh haloMesh = CreateTorusMesh(4.12f, 0.18f, 40, 10);
            _meshes.Add(haloMesh);
            GameObject halo = new GameObject("AtmosphereHalo");
            halo.transform.SetParent(_earthGroup, false);
            halo.transform.localRotation = Quaternion.Euler(0f, 0f, 0f);
            halo.AddComponent<MeshFilter>().sharedMesh = haloMesh;
            halo.AddComponent<MeshRenderer>().sharedMaterial = GetMat(new Color(0.36f, 0.82f, 1f), true);

            // Speed-streak lines rushing downward around the chair to sell blistering upward speed!
            for (int i = 0; i < 12; i++)
            {
                float a = (i / 12f) * Mathf.PI * 2f;
                AddBox(_spaceStage, "SpeedStreak_" + i,
                    new Vector3(Mathf.Cos(a) * (2.1f + (i % 2) * 0.8f), -1.5f + (i % 4) * 1.4f, Mathf.Sin(a) * (2.1f + (i % 2) * 0.8f)),
                    new Vector3(0.035f, 1.3f, 0.035f), new Color(0.86f, 0.94f, 1f), true);
            }
        }

        // ============================================================
        // TRANSIENT SKY VFX HELPERS (Contrail, Twinkle, Zodiac Firework)
        // ============================================================
        private void SpawnSkyStars(Vector3 center, Quaternion rot, int count, float spread)
        {
            EnsureTransientGroups();
            for (int i = 0; i < count; i++)
            {
                Vector3 local = new Vector3(
                    Mathf.Sin(i * 12.9898f) * spread * 0.8f,
                    Mathf.Cos(i * 78.233f) * spread * 0.45f,
                    Mathf.Sin(i * 39.425f) * 2.5f);
                AddSphere(_skyStarGroup, "Star_" + i, center + rot * local,
                    Vector3.one * (0.09f + (i % 3) * 0.045f),
                    i % 3 == 0 ? new Color(1f, 0.94f, 0.65f) : Color.white, true);
            }
        }

        private void SpawnContrail(Vector3 from, Vector3 to, int count, float baseScale)
        {
            EnsureTransientGroups();
            for (int i = 0; i < count; i++)
            {
                float u = i / (float)Mathf.Max(count - 1, 1);
                Vector3 pos = Vector3.Lerp(from, to, u);
                AddSphere(_skyStarGroup, "Contrail_" + i, pos,
                    Vector3.one * (baseScale * Mathf.Lerp(1.6f, 0.55f, u)),
                    new Color(0.92f, 0.94f, 0.98f), true);
            }
        }

        private void SpawnTwinkleStar(Vector3 center, float scale, float spinDeg)
        {
            EnsureTransientGroups();
            Transform star = new GameObject("TwinklePing").transform;
            star.SetParent(_skyStarGroup, false);
            star.position = center;
            if (_cam != null)
                star.rotation = Quaternion.LookRotation(_cam.transform.position - center) * Quaternion.Euler(0f, 0f, spinDeg * 0.2f);
            Color c = new Color(1f, 0.96f, 0.60f);
            AddSphere(star, "Core", Vector3.zero, Vector3.one * (0.42f * scale), Color.white, true);
            // Crisp tapered 4-point star diamond rays using cones!
            for (int i = 0; i < 4; i++)
            {
                float angle = i * 90f;
                Transform ray = new GameObject("Ray_" + i).transform;
                ray.SetParent(star, false);
                ray.localRotation = Quaternion.Euler(0f, 0f, angle);
                AddConeSpike(ray, Vector3.zero, new Vector3(0.28f * scale, 2.05f * scale, 0.10f * scale), c);
            }
            for (int i = 0; i < 4; i++)
            {
                float angle = i * 90f + 45f;
                Transform ray = new GameObject("SmallRay_" + i).transform;
                ray.SetParent(star, false);
                ray.localRotation = Quaternion.Euler(0f, 0f, angle);
                AddConeSpike(ray, Vector3.zero, new Vector3(0.16f * scale, 1.05f * scale, 0.08f * scale), Color.white);
            }
        }

        private void SpawnZodiacFirework(Vector3 center, int zodiacId, float u, float radius)
        {
            EnsureTransientGroups();
            List<FireworkDot> shape = ZodiacFireworkShapes.GetShape(zodiacId);

            // Opening flash bloom
            if (u < 0.25f)
            {
                float flash = Mathf.Lerp(3.2f, 0.1f, u / 0.25f);
                AddSphere(_fireworkGroup, "BurstFlash", center, Vector3.one * flash,
                    new Color(1f, 0.96f, 0.72f), true);
            }

            float expand = Mathf.Lerp(0.15f, radius, Mathf.Pow(Mathf.Clamp01(u / 0.55f), 0.65f));
            float droop = u > 0.55f ? (u - 0.55f) * (u - 0.55f) * 2.4f : 0f;
            float fadeScale = u < 0.65f ? 1f : Mathf.Lerp(1f, 0.22f, (u - 0.65f) / 0.35f);

            // Outer ambient festive firework halo dots so the burst feels huge & celebratory!
            const int haloCount = 18;
            for (int i = 0; i < haloCount; i++)
            {
                float a = (i / (float)haloCount) * Mathf.PI * 2f;
                Vector3 pos = center + new Vector3(Mathf.Cos(a) * expand * 1.32f, Mathf.Sin(a) * expand * 1.24f - droop * 1.1f, 0.15f);
                AddSphere(_fireworkGroup, "Halo_" + i, pos, Vector3.one * (0.16f * fadeScale),
                    i % 2 == 0 ? new Color(1f, 0.88f, 0.35f) : new Color(1f, 0.50f, 0.32f), true);
            }

            // Crisp Zodiac animal constellation dots (negate X because camera looks from +Z toward -Z!)
            for (int i = 0; i < shape.Count; i++)
            {
                FireworkDot d = shape[i];
                Vector3 pos = center + new Vector3(-d.Position.x * expand, d.Position.y * expand - droop, 0f);
                float dotSize = 0.23f * d.Size * fadeScale;
                AddSphere(_fireworkGroup, $"ZDot_{i}", pos, Vector3.one * dotSize, d.Color, true);

                // Subtle trailing spark fading behind each expanding dot
                if (u > 0.08f && u < 0.72f)
                {
                    Vector3 prevPos = center + new Vector3(-d.Position.x * (expand * 0.86f), d.Position.y * (expand * 0.86f) - droop * 0.6f, 0.08f);
                    AddSphere(_fireworkGroup, $"ZTrail_{i}", prevPos, Vector3.one * (dotSize * 0.45f),
                        Color.Lerp(d.Color, Color.white, 0.5f), true);
                }
            }
        }

        private void EnsureTransientGroups()
        {
            if (_skyStarGroup == null)
            {
                _skyStarGroup = new GameObject("SkyStars").transform;
                _skyStarGroup.SetParent(_vfxRoot, false);
            }
            if (_fireworkGroup == null)
            {
                _fireworkGroup = new GameObject("ZodiacFirework").transform;
                _fireworkGroup.SetParent(_vfxRoot, false);
            }
        }

        private void ClearTransientObjects()
        {
            if (_skyStarGroup != null) { SafeDestroy(_skyStarGroup.gameObject); _skyStarGroup = null; }
            if (_fireworkGroup != null) { SafeDestroy(_fireworkGroup.gameObject); _fireworkGroup = null; }
        }

        private void SetSpaceVisible(bool visible)
        {
            if (_spaceStage != null) _spaceStage.gameObject.SetActive(visible);
        }

        private void SetSurvivorsVisible(bool visible)
        {
            if (_survivors == null) return;
            foreach (RocketChair3D s in _survivors)
                if (s != null && s != _victim) s.gameObject.SetActive(visible);
        }

        private Vector3 ComputeGroupCenter()
        {
            if (_survivors == null || _survivors.Length == 0) return _victimBaseWorld;
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (RocketChair3D s in _survivors)
            {
                if (s == null) continue;
                sum += s.transform.position;
                n++;
            }
            return n > 0 ? sum / n : _victimBaseWorld;
        }

        private void ClearVfx()
        {
            ClearTransientObjects();
            if (_spaceStage != null) { SafeDestroy(_spaceStage.gameObject); _spaceStage = null; }
            _spaceChair = null;
            foreach (Material m in _materials) SafeDestroy(m);
            _materials.Clear();
            foreach (Mesh m in _meshes) SafeDestroy(m);
            _meshes.Clear();
        }

        private GameObject AddSphere(Transform parent, string name, Vector3 pos, Vector3 scale, Color color, bool unlit, float smoothness = 0.25f)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = GetMat(color, unlit, smoothness);
            Collider c = go.GetComponent<Collider>();
            if (c != null) SafeDestroy(c);
            return go;
        }

        private GameObject AddBox(Transform parent, string name, Vector3 pos, Vector3 scale, Color color, bool unlit, Quaternion? rot = null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = GetMat(color, unlit, 0.2f);
            Collider c = go.GetComponent<Collider>();
            if (c != null) SafeDestroy(c);
            return go;
        }

        private Material GetMat(Color color, bool unlit, float smoothness = 0.2f)
        {
            Material m = new Material(unlit ? _unlitShader : _litShader) { color = color };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (!unlit && m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            _materials.Add(m);
            return m;
        }

        private static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }

        private void AddConeSpike(Transform parent, Vector3 pos, Vector3 scale, Color color)
        {
            Mesh mesh = CreateSpikeMesh();
            _meshes.Add(mesh);
            GameObject go = new GameObject("Spike");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = GetMat(color, true);
        }

        private static Mesh CreateSpikeMesh()
        {
            const int sides = 8;
            List<Vector3> verts = new List<Vector3> { Vector3.up, Vector3.zero };
            List<int> tris = new List<int>();
            for (int s = 0; s < sides; s++)
            {
                float a = (s / (float)sides) * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a) * 0.5f, 0f, Mathf.Sin(a) * 0.5f));
            }
            for (int s = 0; s < sides; s++)
            {
                int next = (s + 1) % sides;
                tris.Add(0); tris.Add(2 + next); tris.Add(2 + s);
                tris.Add(1); tris.Add(2 + s); tris.Add(2 + next);
            }
            Mesh m = new Mesh { name = "StarSpike" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Mesh CreateTorusMesh(float majorR, float minorR, int majorSeg, int minorSeg)
        {
            List<Vector3> verts = new List<Vector3>();
            List<int> tris = new List<int>();
            for (int i = 0; i <= majorSeg; i++)
            {
                float u = (i / (float)majorSeg) * Mathf.PI * 2f;
                float cu = Mathf.Cos(u), su = Mathf.Sin(u);
                for (int j = 0; j <= minorSeg; j++)
                {
                    float v = (j / (float)minorSeg) * Mathf.PI * 2f;
                    float r = majorR + minorR * Mathf.Cos(v);
                    verts.Add(new Vector3(cu * r, minorR * Mathf.Sin(v), su * r));
                }
            }
            int stride = minorSeg + 1;
            for (int i = 0; i < majorSeg; i++)
            for (int j = 0; j < minorSeg; j++)
            {
                int a = i * stride + j, b = (i + 1) * stride + j, c = a + 1, d = b + 1;
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
            Mesh m = new Mesh { name = "EarthHalo" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
