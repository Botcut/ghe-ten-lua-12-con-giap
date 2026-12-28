using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace TikTokBattleChaos.Presentation
{
    public enum RocketChairState
    {
        Safe = 0,
        BurningFuse2 = 1,
        BurningFuse1 = 2,
        Launching = 3,
        ExplodedGone = 4
    }

    /// <summary>
    /// Reusable 3D Rocket Chair ("Ghế Tên Lửa") strapped with any of the 12 Zodiac characters.
    /// Supports live fuse states (Safe / 2 turns / 1 turn) and the full 2.8s sequence:
    /// Ignite (0.0-0.8s) -> Launch straight up (0.8-1.8s) -> Colorful Fireworks (1.8-2.8s) -> Completely Gone.
    /// </summary>
    public sealed class RocketChair3D : MonoBehaviour
    {
        private const float SeatTopY = 0.62f;
        public const float DefaultCharacterScale = 0.86f;
        public static readonly Vector3 DefaultCharacterLocalPosition = new Vector3(0f, SeatTopY + 0.055f, 0.08f);
        private const float IgniteEnd = 0.8f;
        private const float LaunchEnd = 1.8f;
        private const float TotalDuration = 2.85f;
        private const float LaunchApexY = 8.6f;

        private ZodiacCharacter3DBuilder _charBuilder;
        private readonly List<Material> _materials = new List<Material>();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private Shader _litShader;
        private Shader _unlitShader;

        private Transform _chairAssembly;
        private Transform _characterHolder;
        private Transform _safetyBeltRoot;
        private Vector3 _safetyBeltBasePos;
        private Transform _rocketBody;
        private Transform _fuseSparkPivot;
        private Transform _flameOuter;
        private Transform _flameInner;
        private Transform _smokeRoot;
        private Transform _fireworkRoot;
        private Transform _oilCoatingRoot;
        private Transform _oilFireRoot;
        private TextMesh _statusBadge;
        private GameObject _badgeRoot;
        private TextMesh _nameTag;
        private GameObject _nameTagRoot;
        private Transform _voiceRingRoot;
        private GameObject _voiceWaveBadgeRoot;
        private TextMesh _voiceWaveBadge;
        private bool _isVoiceSpeaking;
        private float _voicePulseTime;

        private Vector3[] _fusePath;
        private readonly List<Transform> _fuseSegments = new List<Transform>();
        private readonly List<Transform> _smokePuffs = new List<Transform>();
        private readonly List<Vector3> _smokeOffsets = new List<Vector3>();
        private readonly List<FireworkParticle> _fireworkParticles = new List<FireworkParticle>();

        private Vector3 _baseLocalPosition;
        private RocketChairState _state = RocketChairState.Safe;
        private int _zodiacId;
        private int _maxFuseMemory = 2;
        private bool _isOiled;
        private Coroutine _activeSequence;
        private float _idleTime;
        private bool _built;
        private ZodiacPlushAnimator _plushAnimator;
        private bool _poseOverrideActive;

        private struct FireworkParticle
        {
            public Transform Transform;
            public Vector3 Direction;
            public float Speed;
            public float BaseScale;
            public float Delay;
        }

        public RocketChairState State => _state;
        public int ZodiacId => _zodiacId;
        public Vector3 AssemblyLocalPosition => _chairAssembly != null ? _chairAssembly.localPosition : Vector3.zero;
        public Transform ChairAssembly => _chairAssembly;
        public Transform CharacterHolder => _characterHolder;
        public Transform RocketPack => _rocketBody;
        public ZodiacPlushAnimator PlushAnimator => _plushAnimator;
        public Vector3 FuseTipWorldPosition => _fuseSparkPivot != null ? _fuseSparkPivot.position : transform.position + Vector3.up;
        public bool IsVoiceSpeaking => _isVoiceSpeaking;

        public void SetPoseOverride(ZodiacPose pose, float intensity = 1f, bool resetTime = false)
        {
            _poseOverrideActive = true;
            if (_plushAnimator != null) _plushAnimator.SetPose(pose, intensity, resetTime);
        }

        public void ClearPoseOverride()
        {
            _poseOverrideActive = false;
            SyncDefaultPlushPose();
        }

        public void TriggerSquash(float amount)
        {
            if (_plushAnimator != null) _plushAnimator.TriggerSquashImpulse(amount);
        }

        public void SetGazeTarget(Vector3 worldPos, float weight = 0.72f)
        {
            if (_plushAnimator != null) _plushAnimator.SetLookTarget(worldPos, weight);
        }

        public void ClearGazeTarget()
        {
            if (_plushAnimator != null) _plushAnimator.ClearLookTarget();
        }

        public void StepPlushAnimator(float dt)
        {
            if (_plushAnimator != null) _plushAnimator.Step(dt);
            SyncSafetyBeltToCharacter();
        }

        private void SyncDefaultPlushPose()
        {
            if (_plushAnimator == null || _poseOverrideActive) return;
            if (_state == RocketChairState.BurningFuse1) _plushAnimator.SetPose(ZodiacPose.PanicFuse1, 1f);
            else if (_state == RocketChairState.BurningFuse2) _plushAnimator.SetPose(ZodiacPose.PanicFuse2, 1f);
            else _plushAnimator.SetPose(ZodiacPose.Idle, 1f);
        }

        public void Build(int zodiacId, RocketChairState initialState = RocketChairState.Safe,
            ZodiacCharacter3DBuilder sharedBuilder = null)
        {
            Clear();
            _zodiacId = ZodiacCharacterCatalog.Normalize(zodiacId);
            _baseLocalPosition = Vector3.zero;
            _litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? _litShader;

            if (sharedBuilder == null)
                _charBuilder = new ZodiacCharacter3DBuilder();
            ZodiacCharacter3DBuilder activeBuilder = sharedBuilder ?? _charBuilder;

            _chairAssembly = new GameObject("ChairAssembly").transform;
            _chairAssembly.SetParent(transform, false);

            BuildChairFrame(_chairAssembly);
            BuildRocketPack(_chairAssembly);
            BuildCharacterAndStraps(_chairAssembly, activeBuilder, _zodiacId);
            BuildFuseAndEffects(_chairAssembly);
            BuildOilOverlays(_chairAssembly);
            BuildStatusBadge(_chairAssembly);

            // Smoke & firework roots live outside _chairAssembly so they remain visible when chair disappears!
            _smokeRoot = new GameObject("SmokeTrail").transform;
            _smokeRoot.SetParent(transform, false);
            _fireworkRoot = new GameObject("FireworksBurst").transform;
            _fireworkRoot.SetParent(transform, false);

            _built = true;
            SetState(initialState);
        }

        public void SetState(RocketChairState state)
        {
            if (!_built) return;
            StopActiveSequence();
            _state = state;

            ClearDynamicVfx();
            _chairAssembly.gameObject.SetActive(state != RocketChairState.ExplodedGone);
            _chairAssembly.localPosition = _baseLocalPosition;
            _chairAssembly.localRotation = Quaternion.identity;

            switch (state)
            {
                case RocketChairState.Safe:
                    SetFuseProgress(_maxFuseMemory <= 1 ? 0.50f : 0f);
                    SetSparkActive(false, 0f);
                    SetThrusterScale(0f);
                    UpdateBadge(_isOiled, _isOiled ? "DÍNH DẦU!" : "", new Color(0.95f, 0.62f, 0.16f));
                    break;

                case RocketChairState.BurningFuse2:
                    SetFuseProgress(0.22f);
                    SetSparkActive(true, 0.85f);
                    SetThrusterScale(0f);
                    UpdateBadge(true, _isOiled ? "DẦU + NGÒI 2!" : "NGÒI: 2", new Color(1f, 0.72f, 0.20f));
                    SpawnStaticIdleSmoke(5, 0.18f, 0.9f, new Color(0.76f, 0.78f, 0.82f));
                    break;

                case RocketChairState.BurningFuse1:
                    SetFuseProgress(0.60f);
                    SetSparkActive(true, 1.35f);
                    SetThrusterScale(0.22f);
                    UpdateBadge(true, _isOiled ? "DẦU + NGÒI 1!" : "NGÒI: 1!", new Color(1f, 0.28f, 0.22f));
                    SpawnStaticIdleSmoke(8, 0.26f, 1.45f, new Color(0.55f, 0.56f, 0.62f));
                    break;

                case RocketChairState.Launching:
                    SetSequenceProgress(1.30f);
                    break;

                case RocketChairState.ExplodedGone:
                    SetSequenceProgress(2.90f);
                    break;
            }
            SyncDefaultPlushPose();
        }

        /// <summary>Plays the full 2.85s animation: Ignite -> Launch -> Fireworks -> Disappear completely.</summary>
        public Coroutine PlayLaunchAndExplode(System.Action onFinished = null)
        {
            StopActiveSequence();
            _activeSequence = StartCoroutine(LaunchAndExplodeRoutine(onFinished));
            return _activeSequence;
        }

        /// <summary>
        /// Deterministic pose evaluation at any timestamp t in [0, 2.95] seconds.
        /// Used both by the runtime coroutine and for crisp preview frame capture.
        /// </summary>
        public void SetSequenceProgress(float timeSeconds)
        {
            if (!_built) return;
            ClearDynamicVfx();

            float t = Mathf.Clamp(timeSeconds, 0f, TotalDuration + 0.1f);

            if (t < IgniteEnd)
            {
                // Phase 1: 0.0 - 0.8s — Fuse races into nozzle, chair rattles intensely!
                _state = RocketChairState.BurningFuse1;
                float u = t / IgniteEnd;
                _chairAssembly.gameObject.SetActive(true);
                float shake = Mathf.Lerp(0.03f, 0.10f, u);
                _chairAssembly.localPosition = _baseLocalPosition + new Vector3(
                    Mathf.Sin(t * 70f) * shake,
                    Mathf.Abs(Mathf.Sin(t * 52f)) * shake * 0.6f,
                    Mathf.Cos(t * 63f) * shake * 0.7f);
                _chairAssembly.localRotation = Quaternion.Euler(
                    Mathf.Sin(t * 48f) * (2.5f + u * 5f),
                    0f,
                    Mathf.Cos(t * 57f) * (3f + u * 6f));

                SetFuseProgress(Mathf.Lerp(0.65f, 1f, u));
                SetSparkActive(true, Mathf.Lerp(1.2f, 2.1f, u));
                SetThrusterScale(Mathf.Lerp(0.25f, 0.95f, u * u));
                UpdateBadge(true, "PHÓNG!", new Color(1f, 0.25f, 0.18f));
                SpawnStaticIdleSmoke(Mathf.RoundToInt(Mathf.Lerp(8, 16, u)), 0.34f, 1.8f, new Color(0.50f, 0.50f, 0.56f));
            }
            else if (t < LaunchEnd)
            {
                // Phase 2: 0.8 - 1.8s — Blasts straight up into the sky with a thick smoke column!
                _state = RocketChairState.Launching;
                float u = (t - IgniteEnd) / (LaunchEnd - IgniteEnd);
                float easedY = Mathf.Pow(u, 1.75f) * LaunchApexY;

                _chairAssembly.gameObject.SetActive(true);
                _chairAssembly.localPosition = _baseLocalPosition + new Vector3(
                    Mathf.Sin(t * 36f) * 0.05f,
                    easedY,
                    Mathf.Cos(t * 32f) * 0.04f);
                _chairAssembly.localRotation = Quaternion.Euler(0f, u * 18f, Mathf.Sin(t * 24f) * 3.5f);

                SetFuseProgress(1f);
                SetSparkActive(false, 0f);
                float flare = 1.15f + Mathf.Sin(t * 55f) * 0.16f;
                SetThrusterScale(flare);
                UpdateBadge(false, "", Color.white);

                SpawnLaunchSmokeColumn(easedY, 20);
            }
            else if (t < TotalDuration)
            {
                // Phase 3: 1.8 - 2.85s — Chair completely gone, dazzling fireworks blossom in the sky!
                _state = RocketChairState.ExplodedGone;
                _chairAssembly.gameObject.SetActive(false);
                UpdateBadge(false, "", Color.white);

                float u = (t - LaunchEnd) / (TotalDuration - LaunchEnd);
                // Keep subtle fading column of smoke drifting up below the burst
                SpawnLaunchSmokeColumn(LaunchApexY * 0.86f, 12, Mathf.Lerp(0.85f, 0.15f, u));
                SpawnFireworkExplosion(new Vector3(0f, LaunchApexY + 0.6f, -0.4f), u);
            }
            else
            {
                // Phase 4: > 2.85s — COMPLETELY GONE, nothing left behind!
                _state = RocketChairState.ExplodedGone;
                _chairAssembly.gameObject.SetActive(false);
                UpdateBadge(false, "", Color.white);
            }
        }

        private IEnumerator LaunchAndExplodeRoutine(System.Action onFinished)
        {
            float elapsed = 0f;
            while (elapsed < TotalDuration)
            {
                SetSequenceProgress(elapsed);
                elapsed += Time.deltaTime;
                yield return null;
            }
            SetSequenceProgress(TotalDuration + 0.05f);
            _activeSequence = null;
            onFinished?.Invoke();
        }

        private void Update()
        {
            if (!_built || !UnityEngine.Application.isPlaying) return;
            if (_activeSequence != null) return;

            _idleTime += Time.deltaTime;
            if (_state == RocketChairState.Safe)
            {
                // Metal chair stays firmly planted on the floor; plush character breathes, blinks & glances naturally!
                _chairAssembly.localPosition = _baseLocalPosition;
                _chairAssembly.localRotation = Quaternion.identity;
            }
            else if (_state == RocketChairState.BurningFuse2 || _state == RocketChairState.BurningFuse1)
            {
                float intensity = _state == RocketChairState.BurningFuse1 ? 0.024f : 0.008f;
                float speed = _state == RocketChairState.BurningFuse1 ? 38f : 20f;
                // Grounded horizontal shudder + tiny tilt while plush character visibly panics in the seat!
                _chairAssembly.localPosition = _baseLocalPosition + new Vector3(
                    Mathf.Sin(_idleTime * speed) * intensity,
                    0f,
                    Mathf.Cos(_idleTime * (speed * 0.87f)) * intensity * 0.65f);
                _chairAssembly.localRotation = Quaternion.Euler(
                    Mathf.Sin(_idleTime * (speed * 0.6f)) * (_state == RocketChairState.BurningFuse1 ? 1.4f : 0.45f),
                    0f,
                    Mathf.Cos(_idleTime * (speed * 0.7f)) * (_state == RocketChairState.BurningFuse1 ? 1.8f : 0.55f));
                if (_fuseSparkPivot != null)
                {
                    float pulse = (_state == RocketChairState.BurningFuse1 ? 1.35f : 0.85f) *
                                  (0.82f + Mathf.Abs(Mathf.Sin(_idleTime * 19f)) * 0.36f);
                    _fuseSparkPivot.localScale = Vector3.one * pulse;
                    _fuseSparkPivot.localRotation = Quaternion.Euler(0f, _idleTime * 240f, _idleTime * 180f);
                }
            }
            SyncDefaultPlushPose();

            if (_badgeRoot != null && _badgeRoot.activeSelf && Camera.main != null)
                _badgeRoot.transform.rotation = Quaternion.LookRotation(_badgeRoot.transform.position - Camera.main.transform.position);

            if (_isVoiceSpeaking)
            {
                _voicePulseTime += Time.unscaledDeltaTime;
                float wave = 0.5f + 0.5f * Mathf.Sin(_voicePulseTime * 11f);
                if (_voiceRingRoot != null && _voiceRingRoot.gameObject.activeSelf)
                {
                    float s = Mathf.Lerp(0.94f, 1.18f, wave);
                    _voiceRingRoot.localScale = new Vector3(s, 1f, s);
                    _voiceRingRoot.localRotation = Quaternion.Euler(0f, _voicePulseTime * 95f, 0f);
                }
                if (_voiceWaveBadgeRoot != null && _voiceWaveBadgeRoot.activeSelf)
                {
                    float bs = Mathf.Lerp(0.95f, 1.16f, wave);
                    _voiceWaveBadgeRoot.transform.localScale = Vector3.one * bs;
                    if (Camera.main != null)
                        _voiceWaveBadgeRoot.transform.rotation = Quaternion.LookRotation(_voiceWaveBadgeRoot.transform.position - Camera.main.transform.position);
                }
            }
        }

        private void LateUpdate()
        {
            if (!_built) return;
            SyncSafetyBeltToCharacter();
        }

        private void SyncSafetyBeltToCharacter()
        {
            if (_safetyBeltRoot == null || _characterHolder == null) return;

            bool charSeated = _characterHolder.gameObject.activeSelf &&
                              (_characterHolder.localPosition - DefaultCharacterLocalPosition).sqrMagnitude < 0.05f;
            if (_safetyBeltRoot.gameObject.activeSelf != charSeated)
                _safetyBeltRoot.gameObject.SetActive(charSeated);
            if (!charSeated) return;

            // Dynamically stretch the contoured lap belt cleanly forward around its seat-bolt pivot
            // whenever the plush character leans forward or bounces — ends stay 100% bolted to the chair,
            // never colliding with armrests and never cutting into the character's belly or paws!
            float extraZ = 0f;
            float pitchX = 0f;

            if (_plushAnimator != null && _plushAnimator.BodyPivot != null)
            {
                Vector3 bp = _plushAnimator.BodyPivot.localPosition;
                Vector3 be = _plushAnimator.BodyPivot.localEulerAngles;
                float pitch = be.x > 180f ? be.x - 360f : be.x; // + = leaning forward, - = leaning back
                float yawAbs = Mathf.Abs(be.y > 180f ? be.y - 360f : be.y);
                float rollAbs = Mathf.Abs(be.z > 180f ? be.z - 360f : be.z);

                float forwardPush = Mathf.Max(0f, bp.z) * DefaultCharacterScale + Mathf.Max(0f, pitch) * 0.0038f;
                float twistPush = (yawAbs * 0.0012f) + (rollAbs * 0.0012f);
                extraZ = Mathf.Clamp(forwardPush + twistPush, 0f, 0.11f);
                pitchX = Mathf.Clamp(pitch * 0.18f, -5f, 8f);
            }

            _safetyBeltRoot.localPosition = _safetyBeltBasePos;
            _safetyBeltRoot.localRotation = Quaternion.Euler(pitchX, 0f, 0f);
            _safetyBeltRoot.localScale = new Vector3(1f, 1f, 1f + extraZ * 1.35f);
        }

        public void ApplyGameplayStatus(int fuseTurns, int maxFuseMemory, bool isOiled)
        {
            _maxFuseMemory = Mathf.Clamp(maxFuseMemory, 1, 2);
            _isOiled = isOiled;
            if (_oilCoatingRoot != null) _oilCoatingRoot.gameObject.SetActive(isOiled);
            if (_oilFireRoot != null) _oilFireRoot.gameObject.SetActive(false);

            RocketChairState st = fuseTurns >= 2 ? RocketChairState.BurningFuse2
                : (fuseTurns == 1 ? RocketChairState.BurningFuse1 : RocketChairState.Safe);
            SetState(st);
        }

        public void SetOilFireEngulfed(bool active, bool includePerson)
        {
            if (_oilFireRoot == null) return;
            _oilFireRoot.gameObject.SetActive(active);
            Transform personFlames = _oilFireRoot.Find("PersonFlames");
            if (personFlames != null) personFlames.gameObject.SetActive(active && includePerson);
        }

        public void SetCharacterVisible(bool visible)
        {
            if (_characterHolder != null) _characterHolder.gameObject.SetActive(visible);
            SyncSafetyBeltToCharacter();
        }

        private void BuildOilOverlays(Transform parent)
        {
            // Glossy dark-amber oil droplets & puddle sheen on rocket + seat when oiled
            _oilCoatingRoot = new GameObject("OilCoating").transform;
            _oilCoatingRoot.SetParent(parent, false);
            Color oilCol = new Color(0.18f, 0.11f, 0.05f);
            AddCylinder(_oilCoatingRoot, "RocketOilSlick", new Vector3(0f, 1.36f, -0.86f),
                new Vector3(0.70f, 0.52f, 0.70f), oilCol, 0.94f);
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f * Mathf.Deg2Rad;
                AddSphere(_oilCoatingRoot, "OilDrop_" + i,
                    new Vector3(Mathf.Cos(a) * 0.36f, 0.74f + (i % 3) * 0.32f, -0.86f + Mathf.Sin(a) * 0.34f),
                    new Vector3(0.12f, 0.22f, 0.12f), oilCol, 0.96f);
            }
            AddBox(_oilCoatingRoot, "SeatOilPool", new Vector3(0f, 0.685f, 0.04f),
                new Vector3(0.92f, 0.025f, 0.74f), oilCol, 0.95f);
            _oilCoatingRoot.gameObject.SetActive(false);

            // Roaring engulfed flames for Oil x Fire lethal combo (rocket flames + optional person flames!)
            _oilFireRoot = new GameObject("OilFireEngulf").transform;
            _oilFireRoot.SetParent(parent, false);
            for (int i = 0; i < 8; i++)
            {
                float a = (i / 8f) * Mathf.PI * 2f;
                AddCone(_oilFireRoot, "RocketFlame_" + i,
                    new Vector3(Mathf.Cos(a) * 0.35f, 0.9f + (i % 3) * 0.55f, -0.86f + Mathf.Sin(a) * 0.35f),
                    new Vector3(0.45f, 0.95f, 0.45f), i % 2 == 0 ? new Color(1f, 0.32f, 0.06f) : new Color(1f, 0.82f, 0.16f),
                    true, Quaternion.Euler(Mathf.Sin(a) * 14f, 0f, -Mathf.Cos(a) * 14f), unlit: true);
            }
            Transform personFlames = new GameObject("PersonFlames").transform;
            personFlames.SetParent(_oilFireRoot, false);
            for (int i = 0; i < 7; i++)
            {
                float a = (i / 7f) * Mathf.PI * 2f;
                AddCone(personFlames, "BodyFlame_" + i,
                    new Vector3(Mathf.Cos(a) * 0.38f, 0.95f + (i % 2) * 0.55f, 0.05f + Mathf.Sin(a) * 0.32f),
                    new Vector3(0.42f, 0.88f, 0.42f), i % 2 == 0 ? new Color(1f, 0.38f, 0.08f) : new Color(1f, 0.88f, 0.20f),
                    true, Quaternion.identity, unlit: true);
            }
            _oilFireRoot.gameObject.SetActive(false);
        }

        public void FaceBadgeToward(Camera cam)
        {
            if (cam == null) return;
            if (_badgeRoot != null)
                _badgeRoot.transform.rotation = Quaternion.LookRotation(_badgeRoot.transform.position - cam.transform.position);
            if (_nameTagRoot != null)
                _nameTagRoot.transform.rotation = Quaternion.LookRotation(_nameTagRoot.transform.position - cam.transform.position);
            if (_voiceWaveBadgeRoot != null)
                _voiceWaveBadgeRoot.transform.rotation = Quaternion.LookRotation(_voiceWaveBadgeRoot.transform.position - cam.transform.position);
        }

        public void Clear()
        {
            StopActiveSequence();
            _built = false;

            _fuseSegments.Clear();
            _smokePuffs.Clear();
            _smokeOffsets.Clear();
            _fireworkParticles.Clear();

            for (int i = transform.childCount - 1; i >= 0; i--)
                SafeDestroy(transform.GetChild(i).gameObject);

            if (_charBuilder != null)
            {
                _charBuilder.Dispose();
                _charBuilder = null;
            }
            foreach (Material m in _materials) SafeDestroy(m);
            _materials.Clear();
            foreach (Mesh m in _meshes) SafeDestroy(m);
            _meshes.Clear();
        }

        private void OnDestroy()
        {
            Clear();
        }

        private void StopActiveSequence()
        {
            if (_activeSequence != null)
            {
                StopCoroutine(_activeSequence);
                _activeSequence = null;
            }
        }

        // ============================================================
        // 1. CHAIR FRAME (Sturdy wood + riveted steel cartoon seat)
        // ============================================================
        private void BuildChairFrame(Transform parent)
        {
            Color wood = new Color(0.56f, 0.34f, 0.18f);
            Color woodDark = new Color(0.39f, 0.22f, 0.11f);
            Color cushion = new Color(0.84f, 0.30f, 0.26f);
            Color steel = new Color(0.34f, 0.38f, 0.44f);
            Color brass = new Color(0.92f, 0.72f, 0.24f);

            Transform chair = new GameObject("WoodenChair").transform;
            chair.SetParent(parent, false);

            // 4 slightly splayed legs with rubber/steel foot caps
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector3 pos = new Vector3(sx * 0.46f, 0.29f, sz * 0.36f);
                Quaternion tilt = Quaternion.Euler(sz * 6f, 0f, -sx * 6f);
                AddBox(chair, $"Leg_{sx}_{sz}", pos, new Vector3(0.11f, 0.58f, 0.11f), woodDark, 0.22f, tilt);
                AddCylinder(chair, $"FootCap_{sx}_{sz}",
                    new Vector3(sx * 0.49f, 0.04f, sz * 0.39f), new Vector3(0.15f, 0.04f, 0.15f), steel, 0.55f);
            }

            // Cross braces connecting legs
            AddBox(chair, "BraceL", new Vector3(-0.47f, 0.20f, 0f), new Vector3(0.06f, 0.07f, 0.72f), woodDark, 0.2f);
            AddBox(chair, "BraceR", new Vector3(0.47f, 0.20f, 0f), new Vector3(0.06f, 0.07f, 0.72f), woodDark, 0.2f);
            AddBox(chair, "BraceBack", new Vector3(0f, 0.20f, -0.37f), new Vector3(0.94f, 0.07f, 0.06f), woodDark, 0.2f);

            // Seat plank + plush red cushion
            AddBox(chair, "SeatBase", new Vector3(0f, 0.55f, 0.02f), new Vector3(1.16f, 0.12f, 0.96f), wood, 0.25f);
            AddBox(chair, "SeatCushion", new Vector3(0f, 0.635f, 0.04f), new Vector3(1.04f, 0.08f, 0.84f), cushion, 0.18f);

            // Sturdy backrest frame behind the character
            AddBox(chair, "BackPostL", new Vector3(-0.48f, 1.05f, -0.40f), new Vector3(0.11f, 1.02f, 0.11f), woodDark, 0.22f);
            AddBox(chair, "BackPostR", new Vector3(0.48f, 1.05f, -0.40f), new Vector3(0.11f, 1.02f, 0.11f), woodDark, 0.22f);
            AddBox(chair, "BackPanel", new Vector3(0f, 1.06f, -0.42f), new Vector3(0.96f, 0.78f, 0.09f), wood, 0.24f);
            AddBox(chair, "BackTopRail", new Vector3(0f, 1.50f, -0.42f), new Vector3(1.10f, 0.12f, 0.12f), woodDark, 0.22f);

            // Brass corner rivets on backrest
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = 0; sy < 2; sy++)
                AddSphere(chair, "Rivet", new Vector3(sx * 0.42f, 0.78f + sy * 0.56f, -0.36f),
                    Vector3.one * 0.065f, brass, 0.82f);

            // Cute side armrests
            for (int s = -1; s <= 1; s += 2)
            {
                AddBox(chair, "ArmPost", new Vector3(s * 0.52f, 0.77f, 0.28f), new Vector3(0.085f, 0.34f, 0.085f), woodDark, 0.22f);
                AddBox(chair, "ArmRest", new Vector3(s * 0.52f, 0.94f, -0.04f), new Vector3(0.12f, 0.08f, 0.82f), wood, 0.24f);
            }
        }

        // ============================================================
        // 2. OVERSIZED CARTOON ROCKET STRAPPED BEHIND THE BACKREST
        // ============================================================
        private void BuildRocketPack(Transform parent)
        {
            Color rocketRed = new Color(0.90f, 0.22f, 0.19f);
            Color rocketCream = new Color(0.97f, 0.92f, 0.80f);
            Color steel = new Color(0.28f, 0.32f, 0.38f);
            Color finDark = new Color(0.68f, 0.14f, 0.14f);
            Color gold = new Color(0.96f, 0.76f, 0.22f);

            _rocketBody = new GameObject("RocketPack").transform;
            _rocketBody.SetParent(parent, false);
            _rocketBody.localPosition = new Vector3(0f, 1.34f, -0.86f);

            // Main cylinder fuselage (tall, chunky, unmistakably iconic!)
            AddCylinder(_rocketBody, "Fuselage", Vector3.zero, new Vector3(0.64f, 0.90f, 0.64f), rocketRed, 0.42f);
            // Cream racing stripes around fuselage
            AddCylinder(_rocketBody, "StripeTop", new Vector3(0f, 0.56f, 0f), new Vector3(0.668f, 0.11f, 0.668f), rocketCream, 0.32f);
            AddCylinder(_rocketBody, "StripeBot", new Vector3(0f, -0.44f, 0f), new Vector3(0.665f, 0.075f, 0.665f), rocketCream, 0.32f);
            // Little yellow stripe accent band
            AddCylinder(_rocketBody, "StripeGold", new Vector3(0f, 0.42f, 0f), new Vector3(0.662f, 0.032f, 0.662f), gold, 0.72f);

            // Pointed red nose cone + bright cream band at base so it unmistakably reads as a ROCKET from front view!
            AddCone(_rocketBody, "NoseCone", new Vector3(0f, 0.88f, 0f), new Vector3(0.66f, 0.72f, 0.66f), rocketRed, true);
            AddCylinder(_rocketBody, "NoseCollar", new Vector3(0f, 0.89f, 0f), new Vector3(0.68f, 0.055f, 0.68f), rocketCream, 0.38f);
            AddSphere(_rocketBody, "NoseTip", new Vector3(0f, 1.59f, 0f), new Vector3(0.09f, 0.12f, 0.09f), gold, 0.85f);

            // Heavy steel mounting clamps + rings fastening rocket to chair backrest
            for (int i = 0; i < 2; i++)
            {
                float yOff = i == 0 ? 0.18f : -0.34f;
                AddCylinder(_rocketBody, "ClampRing_" + i, new Vector3(0f, yOff, 0f),
                    new Vector3(0.71f, 0.065f, 0.71f), steel, 0.58f);
                AddBox(_rocketBody, "ClampBracket_" + i, new Vector3(0f, yOff, 0.36f),
                    new Vector3(0.56f, 0.14f, 0.22f), steel, 0.55f);
            }

            // 4 sleek swept delta fins at base
            for (int i = 0; i < 4; i++)
            {
                float angle = i * 90f + 45f;
                Transform finPivot = new GameObject($"FinPivot_{i}").transform;
                finPivot.SetParent(_rocketBody, false);
                finPivot.localRotation = Quaternion.Euler(0f, angle, 0f);
                AddBox(finPivot, "Fin", new Vector3(0f, -0.58f, -0.44f),
                    new Vector3(0.065f, 0.52f, 0.38f), finDark, 0.38f, Quaternion.Euler(-22f, 0f, 0f));
                AddBox(finPivot, "FinEdge", new Vector3(0f, -0.78f, -0.56f),
                    new Vector3(0.075f, 0.14f, 0.14f), gold, 0.72f);
            }

            // Flared metal exhaust nozzle aiming straight down (-Y)
            AddCone(_rocketBody, "NozzleOuter", new Vector3(0f, -1.04f, 0f), new Vector3(0.52f, 0.26f, 0.52f), steel, false);
            AddCylinder(_rocketBody, "NozzleRim", new Vector3(0f, -1.04f, 0f), new Vector3(0.54f, 0.04f, 0.54f), new Color(0.18f, 0.20f, 0.24f), 0.65f);

            // Layered thruster exhaust flames (hidden when Safe)
            _flameOuter = AddCone(_rocketBody, "FlameOuter", new Vector3(0f, -1.03f, 0f),
                new Vector3(0.68f, 1.95f, 0.68f), new Color(1f, 0.38f, 0.08f), true,
                Quaternion.Euler(180f, 0f, 0f), unlit: true).transform;
            _flameInner = AddCone(_rocketBody, "FlameInner", new Vector3(0f, -1.03f, 0f),
                new Vector3(0.38f, 1.32f, 0.38f), new Color(1f, 0.92f, 0.42f), true,
                Quaternion.Euler(180f, 0f, 0f), unlit: true).transform;
            SetThrusterScale(0f);
        }

        // ============================================================
        // 3. STRAPPED-IN ZODIAC CHARACTER + CONTOURED LAP SAFETY BELT
        // ============================================================
        private void BuildCharacterAndStraps(Transform parent, ZodiacCharacter3DBuilder builder, int zodiacId)
        {
            _characterHolder = new GameObject("SeatedZodiac").transform;
            _characterHolder.SetParent(parent, false);
            _characterHolder.localPosition = DefaultCharacterLocalPosition;
            _characterHolder.localScale = Vector3.one * DefaultCharacterScale;
            GameObject builtChar = builder.BuildCharacter(zodiacId, _characterHolder);
            _plushAnimator = builtChar != null ? builtChar.GetComponent<ZodiacPlushAnimator>() : null;
            _poseOverrideActive = false;

            Color strap = new Color(0.24f, 0.26f, 0.32f);
            Color buckle = new Color(0.96f, 0.78f, 0.24f);

            // Flush backrest harness anchors cleanly behind the character (z = -0.355 -> ZERO shoulder/arm clipping!)
            for (int s = -1; s <= 1; s += 2)
            {
                AddBox(parent, "BackHarnessAnchor_" + s, new Vector3(s * 0.34f, SeatTopY + 0.56f, -0.355f),
                    new Vector3(0.085f, 0.44f, 0.045f), strap, 0.26f);
                AddBox(parent, "BackHarnessRing_" + s, new Vector3(s * 0.34f, SeatTopY + 0.76f, -0.345f),
                    new Vector3(0.105f, 0.065f, 0.055f), buckle, 0.80f);
                // Side seat-belt anchor brackets bolted cleanly inside the seat frame (clear of wooden arm posts!)
                AddBox(parent, "BeltSideBolt_" + s, new Vector3(s * 0.465f, SeatTopY + 0.27f, 0.02f),
                    new Vector3(0.055f, 0.095f, 0.105f), buckle, 0.78f);
            }

            // Contoured low-slung front-arc LAP SAFETY BELT pivoted directly on the side bolt axis (z = 0.02)
            // so elastic Z-stretch keeps both ends locked to the bolts while clearing belly & arms cleanly!
            _safetyBeltRoot = new GameObject("SafetyBeltRoot").transform;
            _safetyBeltRoot.SetParent(parent, false);
            _safetyBeltBasePos = new Vector3(0f, SeatTopY + 0.27f, 0.02f);
            _safetyBeltRoot.localPosition = _safetyBeltBasePos;

            Vector3[] lapArc =
            {
                new Vector3(-0.455f, 0.00f, 0.00f),
                new Vector3(-0.440f, 0.01f, 0.20f),
                new Vector3(-0.305f, 0.02f, 0.37f),
                new Vector3( 0.000f, 0.025f, 0.435f),
                new Vector3( 0.305f, 0.02f, 0.37f),
                new Vector3( 0.440f, 0.01f, 0.20f),
                new Vector3( 0.455f, 0.00f, 0.00f)
            };
            for (int i = 0; i < lapArc.Length - 1; i++)
            {
                Vector3 a = lapArc[i];
                Vector3 b = lapArc[i + 1];
                Vector3 mid = (a + b) * 0.5f;
                Vector3 dir = b - a;
                Quaternion rot = Quaternion.LookRotation(dir.normalized, Vector3.up);
                AddBox(_safetyBeltRoot, "LapStrapSeg_" + i, mid,
                    new Vector3(0.036f, 0.082f, dir.magnitude + 0.032f), strap, 0.26f, rot);
            }

            // Shiny golden front clasp centered cleanly on the front lap strap
            AddBox(_safetyBeltRoot, "BeltBuckle", new Vector3(0f, 0.025f, 0.455f),
                new Vector3(0.155f, 0.115f, 0.044f), buckle, 0.84f);
            AddBox(_safetyBeltRoot, "BeltBuckleIn", new Vector3(0f, 0.025f, 0.472f),
                new Vector3(0.085f, 0.064f, 0.022f), strap, 0.30f);
        }

        // ============================================================
        // 4. CURVED FUSE CORD + SPARK + SMOKE + FIREWORKS
        // ============================================================
        private void BuildFuseAndEffects(Transform parent)
        {
            Color rope = new Color(0.76f, 0.64f, 0.42f);
            // Loops gracefully out to the right-side (+X) so it reads clearly from front 3/4 view!
            _fusePath = new[]
            {
                new Vector3(0.02f, 0.24f, -0.84f),
                new Vector3(0.28f, 0.16f, -0.78f),
                new Vector3(0.58f, 0.22f, -0.58f),
                new Vector3(0.76f, 0.42f, -0.26f),
                new Vector3(0.84f, 0.66f, 0.08f),
                new Vector3(0.80f, 0.90f, 0.24f)
            };

            const int segments = 12;
            _fuseSegments.Clear();
            for (int i = 0; i < segments; i++)
            {
                float u0 = i / (float)segments;
                float u1 = (i + 1) / (float)segments;
                Vector3 p0 = SamplePolyline(_fusePath, u0);
                Vector3 p1 = SamplePolyline(_fusePath, u1);
                Vector3 mid = (p0 + p1) * 0.5f;
                Vector3 dir = p1 - p0;
                GameObject seg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                seg.name = "FuseSeg_" + i;
                seg.transform.SetParent(parent, false);
                seg.transform.localPosition = mid;
                seg.transform.localRotation = Quaternion.FromToRotation(Vector3.up, dir.normalized);
                seg.transform.localScale = new Vector3(0.06f, dir.magnitude * 0.56f, 0.06f);
                seg.GetComponent<Renderer>().sharedMaterial = GetMat(rope, 0.15f);
                StripCollider(seg);
                _fuseSegments.Add(seg.transform);
            }

            // Bright multi-star fuse spark cluster at the burning tip
            _fuseSparkPivot = new GameObject("FuseSpark").transform;
            _fuseSparkPivot.SetParent(parent, false);
            AddSphere(_fuseSparkPivot, "Core", Vector3.zero, Vector3.one * 0.18f, new Color(1f, 0.96f, 0.60f), 0f, unlit: true);
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f;
                AddCone(_fuseSparkPivot, "Spike_" + i, Vector3.zero, new Vector3(0.08f, 0.28f, 0.08f),
                    i % 2 == 0 ? new Color(1f, 0.42f, 0.10f) : new Color(1f, 0.85f, 0.22f), true,
                    Quaternion.Euler(a, i * 37f, 90f), unlit: true);
            }
            _fuseSparkPivot.gameObject.SetActive(false);
        }

        private void BuildStatusBadge(Transform parent)
        {
            _badgeRoot = new GameObject("StatusBadge");
            _badgeRoot.transform.SetParent(parent, false);
            _badgeRoot.transform.localPosition = new Vector3(0f, 3.04f, 0.10f);

            _statusBadge = _badgeRoot.AddComponent<TextMesh>();
            _statusBadge.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _statusBadge.fontSize = 54;
            _statusBadge.characterSize = 0.040f;
            _statusBadge.anchor = TextAnchor.MiddleCenter;
            _statusBadge.alignment = TextAlignment.Center;
            _statusBadge.fontStyle = FontStyle.Bold;
            _badgeRoot.SetActive(false);

            // Clean floating 3D Player Nameplate right above the plushie's head!
            _nameTagRoot = new GameObject("PlayerNameTag");
            _nameTagRoot.transform.SetParent(parent, false);
            _nameTagRoot.transform.localPosition = new Vector3(0f, 2.66f, 0.14f);

            _nameTag = _nameTagRoot.AddComponent<TextMesh>();
            _nameTag.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _nameTag.fontSize = 48;
            _nameTag.characterSize = 0.032f;
            _nameTag.anchor = TextAnchor.MiddleCenter;
            _nameTag.alignment = TextAlignment.Center;
            _nameTag.fontStyle = FontStyle.Bold;
            _nameTag.color = new Color(1f, 0.96f, 0.86f);
            _nameTagRoot.SetActive(false);

            // 3D Glowing Voice Speaking Halo + Floating Sound-Wave Badge above nameplate!
            _voiceRingRoot = new GameObject("VoiceSpeakingRing").transform;
            _voiceRingRoot.SetParent(parent, false);
            _voiceRingRoot.localPosition = new Vector3(0f, 2.32f, 0.10f);
            Mesh haloMesh = CreateTorusMesh(0.54f, 0.045f, 28, 10);
            _meshes.Add(haloMesh);
            GameObject haloObj = new GameObject("HaloTorus");
            haloObj.transform.SetParent(_voiceRingRoot, false);
            haloObj.AddComponent<MeshFilter>().sharedMesh = haloMesh;
            haloObj.AddComponent<MeshRenderer>().sharedMaterial = GetMat(new Color(0.18f, 0.96f, 0.56f), 0f, unlit: true);
            _voiceRingRoot.gameObject.SetActive(false);

            _voiceWaveBadgeRoot = new GameObject("VoiceWaveBadge");
            _voiceWaveBadgeRoot.transform.SetParent(parent, false);
            _voiceWaveBadgeRoot.transform.localPosition = new Vector3(0f, 2.88f, 0.16f);
            _voiceWaveBadge = _voiceWaveBadgeRoot.AddComponent<TextMesh>();
            _voiceWaveBadge.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _voiceWaveBadge.fontSize = 44;
            _voiceWaveBadge.characterSize = 0.028f;
            _voiceWaveBadge.anchor = TextAnchor.MiddleCenter;
            _voiceWaveBadge.alignment = TextAlignment.Center;
            _voiceWaveBadge.fontStyle = FontStyle.Bold;
            _voiceWaveBadge.color = new Color(0.24f, 0.98f, 0.60f);
            _voiceWaveBadge.text = "(( MIC ))";
            _voiceWaveBadgeRoot.SetActive(false);
        }

        public void SetVoiceSpeaking(bool speaking)
        {
            if (_isVoiceSpeaking == speaking &&
                (_voiceRingRoot == null || _voiceRingRoot.gameObject.activeSelf == speaking))
                return;
            _isVoiceSpeaking = speaking;
            if (!speaking) _voicePulseTime = 0f;
            if (_voiceRingRoot != null) _voiceRingRoot.gameObject.SetActive(speaking);
            if (_voiceWaveBadgeRoot != null) _voiceWaveBadgeRoot.gameObject.SetActive(speaking);
            if (speaking && Camera.main != null) FaceBadgeToward(Camera.main);
        }

        public void SetPlayerNameTag(string playerName, bool visible, bool highlightTurn = false)
        {
            if (_nameTagRoot == null || _nameTag == null) return;
            _nameTagRoot.SetActive(visible && !string.IsNullOrWhiteSpace(playerName));
            if (!visible || string.IsNullOrWhiteSpace(playerName)) return;
            _nameTag.text = highlightTurn ? $"★ {playerName}" : playerName;
            _nameTag.color = highlightTurn ? new Color(1f, 0.88f, 0.30f) : new Color(0.95f, 0.96f, 1f);
            if (Camera.main != null) FaceBadgeToward(Camera.main);
        }

        private void UpdateBadge(bool visible, string text, Color color)
        {
            if (_badgeRoot == null || _statusBadge == null) return;
            _badgeRoot.SetActive(visible);
            if (!visible) return;
            _statusBadge.text = text;
            _statusBadge.color = color;
            if (Camera.main != null) FaceBadgeToward(Camera.main);
        }

        private void SetFuseProgress(float burnedFraction)
        {
            int count = _fuseSegments.Count;
            // Higher index = outer tip (burns first!)
            int burnedCount = Mathf.Clamp(Mathf.RoundToInt(burnedFraction * count), 0, count);
            int visibleCount = count - burnedCount;
            for (int i = 0; i < count; i++)
                _fuseSegments[i].gameObject.SetActive(i < visibleCount);

            if (_fuseSparkPivot != null)
            {
                float tipU = Mathf.Clamp01(1f - burnedFraction);
                _fuseSparkPivot.localPosition = SamplePolyline(_fusePath, tipU);
            }
        }

        private void SetSparkActive(bool active, float scale)
        {
            if (_fuseSparkPivot == null) return;
            _fuseSparkPivot.gameObject.SetActive(active);
            if (active) _fuseSparkPivot.localScale = Vector3.one * scale;
        }

        private void SetThrusterScale(float scale)
        {
            bool active = scale > 0.01f;
            if (_flameOuter != null)
            {
                _flameOuter.gameObject.SetActive(active);
                if (active) _flameOuter.localScale = new Vector3(0.68f * Mathf.Clamp(scale, 0.45f, 1.3f), 1.95f * scale, 0.68f * Mathf.Clamp(scale, 0.45f, 1.3f));
            }
            if (_flameInner != null)
            {
                _flameInner.gameObject.SetActive(active);
                if (active) _flameInner.localScale = new Vector3(0.38f * Mathf.Clamp(scale, 0.45f, 1.3f), 1.32f * scale, 0.38f * Mathf.Clamp(scale, 0.45f, 1.3f));
            }
        }

        private void ClearDynamicVfx()
        {
            if (_smokeRoot != null)
                for (int i = _smokeRoot.childCount - 1; i >= 0; i--)
                    SafeDestroy(_smokeRoot.GetChild(i).gameObject);
            if (_fireworkRoot != null)
                for (int i = _fireworkRoot.childCount - 1; i >= 0; i--)
                    SafeDestroy(_fireworkRoot.GetChild(i).gameObject);
            _smokePuffs.Clear();
            _smokeOffsets.Clear();
            _fireworkParticles.Clear();
        }

        private void SpawnStaticIdleSmoke(int count, float maxRadius, float maxHeight, Color color)
        {
            if (_smokeRoot == null || _fuseSparkPivot == null) return;
            Vector3 origin = _fuseSparkPivot.localPosition;
            for (int i = 0; i < count; i++)
            {
                float t = (i + 0.5f) / count;
                Vector3 pos = origin + new Vector3(
                    Mathf.Sin(i * 2.1f) * maxRadius * t,
                    t * maxHeight * 0.72f,
                    Mathf.Cos(i * 1.7f) * maxRadius * t);
                float size = Mathf.Lerp(0.14f, 0.34f, t);
                AddSphere(_smokeRoot, "IdleSmoke_" + i, pos, Vector3.one * size, color, 0.08f, unlit: false);
            }
        }

        private void SpawnLaunchSmokeColumn(float apexY, int count, float alphaScale = 1f)
        {
            if (_smokeRoot == null) return;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Mathf.Max(count - 1, 1);
                float y = Mathf.Lerp(0.18f, apexY - 0.15f, t);
                float spread = Mathf.Lerp(0.65f, 0.18f, t);
                Vector3 pos = new Vector3(
                    Mathf.Sin(i * 2.3f) * spread,
                    y,
                    -0.84f + Mathf.Cos(i * 1.9f) * spread * 0.7f);
                float size = Mathf.Lerp(1.20f, 0.42f, t) * alphaScale;
                Color c = t > 0.78f
                    ? Color.Lerp(new Color(1f, 0.68f, 0.25f), new Color(0.95f, 0.94f, 0.92f), (1f - t) * 4f)
                    : Color.Lerp(new Color(0.84f, 0.85f, 0.88f), new Color(0.98f, 0.96f, 0.92f), t);
                AddSphere(_smokeRoot, "LaunchSmoke_" + i, pos, Vector3.one * size, c, 0.06f);
            }
        }

        private void SpawnFireworkExplosion(Vector3 center, float u)
        {
            if (_fireworkRoot == null) return;
            Color[] palette =
            {
                new Color(1f, 0.32f, 0.30f), // Coral Red
                new Color(1f, 0.84f, 0.22f), // Sunny Gold
                new Color(0.28f, 0.94f, 0.86f), // Aqua Mint
                new Color(0.76f, 0.44f, 1f), // Festive Violet
                new Color(1f, 0.56f, 0.18f)  // Bright Orange
            };

            // Bright central flash fading out early
            if (u < 0.45f)
            {
                float flashScale = Mathf.Lerp(2.4f, 0.15f, u / 0.45f);
                AddSphere(_fireworkRoot, "FlashCore", center, Vector3.one * flashScale,
                    new Color(1f, 0.96f, 0.72f), 0f, unlit: true);
            }

            // Outer ring of 24 colorful bursting stars
            const int outerCount = 24;
            for (int i = 0; i < outerCount; i++)
            {
                float phi = Mathf.Acos(1f - 2f * ((i + 0.5f) / outerCount));
                float theta = i * 2.39996f; // golden angle for uniform sphere!
                Vector3 dir = new Vector3(
                    Mathf.Sin(phi) * Mathf.Cos(theta),
                    Mathf.Cos(phi),
                    Mathf.Sin(phi) * Mathf.Sin(theta));
                float dist = Mathf.Lerp(0.4f, 4.1f, Mathf.Pow(u, 0.62f));
                Vector3 pos = center + dir * dist + Vector3.down * (u * u * 1.1f);
                float size = Mathf.Lerp(0.42f, 0.08f, u);
                Color col = palette[i % palette.Length];
                AddSphere(_fireworkRoot, $"Star_{i}", pos, Vector3.one * size, col, 0f, unlit: true);

                // Spark trail bead behind each star!
                Vector3 tailPos = center + dir * (dist * 0.74f) + Vector3.down * (u * u * 0.75f);
                AddSphere(_fireworkRoot, $"Trail_{i}", tailPos, Vector3.one * (size * 0.55f),
                    Color.Lerp(col, Color.white, 0.45f), 0f, unlit: true);
            }

            // Inner ring of golden glitter sparkles
            const int innerCount = 12;
            for (int i = 0; i < innerCount; i++)
            {
                float a = (i / (float)innerCount) * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a) * 0.65f, Mathf.Sin(a) * 0.45f).normalized;
                float dist = Mathf.Lerp(0.2f, 2.2f, u);
                Vector3 pos = center + dir * dist;
                float size = Mathf.Lerp(0.26f, 0.04f, u);
                AddSphere(_fireworkRoot, $"Glitter_{i}", pos, Vector3.one * size, new Color(1f, 0.94f, 0.52f), 0f, unlit: true);
            }
        }

        // ============================================================
        // HELPERS
        // ============================================================
        private static Vector3 SamplePolyline(Vector3[] pts, float u)
        {
            if (pts == null || pts.Length == 0) return Vector3.zero;
            if (pts.Length == 1) return pts[0];
            float scaled = Mathf.Clamp01(u) * (pts.Length - 1);
            int idx = Mathf.Min(Mathf.FloorToInt(scaled), pts.Length - 2);
            return Vector3.Lerp(pts[idx], pts[idx + 1], scaled - idx);
        }

        private GameObject AddBox(Transform parent, string name, Vector3 pos, Vector3 scale, Color color, float smoothness, Quaternion? rot = null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = GetMat(color, smoothness);
            StripCollider(go);
            return go;
        }

        private GameObject AddCylinder(Transform parent, string name, Vector3 pos, Vector3 scale, Color color, float smoothness, Quaternion? rot = null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = GetMat(color, smoothness);
            StripCollider(go);
            return go;
        }

        private GameObject AddSphere(Transform parent, string name, Vector3 pos, Vector3 scale, Color color, float smoothness, bool unlit = false)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = GetMat(color, smoothness, unlit);
            StripCollider(go);
            return go;
        }

        private GameObject AddCone(Transform parent, string name, Vector3 pos, Vector3 scale, Color color, bool rounded,
            Quaternion? rot = null, bool unlit = false)
        {
            Mesh mesh = CreateConeMesh(rounded);
            _meshes.Add(mesh);
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = GetMat(color, 0.35f, unlit);
            return go;
        }

        private void AddTorusMeshObj(Transform parent, string name, Vector3 pos, Quaternion rot,
            float majorR, float minorR, Color color, float smoothness)
        {
            Mesh mesh = CreateTorusMesh(majorR, minorR, 24, 10);
            _meshes.Add(mesh);
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = GetMat(color, smoothness);
        }

        private Material GetMat(Color color, float smoothness, bool unlit = false)
        {
            Material mat = new Material(unlit ? _unlitShader : _litShader) { color = color };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (!unlit && mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (!unlit && mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", smoothness > 0.72f ? 0.35f : 0.0f);
            _materials.Add(mat);
            return mat;
        }

        private static void StripCollider(GameObject go)
        {
            Collider c = go.GetComponent<Collider>();
            if (c != null) SafeDestroy(c);
        }

        private static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }

        private static Mesh CreateConeMesh(bool rounded)
        {
            const int sides = 18;
            const int rings = 6;
            List<Vector3> verts = new List<Vector3>();
            List<int> tris = new List<int>();
            for (int r = 0; r <= rings; r++)
            {
                float t = r / (float)rings;
                float radius = rounded ? 0.5f * Mathf.Pow(1f - t, 0.78f) : 0.5f * (1f - t);
                if (r == rings) radius = rounded ? 0.025f : 0f;
                for (int s = 0; s < sides; s++)
                {
                    float a = (s / (float)sides) * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(a) * radius, t, Mathf.Sin(a) * radius));
                }
            }
            for (int r = 0; r < rings; r++)
            for (int s = 0; s < sides; s++)
            {
                int next = (s + 1) % sides;
                int a = r * sides + s, b = r * sides + next;
                int c = (r + 1) * sides + s, d = (r + 1) * sides + next;
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
            int bot = verts.Count; verts.Add(Vector3.zero);
            for (int s = 0; s < sides; s++) { tris.Add(bot); tris.Add(s); tris.Add((s + 1) % sides); }
            int top = verts.Count; verts.Add(new Vector3(0f, 1.01f, 0f));
            int ts = rings * sides;
            for (int s = 0; s < sides; s++) { tris.Add(top); tris.Add(ts + (s + 1) % sides); tris.Add(ts + s); }

            Mesh m = new Mesh { name = "RocketCone" };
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
            Mesh m = new Mesh { name = "StrapTorus" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
