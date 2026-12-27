using System;
using System.Collections;
using System.Collections.Generic;
using TikTokBattleChaos.Core;
using UnityEngine;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>
    /// Full v2.0 3D Card & World VFX Director for "Ghế Tên Lửa — 12 Con Giáp".
    /// Implements bespoke, unmistakable 3D animations for ALL 22 cards + Deck Trapdoor Refill,
    /// using real online-sourced SFX and world-anchored transforms so every player in Online/Offline
    /// mode watches every animation from their own seat perspective.
    /// </summary>
    public sealed class RocketCardVfx3D : MonoBehaviour
    {
        private readonly List<Material> _materials = new List<Material>();
        private Shader _litShader;
        private Shader _unlitShader;
        private Transform _vfxRoot;
        private Coroutine _active;

        // Safe restoration state (prevents camera or chair from ever staying displaced on interrupt!)
        private Camera _cam;
        private bool _camModified;
        private Vector3 _savedCamPos;
        private Quaternion _savedCamRot;
        private float _savedCamFov;
        private Color _savedCamBg;

        private readonly List<(Transform tr, Vector3 pos, Quaternion rot, Vector3 scale)> _savedTransforms
            = new List<(Transform, Vector3, Quaternion, Vector3)>();
        private readonly List<(Renderer ren, Material mat)> _savedMaterials
            = new List<(Renderer, Material)>();
        private readonly List<GameObject> _extraObjects = new List<GameObject>();
        private readonly List<RocketChair3D> _hiddenCharacters = new List<RocketChair3D>();
        private readonly List<RocketChair3D> _posedChairs = new List<RocketChair3D>();
        private Transform _stageRoot;
        private ZodiacCharacter3DBuilder _charBuilder;

        /// <summary>When > 0, allows deterministic EditMode frame-by-frame stepping for MP4 demo recording.</summary>
        public static float OverrideDeltaTime = -1f;
        private static float Dt => OverrideDeltaTime > 0f ? OverrideDeltaTime : Time.deltaTime;

        // ============================================================
        // NATURAL MOTION CURVES & ARTICULATED PLUSH POSE HELPERS
        // ============================================================
        private static float EaseInOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f;
        }

        private static float EaseOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }

        private static float EaseOutBack(float t, float overshoot = 1.70158f)
        {
            t = Mathf.Clamp01(t);
            float c3 = overshoot + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + overshoot * u * u;
        }

        private static float EaseOutBounce(float t)
        {
            t = Mathf.Clamp01(t);
            const float n1 = 7.5625f;
            const float d1 = 2.75f;
            if (t < 1f / d1) return n1 * t * t;
            if (t < 2f / d1) { t -= 1.5f / d1; return n1 * t * t + 0.75f; }
            if (t < 2.5f / d1) { t -= 2.25f / d1; return n1 * t * t + 0.9375f; }
            t -= 2.625f / d1;
            return n1 * t * t + 0.984375f;
        }

        private static Vector3 OrganicCamDrift(float t, float amp = 0.032f)
        {
            return new Vector3(
                Mathf.Sin(t * 1.35f) * amp,
                Mathf.Cos(t * 1.05f + 0.6f) * amp * 0.75f,
                Mathf.Sin(t * 0.85f + 1.4f) * amp * 0.5f);
        }

        private void SetChairPose(RocketChair3D chair, ZodiacPose pose, float intensity = 1f, bool resetTime = false)
        {
            if (chair == null) return;
            if (!_posedChairs.Contains(chair)) _posedChairs.Add(chair);
            chair.SetPoseOverride(pose, intensity, resetTime);
            if (OverrideDeltaTime > 0f) chair.StepPlushAnimator(Dt);
        }

        private void StepPosedChairs()
        {
            if (OverrideDeltaTime <= 0f) return;
            for (int i = 0; i < _posedChairs.Count; i++)
                if (_posedChairs[i] != null) _posedChairs[i].StepPlushAnimator(Dt);
        }

        private void ClearAllChairPoses()
        {
            for (int i = 0; i < _posedChairs.Count; i++)
                if (_posedChairs[i] != null) _posedChairs[i].ClearPoseOverride();
            _posedChairs.Clear();
        }

        private static Vector3 GetHandWorldPos(RocketChair3D chair, bool rightHand, Vector3 fallback)
        {
            if (chair != null && chair.PlushAnimator != null)
            {
                Transform m = rightHand ? chair.PlushAnimator.RightHandMount : chair.PlushAnimator.LeftHandMount;
                if (m != null) return m.position;
            }
            return fallback;
        }

        private static Quaternion GetHandWorldRot(RocketChair3D chair, bool rightHand, Quaternion fallback)
        {
            if (chair != null && chair.PlushAnimator != null)
            {
                Transform m = rightHand ? chair.PlushAnimator.RightHandMount : chair.PlushAnimator.LeftHandMount;
                if (m != null) return m.rotation;
            }
            return fallback;
        }

        private IEnumerator WaitSec(float sec)
        {
            float el = 0f;
            while (el < sec)
            {
                StepPosedChairs();
                el += Dt;
                yield return null;
            }
        }

        public bool IsPlaying => _active != null;

        public IEnumerator CreateEventEnumerator(
            RocketAnimEvent ev,
            RocketChair3D actorChair,
            RocketChair3D targetChair,
            RocketChair3D[] extraChairs,
            Camera mainCam,
            Vector3 deckPos,
            RocketAudioManager audio,
            Transform stageRoot = null)
        {
            EnsureInit();
            ClearVfx();
            _cam = mainCam != null ? mainCam : Camera.main;
            _stageRoot = stageRoot;
            return PlayEventRoutine(ev, actorChair, targetChair, extraChairs ?? Array.Empty<RocketChair3D>(), deckPos, audio, null);
        }

        private void Awake() => EnsureInit();

        public void EnsureInit()
        {
            if (_litShader == null) _litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (_unlitShader == null) _unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? _litShader;
            if (_vfxRoot == null)
            {
                _vfxRoot = new GameObject("CardVfxRoot_v2").transform;
                _vfxRoot.SetParent(transform, false);
            }
        }

        public void PlayEvent(
            RocketAnimEvent ev,
            RocketChair3D actorChair,
            RocketChair3D targetChair,
            RocketChair3D[] extraChairs,
            Camera mainCam,
            Vector3 deckPos,
            RocketAudioManager audio,
            Action onComplete = null,
            Transform stageRoot = null)
        {
            EnsureInit();
            ClearVfx();
            _cam = mainCam != null ? mainCam : Camera.main;
            _stageRoot = stageRoot;
            _active = StartCoroutine(PlayEventRoutine(ev, actorChair, targetChair, extraChairs ?? Array.Empty<RocketChair3D>(), deckPos, audio, onComplete));
        }

        /// <summary>Deterministic static visual snapshot for Editor verification renders.</summary>
        public void ShowInstantPreview(
            RocketCardType type,
            RocketChair3D actorChair,
            RocketChair3D targetChair,
            Vector3 deckPos)
        {
            EnsureInit();
            ClearVfx();
            Transform r = new GameObject("Preview_" + type).transform;
            r.SetParent(_vfxRoot, false);
            Vector3 aPos = actorChair != null ? actorChair.transform.position : new Vector3(0f, 0f, -3.55f);
            Vector3 aFwd = actorChair != null ? actorChair.transform.forward : Vector3.forward;
            Vector3 tPos = targetChair != null ? targetChair.transform.position : new Vector3(-5f, 0f, -0.15f);
            Vector3 tFwd = targetChair != null ? targetChair.transform.forward : Vector3.right;

            switch (type)
            {
                case RocketCardType.TamXaPhong:
                    BuildFrostedShowerBooth(r, aPos - aFwd * 1.05f + (actorChair != null ? actorChair.transform.right : Vector3.right) * 1.25f, Quaternion.LookRotation(aFwd));
                    SpawnSoapBubbles(r, aPos + Vector3.up * 1.5f, 16, 1.3f);
                    break;
                case RocketCardType.QuatGio:
                    BuildVintageStandingFan(r, tPos - tFwd * 1.95f, Quaternion.LookRotation(tFwd));
                    SpawnFireFlare(r, tPos - tFwd * 0.90f + Vector3.up * 1.3f, 1.4f);
                    break;
                case RocketCardType.ThienNhan:
                    BuildMechanicalSkyEye(r, deckPos + Vector3.up * 4.6f, deckPos);
                    break;
                case RocketCardType.TietLoCoDuyen:
                    BuildOngBut(r, aPos + Vector3.right * 1.65f, Quaternion.LookRotation(aFwd));
                    for (int i = 0; i < 3; i++)
                        CreateBox(r, "FloatCard_" + i, deckPos + new Vector3((i - 1) * 0.85f, 1.45f, 0f), new Vector3(0.65f, 0.05f, 0.95f), new Color(1f, 0.90f, 0.45f), true);
                    break;
                case RocketCardType.HoiChieuTroiMua:
                    BuildUmbrella(r, aPos + Vector3.up * 2.55f, new Color(0.24f, 0.68f, 0.96f));
                    BuildUmbrella(r, tPos + Vector3.up * 2.55f, new Color(0.95f, 0.36f, 0.32f));
                    BuildLightningBolt(r, tPos + Vector3.up * 8.5f, tPos + Vector3.up * 2.4f);
                    break;
                case RocketCardType.DoDau:
                    GameObject can = CreateOilCan(r, tPos + Vector3.up * 2.35f);
                    can.transform.rotation = Quaternion.Euler(0f, 0f, -62f);
                    SpawnBurst(r, tPos + Vector3.up * 1.25f, new Color(0.16f, 0.10f, 0.05f), 12, 0.9f, unlit: false);
                    break;
                default:
                    SpawnBurst(r, deckPos + Vector3.up * 1.2f, RocketCardCatalog.GroupColor(type), 14, 1.2f, unlit: true);
                    break;
            }
        }

        private IEnumerator PlayEventRoutine(
            RocketAnimEvent ev,
            RocketChair3D actorChair,
            RocketChair3D targetChair,
            RocketChair3D[] extraChairs,
            Vector3 deckPos,
            RocketAudioManager audio,
            Action onComplete)
        {
            Transform r = new GameObject($"Vfx_{(RocketAnimEventKind)ev.Kind}_{(RocketCardType)ev.CardType}").transform;
            r.SetParent(_vfxRoot, false);

            RocketAnimEventKind kind = (RocketAnimEventKind)ev.Kind;
            RocketCardType cardType = (RocketCardType)ev.CardType;
            bool isCounterSwap = kind == RocketAnimEventKind.CounterSwapAttack;

            // Default world anchor positions
            Vector3 aPos = actorChair != null ? actorChair.transform.position : new Vector3(0f, 0f, -4.25f);
            Vector3 tPos = targetChair != null ? targetChair.transform.position : aPos;

            // Smart 3rd-person reaction pullback when using Chest-Mounted POV camera:
            // If an animation happens ON the player whose chest the camera is currently mounted on
            // (or across all 4 chairs like RainLightningStrike), smoothly swing out so you see yourself clearly!
            bool autoPulledBack = false;
            yield return TryPullbackForChestPov(kind, cardType, actorChair, targetChair, () => autoPulledBack = true);

            // 1. Handle special world/event kinds first
            if (kind == RocketAnimEventKind.DeckRefillTrapdoor)
            {
                yield return AnimDeckRefillTrapdoor(r, deckPos, audio);
            }
            else if (kind == RocketAnimEventKind.DotLuaIgnite)
            {
                yield return AnimDotLuaBehindRocket(r, targetChair ?? actorChair, audio);
            }
            else if (kind == RocketAnimEventKind.DoDauPour)
            {
                yield return AnimDoDauPour(r, targetChair ?? actorChair, audio);
            }
            else if (kind == RocketAnimEventKind.CancelMeme)
            {
                yield return AnimCancelMeme(r, actorChair, ev.CardVariant, audio);
            }
            else if (kind == RocketAnimEventKind.RainLightningStrike)
            {
                yield return AnimRainLightningStrike(r, extraChairs, targetChair, audio);
            }
            else if (kind == RocketAnimEventKind.ElectricShockStart || kind == RocketAnimEventKind.ElectricShockTick)
            {
                yield return AnimElectricShock(r, actorChair, targetChair, isCounterSwap, kind == RocketAnimEventKind.ElectricShockTick, audio);
            }
            else if (kind == RocketAnimEventKind.CounterSwapAttack)
            {
                if (cardType == RocketCardType.NiemVuiNhanDoi)
                    yield return AnimNiemVuiNhanDoi(r, actorChair, targetChair, true, Mathf.Max(2, ev.CountValue), audio);
                else if (cardType == RocketCardType.PhatSungBatNgo)
                    yield return AnimPhatSungBatNgo(r, actorChair, targetChair, true, Mathf.Max(2, ev.CountValue), deckPos, audio);
                else
                    yield return AnimElectricShock(r, actorChair, targetChair, true, false, audio);
            }
            else if (kind == RocketAnimEventKind.CardDraw)
            {
                if (audio != null) audio.PlayDraw();
                GameObject drawnCard = CreateBox(r, "DrawCard", deckPos + Vector3.up * 0.25f, new Vector3(0.65f, 0.05f, 0.95f), new Color(0.96f, 0.90f, 0.72f), true);
                yield return ArcMove(drawnCard, deckPos + Vector3.up * 0.25f, aPos + Vector3.up * 1.25f, 1.15f, 0.30f);
            }
            else
            {
                // Standard RocketAnimEventKind.CardEffect dispatch for all 22 cards!
                switch (cardType)
                {
                    case RocketCardType.TamXaPhong:
                        yield return AnimTamXaPhong(r, actorChair, audio);
                        break;
                    case RocketCardType.QuatGio:
                        yield return AnimQuatGio(r, actorChair, extraChairs.Length > 0 ? extraChairs : (targetChair != null ? new[] { targetChair } : Array.Empty<RocketChair3D>()), audio);
                        break;
                    case RocketCardType.DapLua:
                        yield return AnimDapLua(r, actorChair, audio);
                        break;
                    case RocketCardType.NiemVuiNhanDoi:
                        yield return AnimNiemVuiNhanDoi(r, actorChair, targetChair, false, Mathf.Max(2, ev.CountValue), audio);
                        break;
                    case RocketCardType.PhatSungBatNgo:
                        yield return AnimPhatSungBatNgo(r, actorChair, targetChair, false, Mathf.Max(2, ev.CountValue), deckPos, audio);
                        break;
                    case RocketCardType.AiBietGiDau:
                        yield return AnimAiBietGiDau(r, actorChair, ev.RandomVariant, audio);
                        break;
                    case RocketCardType.DaoChieu:
                        yield return AnimDaoChieu(r, deckPos, audio);
                        break;
                    case RocketCardType.XaoTronTuongLai:
                        yield return AnimXaoTronTuongLai(r, deckPos, audio);
                        break;
                    case RocketCardType.MoKimDayBe:
                        yield return AnimMoKimDayBe(r, actorChair, deckPos, audio);
                        break;
                    case RocketCardType.AnMay:
                        yield return AnimAnMay(r, actorChair, targetChair, ev.CountValue, audio);
                        break;
                    case RocketCardType.NhamMatChonBua:
                        yield return AnimNhamMatChonBua(r, actorChair, targetChair, ev.CountValue, audio);
                        break;
                    case RocketCardType.MuonTho:
                        yield return AnimMuonTho(r, actorChair, targetChair, ev.CountValue, audio);
                        break;
                    case RocketCardType.ThienNhan:
                        yield return AnimThienNhan(r, deckPos, audio);
                        break;
                    case RocketCardType.TietLoCoDuyen:
                        yield return AnimTietLoCoDuyen(r, actorChair, deckPos, audio);
                        break;
                    case RocketCardType.ChonVuiKhoBau:
                        yield return AnimChonVuiKhoBau(r, actorChair, deckPos, audio);
                        break;
                    default:
                        if (audio != null) audio.PlayCardSfx(cardType, ev.CardVariant, ev.RandomVariant);
                        yield return ExpandBurst(r, Vector3.Lerp(aPos, tPos, 0.5f) + Vector3.up * 1.4f, RocketCardCatalog.GroupColor(cardType, ev.CardVariant), 14, 1.4f, 0.45f);
                        break;
                }
            }

            if (autoPulledBack)
                yield return EaseCameraBack(0.32f);

            RestoreAllModifiedState();
            ClearChildren();
            _active = null;
            onComplete?.Invoke();
        }

        private IEnumerator TryPullbackForChestPov(
            RocketAnimEventKind kind, RocketCardType cardType,
            RocketChair3D actorChair, RocketChair3D targetChair, Action onPulled)
        {
            if (_cam == null) yield break;

            // Events that already orchestrate their own full camera movement stay untouched
            if (kind == RocketAnimEventKind.DotLuaIgnite ||
                kind == RocketAnimEventKind.DoDauPour ||
                kind == RocketAnimEventKind.CancelMeme ||
                kind == RocketAnimEventKind.ElectricShockStart ||
                kind == RocketAnimEventKind.ElectricShockTick ||
                kind == RocketAnimEventKind.RainLightningStrike ||
                kind == RocketAnimEventKind.DeckRefillTrapdoor ||
                kind == RocketAnimEventKind.CardDraw) yield break;
            if (kind == RocketAnimEventKind.CardEffect &&
                (cardType == RocketCardType.QuatGio || cardType == RocketCardType.DapLua ||
                 cardType == RocketCardType.DaoChieu || cardType == RocketCardType.PhatSungBatNgo ||
                 cardType == RocketCardType.NiemVuiNhanDoi || cardType == RocketCardType.AiBietGiDau ||
                 cardType == RocketCardType.MuonTho || cardType == RocketCardType.XaoTronTuongLai ||
                 cardType == RocketCardType.ThienNhan || cardType == RocketCardType.TietLoCoDuyen ||
                 cardType == RocketCardType.ChonVuiKhoBau || cardType == RocketCardType.MoKimDayBe)) yield break;

            // Rain & Lightning involves ALL 4 chairs (including our own!) -> pull out to scenic wide arena view
            if (kind == RocketAnimEventKind.RainLightningStrike)
            {
                SaveCamera();
                onPulled?.Invoke();
                Vector3 widePos = new Vector3(0f, 6.2f, -10.8f);
                Quaternion wideRot = Quaternion.LookRotation((new Vector3(0f, 1.25f, 0.2f) - widePos).normalized);
                yield return GlideCameraTo(widePos, wideRot, 48f, 0.28f);
                yield break;
            }

            // Pick the primary chair to observe
            RocketChair3D focus = targetChair ?? actorChair;
            if (kind == RocketAnimEventKind.CancelMeme ||
                (kind == RocketAnimEventKind.CardEffect &&
                 (cardType == RocketCardType.TamXaPhong || cardType == RocketCardType.AiBietGiDau)))
            {
                focus = actorChair ?? targetChair;
            }
            if (focus == null) yield break;

            Vector3 toFocus = focus.transform.position - _cam.transform.position;
            float flatDist = new Vector2(toFocus.x, toFocus.z).magnitude;
            float fwdDot = Vector3.Dot(toFocus.normalized, _cam.transform.forward);

            // If focus chair is behind or right under the chest camera, swing out to a crisp 3/4 reaction view!
            if (flatDist < 2.6f || fwdDot < 0.35f)
            {
                SaveCamera();
                onPulled?.Invoke();
                Vector3 fp = focus.transform.position;
                Vector3 ff = focus.transform.forward;
                Vector3 fr = focus.transform.right;
                Vector3 reactPos = fp + ff * 4.55f + fr * 1.45f + Vector3.up * 2.35f;
                Quaternion reactRot = Quaternion.LookRotation((fp + Vector3.up * 1.35f - reactPos).normalized);
                yield return GlideCameraTo(reactPos, reactRot, 46f, 0.26f);
            }
        }

        private IEnumerator GlideCameraTo(Vector3 targetPos, Quaternion targetRot, float targetFov, float dur)
        {
            if (_cam == null) yield break;
            Vector3 startPos = _cam.transform.position;
            Quaternion startRot = _cam.transform.rotation;
            float startFov = _cam.fieldOfView;
            float arcLift = Mathf.Min(0.45f, Vector3.Distance(startPos, targetPos) * 0.045f);
            float el = 0f;
            while (el < dur)
            {
                float u = Mathf.Clamp01(el / dur);
                float s = EaseInOutCubic(u);
                Vector3 pos = Vector3.Lerp(startPos, targetPos, s) + Vector3.up * (Mathf.Sin(u * Mathf.PI) * arcLift);
                _cam.transform.position = pos;
                _cam.transform.rotation = Quaternion.Slerp(startRot, targetRot, s);
                _cam.fieldOfView = Mathf.Lerp(startFov, targetFov, s);
                StepPosedChairs();
                el += Dt;
                yield return null;
            }
            _cam.transform.position = targetPos;
            _cam.transform.rotation = targetRot;
            _cam.fieldOfView = targetFov;
        }

        // ============================================================
        // 1. ĐỐT LỬA — Camera swings behind chair to show rocket + fuse cord igniting!
        // ============================================================
        private IEnumerator AnimDotLuaBehindRocket(Transform r, RocketChair3D chair, RocketAudioManager audio)
        {
            if (chair == null) yield break;
            SaveCamera();
            Vector3 backDir = -chair.transform.forward;
            Vector3 rocketFocus = chair.transform.position + backDir * 0.72f + Vector3.up * 1.15f;
            Vector3 camTargetPos = chair.transform.position + backDir * 3.75f + chair.transform.right * 1.15f + Vector3.up * 2.05f;

            // Smooth swing to back of rocket chair (0.62s)
            SetChairPose(chair, ZodiacPose.PanicFuse2, 1f, true);
            if (audio != null) audio.PlayMicro("lighter_flick", 0.90f);
            float el = 0f;
            while (el < 0.62f)
            {
                float u = EaseInOutCubic(el / 0.62f);
                if (_cam != null)
                {
                    _cam.transform.position = Vector3.Lerp(_savedCamPos, camTargetPos, u);
                    _cam.transform.rotation = Quaternion.Slerp(_savedCamRot, Quaternion.LookRotation(rocketFocus - camTargetPos), u);
                    _cam.fieldOfView = Mathf.Lerp(_savedCamFov, 38f, u);
                }
                StepPosedChairs();
                el += Dt;
                yield return null;
            }

            if (audio != null) audio.Play("fuse_ignite", 1.0f);
            chair.TriggerSquash(0.14f);

            // Dramatic flare along fuse tip & rocket back (1.35s)
            Vector3 sparkPos = chair.FuseTipWorldPosition;
            GameObject flash = CreateSphere(r, "IgniteFlash", sparkPos, Vector3.one * 0.55f, new Color(1f, 0.86f, 0.25f), true);
            GameObject[] sparks = new GameObject[12];
            Vector3[] dirs = new Vector3[12];
            for (int i = 0; i < 12; i++)
            {
                float a = (i / 12f) * Mathf.PI * 2f;
                dirs[i] = new Vector3(Mathf.Cos(a), 0.35f + (i % 3) * 0.35f, Mathf.Sin(a)).normalized;
                sparks[i] = CreateSphere(r, "Spk_" + i, sparkPos, Vector3.one * 0.16f,
                    i % 2 == 0 ? new Color(1f, 0.42f, 0.08f) : new Color(1f, 0.94f, 0.35f), true);
            }

            el = 0f;
            while (el < 1.35f)
            {
                float u = el / 1.35f;
                if (flash != null) flash.transform.localScale = Vector3.one * (0.42f + Mathf.Sin(el * 36f) * 0.22f);
                for (int i = 0; i < 12; i++)
                {
                    float pu = (u * 2.6f + i * 0.08f) % 1f;
                    sparks[i].transform.position = sparkPos + dirs[i] * (pu * 1.15f) + Vector3.down * (pu * pu * 0.4f);
                    sparks[i].transform.localScale = Vector3.one * Mathf.Lerp(0.18f, 0.03f, pu);
                }
                el += Dt;
                StepPosedChairs();
                if (_cam != null) _cam.transform.position = camTargetPos + OrganicCamDrift(el, 0.025f);
                yield return null;
            }

            // Smooth return to main camera (0.55s)
            el = 0f;
            while (el < 0.55f)
            {
                float u = EaseInOutCubic(el / 0.55f);
                if (_cam != null)
                {
                    _cam.transform.position = Vector3.Lerp(camTargetPos, _savedCamPos, u);
                    _cam.transform.rotation = Quaternion.Slerp(Quaternion.LookRotation(rocketFocus - camTargetPos), _savedCamRot, u);
                    _cam.fieldOfView = Mathf.Lerp(38f, _savedCamFov, u);
                }
                el += Dt;
                yield return null;
            }
        }

        // ============================================================
        // 2. ĐỔ DẦU — 3/4 close-up: Vintage red-gold oil jug drops in, pours a continuous glossy dark-amber
        //             oil stream soaking chair & rocket with physics oil splashes & expanding floor oil slick!
        // ============================================================
        private IEnumerator AnimDoDauPour(Transform r, RocketChair3D chair, RocketAudioManager audio)
        {
            if (chair == null) yield break;
            SaveCamera();
            Vector3 p = chair.transform.position;
            Vector3 fwd = chair.transform.forward;
            Vector3 right = chair.transform.right;
            Quaternion chairRot = chair.transform.rotation;

            // Unobstructed 3/4 view framing character, rocket pack & pouring oil jug!
            Vector3 heroFocus = p - fwd * 0.25f + Vector3.up * 1.60f;
            Vector3 refCam = _cam != null ? _cam.transform.position : (p + right * 4.5f + fwd * 2.5f + Vector3.up * 2.5f);
            float sideSign = Vector3.Dot(refCam - p, right) >= 0f ? 1f : -1f;
            Vector3 heroCamPos = p + right * (sideSign * 4.45f) + fwd * 2.45f + Vector3.up * 2.45f;
            Quaternion heroCamRot = Quaternion.LookRotation((heroFocus - heroCamPos).normalized);

            Vector3 canTop = p - fwd * 0.22f + right * 0.35f + Vector3.up * 5.0f;
            Vector3 canHover = p - fwd * 0.22f + right * 0.35f + Vector3.up * 2.75f;
            GameObject can = CreateOilCan(r, canTop);
            can.transform.rotation = chairRot;

            Vector3 camStartPos = _cam != null ? _cam.transform.position : heroCamPos;
            Quaternion camStartRot = _cam != null ? _cam.transform.rotation : heroCamRot;
            float camStartFov = _cam != null ? _cam.fieldOfView : 64f;

            float el = 0f;
            while (el < 0.50f)
            {
                float u = Mathf.Clamp01(el / 0.50f);
                float s = EaseInOutCubic(u);
                float drop = EaseOutBounce(u);
                can.transform.position = Vector3.Lerp(canTop, canHover, drop);
                can.transform.rotation = chairRot * Quaternion.Euler(0f, 0f, Mathf.Sin(u * Mathf.PI * 2f) * 8f * (1f - u));
                if (_cam != null)
                {
                    _cam.transform.position = Vector3.Lerp(camStartPos, heroCamPos, s);
                    _cam.transform.rotation = Quaternion.Slerp(camStartRot, heroCamRot, s);
                    _cam.fieldOfView = Mathf.Lerp(camStartFov, 45f, s);
                }
                StepPosedChairs();
                el += Dt;
                yield return null;
            }

            if (audio != null) audio.Play("oil_pour", 1.0f);
            SetChairPose(chair, ZodiacPose.WetShiver, 1f, true);
            chair.TriggerSquash(-0.14f);
            GameObject pop = SpawnWorldPopText(r, "ĐỔ DẦU!", p + Vector3.up * 2.85f, new Color(1f, 0.72f, 0.22f));

            // Continuous glossy dark-amber oil stream + expanding glossy floor oil slick + physics oil droplets!
            Color oilDark = new Color(0.14f, 0.08f, 0.03f, 0.90f);
            Color oilSheen = new Color(0.45f, 0.26f, 0.08f, 0.78f);
            GameObject oilStream = CreateGlassCylinder(r, "OilStream", canHover + Vector3.down * 1.05f - right * 0.32f,
                new Vector3(0.16f, 1.05f, 0.16f), oilDark);
            GameObject oilCore = CreateGlassCylinder(r, "OilCore", canHover + Vector3.down * 1.05f - right * 0.32f,
                new Vector3(0.08f, 1.04f, 0.08f), oilSheen);
            GameObject oilPuddle = CreateGlassCylinder(r, "OilSlickFloor", new Vector3(p.x, 0.035f, p.z) - fwd * 0.22f,
                new Vector3(0.25f, 0.015f, 0.25f), oilDark);

            var splashes = new List<(Transform tr, Vector3 orig, Vector3 vel, float delay, float life)>();
            for (int i = 0; i < 18; i++)
            {
                float a = (i / 18f) * Mathf.PI * 2f;
                Vector3 orig = p - fwd * (i % 2 == 0 ? 0.65f : 0.0f) + Vector3.up * 1.65f;
                GameObject d = CreateSphere(r, "OilDrop_" + i, orig, new Vector3(0.11f, 0.16f, 0.11f), new Color(0.16f, 0.09f, 0.04f), false);
                d.SetActive(false);
                splashes.Add((d.transform, orig, new Vector3(Mathf.Cos(a) * (1.0f + (i % 3) * 0.35f), 1.15f + (i % 3) * 0.35f, Mathf.Sin(a) * (1.0f + (i % 3) * 0.35f)), (i % 6) * 0.16f, 0.56f));
            }

            float pourDur = 1.38f;
            el = 0f;
            while (el < pourDur)
            {
                float u = Mathf.Clamp01(el / pourDur);
                float tilt = Mathf.Lerp(0f, 82f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u * 2.1f)));
                can.transform.rotation = chairRot * Quaternion.Euler(0f, 0f, tilt);

                float flow = Mathf.Sin(Mathf.Clamp01((u - 0.06f) / 0.88f) * Mathf.PI);
                float pulse = 1f + Mathf.Sin(el * 28f) * 0.14f;
                oilStream.SetActive(flow > 0.04f);
                oilCore.SetActive(flow > 0.04f);
                oilStream.transform.localScale = new Vector3(0.17f * flow * pulse, 1.05f * Mathf.Clamp01(flow * 1.4f), 0.17f * flow * pulse);
                oilCore.transform.localScale = new Vector3(0.08f * flow, 1.04f * Mathf.Clamp01(flow * 1.4f), 0.08f * flow);

                float pudSc = Mathf.SmoothStep(0.3f, 2.35f, Mathf.Clamp01((u - 0.15f) / 0.72f));
                oilPuddle.transform.localScale = new Vector3(pudSc, 0.015f, pudSc);
                UpdatePhysicsDroplets(splashes, el, -10.5f);
                if (_cam != null) _cam.transform.position = heroCamPos + OrganicCamDrift(el, 0.028f);
                if (u > 0.85f)
                {
                    float outU = (u - 0.85f) / 0.15f;
                    can.transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.02f, EaseInOutCubic(outU));
                }
                StepPosedChairs();
                el += Dt;
                yield return null;
            }
            DestroyObj(oilStream);
            DestroyObj(oilCore);
            DestroyObj(pop);
            foreach (var sp in splashes) if (sp.tr != null) DestroyObj(sp.tr.gameObject);
            yield return EaseCameraBack(0.34f);
        }

        // ============================================================
        // 3. TẮM XÀ PHÒNG — Portable frosted-glass shower booth slams "RẦM", 3s scrubbing silhouette + water spray, exits with bubbles!
        // ============================================================
        private IEnumerator AnimTamXaPhong(Transform r, RocketChair3D chair, RocketAudioManager audio)
        {
            if (chair == null) yield break;
            Vector3 basePos = chair.transform.position;
            Vector3 backPos = basePos - chair.transform.forward * 1.05f + chair.transform.right * 1.25f;
            Quaternion rot = Quaternion.LookRotation(chair.transform.forward);

            // Drop portable frosted-glass booth from sky -> SLAM "RẦM!" with natural gravity bounce & squash!
            Transform booth = BuildFrostedShowerBooth(r, backPos + Vector3.up * 7.5f, rot);
            float el = 0f;
            while (el < 0.42f)
            {
                float u = Mathf.Clamp01(el / 0.42f);
                booth.position = Vector3.Lerp(backPos + Vector3.up * 7.5f, backPos, EaseOutBounce(u));
                float sq = u > 0.35f ? Mathf.Sin(Mathf.Clamp01((u - 0.35f) / 0.3f) * Mathf.PI) * 0.10f : 0f;
                booth.localScale = new Vector3(1f + sq, 1f - sq, 1f + sq);
                StepPosedChairs();
                el += Dt;
                yield return null;
            }
            booth.position = backPos;
            booth.localScale = Vector3.one;
            if (audio != null) audio.Play("booth_slam", 1.0f);
            SpawnBurst(r, backPos + Vector3.up * 0.2f, new Color(0.86f, 0.88f, 0.90f), 10, 1.3f, unlit: false);
            yield return WaitSec(0.18f);

            // Character steps inside frosted booth + glass door slides shut!
            if (audio != null) audio.PlayMicro("door_creak_close", 0.88f);
            HideCharacter(chair);
            Transform sil = booth.Find("ScrubSilhouette");
            Transform spray = booth.Find("WaterSpray");
            if (sil != null) sil.gameObject.SetActive(true);
            if (spray != null) spray.gameObject.SetActive(true);

            if (audio != null) audio.Play("shower_bubbles", 0.95f);

            // ~2.6s scrubbing silhouette + pulsing showerhead spray visible through frosted glass!
            el = 0f;
            while (el < 2.55f)
            {
                if (sil != null)
                {
                    sil.localPosition = new Vector3(Mathf.Sin(el * 11f) * 0.18f, 0.92f + Mathf.Abs(Mathf.Sin(el * 8f)) * 0.12f, 0f);
                    sil.localRotation = Quaternion.Euler(0f, Mathf.Sin(el * 6f) * 28f, Mathf.Sin(el * 14f) * 12f);
                }
                if (spray != null)
                {
                    spray.localScale = new Vector3(1f, 0.85f + Mathf.Abs(Mathf.Sin(el * 24f)) * 0.3f, 1f);
                    spray.Rotate(0f, Dt * 220f, 0f);
                }
                if (Mathf.FloorToInt(el * 10f) % 3 == 0)
                    CreateSphere(r, "SteamBub", backPos + new Vector3(Mathf.Sin(el * 9f) * 0.55f, 2.45f + (el % 0.6f), Mathf.Cos(el * 7f) * 0.55f),
                        Vector3.one * 0.18f, new Color(0.82f, 0.95f, 1f), true);
                el += Dt;
                yield return null;
            }

            // Door opens + character emerges sparkling clean covered in floating popping soap bubbles!
            RestoreHiddenCharacters();
            SetChairPose(chair, ZodiacPose.HappyJump, 1f, true);
            chair.TriggerSquash(0.18f);
            if (audio != null)
            {
                audio.PlayMicro("door_creak_close", 0.82f, 1.15f);
                audio.Play("soap_bubble_pop", 0.95f);
            }
            if (sil != null) sil.gameObject.SetActive(false);
            if (spray != null) spray.gameObject.SetActive(false);
            Transform bubbles = new GameObject("SoapBubbles").transform;
            bubbles.SetParent(r, false);
            SpawnSoapBubbles(bubbles, basePos + Vector3.up * 1.1f, 18, 1.15f);

            el = 0f;
            while (el < 1.15f)
            {
                float u = el / 1.15f;
                booth.position = Vector3.Lerp(backPos, backPos + Vector3.up * 7.5f, Mathf.Clamp01((u - 0.35f) / 0.65f) * Mathf.Clamp01((u - 0.35f) / 0.65f));
                bubbles.position = Vector3.up * (u * 1.05f);
                bubbles.Rotate(0f, Dt * 60f, 0f);
                el += Dt;
                yield return null;
            }
        }

        // ============================================================
        // 4. QUẠT GIÓ — Actual Zodiac character runs behind EACH burning chair,
        //    pulls detailed vintage Vietnamese standing fan from glowing Doraemon 4D belly pocket,
        //    clicks red button "CẠCH!", fan sputters & rattles violently with wind vortex,
        //    rocket erupts into multi-layered roaring jet inferno + firelight + camera shake!
        // ============================================================
        private IEnumerator AnimQuatGio(Transform r, RocketChair3D actorChair, RocketChair3D[] burningChairs, RocketAudioManager audio)
        {
            if (burningChairs == null || burningChairs.Length == 0)
            {
                if (audio != null) audio.Play("fan_rattle_start", 0.9f);
                if (actorChair != null)
                {
                    Vector3 fPos = actorChair.transform.position + actorChair.transform.forward * 1.45f;
                    BuildVintageStandingFan(r, fPos, actorChair.transform.rotation);
                    SpawnWorldPopText(r, "KHÔNG CÓ AI CHÁY!", fPos + Vector3.up * 2.2f, new Color(0.75f, 0.90f, 1f));
                }
                yield return WaitSec(1.1f);
                yield break;
            }

            SaveCamera();
            if (_charBuilder == null) _charBuilder = new ZodiacCharacter3DBuilder();

            var validChairs = new List<RocketChair3D>();
            for (int i = 0; i < burningChairs.Length; i++)
                if (burningChairs[i] != null) validChairs.Add(burningChairs[i]);
            if (validChairs.Count == 0) yield break;

            // Spawn actual 3D clone of actor Zodiac character so the real animal runs behind each burning chair!
            Vector3 homeSeatPos = actorChair != null ? actorChair.transform.position : new Vector3(0f, 0f, -3.55f);
            Vector3 homeFloorPos = new Vector3(homeSeatPos.x, 0f, homeSeatPos.z) + (actorChair != null ? actorChair.transform.right * 0.95f : Vector3.right);
            int actorZodiac = actorChair != null ? actorChair.ZodiacId : 3;

            Transform runnerRoot = new GameObject("QuatGioActorRunner").transform;
            runnerRoot.SetParent(r, false);
            runnerRoot.position = homeFloorPos;
            GameObject runnerVisual = _charBuilder.BuildCharacter(actorZodiac, runnerRoot);
            runnerVisual.transform.localPosition = Vector3.zero;
            runnerVisual.transform.localScale = Vector3.one * 0.92f;
            ZodiacPlushAnimator runnerAnim = runnerVisual.GetComponent<ZodiacPlushAnimator>();
            if (actorChair != null) HideCharacter(actorChair);

            var fans = new List<Transform>();
            var blades = new List<Transform>();
            var blurDiscs = new List<GameObject>();
            var cages = new List<Transform>();
            var poles = new List<Transform>();
            var redBtns = new List<Transform>();
            var fanLabels = new List<GameObject>();

            // Phase 1 & 2: Actor hops behind EACH burning chair & pulls a vintage standing fan from Doraemon belly pocket!
            for (int i = 0; i < validChairs.Count; i++)
            {
                RocketChair3D bc = validChairs[i];
                Vector3 chairPos = bc.transform.position;
                Vector3 chairFwd = bc.transform.forward;
                Vector3 chairRight = bc.transform.right;
                Vector3 fanSpot = chairPos - chairFwd * 2.15f;
                Vector3 standSpot = fanSpot - chairFwd * 0.65f + chairRight * 0.45f;
                Quaternion faceRocket = Quaternion.LookRotation(chairFwd);

                // Smooth camera frame toward this burning chair from the viewer's own side!
                ComputeViewerSideCam(chairPos - chairFwd * 1.15f + Vector3.up * 1.35f, 6.2f, 3.35f, out Vector3 targetCamPos, out Quaternion targetCamRot);
                Vector3 startCamPos = _cam != null ? _cam.transform.position : Vector3.zero;
                Quaternion startCamRot = _cam != null ? _cam.transform.rotation : Quaternion.identity;

                // Scurry / waddle with lively articulated plush arm-and-leg running strides around the table!
                if (audio != null) audio.PlayMicro("cartoon_run", 0.72f, 1.05f + i * 0.08f);
                if (runnerAnim != null) { runnerAnim.SetPose(ZodiacPose.Running, 1f, true); runnerAnim.TriggerSquashImpulse(-0.14f); }
                Vector3 runFrom = runnerRoot.position;
                Vector3 midPt = (runFrom + standSpot) * 0.5f;
                if (new Vector2(midPt.x, midPt.z).magnitude < 3.6f)
                    midPt = new Vector3(midPt.x, 0f, midPt.z).normalized * 4.4f;
                midPt.y = 0f;

                float runDur = 0.60f;
                float el = 0f;
                int lastDustStep = -1;
                while (el < runDur)
                {
                    float u = Mathf.Clamp01(el / runDur);
                    float s = EaseInOutCubic(u);
                    // Quadratic Bezier path around the table
                    Vector3 p = (1f - s) * (1f - s) * runFrom + 2f * (1f - s) * s * midPt + s * s * standSpot;
                    Vector3 tan = 2f * (1f - s) * (midPt - runFrom) + 2f * s * (standSpot - midPt);
                    p.y = Mathf.Abs(Mathf.Sin(u * Mathf.PI * 4f)) * 0.24f;
                    runnerRoot.position = p;
                    if (tan.sqrMagnitude > 0.001f)
                    {
                        Quaternion targetHeading = Quaternion.LookRotation(new Vector3(tan.x, 0f, tan.z).normalized);
                        runnerRoot.rotation = Quaternion.Slerp(runnerRoot.rotation, targetHeading, Mathf.Clamp01(Dt * 14f + 0.15f));
                    }
                    if (runnerAnim != null && OverrideDeltaTime > 0f) runnerAnim.Step(Dt);

                    int step = Mathf.FloorToInt(u * 5f);
                    if (step != lastDustStep)
                    {
                        lastDustStep = step;
                        SpawnDustPuff(r, new Vector3(p.x, 0.14f, p.z), 0.24f);
                    }
                    if (_cam != null)
                    {
                        _cam.transform.position = Vector3.Lerp(startCamPos, targetCamPos, s);
                        _cam.transform.rotation = Quaternion.Slerp(startCamRot, targetCamRot, s);
                        _cam.fieldOfView = Mathf.Lerp(_savedCamFov, 44f, s);
                    }
                    StepPosedChairs();
                    el += Dt;
                    yield return null;
                }
                runnerRoot.position = standSpot;
                runnerRoot.rotation = Quaternion.LookRotation((fanSpot - standSpot).normalized);

                // DORAEMON 4D BELLY POCKET REVEAL ("TÈN TEN!") — plush arms lift & present gadget triumphantly!
                if (audio != null) audio.PlayMicro("doraemon_pocket", 0.98f);
                if (runnerAnim != null) { runnerAnim.SetPose(ZodiacPose.CastingMagic, 1f, true); runnerAnim.TriggerSquashImpulse(0.16f); }
                Transform pocket = BuildDoraemonBellyPocket(r, runnerRoot.position + runnerRoot.forward * 0.42f + Vector3.up * 0.78f, runnerRoot.rotation);
                Transform pocketBeam = pocket.Find("MagicBeam");
                Transform pocketRings = pocket.Find("MagicRings");
                Transform fan = BuildVintageStandingFan(r, pocket.position + Vector3.up * 0.15f, faceRocket);
                fan.localScale = Vector3.one * 0.08f;

                var pullSparkles = SpawnOrbitSparkles(r, pocket.position + Vector3.up * 0.25f, 14);
                float pullDur = 0.84f;
                el = 0f;
                while (el < pullDur)
                {
                    float u = Mathf.Clamp01(el / pullDur);
                    if (runnerAnim != null && OverrideDeltaTime > 0f) runnerAnim.Step(Dt);

                    // Fan pops out of Doraemon pocket with comic EaseOutBack overshoot & lands cleanly behind rocket!
                    float arcU = Mathf.Clamp01(u / 0.78f);
                    float smoothArc = EaseInOutCubic(arcU);
                    Vector3 fp = Vector3.Lerp(pocket.position + Vector3.up * 0.12f, fanSpot, smoothArc);
                    fp.y += Mathf.Sin(arcU * Mathf.PI) * 1.15f;
                    fan.position = fp;

                    float sc = Mathf.Lerp(0.08f, 1.0f, EaseOutBack(Mathf.Clamp01(u / 0.85f), 1.45f));
                    fan.localScale = Vector3.one * sc;

                    if (pocketBeam != null)
                    {
                        float bScale = Mathf.Sin(u * Mathf.PI);
                        pocketBeam.localScale = new Vector3(0.55f * bScale, 1.45f * bScale, 0.55f * bScale);
                    }
                    if (pocketRings != null)
                    {
                        pocketRings.Rotate(0f, Dt * 360f, 0f);
                        pocketRings.localScale = Vector3.one * (0.5f + u * 1.4f);
                    }
                    UpdateOrbitSparkles(pullSparkles, fan.position + Vector3.up * 0.9f, el, 1f - u * 0.5f);
                    StepPosedChairs();
                    el += Dt;
                    yield return null;
                }
                fan.position = fanSpot;
                fan.localScale = Vector3.one;
                DestroyObj(pocket.gameObject);
                foreach (Transform sp in pullSparkles) if (sp != null) DestroyObj(sp.gameObject);

                // Heavy landing thud dust ring + comic label!
                SpawnBurst(r, fanSpot + Vector3.up * 0.15f, new Color(0.84f, 0.86f, 0.88f), 8, 0.75f, unlit: false);
                if (i == 0) fanLabels.Add(SpawnWorldPopText(r, "QUẠT RÈ!", fanSpot + Vector3.up * 2.55f, new Color(0.35f, 0.92f, 1f)));

                fans.Add(fan);
                poles.Add(fan.Find("PoleGroup"));
                cages.Add(fan.Find("FanHead"));
                blades.Add(fan.Find("FanHead/Blades"));
                Transform bd = fan.Find("FanHead/BladeBlurDisc");
                blurDiscs.Add(bd != null ? bd.gameObject : null);
                redBtns.Add(fan.Find("Btn3"));
                yield return WaitSec(0.14f);
            }

            // Actor leaps smoothly back to their seat facing home direction (natural HappyJump arc, no robotic tornado spin!)
            if (runnerAnim != null) { runnerAnim.SetPose(ZodiacPose.HappyJump, 1f, true); runnerAnim.TriggerSquashImpulse(0.18f); }
            Vector3 retStart = runnerRoot.position;
            Quaternion retStartRot = runnerRoot.rotation;
            Quaternion retEndRot = actorChair != null ? actorChair.transform.rotation : Quaternion.identity;
            float retDur = 0.38f;
            float rel = 0f;
            while (rel < retDur)
            {
                float u = Mathf.Clamp01(rel / retDur);
                float s = EaseInOutCubic(u);
                Vector3 p = Vector3.Lerp(retStart, homeFloorPos, s);
                p.y = Mathf.Sin(u * Mathf.PI) * 0.92f;
                runnerRoot.position = p;
                runnerRoot.rotation = Quaternion.Slerp(retStartRot, retEndRot, s);
                if (runnerAnim != null && OverrideDeltaTime > 0f) runnerAnim.Step(Dt);
                rel += Dt;
                yield return null;
            }
            DestroyObj(runnerRoot.gameObject);
            RestoreHiddenCharacters();
            if (actorChair != null) actorChair.TriggerSquash(-0.14f);

            // Compute framing camera covering all burning chairs + their fans comfortably inside viewport
            Vector3 avgFocus = Vector3.zero;
            foreach (RocketChair3D bc in validChairs) avgFocus += bc.transform.position - bc.transform.forward * 1.45f;
            avgFocus = avgFocus / validChairs.Count + Vector3.up * 1.25f;
            float viewDist = validChairs.Count > 1 ? 10.6f : 7.0f;
            ComputeViewerSideCam(avgFocus, viewDist, validChairs.Count > 1 ? 4.85f : 3.45f, out Vector3 blastCamPos, out Quaternion blastCamRot);

            // Phase 3: Red button "CẠCH!" snaps down -> sputtering vintage fan startup!
            if (audio != null) audio.PlayMicro("fan_switch_click", 1.0f);
            for (int i = 0; i < redBtns.Count; i++)
            {
                if (redBtns[i] != null) redBtns[i].localPosition += new Vector3(0f, -0.025f, -0.02f);
                SpawnBurst(r, fans[i].position + Vector3.up * 0.16f + fans[i].forward * 0.22f, new Color(1f, 0.35f, 0.2f), 5, 0.35f, unlit: true);
            }
            yield return WaitSec(0.22f);

            if (audio != null)
            {
                audio.Play("fan_old_rattle", 1.0f);
                audio.PlayMicro("fan_rattle_start", 0.78f);
                audio.PlayMicro("wind_fan", 0.65f);
            }

            // Build dynamic wind streams + air pressure rings + roaring inferno + dynamic fire PointLights!
            var windGroups = new List<Transform>();
            var infernoGroups = new List<Transform>();
            var fireLights = new List<Light>();
            var embers = new List<(Transform tr, Vector3 basePos, Vector3 vel, float phase, float life)>();
            var chairShakeSaved = new List<Transform>();

            for (int i = 0; i < validChairs.Count; i++)
            {
                RocketChair3D bc = validChairs[i];
                if (bc.ChairAssembly != null)
                {
                    SaveTransform(bc.ChairAssembly);
                    chairShakeSaved.Add(bc.ChairAssembly);
                }
                windGroups.Add(BuildWindVortexStreams(r, fans[i].position + Vector3.up * 1.50f + fans[i].forward * 0.22f, fans[i].rotation));
            }

            bool playedFlare = false;
            Vector3 camPreBlastPos = _cam != null ? _cam.transform.position : Vector3.zero;
            Quaternion camPreBlastRot = _cam != null ? _cam.transform.rotation : Quaternion.identity;

            float blastDur = 2.65f;
            float bel = 0f;
            while (bel < blastDur)
            {
                float u = Mathf.Clamp01(bel / blastDur);

                // Authentic sputtering old standing fan RPM curve: twitch -> hesitate -> RATTLE FULL BLAST!
                float rpm;
                float rattleAmp;
                if (bel < 0.24f)
                {
                    rpm = Mathf.Lerp(90f, 320f, bel / 0.24f);
                    rattleAmp = 0.022f;
                }
                else if (bel < 0.42f)
                {
                    rpm = Mathf.Lerp(320f, 180f, (bel - 0.24f) / 0.18f); // classic motor cough/stutter!
                    rattleAmp = 0.048f;
                }
                else
                {
                    float ramp = Mathf.Clamp01((bel - 0.42f) / 0.42f);
                    rpm = Mathf.Lerp(260f, 2200f, ramp);
                    rattleAmp = Mathf.Lerp(0.068f, 0.042f, ramp);
                }

                for (int i = 0; i < fans.Count; i++)
                {
                    if (blades[i] != null) blades[i].Rotate(0f, 0f, Dt * rpm);
                    if (blurDiscs[i] != null) blurDiscs[i].SetActive(bel > 0.62f);

                    if (cages[i] != null)
                    {
                        // Rattling old cage vibration + slight oscillation!
                        cages[i].localPosition = new Vector3(
                            Mathf.Sin(bel * 96f + i) * rattleAmp,
                            1.50f + Mathf.Cos(bel * 82f + i) * (rattleAmp * 0.55f),
                            Mathf.Sin(bel * 64f) * (rattleAmp * 0.35f));
                        cages[i].localRotation = Quaternion.Euler(
                            Mathf.Cos(bel * 72f) * 3.8f,
                            Mathf.Sin(bel * 6.5f + i) * 16f,
                            Mathf.Sin(bel * 88f + i) * 6.5f);
                    }
                    if (poles[i] != null)
                        poles[i].localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(bel * 78f + i) * 2.4f);

                    // Animate swirling wind ribbons & air rings streaming into the rocket!
                    if (i < windGroups.Count && windGroups[i] != null)
                    {
                        float windIntensity = Mathf.Clamp01((bel - 0.35f) / 0.35f);
                        windGroups[i].gameObject.SetActive(windIntensity > 0.02f);
                        UpdateWindVortexStreams(windGroups[i], bel, windIntensity);
                    }
                }

                // Trigger HUGE multi-layered jet inferno + real firelight when wind hits the fuse!
                if (!playedFlare && bel >= 0.58f)
                {
                    playedFlare = true;
                    foreach (GameObject lbl in fanLabels) DestroyObj(lbl);
                    fanLabels.Clear();
                    if (audio != null)
                    {
                        audio.Play("fire_flare", 1.0f);
                        audio.PlayMicro("rocket_ignite", 0.72f, 1.12f);
                    }
                    for (int i = 0; i < validChairs.Count; i++)
                    {
                        RocketChair3D bc = validChairs[i];
                        SetChairPose(bc, ZodiacPose.PanicFuse1, 1f, true);
                        bc.TriggerSquash(0.16f);
                        Vector3 rocketCenter = bc.transform.position - bc.transform.forward * 0.86f + Vector3.up * 1.18f;
                        Transform inf = BuildRoaringJetInferno(r, rocketCenter, Quaternion.LookRotation(bc.transform.forward));
                        infernoGroups.Add(inf);

                        // Real orange-gold flickering firelight!
                        GameObject lightGo = new GameObject("QuatGioFireLight_" + i);
                        lightGo.transform.SetParent(r, false);
                        lightGo.transform.position = rocketCenter + Vector3.up * 0.55f;
                        Light fl = lightGo.AddComponent<Light>();
                        fl.type = LightType.Point;
                        fl.color = new Color(1f, 0.52f, 0.14f);
                        fl.range = 7.5f;
                        fl.intensity = 5.5f;
                        fireLights.Add(fl);

                        // Spawn 18 rising glowing embers + smoke per burning chair
                        for (int e = 0; e < 18; e++)
                        {
                            bool isSmoke = e >= 13;
                            float a = (e / 18f) * Mathf.PI * 2f + i;
                            GameObject em = CreateSphere(r, isSmoke ? "BlastSmoke" : "BlastEmber",
                                rocketCenter, Vector3.one * (isSmoke ? 0.36f : 0.11f),
                                isSmoke ? new Color(0.28f, 0.22f, 0.20f) : (e % 2 == 0 ? new Color(1f, 0.90f, 0.30f) : new Color(1f, 0.42f, 0.08f)),
                                unlit: !isSmoke);
                            Vector3 vel = new Vector3(Mathf.Cos(a) * (0.9f + (e % 3) * 0.35f), 2.4f + (e % 4) * 0.65f, Mathf.Sin(a) * (0.9f + (e % 3) * 0.35f))
                                          + bc.transform.forward * 0.85f;
                            embers.Add((em.transform, rocketCenter, vel, (e * 0.17f) % 1f, isSmoke ? 1.15f : 0.85f));
                        }

                        SpawnWorldPopText(r, "BÙNG LỬA! -1 LƯỢT!", bc.transform.position + Vector3.up * 3.92f, new Color(1f, 0.54f, 0.14f));
                    }
                }

                // Animate roaring flames, flickering firelights, rising embers, panicked chair rattle & camera micro-shake!
                if (playedFlare)
                {
                    float flareAge = bel - 0.58f;
                    float env = Mathf.Clamp01(flareAge / 0.22f) * (1f - Mathf.Clamp01((bel - (blastDur - 0.45f)) / 0.45f));
                    for (int i = 0; i < infernoGroups.Count; i++)
                        AnimateRoaringJetInferno(infernoGroups[i], flareAge, env);
                    for (int i = 0; i < fireLights.Count; i++)
                        if (fireLights[i] != null)
                            fireLights[i].intensity = (4.2f + Mathf.Sin(bel * 42f + i) * 1.6f) * env;
                    for (int i = 0; i < chairShakeSaved.Count; i++)
                    {
                        Transform ca = chairShakeSaved[i];
                        if (ca != null)
                            ca.localPosition = new Vector3(Mathf.Sin(bel * 68f + i) * 0.075f * env, Mathf.Abs(Mathf.Sin(bel * 48f)) * 0.04f * env, Mathf.Cos(bel * 56f + i) * 0.055f * env);
                    }
                    foreach (var em in embers)
                    {
                        if (em.tr == null) continue;
                        float cyc = (flareAge / em.life + em.phase) % 1f;
                        em.tr.position = em.basePos + em.vel * cyc + new Vector3(Mathf.Sin(bel * 12f + em.phase * 10f) * 0.18f, 0f, 0f);
                        float sc = em.tr.name.Contains("Smoke") ? Mathf.Lerp(0.18f, 0.65f, cyc) * env : Mathf.Lerp(0.13f, 0.02f, cyc) * env;
                        em.tr.localScale = Vector3.one * Mathf.Max(0.001f, sc);
                    }
                }

                if (_cam != null)
                {
                    float camU = Mathf.Clamp01(bel / 0.45f);
                    float cs = camU * camU * (3f - 2f * camU);
                    Vector3 shake = playedFlare
                        ? new Vector3(Mathf.Sin(bel * 58f), Mathf.Cos(bel * 66f), 0f) * (0.065f * Mathf.Clamp01(1f - (bel - 0.58f) / 1.4f))
                        : Vector3.zero;
                    _cam.transform.position = Vector3.Lerp(camPreBlastPos, blastCamPos, cs) + shake + OrganicCamDrift(bel, 0.024f);
                    _cam.transform.rotation = Quaternion.Slerp(camPreBlastRot, blastCamRot, cs);
                    _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, validChairs.Count > 1 ? 47f : 43f, Dt * 6f);
                }

                StepPosedChairs();
                bel += Dt;
                yield return null;
            }

            // Smooth camera return to player's table perspective!
            yield return EaseCameraBack(0.40f);
            RestoreSavedTransforms();
        }

        // ============================================================
        // 5. DẬP LỬA — Cinematic close-up: Galvanized water bucket drops in,
        //    tips a real translucent waterfall stream soaking player + rocket,
        //    expanding floor puddle + sizzling steam cloud snuffing the rocket,
        //    frantic 360° wet-dog shake flinging physics droplets,
        //    then ornate red-gold bamboo folding fan dries BOTH player AND rocket behind!
        // ============================================================
        private IEnumerator AnimDapLua(Transform r, RocketChair3D chair, RocketAudioManager audio)
        {
            if (chair == null) yield break;
            SaveCamera();

            Vector3 p = chair.transform.position;
            Vector3 fwd = chair.transform.forward;
            Vector3 right = chair.transform.right;
            Vector3 rocketPos = p - fwd * 0.86f + Vector3.up * 1.25f;
            Quaternion chairRot = chair.transform.rotation;

            // Unobstructed 3/4 side-front hero close-up: Rocket clearly visible on one side, Character + Bucket + Folding Fan 100% clear!
            Vector3 heroFocus = p - fwd * 0.28f + Vector3.up * 1.62f;
            Vector3 refCamPos = _cam != null ? _cam.transform.position : (p + right * 4.5f + fwd * 2.5f + Vector3.up * 2.5f);
            float sideSign = Vector3.Dot(refCamPos - p, right) >= 0f ? 1f : -1f;
            Vector3 heroCamPos = p + right * (sideSign * 4.55f) + fwd * 2.45f + Vector3.up * 2.55f;
            Quaternion heroCamRot = Quaternion.LookRotation((heroFocus - heroCamPos).normalized);
            Vector3 camStartPos = _cam != null ? _cam.transform.position : Vector3.zero;
            Quaternion camStartRot = _cam != null ? _cam.transform.rotation : Quaternion.identity;

            // Beat 1: Detailed Galvanized Water Bucket drops into frame above player + rocket!
            Vector3 bucketTopPos = p - fwd * 0.25f + Vector3.up * 5.2f;
            Vector3 bucketHoverPos = p - fwd * 0.25f + Vector3.up * 2.85f;
            Transform bucket = BuildWaterBucket(r, bucketTopPos);
            bucket.rotation = chairRot;
            Transform bucketWater = bucket.Find("WaterSurface");

            float dropDur = 0.58f;
            float el = 0f;
            while (el < dropDur)
            {
                float u = Mathf.Clamp01(el / dropDur);
                float bounceY = Mathf.Lerp(5.2f, 2.85f, EaseOutBounce(u));
                bucket.position = new Vector3(bucketHoverPos.x, bounceY, bucketHoverPos.z);
                bucket.rotation = chairRot * Quaternion.Euler(0f, 0f, Mathf.Sin(u * Mathf.PI * 2.5f) * 9f * (1f - u));
                if (_cam != null)
                {
                    float s = EaseInOutCubic(u);
                    _cam.transform.position = Vector3.Lerp(camStartPos, heroCamPos, s);
                    _cam.transform.rotation = Quaternion.Slerp(camStartRot, heroCamRot, s);
                    _cam.fieldOfView = Mathf.Lerp(_savedCamFov, 45f, s);
                }
                StepPosedChairs();
                el += Dt;
                yield return null;
            }
            bucket.position = bucketHoverPos;

            // Beat 2: Bucket tips -> REAL animated waterfall cascade + physics splash droplets + puddle + sizzling steam!
            if (audio != null) audio.Play("water_bucket", 1.0f);

            Transform waterfall = BuildWaterfallCascade(r, bucketHoverPos + Vector3.down * 0.22f, chairRot);
            Transform puddle = CreateGlassCylinder(r, "WaterPuddle", new Vector3(p.x, 0.03f, p.z) - fwd * 0.25f, new Vector3(0.2f, 0.015f, 0.2f), new Color(0.26f, 0.78f, 1f, 0.55f)).transform;
            Transform ripple1 = CreateGlassCylinder(r, "Ripple1", new Vector3(p.x, 0.04f, p.z) - fwd * 0.25f, new Vector3(0.3f, 0.01f, 0.3f), new Color(0.75f, 0.94f, 1f, 0.50f)).transform;

            // Physics splash droplets that bounce off head & rocket and fall cleanly to the floor!
            var splashDrops = new List<(Transform tr, Vector3 origin, Vector3 vel, float delay, float life)>();
            for (int i = 0; i < 24; i++)
            {
                bool onRocket = i % 3 == 0;
                Vector3 orig = onRocket ? rocketPos + Vector3.up * 0.55f : p + Vector3.up * 1.85f;
                float a = (i / 24f) * Mathf.PI * 2f;
                float spd = 1.25f + (i % 4) * 0.42f;
                GameObject drop = CreateGlassSphere(r, "SplashDrop_" + i, orig, new Vector3(0.11f, 0.16f, 0.11f),
                    i % 2 == 0 ? new Color(0.32f, 0.84f, 1f, 0.88f) : new Color(0.80f, 0.96f, 1f, 0.90f));
                drop.SetActive(false);
                splashDrops.Add((drop.transform, orig, new Vector3(Mathf.Cos(a) * spd, 1.55f + (i % 3) * 0.55f, Mathf.Sin(a) * spd), (i % 6) * 0.11f, 0.58f));
            }

            // Rising, expanding white sizzling steam clouds off the snuffed rocket!
            var steamPuffs = new List<(Transform tr, Vector3 origin, Vector3 vel, float delay, float life)>();
            for (int i = 0; i < 16; i++)
            {
                float a = (i / 16f) * Mathf.PI * 2f;
                Vector3 orig = rocketPos + new Vector3(Mathf.Cos(a) * 0.32f, -0.15f + (i % 3) * 0.32f, Mathf.Sin(a) * 0.32f);
                GameObject puff = CreateGlassSphere(r, "SteamCloud_" + i, orig, Vector3.one * 0.1f, new Color(0.94f, 0.97f, 1f, 0.72f));
                puff.SetActive(false);
                steamPuffs.Add((puff.transform, orig, new Vector3(Mathf.Cos(a) * 0.55f, 1.75f + (i % 3) * 0.45f, Mathf.Sin(a) * 0.55f), 0.25f + (i % 5) * 0.14f, 0.92f));
            }

            // Glistening dripping droplets clinging & dripping down character + rocket!
            var clingDrips = new List<(Transform tr, Vector3 startPos, float phase)>();
            for (int i = 0; i < 10; i++)
            {
                bool onRocket = i >= 6;
                float a = (i / 10f) * Mathf.PI * 2f;
                Vector3 sp = onRocket
                    ? rocketPos + new Vector3(Mathf.Cos(a) * 0.36f, 0.35f, Mathf.Sin(a) * 0.36f)
                    : p + new Vector3(Mathf.Cos(a) * 0.42f, 1.48f, Mathf.Sin(a) * 0.34f);
                GameObject d = CreateGlassSphere(r, "ClingDrip_" + i, sp, new Vector3(0.08f, 0.14f, 0.08f), new Color(0.42f, 0.88f, 1f, 0.92f));
                d.SetActive(false);
                clingDrips.Add((d.transform, sp, i * 0.19f));
            }

            Transform body = chair.CharacterHolder ?? chair.ChairAssembly;
            SaveTransform(body);
            Vector3 bodyBaseScale = body != null ? body.localScale : Vector3.one;

            bool playedSteam = false;
            GameObject wetPopText = null;
            float pourDur = 1.12f;
            el = 0f;
            while (el < pourDur)
            {
                float u = Mathf.Clamp01(el / pourDur);
                // Tilt bucket smoothly to pour water onto BOTH player & rocket
                float tilt = Mathf.Lerp(0f, -132f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u * 1.95f)));
                bucket.rotation = chairRot * Quaternion.Euler(0f, 0f, tilt);
                if (bucketWater != null)
                {
                    float wl = Mathf.Clamp01(1f - u * 1.25f);
                    bucketWater.localScale = new Vector3(0.62f * wl, 0.04f, 0.62f * wl);
                    bucketWater.gameObject.SetActive(wl > 0.05f);
                }

                // Animate translucent waterfall sheet thickness & flow!
                float flowEnv = Mathf.Sin(Mathf.Clamp01((u - 0.06f) / 0.84f) * Mathf.PI);
                waterfall.gameObject.SetActive(flowEnv > 0.03f);
                UpdateWaterfallCascade(waterfall, el, flowEnv);

                // Expanding water puddle + ripple ring on floor
                float pud = Mathf.SmoothStep(0.25f, 2.75f, Mathf.Clamp01((u - 0.12f) / 0.72f));
                puddle.localScale = new Vector3(pud, 0.016f, pud);
                float rip = ((el * 1.6f) % 1f);
                ripple1.localScale = new Vector3(0.4f + rip * 2.8f, 0.01f, 0.4f + rip * 2.8f);

                // Sizzling steam & fire extinguish right as water drenches the rocket!
                if (!playedSteam && el >= 0.26f)
                {
                    playedSteam = true;
                    if (audio != null)
                    {
                        audio.PlayMicro("steam_hiss", 0.96f);
                        audio.PlayMicro("fire_extinguish", 0.85f);
                    }
                    wetPopText = SpawnWorldPopText(r, "ƯỚT NHẸP!", p + Vector3.up * 2.82f, new Color(0.40f, 0.90f, 1f));
                }

                // Articulated plush character squishes down drenched, hunches shoulders & shivers with drooping wet ears!
                if (el >= 0.18f)
                {
                    if (chair.PlushAnimator == null || chair.PlushAnimator.CurrentPose != ZodiacPose.WetShiver)
                    {
                        SetChairPose(chair, ZodiacPose.WetShiver, 1f, true);
                        chair.TriggerSquash(-0.18f);
                    }
                }

                UpdatePhysicsDroplets(splashDrops, el, -11.5f);
                UpdateRisingSteam(steamPuffs, el);
                if (el >= 0.35f) UpdateClingDrips(clingDrips, el);
                if (_cam != null) _cam.transform.position = heroCamPos + OrganicCamDrift(el, 0.025f);
                StepPosedChairs();

                el += Dt;
                yield return null;
            }
            DestroyObj(waterfall.gameObject);
            DestroyObj(bucket.gameObject);
            foreach (var d in splashDrops) if (d.tr != null) DestroyObj(d.tr.gameObject);

            // Beat 3: Frantic 360° Wet-Dog Shake flinging 32 water droplets in radial parabolic arcs!
            if (audio != null) audio.PlayMicro("wet_dog_shake", 1.0f);
            var flingDrops = new List<(Transform tr, Vector3 origin, Vector3 vel, float delay, float life)>();
            for (int i = 0; i < 32; i++)
            {
                float a = (i / 32f) * Mathf.PI * 2f + (i % 3) * 0.18f;
                float spd = 2.4f + (i % 5) * 0.55f;
                Vector3 orig = (i % 4 == 0 ? rocketPos : p + Vector3.up * 1.25f) + new Vector3(Mathf.Cos(a) * 0.25f, (i % 3) * 0.22f, Mathf.Sin(a) * 0.25f);
                GameObject drop = CreateGlassSphere(r, "FlingDrop_" + i, orig, new Vector3(0.09f, 0.09f, 0.22f),
                    i % 2 == 0 ? new Color(0.40f, 0.88f, 1f, 0.92f) : new Color(0.88f, 0.98f, 1f, 0.92f));
                drop.SetActive(false);
                flingDrops.Add((drop.transform, orig, new Vector3(Mathf.Cos(a) * spd, 1.35f + (i % 4) * 0.42f, Mathf.Sin(a) * spd), (i % 8) * 0.065f, 0.55f));
            }

            float shakeDur = 0.98f;
            el = 0f;
            while (el < shakeDur)
            {
                float u = el / shakeDur;
                float env = Mathf.Sin(u * Mathf.PI);
                // Natural head-leading wet-dog shake: HEAD whips first, BODY follows with phase lag, EARS slap side-to-side!
                SetChairPose(chair, ZodiacPose.WetDogShake, Mathf.Max(0.15f, env), el == 0f);
                UpdatePhysicsDroplets(flingDrops, el, -10.5f, orientToVelocity: true);
                UpdateRisingSteam(steamPuffs, pourDur + el);
                foreach (var cd in clingDrips)
                    if (cd.tr != null) cd.tr.gameObject.SetActive(u < 0.45f);
                if (_cam != null) _cam.transform.position = heroCamPos + OrganicCamDrift(el + 1.2f, 0.025f);
                StepPosedChairs();
                el += Dt;
                yield return null;
            }
            RestoreSavedTransforms();
            DestroyObj(wetPopText);
            foreach (var d in flingDrops) if (d.tr != null) DestroyObj(d.tr.gameObject);
            foreach (var cd in clingDrips) if (cd.tr != null) DestroyObj(cd.tr.gameObject);
            foreach (var st in steamPuffs) if (st.tr != null) DestroyObj(st.tr.gameObject);

            // Beat 4: Whip out Ornate Red-Gold Bamboo Folding Fan -> Fan SELF dry -> Turn back & Fan ROCKET dry!
            if (audio != null) audio.Play("hand_fan_flap", 0.98f);
            Vector3 selfFanPos = p + right * 0.82f + fwd * 0.35f + Vector3.up * 1.38f;
            Vector3 rocketFanPos = p + right * 0.88f - fwd * 0.48f + Vector3.up * 1.42f;
            Transform handFan = BuildHandheldFan(r, selfFanPos, chairRot);
            Transform fanLeafPivot = handFan.Find("FanLeafPivot");
            if (fanLeafPivot != null) fanLeafPivot.localScale = new Vector3(0.12f, 1f, 1f);

            var breezeArcs = BuildBreezeArcs(r, p + Vector3.up * 1.35f, chairRot);
            var drySparkles = SpawnOrbitSparkles(r, p + Vector3.up * 1.45f, 10);

            SaveTransform(body);
            bool playedDryDing = false;
            float fanDur = 1.62f;
            el = 0f;
            while (el < fanDur)
            {
                float u = Mathf.Clamp01(el / fanDur);

                // Crisp snap-open folding fan at start, snap-shut at very end!
                if (fanLeafPivot != null)
                {
                    float spread = u < 0.12f
                        ? Mathf.Lerp(0.12f, 1.0f, u / 0.12f)
                        : (u > 0.90f ? Mathf.Lerp(1.0f, 0.12f, (u - 0.90f) / 0.10f) : 1.0f);
                    fanLeafPivot.localScale = new Vector3(spread, 1f, 1f);
                }

                // Sub-phase A (0.0-0.50): Plush paw genuinely holds & waves fan in front of face!
                // Sub-phase B (0.50-1.0): Twists torso & head back, right paw fans the ROCKET dry!
                float rocketBlend = EaseInOutCubic(Mathf.Clamp01((u - 0.46f) / 0.16f));
                SetChairPose(chair, rocketBlend < 0.5f ? ZodiacPose.FanningSelf : ZodiacPose.FanningBehind, 1f, false);
                StepPosedChairs();

                Vector3 fallbackPos = Vector3.Lerp(selfFanPos, rocketFanPos, rocketBlend);
                Vector3 pawPos = GetHandWorldPos(chair, true, fallbackPos);
                handFan.position = Vector3.Lerp(pawPos + right * 0.10f + Vector3.up * 0.08f, fallbackPos, 0.25f);
                float flap = Mathf.Sin(el * 24f);
                Quaternion baseAim = Quaternion.Slerp(
                    chairRot * Quaternion.Euler(0f, -24f, 12f),
                    chairRot * Quaternion.Euler(14f, 138f, -14f),
                    rocketBlend);
                handFan.rotation = baseAim * Quaternion.Euler(flap * 14f, flap * 40f, flap * 16f);
                if (_cam != null) _cam.transform.position = heroCamPos + OrganicCamDrift(el + 2.5f, 0.025f);

                // Animate cool breeze arcs blowing across character first, then across rocket!
                Vector3 breezeCenter = Vector3.Lerp(p + Vector3.up * 1.38f, rocketPos + Vector3.up * 0.15f, rocketBlend);
                UpdateBreezeArcs(breezeArcs, breezeCenter, chairRot, el, rocketBlend);
                UpdateOrbitSparkles(drySparkles, breezeCenter + Vector3.up * 0.2f, el * 1.4f, Mathf.Sin(u * Mathf.PI));

                // Puddle evaporates away as character dries off!
                float evap = Mathf.Clamp01(1f - u * 0.95f);
                puddle.localScale = new Vector3(2.75f * evap, 0.016f, 2.75f * evap);
                ripple1.gameObject.SetActive(false);

                if (!playedDryDing && u >= 0.72f)
                {
                    playedDryDing = true;
                    if (audio != null) audio.PlayMicro("twinkle_ping", 0.92f);
                    SpawnWorldPopText(r, "KHÔ RÁO!", p + Vector3.up * 2.82f, new Color(1f, 0.92f, 0.42f));
                }

                el += Dt;
                yield return null;
            }

            DestroyObj(handFan.gameObject);
            DestroyObj(breezeArcs.gameObject);
            foreach (Transform sp in drySparkles) if (sp != null) DestroyObj(sp.gameObject);
            RestoreSavedTransforms();

            // Smooth camera pull-back to normal table angle!
            yield return EaseCameraBack(0.42f);
        }

        // ============================================================
        // 6. CHẶN ĐÒN (5 meme names: Không pé ơi / Anh sủi đây / Amazing gút chóp em / STOP / Úm ba la zì bùm)
        //    Hero front close-up -> Look left, look right -> Raise detailed 3D ✌️ peace sign ->
        //    TRUE GRADUAL ALPHA FADE-OUT INVISIBLE at 100% FULL SIZE (zero shrinking, zero blinking!) ->
        //    comedic empty chair beat -> smooth re-materialize!
        // ============================================================
        private IEnumerator AnimCancelMeme(Transform r, RocketChair3D chair, int variant, RocketAudioManager audio)
        {
            if (chair == null) yield break;
            SaveCamera();

            Vector3 p = chair.transform.position;
            Vector3 fwd = chair.transform.forward;
            Vector3 right = chair.transform.right;
            Transform body = chair.CharacterHolder ?? chair.ChairAssembly;
            SaveTransform(body);

            // Smooth front-3/4 hero close-up so player's face, eyes, ✌️ hand, label & gradual ghost fade are crystal clear!
            Vector3 heroCamPos = p + fwd * 4.55f + right * 0.72f + Vector3.up * 2.10f;
            Quaternion heroCamRot = Quaternion.LookRotation((p + Vector3.up * 1.48f - heroCamPos).normalized);
            yield return GlideCameraTo(heroCamPos, heroCamRot, 44f, 0.28f);

            // If Variant 3 ("STOP"), slam down iconic red octagonal STOP street sign — NO invisibility fade!
            if (variant == 3)
            {
                if (audio != null) audio.Play("stop_horn", 1.0f);
                SetChairPose(chair, ZodiacPose.CastingMagic, 1f, true);
                Vector3 signTarget = p + fwd * 1.48f - right * 0.55f;
                Transform stopSign = BuildStopSign(r, signTarget + Vector3.up * 5.2f, chair.transform.rotation);
                float sel = 0f;
                while (sel < 0.36f)
                {
                    float u = Mathf.Clamp01(sel / 0.36f);
                    stopSign.position = Vector3.Lerp(signTarget + Vector3.up * 5.2f, signTarget, EaseOutBounce(u));
                    StepPosedChairs();
                    sel += Dt;
                    yield return null;
                }
                stopSign.position = signTarget;
                chair.TriggerSquash(-0.15f);

                // Heavy impact dust burst + crisp red shockwave ring + comic slam shake!
                SpawnBurst(r, signTarget + Vector3.up * 0.14f, new Color(0.90f, 0.92f, 0.95f), 10, 1.05f, unlit: false);
                Transform shockRing = CreateGlassCylinder(r, "StopShockRing", signTarget + Vector3.up * 0.06f,
                    new Vector3(0.4f, 0.025f, 0.4f), new Color(1f, 0.22f, 0.20f, 0.72f)).transform;
                GameObject stopPop = SpawnWorldPopText(r, "DỪNG LẠI!", p + Vector3.up * 2.48f, new Color(1f, 0.28f, 0.24f));

                float holdDur = 1.38f;
                float hel = 0f;
                while (hel < holdDur)
                {
                    float hu = hel / holdDur;
                    // Snappy camera thump + sign impact bounce on first 0.28s
                    if (hel < 0.28f && _cam != null)
                    {
                        float sh = 1f - hel / 0.28f;
                        _cam.transform.position = heroCamPos + new Vector3(Mathf.Sin(hel * 85f) * 0.10f, Mathf.Cos(hel * 95f) * 0.14f, 0f) * sh;
                    }
                    else if (_cam != null)
                    {
                        _cam.transform.position = heroCamPos;
                    }

                    float ringU = Mathf.Clamp01(hel / 0.42f);
                    shockRing.gameObject.SetActive(ringU < 0.98f);
                    float rSc = Mathf.Lerp(0.45f, 3.1f, ringU);
                    shockRing.localScale = new Vector3(rSc, 0.025f, rSc);

                    float signBounce = hel < 0.24f ? 1f + Mathf.Sin((hel / 0.24f) * Mathf.PI) * 0.14f : 1f;
                    float signOut = hu > 0.88f ? Mathf.Lerp(1f, 0.02f, (hu - 0.88f) / 0.12f) : 1f;
                    stopSign.localScale = new Vector3(signBounce, 2f - signBounce, signBounce) * signOut;
                    stopSign.rotation = chair.transform.rotation * Quaternion.Euler(0f, 0f, Mathf.Sin(hel * 26f) * 5.5f * (1f - hu));

                    StepPosedChairs();
                    hel += Dt;
                    yield return null;
                }

                DestroyObj(stopPop);
                DestroyObj(shockRing.gameObject);
                DestroyObj(stopSign.gameObject);
                RestoreSavedTransforms();
                yield return EaseCameraBack(0.32f);
                yield break;
            }

            // Beat 1: Natural articulated glance LEFT (head leads, shoulders follow, ears lag!) -> pause -> RIGHT -> back!
            float lookDur = 1.12f;
            float el = 0f;
            while (el < lookDur)
            {
                if (el < 0.48f) SetChairPose(chair, ZodiacPose.LookLeft, 1f, el == 0f);
                else if (el < 0.96f) SetChairPose(chair, ZodiacPose.LookRight, 1f, false);
                else SetChairPose(chair, ZodiacPose.Idle, 1f, false);
                if (_cam != null) _cam.transform.position = heroCamPos + OrganicCamDrift(el, 0.024f);
                StepPosedChairs();
                el += Dt;
                yield return null;
            }

            // Beat 2: Raise plush RIGHT ARM smoothly with smug head tilt + ✌️ Peace-Sign hand mounted at RightHandMount!
            if (audio != null) audio.PlayMicro("peace_disappear_meme", 1.0f);
            SetChairPose(chair, ZodiacPose.PeaceSign, 1f, true);
            chair.TriggerSquash(0.10f);
            Vector3 peaceFallback = p + right * 0.68f + fwd * 0.36f + Vector3.up * 1.56f;
            Transform peace = BuildPeaceHand(r, GetHandWorldPos(chair, true, peaceFallback), chair.transform.rotation * Quaternion.Euler(0f, -14f, -8f));
            peace.localScale = Vector3.one * 0.08f;

            string[] memeLabels =
            {
                "KHÔNG PÉ ƠI!",
                "ANH SỦI ĐÂY!",
                "AMAZING GÚT CHÓP!",
                "STOP!",
                "ÚM BA LA ZÌ BÙM!"
            };
            Color labelCol = variant == 3 ? new Color(1f, 0.32f, 0.28f)
                : (variant == 4 ? new Color(0.82f, 0.56f, 1f) : new Color(0.55f, 0.95f, 1f));
            GameObject memeText = SpawnWorldPopText(r, memeLabels[Mathf.Clamp(variant, 0, memeLabels.Length - 1)],
                p + Vector3.up * 2.42f, labelCol);

            float popDur = 0.44f;
            el = 0f;
            while (el < popDur)
            {
                float u = Mathf.Clamp01(el / popDur);
                StepPosedChairs();
                peace.position = Vector3.Lerp(GetHandWorldPos(chair, true, peaceFallback) + right * 0.14f + Vector3.up * 0.12f, peaceFallback + right * 0.10f, 0.30f);
                peace.localScale = Vector3.one * Mathf.Lerp(0.08f, 0.80f, EaseOutBack(u, 1.5f));
                if (_cam != null) _cam.transform.position = heroCamPos + OrganicCamDrift(el + 1.1f, 0.024f);
                el += Dt;
                yield return null;
            }
            peace.localScale = Vector3.one * 0.80f;

            // Prepare TRUE URP TRANSPARENT fade materials for EVERY renderer on the character AND ✌️ peace hand!
            // Character stays 100% FULL SCALE (zero shrinking, zero on/off blinking!)
            var fadeTargets = new List<(Renderer ren, Material fadeMat, Color baseCol, UnityEngine.Rendering.ShadowCastingMode origShadow)>();
            CollectFadeRenderers(body, fadeTargets, saveOrigToRestoreList: true);
            CollectFadeRenderers(peace, fadeTargets, saveOrigToRestoreList: false);

            // Beat 3: Pure, clean gradual alpha fade-out (1.0 -> 0.0 over 1.55s at 100% FULL SIZE, no extra effects!)
            float fadeDur = 1.55f;
            el = 0f;
            while (el < fadeDur)
            {
                float u = Mathf.Clamp01(el / fadeDur);
                // Smooth ease-in-out fade curve so mid-transparency (0.75 -> 0.45 -> 0.18 -> 0.0) is clearly visible!
                float alpha = 1f - (u * u * (3f - 2f * u));
                ApplyAlphaToFadeTargets(fadeTargets, alpha);

                // Meme label gently fades near the end of the vanish
                if (memeText != null)
                {
                    TextMesh tm = memeText.GetComponent<TextMesh>();
                    if (tm != null) tm.color = new Color(labelCol.r, labelCol.g, labelCol.b, Mathf.Clamp01(1f - Mathf.Max(0f, (u - 0.65f) / 0.35f)));
                }

                el += Dt;
                yield return null;
            }

            // Hold completely INVISIBLE (empty chair comedic beat!)
            ApplyAlphaToFadeTargets(fadeTargets, 0f);
            DestroyObj(memeText);
            yield return WaitSec(0.45f);

            // Beat 4: Smooth re-materialize (0.0 -> 1.0) so character returns cleanly to the table!
            DestroyObj(peace.gameObject);
            float returnDur = 0.38f;
            el = 0f;
            while (el < returnDur)
            {
                float u = Mathf.Clamp01(el / returnDur);
                float alpha = u * u * (3f - 2f * u);
                // Fade only character renderers back in
                for (int i = 0; i < fadeTargets.Count; i++)
                {
                    var ft = fadeTargets[i];
                    if (ft.ren == null) continue;
                    ft.ren.enabled = alpha > 0.01f;
                    Color c = new Color(ft.baseCol.r, ft.baseCol.g, ft.baseCol.b, alpha);
                    ft.fadeMat.color = c;
                    if (ft.fadeMat.HasProperty("_BaseColor")) ft.fadeMat.SetColor("_BaseColor", c);
                }
                el += Dt;
                yield return null;
            }

            // Restore original shadow modes & opaque materials cleanly
            for (int i = 0; i < fadeTargets.Count; i++)
            {
                var ft = fadeTargets[i];
                if (ft.ren != null)
                {
                    ft.ren.enabled = true;
                    ft.ren.shadowCastingMode = ft.origShadow;
                }
            }
            RestoreSavedTransforms();
            yield return EaseCameraBack(0.32f);
        }

        private void CollectFadeRenderers(
            Transform root,
            List<(Renderer ren, Material fadeMat, Color baseCol, UnityEngine.Rendering.ShadowCastingMode origShadow)> list,
            bool saveOrigToRestoreList)
        {
            if (root == null) return;
            foreach (Renderer ren in root.GetComponentsInChildren<Renderer>(true))
            {
                if (ren == null || ren is ParticleSystemRenderer) continue;
                Material orig = ren.sharedMaterial;
                if (orig == null) continue;
                Color baseCol = orig.HasProperty("_BaseColor") ? orig.GetColor("_BaseColor") : orig.color;
                baseCol.a = 1f;
                if (saveOrigToRestoreList) _savedMaterials.Add((ren, orig));

                Material fadeMat = GetTransparentMat(baseCol);
                if (orig.HasProperty("_Smoothness") && fadeMat.HasProperty("_Smoothness"))
                    fadeMat.SetFloat("_Smoothness", orig.GetFloat("_Smoothness"));
                var origShadow = ren.shadowCastingMode;
                ren.sharedMaterial = fadeMat;
                list.Add((ren, fadeMat, baseCol, origShadow));
            }
        }

        private static void ApplyAlphaToFadeTargets(
            List<(Renderer ren, Material fadeMat, Color baseCol, UnityEngine.Rendering.ShadowCastingMode origShadow)> list,
            float alpha)
        {
            float a = Mathf.Clamp01(alpha);
            for (int i = 0; i < list.Count; i++)
            {
                var ft = list[i];
                if (ft.ren == null || ft.fadeMat == null) continue;
                bool visible = a > 0.015f;
                ft.ren.enabled = visible;
                ft.ren.shadowCastingMode = a > 0.72f ? ft.origShadow : UnityEngine.Rendering.ShadowCastingMode.Off;
                if (visible)
                {
                    Color c = new Color(ft.baseCol.r, ft.baseCol.g, ft.baseCol.b, a);
                    ft.fadeMat.color = c;
                    if (ft.fadeMat.HasProperty("_BaseColor")) ft.fadeMat.SetColor("_BaseColor", c);
                }
            }
        }

        // ============================================================
        // 7. NIỀM VUI NHÂN ĐÔI (+ Counter Swap "Hoán đổi thân phận"!)
        //    Gift box arcs to victim -> ribbon lid pops off -> spring-loaded cartoon bomb hisses & swells red-hot ->
        //    MASSIVE multi-layer fireball + white flash + shockwave ring + real PointLight + flying shredded box debris ->
        //    smoke clears revealing JET-BLACK CHARRED FACE with bright white cartoon eyes coughing smoke rings!
        // ============================================================
        private IEnumerator AnimNiemVuiNhanDoi(Transform r, RocketChair3D actorChair, RocketChair3D targetChair,
            bool counterSwapped, int stackTurns, RocketAudioManager audio)
        {
            RocketChair3D victim = counterSwapped ? actorChair : targetChair;
            RocketChair3D giver = counterSwapped ? targetChair : actorChair;
            if (victim == null) yield break;

            SaveCamera();
            if (counterSwapped && actorChair != null && targetChair != null)
            {
                // Wide shot for seat swap first
                Vector3 widePos = new Vector3(0f, 6.2f, -11.0f);
                yield return GlideCameraTo(widePos, Quaternion.LookRotation((new Vector3(0f, 1.1f, 0f) - widePos).normalized), 48f, 0.24f);
                yield return SwapChairsVisual(r, actorChair, targetChair, audio);
            }

            Vector3 vp = victim.transform.position;
            Vector3 vFwd = victim.transform.forward;
            Vector3 vRight = victim.transform.right;
            Quaternion vRot = victim.transform.rotation;
            Vector3 start = giver != null ? giver.transform.position + Vector3.up * 1.25f : vp + vFwd * 3.0f + Vector3.up * 1.25f;
            Vector3 end = vp + vFwd * 0.92f + Vector3.up * 1.05f;

            // Hero close-up framing the victim & gift box cleanly!
            Vector3 heroCamPos = vp + vFwd * 4.75f + vRight * 1.05f + Vector3.up * 2.25f;
            Quaternion heroCamRot = Quaternion.LookRotation((vp + Vector3.up * 1.40f - heroCamPos).normalized);
            Vector3 camStartPos = _cam != null ? _cam.transform.position : heroCamPos;
            Quaternion camStartRot = _cam != null ? _cam.transform.rotation : heroCamRot;
            float camStartFov = _cam != null ? _cam.fieldOfView : 64f;

            // Beat 1: Ribbon-wrapped 2-part gift box arcs into victim's lap while giver points & camera glides in!
            if (giver != null) { SetChairPose(giver, ZodiacPose.Pointing, 1f, true); giver.TriggerSquash(0.10f); }
            Transform gift = BuildGiftBox(r, start);
            Transform lid = gift.Find("GiftLid");
            Transform bomb = gift.Find("HiddenBomb");
            Transform bombSphere = bomb != null ? bomb.Find("BombBody") : null;
            Transform bombSpark = bomb != null ? bomb.Find("FuseSpark") : null;
            if (bomb != null) bomb.gameObject.SetActive(false);

            float arcDur = 0.66f;
            float el = 0f;
            while (el < arcDur)
            {
                float u = Mathf.Clamp01(el / arcDur);
                float s = EaseInOutCubic(u);
                Vector3 gp = Vector3.Lerp(start, end, s);
                gp.y += Mathf.Sin(u * Mathf.PI) * 1.65f;
                gift.position = gp;
                gift.rotation = vRot * Quaternion.Euler(0f, s * 360f, Mathf.Sin(u * Mathf.PI * 2f) * 14f);
                if (_cam != null)
                {
                    _cam.transform.position = Vector3.Lerp(camStartPos, heroCamPos, s);
                    _cam.transform.rotation = Quaternion.Slerp(camStartRot, heroCamRot, s);
                    _cam.fieldOfView = Mathf.Lerp(camStartFov, 45f, s);
                }
                StepPosedChairs();
                el += Dt;
                yield return null;
            }
            gift.position = end;
            gift.rotation = vRot;
            // Victim recoils into terrified CowerFear (paws shielding face, wide eyes!) as bomb springs out!
            SetChairPose(victim, ZodiacPose.CowerFear, 1f, true);
            victim.TriggerSquash(-0.12f);

            // Beat 2: Lid pops off -> Spring-loaded cartoon bomb springs out hissing & swelling red-hot!
            if (audio != null)
            {
                audio.PlayMicro("gift_open_pop", 1.0f);
                audio.PlayMicro("fuse_ignite", 0.88f);
            }
            if (bomb != null) bomb.gameObject.SetActive(true);

            Transform body = victim.CharacterHolder ?? victim.ChairAssembly;
            SaveTransform(body);
            Material bombMat = bombSphere != null ? bombSphere.GetComponent<Renderer>().sharedMaterial : null;
            Color bombDark = new Color(0.10f, 0.11f, 0.14f);
            Color bombRedHot = new Color(1.0f, 0.24f, 0.06f);

            float openDur = 0.78f;
            el = 0f;
            while (el < openDur)
            {
                float u = Mathf.Clamp01(el / openDur);
                // Lid flips off cleanly upward & backward!
                if (lid != null)
                {
                    float lu = Mathf.Clamp01(u / 0.45f);
                    lid.localPosition = new Vector3(0f, 0.36f + Mathf.Sin(lu * Mathf.PI * 0.75f) * 1.25f, -lu * 1.15f);
                    lid.localRotation = Quaternion.Euler(-lu * 165f, 0f, lu * 48f);
                    if (u > 0.55f) lid.gameObject.SetActive(false);
                }
                // Cartoon bomb pops up on a spring & swells frantically glowing cherry red!
                if (bomb != null)
                {
                    float popY = Mathf.SmoothStep(0.05f, 0.62f, Mathf.Clamp01(u / 0.32f));
                    float pulse = u > 0.35f ? 1f + Mathf.Abs(Mathf.Sin((u - 0.35f) * 32f)) * (0.28f + u * 0.35f) : Mathf.Lerp(0.3f, 1.05f, u / 0.35f);
                    bomb.localPosition = new Vector3(Mathf.Sin(el * 55f) * 0.04f * u, popY, 0f);
                    bomb.localScale = Vector3.one * pulse;
                }
                if (bombMat != null && u > 0.32f)
                {
                    float heat = Mathf.Clamp01((u - 0.32f) / 0.68f);
                    Color bc = Color.Lerp(bombDark, bombRedHot, Mathf.Abs(Mathf.Sin(heat * Mathf.PI * 3.5f)) * 0.65f + heat * 0.45f);
                    bombMat.color = bc;
                    if (bombMat.HasProperty("_BaseColor")) bombMat.SetColor("_BaseColor", bc);
                }
                if (bombSpark != null)
                {
                    float spSc = 0.22f + Mathf.Abs(Mathf.Sin(el * 48f)) * 0.18f;
                    bombSpark.localScale = Vector3.one * spSc;
                    bombSpark.Rotate(0f, Dt * 420f, Dt * 300f);
                }
                // Articulated plush victim shields face & shivers in terrified anticipation!
                if (_cam != null) _cam.transform.position = heroCamPos + OrganicCamDrift(el, 0.024f);
                StepPosedChairs();
                el += Dt;
                yield return null;
            }

            // Beat 3: MASSIVE MULTI-LAYER CARTOON BOMB EXPLOSION!
            Vector3 blastCenter = end + Vector3.up * 0.35f;
            DestroyObj(gift.gameObject);
            if (audio != null)
            {
                audio.Play("gift_boom", 1.0f);
                audio.PlayMicro("firework_explode", 0.72f, 0.88f);
            }

            // Real blinding flash + fiery PointLight!
            GameObject lightGo = new GameObject("GiftBlastLight");
            lightGo.transform.SetParent(r, false);
            lightGo.transform.position = blastCenter + Vector3.up * 0.4f;
            Light blastLight = lightGo.AddComponent<Light>();
            blastLight.type = LightType.Point;
            blastLight.color = new Color(1f, 0.78f, 0.35f);
            blastLight.range = 12f;
            blastLight.intensity = 10f;

            // Layer 1: Blinding incandescent flash core
            GameObject flashCore = CreateGlassSphere(r, "BlastFlashCore", blastCenter, Vector3.one * 0.35f, new Color(1f, 0.99f, 0.86f, 0.96f));
            Material flashMat = flashCore.GetComponent<Renderer>().sharedMaterial;

            // Layer 2: Dual expanding shockwave rings (horizontal fiery ring + angled blast ring!)
            GameObject shockRingH = CreateGlassCylinder(r, "BlastShockH", blastCenter, new Vector3(0.4f, 0.04f, 0.4f), new Color(1f, 0.72f, 0.22f, 0.85f));
            Material shockHMat = shockRingH.GetComponent<Renderer>().sharedMaterial;
            GameObject shockRingV = CreateGlassCylinder(r, "BlastShockV", blastCenter, new Vector3(0.4f, 0.04f, 0.4f), new Color(1f, 0.92f, 0.55f, 0.75f), Quaternion.Euler(35f, 0f, 25f));
            Material shockVMat = shockRingV.GetComponent<Renderer>().sharedMaterial;

            // Layer 3: 14 Volumetric Fireball + Billowing Soot Plume puffs (yellow -> orange -> crimson -> dark charcoal!)
            var firePuffs = new List<(Transform tr, Material mat, Vector3 dir, float speed, float maxScale, float delay, bool isSoot)>();
            for (int i = 0; i < 16; i++)
            {
                bool isSoot = i >= 10;
                float a = (i / 16f) * Mathf.PI * 2f + (i % 3) * 0.35f;
                float elev = isSoot ? (0.45f + (i % 3) * 0.35f) : (0.15f + (i % 4) * 0.25f);
                Vector3 dir = new Vector3(Mathf.Cos(a), elev, Mathf.Sin(a)).normalized;
                Color startC = isSoot ? new Color(0.14f, 0.13f, 0.15f, 0.92f)
                    : (i % 3 == 0 ? new Color(1f, 0.94f, 0.35f, 0.95f) : (i % 3 == 1 ? new Color(1f, 0.48f, 0.08f, 0.94f) : new Color(0.95f, 0.18f, 0.06f, 0.92f)));
                GameObject pf = CreateGlassSphere(r, "FirePuff_" + i, blastCenter, Vector3.one * 0.15f, startC);
                firePuffs.Add((pf.transform, pf.GetComponent<Renderer>().sharedMaterial, dir,
                    isSoot ? 1.75f + (i % 3) * 0.45f : 2.35f + (i % 4) * 0.55f,
                    isSoot ? 1.15f + (i % 3) * 0.28f : 0.95f + (i % 3) * 0.25f,
                    isSoot ? 0.10f + (i % 3) * 0.06f : (i % 3) * 0.03f, isSoot));
            }

            // Layer 4: 18 Physics-driven flying debris pieces (shredded crimson box flaps, gold ribbon strips, glowing sparks!)
            var debris = new List<(Transform tr, Vector3 vel, Vector3 spin, float baseSc)>();
            for (int i = 0; i < 18; i++)
            {
                float a = (i / 18f) * Mathf.PI * 2f + (i % 4) * 0.2f;
                float spd = 3.2f + (i % 5) * 0.95f;
                Vector3 vel = new Vector3(Mathf.Cos(a) * spd, 2.8f + (i % 4) * 1.15f, Mathf.Sin(a) * spd);
                Vector3 spin = new Vector3(240f + i * 35f, 180f + i * 42f, 310f - i * 25f);
                GameObject deb;
                float bsc;
                if (i < 7)
                {
                    // Shredded crimson gift-box cardboard panels!
                    deb = CreateBox(r, "BoxScrap_" + i, blastCenter, new Vector3(0.32f, 0.26f, 0.05f), new Color(0.92f, 0.20f, 0.30f), false);
                    bsc = 1f;
                }
                else if (i < 12)
                {
                    // Spinning golden ribbon strips!
                    deb = CreateBox(r, "RibbonScrap_" + i, blastCenter, new Vector3(0.42f, 0.10f, 0.03f), new Color(1f, 0.86f, 0.22f), true);
                    bsc = 1f;
                }
                else
                {
                    // Glowing hot explosion sparks!
                    deb = CreateSphere(r, "BlastSpark_" + i, blastCenter, Vector3.one * 0.12f, i % 2 == 0 ? new Color(1f, 0.94f, 0.40f) : new Color(1f, 0.48f, 0.10f), true);
                    bsc = 0.12f;
                }
                debris.Add((deb.transform, vel, spin, bsc));
            }

            // Apply HILARIOUS CHARRED SOOT-BLACK FACE ("mặt đen thui") keeping bright white cartoon eyes intact!
            ApplyCharredSootFace(body);

            GameObject boomText = SpawnWorldPopText(r, $"BÙM! x{stackTurns}", vp + Vector3.up * 2.46f, new Color(1f, 0.48f, 0.12f));
            boomText.transform.localScale = Vector3.one * 0.25f;

            float boomDur = 1.28f;
            el = 0f;
            while (el < boomDur)
            {
                float u = Mathf.Clamp01(el / boomDur);

                // Intense camera blast shake decaying smoothly!
                if (_cam != null)
                {
                    float sh = Mathf.Pow(1f - u, 1.8f);
                    _cam.transform.position = heroCamPos + new Vector3(Mathf.Sin(el * 78f) * 0.26f, Mathf.Cos(el * 92f) * 0.22f, Mathf.Sin(el * 62f) * 0.12f) * sh;
                }

                // PointLight flashes bright white -> orange -> fades out
                blastLight.intensity = Mathf.Pow(1f - u, 1.6f) * 10.5f;
                blastLight.color = Color.Lerp(new Color(1f, 0.95f, 0.72f), new Color(1f, 0.35f, 0.06f), Mathf.Clamp01(u * 2.2f));

                // Layer 1: Flash core bursts & vanishes fast (0..0.28s)
                float fcU = Mathf.Clamp01(el / 0.28f);
                flashCore.SetActive(fcU < 0.98f);
                if (fcU < 0.98f)
                {
                    flashCore.transform.localScale = Vector3.one * Mathf.Lerp(0.35f, 2.85f, Mathf.Pow(fcU, 0.55f));
                    Color fc = new Color(1f, 0.98f, 0.80f, (1f - fcU) * 0.95f);
                    flashMat.color = fc;
                    if (flashMat.HasProperty("_BaseColor")) flashMat.SetColor("_BaseColor", fc);
                }

                // Layer 2: Dual shockwave blast rings!
                float srU = Mathf.Clamp01(el / 0.55f);
                shockRingH.SetActive(srU < 0.98f);
                shockRingV.SetActive(srU < 0.98f);
                if (srU < 0.98f)
                {
                    float sH = Mathf.Lerp(0.45f, 5.4f, Mathf.Pow(srU, 0.65f));
                    shockRingH.transform.localScale = new Vector3(sH, 0.045f, sH);
                    Color ch = new Color(1f, 0.68f, 0.18f, (1f - srU) * 0.82f);
                    shockHMat.color = ch; if (shockHMat.HasProperty("_BaseColor")) shockHMat.SetColor("_BaseColor", ch);

                    float sV = Mathf.Lerp(0.35f, 4.4f, Mathf.Pow(srU, 0.60f));
                    shockRingV.transform.localScale = new Vector3(sV, 0.04f, sV);
                    Color cv = new Color(1f, 0.92f, 0.52f, (1f - srU) * 0.72f);
                    shockVMat.color = cv; if (shockVMat.HasProperty("_BaseColor")) shockVMat.SetColor("_BaseColor", cv);
                }

                // Layer 3: Expanding fireball -> rising billowing charcoal soot clouds!
                for (int i = 0; i < firePuffs.Count; i++)
                {
                    var pf = firePuffs[i];
                    float age = el - pf.delay;
                    if (age < 0f) { pf.tr.gameObject.SetActive(false); continue; }
                    float pu = Mathf.Clamp01(age / (boomDur - pf.delay));
                    pf.tr.gameObject.SetActive(pu < 0.98f);
                    Vector3 pos = blastCenter + pf.dir * (pf.speed * Mathf.Pow(pu, 0.62f)) + Vector3.up * (pu * (pf.isSoot ? 1.65f : 0.85f));
                    pf.tr.position = pos;
                    float sc = Mathf.Sin(Mathf.Clamp01(pu * 1.15f) * Mathf.PI * 0.85f) * pf.maxScale;
                    pf.tr.localScale = Vector3.one * Mathf.Max(0.01f, sc);
                    Color cur = pf.isSoot
                        ? new Color(0.12f, 0.11f, 0.13f, (1f - pu) * 0.88f)
                        : Color.Lerp(new Color(1f, 0.88f, 0.25f, 0.95f), new Color(0.18f, 0.14f, 0.14f, (1f - pu) * 0.82f), Mathf.Clamp01(pu * 1.45f));
                    pf.mat.color = cur;
                    if (pf.mat.HasProperty("_BaseColor")) pf.mat.SetColor("_BaseColor", cur);
                }

                // Layer 4: Flying cardboard flaps, gold ribbons & sparks with real gravity!
                for (int i = 0; i < debris.Count; i++)
                {
                    var db = debris[i];
                    Vector3 dp = blastCenter + db.vel * el + new Vector3(0f, -5.8f * el * el, 0f);
                    if (dp.y < 0.06f) dp.y = 0.06f;
                    db.tr.position = dp;
                    db.tr.Rotate(db.spin * Dt);
                    if (u > 0.72f)
                    {
                        float fadeSc = Mathf.Clamp01(1f - (u - 0.72f) / 0.28f);
                        db.tr.localScale *= Mathf.Lerp(1f, 0.92f, 1f - fadeSc);
                    }
                }

                // Victim blown violently backward with articulated BlownBack arms/head/legs recoil!
                float recoil = Mathf.Sin(Mathf.Clamp01(el / 0.58f) * Mathf.PI);
                SetChairPose(victim, ZodiacPose.BlownBack, Mathf.Max(0.25f, recoil), el == 0f);
                if (el == 0f) victim.TriggerSquash(-0.24f);

                // Punchy elastic "BÙM! x2" title pop!
                if (boomText != null)
                    boomText.transform.localScale = Vector3.one * Mathf.Lerp(0.25f, 1.08f, EaseOutBack(Mathf.Clamp01(el / 0.30f), 1.8f));

                StepPosedChairs();
                el += Dt;
                yield return null;
            }
            if (_cam != null) _cam.transform.position = heroCamPos;
            DestroyObj(flashCore);
            DestroyObj(shockRingH);
            DestroyObj(shockRingV);
            DestroyObj(lightGo);
            foreach (var pf in firePuffs) if (pf.tr != null) DestroyObj(pf.tr.gameObject);
            foreach (var db in debris) if (db.tr != null) DestroyObj(db.tr.gameObject);

            // Beat 4: Smoke clears revealing JET-BLACK CHARRED FACE coughing 2 cartoon smoke rings + rising head smoke!
            if (audio != null) audio.PlayMicro("cough_soot", 0.98f);
            var headWisps = new List<(Transform tr, Material mat, Vector3 basePos, float phase)>();
            for (int i = 0; i < 6; i++)
            {
                float a = (i / 6f) * Mathf.PI * 2f;
                Vector3 wp = vp + new Vector3(Mathf.Cos(a) * 0.22f, 1.75f, Mathf.Sin(a) * 0.22f);
                GameObject w = CreateGlassSphere(r, "SingedSmoke_" + i, wp, Vector3.one * 0.16f, new Color(0.22f, 0.22f, 0.25f, 0.62f));
                headWisps.Add((w.transform, w.GetComponent<Renderer>().sharedMaterial, wp, i * 0.18f));
            }
            GameObject coughRing1 = CreateGlassCylinder(r, "CoughPuff1", vp + vFwd * 0.42f + Vector3.up * 1.48f, new Vector3(0.18f, 0.06f, 0.18f), new Color(0.26f, 0.26f, 0.30f, 0.78f), vRot * Quaternion.Euler(90f, 0f, 0f));
            GameObject coughRing2 = CreateGlassCylinder(r, "CoughPuff2", vp + vFwd * 0.42f + Vector3.up * 1.48f, new Vector3(0.18f, 0.06f, 0.18f), new Color(0.26f, 0.26f, 0.30f, 0.78f), vRot * Quaternion.Euler(90f, 0f, 0f));
            coughRing2.SetActive(false);

            float coughDur = 1.05f;
            SetChairPose(victim, ZodiacPose.Coughing, 1f, true);
            el = 0f;
            while (el < coughDur)
            {
                float u = el / coughDur;
                if (_cam != null) _cam.transform.position = heroCamPos + OrganicCamDrift(el + 2.0f, 0.025f);
                StepPosedChairs();

                // Cough smoke puffs float forward & expand out of mouth!
                float p1 = Mathf.Clamp01(u / 0.65f);
                coughRing1.SetActive(p1 < 0.96f);
                coughRing1.transform.position = vp + vFwd * (0.45f + p1 * 1.15f) + Vector3.up * (1.48f + p1 * 0.35f);
                coughRing1.transform.localScale = new Vector3(0.18f + p1 * 0.42f, 0.06f, 0.18f + p1 * 0.42f);

                if (u > 0.44f)
                {
                    float p2 = Mathf.Clamp01((u - 0.44f) / 0.56f);
                    coughRing2.SetActive(p2 < 0.96f);
                    coughRing2.transform.position = vp + vFwd * (0.45f + p2 * 1.05f) + Vector3.up * (1.48f + p2 * 0.35f);
                    coughRing2.transform.localScale = new Vector3(0.18f + p2 * 0.38f, 0.06f, 0.18f + p2 * 0.38f);
                }

                // Thin curls of grey smoke wafting off singed head!
                for (int i = 0; i < headWisps.Count; i++)
                {
                    var w = headWisps[i];
                    float cyc = (el * 1.15f + w.phase) % 1f;
                    w.tr.position = w.basePos + new Vector3(Mathf.Sin(el * 5f + i) * 0.14f, cyc * 1.15f, Mathf.Cos(el * 4.5f + i) * 0.14f);
                    w.tr.localScale = Vector3.one * Mathf.Lerp(0.14f, 0.40f, cyc);
                    Color wc = new Color(0.24f, 0.24f, 0.28f, (1f - cyc) * 0.58f);
                    w.mat.color = wc; if (w.mat.HasProperty("_BaseColor")) w.mat.SetColor("_BaseColor", wc);
                }

                el += Dt;
                yield return null;
            }

            DestroyObj(boomText);
            DestroyObj(coughRing1);
            DestroyObj(coughRing2);
            foreach (var w in headWisps) if (w.tr != null) DestroyObj(w.tr.gameObject);
            RestoreSavedTransforms();

            if (counterSwapped && actorChair != null && targetChair != null)
            {
                Vector3 widePos = new Vector3(0f, 6.2f, -11.0f);
                yield return GlideCameraTo(widePos, Quaternion.LookRotation((new Vector3(0f, 1.1f, 0f) - widePos).normalized), 48f, 0.22f);
                yield return SwapChairsVisual(r, actorChair, targetChair, null);
            }
            yield return EaseCameraBack(0.34f);
        }

        private void ApplyCharredSootFace(Transform characterRoot)
        {
            if (characterRoot == null) return;
            foreach (Renderer ren in characterRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (ren == null || ren is ParticleSystemRenderer) continue;
                Material orig = ren.sharedMaterial;
                if (orig == null) continue;
                Color c = orig.HasProperty("_BaseColor") ? orig.GetColor("_BaseColor") : orig.color;

                // Keep pure bright-white eye highlights/sclera crisp white for hilarious Looney Tunes burnt-soot comedy!
                bool isWhiteEye = c.r > 0.90f && c.g > 0.90f && c.b > 0.90f;
                if (isWhiteEye) continue;

                _savedMaterials.Add((ren, orig));
                Color soot = Color.Lerp(c * 0.15f, new Color(0.06f, 0.055f, 0.065f), 0.80f);
                soot.a = 1f;
                ren.sharedMaterial = GetMat(soot, false);
            }
        }

        // ============================================================
        // 8. PHÁT SÚNG BẤT NGỜ — Point finger -> Laser sweeps & spinning red sniper reticle locks on terrified victim ->
        //    Dramatic cut to rooftop sniper -> bolt cock + zoom -> VIOLENT "PẰNG!" muzzle blast, rifle recoil,
        //    ejecting brass shell & tracer streak -> Supersonic cards with Mach shock rings SLAM into victim with whiplash!
        // ============================================================
        private IEnumerator AnimPhatSungBatNgo(Transform r, RocketChair3D actorChair, RocketChair3D targetChair,
            bool counterSwapped, int cardCount, Vector3 deckPos, RocketAudioManager audio)
        {
            RocketChair3D victim = counterSwapped ? actorChair : targetChair;
            RocketChair3D shooter = counterSwapped ? targetChair : actorChair;
            if (victim == null) yield break;

            SaveCamera();
            if (counterSwapped && actorChair != null && targetChair != null)
            {
                Vector3 widePos = new Vector3(0f, 6.2f, -11.0f);
                yield return GlideCameraTo(widePos, Quaternion.LookRotation((new Vector3(0f, 1.1f, 0f) - widePos).normalized), 48f, 0.24f);
                yield return SwapChairsVisual(r, actorChair, targetChair, audio);
            }

            Vector3 vp = victim.transform.position;
            Vector3 vFwd = victim.transform.forward;
            Vector3 vRight = victim.transform.right;
            Vector3 victimHead = vp + Vector3.up * 1.62f;
            Transform vBody = victim.CharacterHolder ?? victim.ChairAssembly;
            SaveTransform(vBody);

            // Beat 1: Attacker leans forward & thrusts RIGHT plush arm pointing straight at the victim!
            if (shooter != null && shooter != victim)
            {
                SetChairPose(shooter, ZodiacPose.Pointing, 1f, true);
                shooter.TriggerSquash(0.12f);
                Vector3 sp = shooter.transform.position;
                Vector3 dirToVic = (vp - sp);
                dirToVic.y = 0f;
                if (dirToVic.sqrMagnitude < 0.01f) dirToVic = shooter.transform.forward;
                dirToVic.Normalize();

                Vector3 handFallback = sp + dirToVic * 1.18f + (shooter.transform.right * 0.42f) + Vector3.up * 1.32f;
                Transform pointHand = BuildPointingHand(r, GetHandWorldPos(shooter, true, handFallback), Quaternion.LookRotation(dirToVic));
                float jabDur = 0.48f;
                float jel = 0f;
                while (jel < jabDur)
                {
                    float u = Mathf.Clamp01(jel / jabDur);
                    float jab = EaseOutBack(Mathf.Clamp01(u / 0.62f), 1.4f);
                    StepPosedChairs();
                    Vector3 pawOrigin = GetHandWorldPos(shooter, true, handFallback);
                    pointHand.position = pawOrigin + dirToVic * (jab * 0.50f);
                    pointHand.localScale = Vector3.one * (0.76f + Mathf.Sin(u * Mathf.PI) * 0.24f);
                    jel += Dt;
                    yield return null;
                }
                DestroyObj(pointHand.gameObject);
            }

            // Build distant tactical rooftop sniper high above the far arena edge!
            Vector3 sniperPos = new Vector3(1.2f, 6.4f, 14.5f);
            Vector3 aimDir = (victimHead - sniperPos).normalized;
            Transform sniper = BuildSniperSilhouette(r, sniperPos, Quaternion.LookRotation(aimDir));
            Transform riflePivot = sniper.Find("RiflePivot");
            Transform scopeGlint = sniper.Find("RiflePivot/ScopeGlint");

            // Beat 2: Tight tense close-up on VICTIM'S FACE as crimson laser sweeps & Tactical Crosshair LOCKS ON!
            Vector3 faceCamPos = vp + vFwd * 3.85f + vRight * 0.65f + Vector3.up * 1.98f;
            Quaternion faceCamRot = Quaternion.LookRotation((victimHead - faceCamPos).normalized);
            yield return GlideCameraTo(faceCamPos, faceCamRot, 42f, 0.22f);

            if (audio != null) audio.Play("laser_lock", 1.0f);
            Vector3 muzzleWorld = sniperPos + aimDir * 1.55f + Vector3.up * 0.14f;
            GameObject laser = CreateBeam(r, "RedLaser", muzzleWorld, victimHead + vRight * 1.4f, 0.042f, new Color(1f, 0.08f, 0.08f));
            GameObject dot = CreateSphere(r, "LaserDot", victimHead, Vector3.one * 0.16f, new Color(1f, 0.14f, 0.10f), true);
            Transform reticle = BuildSniperReticle(r, victimHead + vFwd * 0.45f, Quaternion.LookRotation((faceCamPos - victimHead).normalized));

            float lockDur = 0.88f;
            float el = 0f;
            while (el < lockDur)
            {
                float u = Mathf.Clamp01(el / lockDur);
                // Laser hunts briefly then SNAPS dead-center onto victim's forehead!
                float hunt = Mathf.Pow(1f - Mathf.Clamp01(u / 0.58f), 2f);
                Vector3 targetPt = victimHead + vRight * (Mathf.Sin(u * 14f) * 0.95f * hunt) + Vector3.up * (Mathf.Cos(u * 11f) * 0.45f * hunt);
                UpdateBeam(laser, muzzleWorld, targetPt, u > 0.58f ? 0.055f : 0.036f);
                dot.transform.position = targetPt + (faceCamPos - targetPt).normalized * 0.36f;
                dot.transform.localScale = Vector3.one * (0.14f + Mathf.Abs(Mathf.Sin(el * 36f)) * 0.09f);

                // Tactical red reticle spins & tightens sharply onto forehead!
                reticle.position = targetPt + (faceCamPos - targetPt).normalized * 0.42f;
                float rScale = u < 0.62f ? Mathf.Lerp(2.4f, 0.92f, u / 0.62f) : 0.92f + Mathf.Sin(el * 42f) * 0.06f;
                reticle.localScale = Vector3.one * rScale;
                if (u < 0.62f) reticle.Rotate(0f, 0f, Dt * 280f);

                // Victim freezes & shields face in pure articulated plush terror!
                SetChairPose(victim, ZodiacPose.CowerFear, Mathf.Lerp(0.45f, 1.1f, u), el == 0f);
                if (_cam != null) _cam.transform.position = faceCamPos + OrganicCamDrift(el, 0.022f);
                StepPosedChairs();
                el += Dt;
                yield return null;
            }
            DestroyObj(reticle.gameObject);

            // Beat 3: Dramatic hard cut to ROOFTOP SNIPER silhouetted against a HUGE glowing pale-blue full moon!
            if (audio != null) audio.PlayMicro("sniper_cock_bolt", 1.0f);
            Vector3 sniperCamBase = sniperPos + sniper.right * 3.25f + Vector3.up * 0.65f - sniper.forward * 0.65f;
            Vector3 sniperCamLook = sniperPos + sniper.forward * 0.55f + Vector3.up * 0.15f;
            // Dramatic glowing pale-blue moonlight disc right behind the sniper silhouette for razor-sharp high contrast!
            Vector3 moonDir = (sniperCamLook - sniperCamBase).normalized;
            GameObject moonBack = CreateSphere(r, "SniperMoonBackdrop", sniperCamLook + moonDir * 6.5f + Vector3.up * 0.6f,
                new Vector3(5.6f, 5.6f, 0.3f), new Color(0.68f, 0.80f, 0.98f), true);
            moonBack.transform.rotation = Quaternion.LookRotation(-moonDir);
            GameObject moonRimLightGo = new GameObject("SniperRimLight");
            moonRimLightGo.transform.SetParent(r, false);
            moonRimLightGo.transform.position = sniperPos - sniper.right * 2.2f + Vector3.up * 1.8f;
            Light rimLight = moonRimLightGo.AddComponent<Light>();
            rimLight.type = LightType.Point;
            rimLight.color = new Color(0.75f, 0.88f, 1f);
            rimLight.range = 10f;
            rimLight.intensity = 6.5f;

            if (_cam != null)
            {
                _cam.transform.position = sniperCamBase;
                _cam.transform.LookAt(sniperCamLook);
                _cam.fieldOfView = 44f;
            }

            // Bolt-cock tension zoom (0.44s)
            float cockDur = 0.44f;
            el = 0f;
            while (el < cockDur)
            {
                float u = el / cockDur;
                if (_cam != null) _cam.fieldOfView = Mathf.Lerp(44f, 36f, u * u);
                if (scopeGlint != null) scopeGlint.localScale = Vector3.one * (0.16f + Mathf.Sin(u * Mathf.PI) * 0.28f);
                if (riflePivot != null) riflePivot.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(u * Mathf.PI * 2f) * 4f);
                el += Dt;
                yield return null;
            }

            // "PẰNG!" — MASSIVE MUZZLE FLASH STAR + REAL BLAST LIGHT + VIOLENT RIFLE RECOIL + EJECTING BRASS SHELL + TRACER!
            if (audio != null)
            {
                audio.Play("sniper_shot", 1.0f);
                audio.PlayMicro("firework_explode", 0.55f, 1.35f);
            }
            DestroyObj(laser);
            DestroyObj(dot);

            Transform muzzleStar = BuildMuzzleFlashStar(r, muzzleWorld, Quaternion.LookRotation(aimDir));
            GameObject muzLightGo = new GameObject("SniperMuzzleLight");
            muzLightGo.transform.SetParent(r, false);
            muzLightGo.transform.position = muzzleWorld;
            Light muzLight = muzLightGo.AddComponent<Light>();
            muzLight.type = LightType.Point;
            muzLight.color = new Color(1f, 0.84f, 0.36f);
            muzLight.range = 14f;
            muzLight.intensity = 13f;

            // Ejecting spinning golden brass shell casing!
            GameObject shell = CreateCylinder(r, "BrassShell", sniperPos + Vector3.up * 0.22f, new Vector3(0.055f, 0.14f, 0.055f), new Color(1f, 0.82f, 0.22f), true);
            Vector3 shellVel = sniper.right * 2.8f + Vector3.up * 2.9f - sniper.forward * 0.7f;

            // Supersonic blinding tracer streak ripping down toward the card table!
            GameObject skyTracer = CreateBeam(r, "SkyTracer", muzzleWorld, muzzleWorld + aimDir * 1.5f, 0.12f, new Color(1f, 0.90f, 0.35f));

            // Gunsmoke puff bursting from muzzle brake
            GameObject muzSmoke = CreateGlassSphere(r, "MuzzleSmoke", muzzleWorld, Vector3.one * 0.25f, new Color(0.82f, 0.84f, 0.88f, 0.72f));
            Material muzSmokeMat = muzSmoke.GetComponent<Renderer>().sharedMaterial;

            float shotDur = 0.52f;
            el = 0f;
            while (el < shotDur)
            {
                float u = Mathf.Clamp01(el / shotDur);
                // Muzzle flash star explodes bright then cuts fast (0..0.18s)
                float fU = Mathf.Clamp01(el / 0.18f);
                muzzleStar.gameObject.SetActive(fU < 0.98f);
                muzzleStar.localScale = Vector3.one * Mathf.Lerp(0.4f, 1.85f, Mathf.Pow(fU, 0.45f)) * (1f - fU * 0.4f);
                muzLight.intensity = Mathf.Pow(1f - Mathf.Clamp01(el / 0.26f), 1.6f) * 13f;

                // Violent rifle recoil kick backward + muzzle climb!
                if (riflePivot != null)
                {
                    float kick = Mathf.Sin(Mathf.Clamp01(el / 0.22f) * Mathf.PI);
                    riflePivot.localPosition = new Vector3(0f, 0.08f * kick, -0.46f * kick);
                    riflePivot.localRotation = Quaternion.Euler(-16f * kick, 0f, 0f);
                }

                // Hard camera gunshot recoil jolt!
                if (_cam != null)
                {
                    float sh = Mathf.Pow(1f - u, 2.0f);
                    _cam.transform.position = sniperCamBase + new Vector3(Mathf.Sin(el * 95f) * 0.24f, Mathf.Cos(el * 110f) * 0.26f, -0.35f * sh) * sh;
                    _cam.fieldOfView = Mathf.Lerp(34f, 44f, Mathf.Clamp01(el / 0.16f));
                }

                // Spinning brass casing flies out in parabolic arc!
                shell.transform.position = sniperPos + Vector3.up * 0.22f + shellVel * el + new Vector3(0f, -5.2f * el * el, 0f);
                shell.transform.Rotate(680f * Dt, 420f * Dt, 540f * Dt);

                // Blazing tracer shoots full speed toward the table!
                float trStart = Mathf.Clamp01((el - 0.08f) / 0.22f);
                float trEnd = Mathf.Clamp01(el / 0.18f);
                skyTracer.SetActive(trStart < 0.98f);
                UpdateBeam(skyTracer, Vector3.Lerp(muzzleWorld, victimHead, trStart), Vector3.Lerp(muzzleWorld, victimHead, trEnd), 0.13f * (1f - trStart * 0.5f));

                // Muzzle brake gunsmoke expands & fades!
                muzSmoke.transform.position = muzzleWorld + aimDir * (0.4f + u * 1.4f) + Vector3.up * (u * 0.65f);
                muzSmoke.transform.localScale = Vector3.one * Mathf.Lerp(0.30f, 1.65f, u);
                Color msc = new Color(0.84f, 0.86f, 0.90f, (1f - u) * 0.68f);
                muzSmokeMat.color = msc; if (muzSmokeMat.HasProperty("_BaseColor")) muzSmokeMat.SetColor("_BaseColor", msc);

                el += Dt;
                yield return null;
            }
            DestroyObj(muzzleStar.gameObject);
            DestroyObj(muzLightGo);
            DestroyObj(moonBack);
            DestroyObj(moonRimLightGo);
            DestroyObj(shell);
            DestroyObj(skyTracer);
            DestroyObj(muzSmoke);
            DestroyObj(sniper.gameObject);

            // Beat 4: Snap to tight high-energy ACTION ANGLE framing Deck -> Victim as SUPERSONIC CARD BULLETS SLAM IN!
            Vector3 actionMid = Vector3.Lerp(deckPos, vp, 0.65f) + Vector3.up * 1.32f;
            ComputeViewerSideCam(actionMid, 5.25f, 2.35f, out Vector3 actCamPos, out Quaternion actCamRot);
            if (_cam != null)
            {
                _cam.transform.position = actCamPos;
                _cam.transform.rotation = actCamRot;
                _cam.fieldOfView = 47f;
            }

            GameObject pangText = SpawnWorldPopText(r, $"PẰNG! +{cardCount} LÁ!", vp + vRight * 0.95f + Vector3.up * 2.55f, new Color(1f, 0.28f, 0.18f));
            pangText.transform.localScale = Vector3.one * 0.25f;

            int shots = Mathf.Clamp(cardCount, 1, 6);
            Vector3 cardStart = deckPos + Vector3.up * 0.35f;
            Vector3 cardEnd = vp + Vector3.up * 1.38f;
            Vector3 cardDir = (cardEnd - cardStart).normalized;

            for (int i = 0; i < shots; i++)
            {
                if (audio != null)
                {
                    audio.PlayMicro("card_bullet_zip", 1.0f, 0.96f + i * 0.08f);
                    if (i > 0) audio.PlayMicro("sniper_shot", 0.58f, 1.12f + i * 0.06f);
                }

                // Razor-sharp glowing bullet card + blazing red-gold tracer tail + 3 Mach sonic rings!
                GameObject bulletCard = CreateBox(r, "SniperCard_" + i, cardStart, new Vector3(0.68f, 0.06f, 0.96f), new Color(1f, 0.26f, 0.20f), true, Quaternion.LookRotation(cardDir));
                GameObject tracer = CreateBeam(r, "CardTracer_" + i, cardStart, cardStart + cardDir * 0.5f, 0.11f, new Color(1f, 0.88f, 0.30f));
                GameObject machRing = CreateGlassCylinder(r, "MachRing_" + i, cardStart, new Vector3(0.55f, 0.03f, 0.55f), new Color(1f, 0.92f, 0.68f, 0.78f), Quaternion.LookRotation(cardDir) * Quaternion.Euler(90f, 0f, 0f));

                // Supersonic straight-line scream (0.20s!)
                float flyDur = 0.20f;
                el = 0f;
                while (el < flyDur)
                {
                    float u = Mathf.Clamp01(el / flyDur);
                    Vector3 cur = Vector3.Lerp(cardStart, cardEnd, u);
                    bulletCard.transform.position = cur;
                    bulletCard.transform.Rotate(0f, 0f, 920f * Dt);
                    UpdateBeam(tracer, Vector3.Lerp(cardStart, cur, 0.25f), cur, 0.10f * (1f - u * 0.4f));
                    machRing.transform.position = Vector3.Lerp(cardStart, cur, 0.65f);
                    float mSc = Mathf.Lerp(0.45f, 1.35f, u);
                    machRing.transform.localScale = new Vector3(mSc, 0.03f, mSc);
                    if (pangText != null)
                        pangText.transform.localScale = Vector3.one * Mathf.Lerp(pangText.transform.localScale.x, 1.12f, Dt * 12f);
                    el += Dt;
                    yield return null;
                }
                DestroyObj(bulletCard);
                DestroyObj(tracer);
                DestroyObj(machRing);

                // VIOLENT IMPACT EXPLOSION + HIT-FLASH LIGHT + VICTIM WHIPLASH + CAMERA JOLT!
                GameObject hitLightGo = new GameObject("CardHitLight_" + i);
                hitLightGo.transform.SetParent(r, false);
                hitLightGo.transform.position = cardEnd;
                Light hitLight = hitLightGo.AddComponent<Light>();
                hitLight.type = LightType.Point;
                hitLight.color = new Color(1f, 0.45f, 0.16f);
                hitLight.range = 8f;
                hitLight.intensity = 9f;

                GameObject hitRing = CreateGlassCylinder(r, "HitRing_" + i, cardEnd, new Vector3(0.4f, 0.04f, 0.4f), new Color(1f, 0.36f, 0.18f, 0.88f), Quaternion.LookRotation(cardDir) * Quaternion.Euler(90f, 0f, 0f));
                Transform impactStar = BuildMuzzleFlashStar(r, cardEnd + (actCamPos - cardEnd).normalized * 0.35f, Quaternion.LookRotation(cardDir));
                impactStar.localScale = Vector3.one * 0.85f;
                SpawnBurst(r, cardEnd, new Color(1f, 0.82f, 0.24f), 12, 1.35f, unlit: true);

                float impDur = 0.24f;
                el = 0f;
                while (el < impDur)
                {
                    float u = el / impDur;
                    hitLight.intensity = (1f - u) * 11f;
                    float hSc = Mathf.Lerp(0.55f, 3.1f, u);
                    hitRing.transform.localScale = new Vector3(hSc, 0.045f, hSc);
                    impactStar.gameObject.SetActive(u < 0.55f);
                    impactStar.localScale = Vector3.one * Mathf.Lerp(0.95f, 1.55f, u * 1.8f) * (1f - u);
                    // Natural articulated whiplash knockback + plush squash on bullet-card impact!
                    float whip = Mathf.Sin(u * Mathf.PI);
                    SetChairPose(victim, ZodiacPose.BlownBack, Mathf.Max(0.25f, whip), el == 0f);
                    if (el == 0f) victim.TriggerSquash(-0.18f);
                    StepPosedChairs();
                    // Sharp camera impact shake!
                    if (_cam != null)
                    {
                        float sh = 1f - u;
                        _cam.transform.position = actCamPos + new Vector3(Mathf.Sin(el * 88f) * 0.20f, Mathf.Cos(el * 96f) * 0.18f, 0f) * sh;
                    }
                    el += Dt;
                    yield return null;
                }
                if (_cam != null) _cam.transform.position = actCamPos;
                DestroyObj(hitLightGo);
                DestroyObj(hitRing);
                DestroyObj(impactStar.gameObject);
            }

            yield return WaitSec(0.35f);
            DestroyObj(pangText);
            RestoreSavedTransforms();

            if (counterSwapped && actorChair != null && targetChair != null)
            {
                Vector3 widePos = new Vector3(0f, 6.2f, -11.0f);
                yield return GlideCameraTo(widePos, Quaternion.LookRotation((new Vector3(0f, 1.1f, 0f) - widePos).normalized), 48f, 0.22f);
                yield return SwapChairsVisual(r, actorChair, targetChair, null);
            }
            yield return EaseCameraBack(0.32f);
        }

        private Transform BuildPointingHand(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("PointingHand").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;
            Color skin = new Color(1.0f, 0.86f, 0.68f);
            CreateSphere(g, "Fist", Vector3.zero, new Vector3(0.34f, 0.30f, 0.32f), skin, false);
            CreateCylinder(g, "PointFinger", new Vector3(0f, 0.05f, 0.36f), new Vector3(0.11f, 0.28f, 0.11f), skin, false, Quaternion.Euler(90f, 0f, 0f));
            CreateSphere(g, "Tip", new Vector3(0f, 0.05f, 0.64f), Vector3.one * 0.115f, skin, false);
            CreateBox(g, "TargetArrow", new Vector3(0f, 0.05f, 0.92f), new Vector3(0.22f, 0.22f, 0.06f), new Color(1f, 0.22f, 0.18f), true, Quaternion.Euler(0f, 0f, 45f));
            return g;
        }

        private Transform BuildSniperReticle(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("SniperReticle").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;
            Color red = new Color(1f, 0.14f, 0.12f);
            for (int i = 0; i < 12; i++)
            {
                float a = (i / 12f) * Mathf.PI * 2f;
                CreateBox(g, "Ring_" + i, new Vector3(Mathf.Cos(a) * 0.56f, Mathf.Sin(a) * 0.56f, 0f),
                    new Vector3(0.045f, 0.26f, 0.02f), red, true, Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg));
            }
            // 4 crisp tactical crosshair ticks pointing inward!
            CreateBox(g, "TickL", new Vector3(-0.46f, 0f, 0f), new Vector3(0.42f, 0.045f, 0.02f), red, true);
            CreateBox(g, "TickR", new Vector3(0.46f, 0f, 0f), new Vector3(0.42f, 0.045f, 0.02f), red, true);
            CreateBox(g, "TickU", new Vector3(0f, 0.46f, 0f), new Vector3(0.045f, 0.42f, 0.02f), red, true);
            CreateBox(g, "TickD", new Vector3(0f, -0.46f, 0f), new Vector3(0.045f, 0.42f, 0.02f), red, true);
            return g;
        }

        private Transform BuildMuzzleFlashStar(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("MuzzleFlashStar").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;
            // Blinding white-hot center + 6 jagged orange-yellow blast spikes + forward jet cone!
            CreateSphere(g, "Core", Vector3.zero, Vector3.one * 0.52f, new Color(1f, 0.99f, 0.85f), true);
            CreateCylinder(g, "ForwardJet", new Vector3(0f, 0f, 0.55f), new Vector3(0.36f, 0.55f, 0.36f), new Color(1f, 0.82f, 0.22f), true, Quaternion.Euler(90f, 0f, 0f));
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f;
                CreateBox(g, "Spike_" + i, new Vector3(0f, 0f, 0.12f), new Vector3(0.16f, 1.35f, 0.16f),
                    i % 2 == 0 ? new Color(1f, 0.90f, 0.28f) : new Color(1f, 0.46f, 0.08f), true, Quaternion.Euler(0f, 0f, a));
            }
            return g;
        }

        // ============================================================
        // 9. CHÍCH ĐIỆN — 2 looming dark shadow enforcers march in on LEFT & RIGHT (front open!),
        //    jab twin live stun batons into victim -> 6 real-time jagged branching lightning arcs
        //    (white-hot core + electric cyan halo), high-voltage strobe PointLight, glowing X-Ray shell
        //    with detailed skeleton inside, flying white-hot sparks, violent spasms & ozone smoke aftershock!
        // ============================================================
        private IEnumerator AnimElectricShock(Transform r, RocketChair3D actorChair, RocketChair3D targetChair,
            bool counterSwapped, bool quickTick, RocketAudioManager audio)
        {
            RocketChair3D victim = counterSwapped ? actorChair : targetChair;
            if (victim == null) yield break;

            SaveCamera();
            if (counterSwapped && actorChair != null && targetChair != null)
            {
                Vector3 widePos = new Vector3(0f, 6.2f, -11.0f);
                yield return GlideCameraTo(widePos, Quaternion.LookRotation((new Vector3(0f, 1.1f, 0f) - widePos).normalized), 48f, 0.24f);
                yield return SwapChairsVisual(r, actorChair, targetChair, audio);
            }

            Vector3 p = victim.transform.position;
            Vector3 fwd = victim.transform.forward;
            Vector3 right = victim.transform.right;
            Quaternion rot = victim.transform.rotation;

            // Hero front close-up framing BOTH looming shadow enforcers on Left & Right + convulsing victim center!
            Vector3 heroCamPos = p + fwd * 4.75f + right * 0.25f + Vector3.up * 2.08f;
            Quaternion heroCamRot = Quaternion.LookRotation((p + Vector3.up * 1.42f - heroCamPos).normalized);
            yield return GlideCameraTo(heroCamPos, heroCamRot, 46f, quickTick ? 0.16f : 0.28f);

            // 2 tall looming dark shadow enforcers stride in from LEFT & RIGHT (front completely open!)
            Vector3 leftStart = p - right * 2.55f;
            Vector3 leftEnd = p - right * 1.38f;
            Vector3 rightStart = p + right * 2.55f;
            Vector3 rightEnd = p + right * 1.38f;

            Transform leftGuard = BuildShadowGuard(r, quickTick ? leftEnd : leftStart, Quaternion.LookRotation(right));
            Transform rightGuard = BuildShadowGuard(r, quickTick ? rightEnd : rightStart, Quaternion.LookRotation(-right));
            Transform leftBaton = leftGuard.Find("BatonPivot");
            Transform rightBaton = rightGuard.Find("BatonPivot");

            if (!quickTick)
            {
                if (audio != null) audio.PlayMicro("heavy_footsteps", 0.96f);
                float marchDur = 0.58f;
                float mel = 0f;
                SetChairPose(victim, ZodiacPose.CowerFear, 0.9f, true);
                while (mel < marchDur)
                {
                    float u = Mathf.Clamp01(mel / marchDur);
                    float s = EaseInOutCubic(u);
                    float stepPhase = u * Mathf.PI * 3f;
                    float stepBob = Mathf.Abs(Mathf.Sin(stepPhase)) * 0.13f;
                    float sway = Mathf.Sin(stepPhase) * 6.5f;
                    leftGuard.position = Vector3.Lerp(leftStart, leftEnd, s) + Vector3.up * stepBob;
                    rightGuard.position = Vector3.Lerp(rightStart, rightEnd, s) + Vector3.up * stepBob;
                    leftGuard.rotation = Quaternion.LookRotation(right) * Quaternion.Euler(4f, 0f, sway);
                    rightGuard.rotation = Quaternion.LookRotation(-right) * Quaternion.Euler(4f, 0f, -sway);
                    // Batons raise menacingly as they close in!
                    if (leftBaton != null) leftBaton.localRotation = Quaternion.Euler(Mathf.Lerp(28f, -4f, s), 0f, 0f);
                    if (rightBaton != null) rightBaton.localRotation = Quaternion.Euler(Mathf.Lerp(28f, -4f, s), 0f, 0f);
                    StepPosedChairs();
                    mel += Dt;
                    yield return null;
                }
                leftGuard.position = leftEnd;
                rightGuard.position = rightEnd;
                leftGuard.rotation = Quaternion.LookRotation(right);
                rightGuard.rotation = Quaternion.LookRotation(-right);
            }

            // Detailed X-Ray skeleton inside a translucent glowing electric-cyan aura shell!
            Transform skeleton = BuildCartoonSkeleton(r, p + Vector3.up * 1.24f, rot);
            GameObject xrayAura = CreateGlassSphere(r, "XRayElectricAura", p + Vector3.up * 1.28f,
                new Vector3(1.18f, 1.62f, 1.05f), new Color(0.18f, 0.78f, 1f, 0.44f));
            Material auraMat = xrayAura.GetComponent<Renderer>().sharedMaterial;
            skeleton.gameObject.SetActive(false);
            xrayAura.SetActive(false);

            Transform body = victim.CharacterHolder ?? victim.ChairAssembly;
            SaveTransform(body);
            Vector3 bodyOrigPos = body != null ? body.localPosition : Vector3.zero;

            // Real high-voltage strobing PointLight (white-hot <-> deep electric blue!)
            GameObject zapLightGo = new GameObject("ElectricShockLight");
            zapLightGo.transform.SetParent(r, false);
            zapLightGo.transform.position = p + Vector3.up * 1.55f + fwd * 0.55f;
            Light zapLight = zapLightGo.AddComponent<Light>();
            zapLight.type = LightType.Point;
            zapLight.color = new Color(0.45f, 0.92f, 1f);
            zapLight.range = 10f;
            zapLight.intensity = 10f;

            // Subtle scene darkness dip so the white-hot electric bolts POP like real high-voltage plasma!
            Color origBg = _cam != null ? _cam.backgroundColor : new Color(0.055f, 0.075f, 0.135f);
            if (_cam != null) _cam.backgroundColor = new Color(0.015f, 0.025f, 0.065f);

            // 8 Live Procedural Jagged High-Voltage Lightning Arcs (razor-thin blinding white core + translucent cyan plasma halo, 7 segments each!)
            const int arcCount = 8;
            const int segsPerArc = 7;
            var arcCores = new GameObject[arcCount, segsPerArc];
            var arcHalos = new GameObject[arcCount, segsPerArc];
            Material haloGlowMat = GetTransparentMat(new Color(0.16f, 0.84f, 1f, 0.46f));
            for (int a = 0; a < arcCount; a++)
            for (int s = 0; s < segsPerArc; s++)
            {
                arcCores[a, s] = CreateBeam(r, $"BoltCore_{a}_{s}", p, p + Vector3.up * 0.1f, 0.020f, Color.white);
                GameObject hGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                hGo.name = $"BoltHalo_{a}_{s}";
                hGo.transform.SetParent(r, false);
                hGo.GetComponent<Renderer>().sharedMaterial = haloGlowMat;
                StripCollider(hGo);
                arcHalos[a, s] = hGo;
            }

            // 20 Physics-driven white-hot & electric-blue flying sparks spitting off contact points!
            var sparks = new List<(Transform tr, Vector3 origin, Vector3 vel, float phase, float life)>();
            for (int i = 0; i < 20; i++)
            {
                bool isLeft = i % 2 == 0;
                Vector3 spOrig = p + (isLeft ? -right * 0.48f : right * 0.48f) + Vector3.up * (1.18f + (i % 3) * 0.18f);
                float a = (i / 20f) * Mathf.PI * 2f;
                Vector3 vel = new Vector3(Mathf.Cos(a) * (2.4f + (i % 4) * 0.7f), 1.8f + (i % 3) * 1.1f, Mathf.Sin(a) * (2.4f + (i % 4) * 0.7f));
                GameObject sp = CreateBox(r, "ZapSpark_" + i, spOrig, new Vector3(0.045f, 0.045f, 0.24f),
                    i % 3 == 0 ? Color.white : (i % 3 == 1 ? new Color(0.32f, 0.94f, 1f) : new Color(0.95f, 0.92f, 0.35f)), true);
                sparks.Add((sp.transform, spOrig, vel, (i * 0.11f) % 1f, 0.38f + (i % 3) * 0.10f));
            }

            if (audio != null)
            {
                audio.Play("electric_zap", 1.0f);
                audio.PlayMicro("skeleton_rattle", 0.92f);
            }
            GameObject zapText = SpawnWorldPopText(r, "TẸT TẸT TẸT!", p + Vector3.up * 2.55f, new Color(0.45f, 0.96f, 1f));

            // Main high-voltage electrocution shock phase!
            float dur = quickTick ? 1.18f : 1.95f;
            float el = 0f;
            var rng = new System.Random(1337);
            Vector3 leftContact = p - right * 0.45f + Vector3.up * 1.24f;
            Vector3 rightContact = p + right * 0.45f + Vector3.up * 1.24f;

            while (el < dur)
            {
                // Jab both batons aggressively into victim's sides with micro-vibrations!
                if (leftBaton != null)
                {
                    leftBaton.localPosition = new Vector3(0f, 0f, 0.24f + Mathf.Sin(el * 65f) * 0.04f);
                    leftBaton.localRotation = Quaternion.Euler(Mathf.Sin(el * 55f) * 6f, 0f, 0f);
                }
                if (rightBaton != null)
                {
                    rightBaton.localPosition = new Vector3(0f, 0f, 0.24f + Mathf.Cos(el * 65f) * 0.04f);
                    rightBaton.localRotation = Quaternion.Euler(Mathf.Cos(el * 55f) * 6f, 0f, 0f);
                }

                // Rapid realistic X-Ray Skeleton + Glowing Electric Aura strobe (~14 Hz)!
                int strobeTick = Mathf.FloorToInt(el * 15f);
                bool showXray = (strobeTick % 2 == 0);
                skeleton.gameObject.SetActive(showXray);
                xrayAura.SetActive(showXray);

                Vector3 spasm = new Vector3(
                    Mathf.Sin(el * 112f) * 0.095f,
                    Mathf.Abs(Mathf.Cos(el * 94f)) * 0.065f,
                    Mathf.Cos(el * 86f) * 0.075f);
                Quaternion spasmRot = Quaternion.Euler(
                    -10f + Mathf.Sin(el * 96f) * 9f,
                    Mathf.Cos(el * 82f) * 14f,
                    Mathf.Sin(el * 108f) * 12f);

                if (body != null)
                {
                    body.gameObject.SetActive(!showXray);
                    body.localPosition = bodyOrigPos + spasm * 0.55f;
                }
                SetChairPose(victim, ZodiacPose.ElectricSpasm, 1f, el == 0f);
                StepPosedChairs();
                skeleton.position = p + Vector3.up * 1.24f + spasm;
                skeleton.rotation = rot * spasmRot;
                xrayAura.transform.position = p + Vector3.up * 1.28f + spasm;
                float auraSc = 1f + Mathf.Sin(el * 48f) * 0.08f;
                xrayAura.transform.localScale = new Vector3(1.18f * auraSc, 1.62f * auraSc, 1.05f * auraSc);
                Color ac = showXray ? new Color(0.22f, 0.84f, 1f, 0.42f) : new Color(0.10f, 0.45f, 0.95f, 0.18f);
                auraMat.color = ac; if (auraMat.HasProperty("_BaseColor")) auraMat.SetColor("_BaseColor", ac);

                // Blinding high-frequency electric strobe PointLight!
                zapLight.intensity = showXray ? 12.5f : 3.2f;
                zapLight.color = (strobeTick % 3 == 0) ? new Color(0.92f, 0.98f, 1f) : new Color(0.24f, 0.84f, 1f);

                // Update ALL 8 jagged branching high-voltage lightning bolts in real time!
                Vector3 lTip = p - right * 0.88f + Vector3.up * 1.30f;
                Vector3 rTip = p + right * 0.88f + Vector3.up * 1.30f;
                // Arc 0 & 1: Left & Right Baton prong -> victim torso (intense primary high-voltage arcs!)
                UpdateJaggedArc(arcCores, arcHalos, 0, segsPerArc, lTip, leftContact + new Vector3(0f, ((float)rng.NextDouble() - 0.5f) * 0.45f, 0.15f), 0.22f, rng);
                UpdateJaggedArc(arcCores, arcHalos, 1, segsPerArc, rTip, rightContact + new Vector3(0f, ((float)rng.NextDouble() - 0.5f) * 0.45f, 0.15f), 0.22f, rng);
                // Arc 2 & 3: Branching plasma filaments arcing across head, ears & shoulders!
                UpdateJaggedArc(arcCores, arcHalos, 2, segsPerArc,
                    lTip, p + Vector3.up * 2.15f + right * (((float)rng.NextDouble() - 0.5f) * 0.70f) + fwd * 0.22f, 0.30f, rng);
                UpdateJaggedArc(arcCores, arcHalos, 3, segsPerArc,
                    rTip, p + Vector3.up * 2.05f + right * (((float)rng.NextDouble() - 0.5f) * 0.70f) + fwd * 0.22f, 0.30f, rng);
                // Arc 4 & 5: Cross-chest & face crackling Tesla arcs!
                UpdateJaggedArc(arcCores, arcHalos, 4, segsPerArc,
                    leftContact + fwd * 0.28f, rightContact + fwd * 0.28f + Vector3.up * 0.32f, 0.28f, rng);
                UpdateJaggedArc(arcCores, arcHalos, 5, segsPerArc,
                    p + Vector3.up * 2.18f + fwd * 0.18f, p + Vector3.up * 0.78f + fwd * 0.38f + right * (((float)rng.NextDouble() - 0.5f) * 0.65f), 0.26f, rng);
                // Arc 6 & 7: Grounding high-voltage tendrils jumping from chair legs to the floor!
                UpdateJaggedArc(arcCores, arcHalos, 6, segsPerArc,
                    p - right * 0.45f + Vector3.up * 0.85f, p - right * (1.10f + (float)rng.NextDouble() * 0.45f) + Vector3.up * 0.04f, 0.24f, rng);
                UpdateJaggedArc(arcCores, arcHalos, 7, segsPerArc,
                    p + right * 0.45f + Vector3.up * 0.85f, p + right * (1.10f + (float)rng.NextDouble() * 0.45f) + Vector3.up * 0.04f, 0.24f, rng);

                // Update 20 fast-flying directional white-hot & cyan sparks!
                for (int i = 0; i < sparks.Count; i++)
                {
                    var sp = sparks[i];
                    float age = (el + sp.phase) % sp.life;
                    Vector3 cur = sp.origin + sp.vel * age + new Vector3(0f, -6.5f * age * age, 0f);
                    if (cur.y < 0.05f) { sp.tr.gameObject.SetActive(false); continue; }
                    sp.tr.gameObject.SetActive(true);
                    sp.tr.position = cur;
                    Vector3 vCur = sp.vel + new Vector3(0f, -13f * age, 0f);
                    if (vCur.sqrMagnitude > 0.01f) sp.tr.rotation = Quaternion.LookRotation(vCur.normalized);
                    float fade = 1f - age / sp.life;
                    sp.tr.localScale = new Vector3(0.045f * fade, 0.045f * fade, 0.28f * fade);
                }

                // High-voltage micro-jitter camera shake!
                if (_cam != null)
                {
                    _cam.transform.position = heroCamPos + new Vector3(
                        Mathf.Sin(el * 115f) * 0.11f,
                        Mathf.Cos(el * 128f) * 0.09f, 0f);
                }
                if (zapText != null)
                    zapText.transform.localScale = Vector3.one * (1.0f + (showXray ? 0.16f : 0f));

                el += Dt;
                yield return null;
            }

            // Clean up active shock arcs & switch back to solid victim for comedic aftershock beat!
            if (_cam != null)
            {
                _cam.transform.position = heroCamPos;
                _cam.backgroundColor = origBg;
            }
            if (body != null) body.gameObject.SetActive(true);
            skeleton.gameObject.SetActive(false);
            xrayAura.SetActive(false);
            for (int a = 0; a < arcCount; a++)
            for (int s = 0; s < segsPerArc; s++)
            {
                DestroyObj(arcCores[a, s]);
                DestroyObj(arcHalos[a, s]);
            }
            foreach (var sp in sparks) if (sp.tr != null) DestroyObj(sp.tr.gameObject);
            DestroyObj(zapLightGo);
            DestroyObj(zapText);

            // Brief funny aftershock: guards pull back & victim slumps smoking with 1 final mini-twitch!
            var ozoneWisps = new List<(Transform tr, Material mat, Vector3 basePos, float phase)>();
            for (int i = 0; i < 5; i++)
            {
                float a = (i / 5f) * Mathf.PI * 2f;
                Vector3 wp = p + new Vector3(Mathf.Cos(a) * 0.22f, 1.78f, Mathf.Sin(a) * 0.22f);
                GameObject w = CreateGlassSphere(r, "OzoneSmoke_" + i, wp, Vector3.one * 0.15f, new Color(0.68f, 0.86f, 0.96f, 0.52f));
                ozoneWisps.Add((w.transform, w.GetComponent<Renderer>().sharedMaterial, wp, i * 0.20f));
            }
            float afterDur = quickTick ? 0.30f : 0.60f;
            SetChairPose(victim, ZodiacPose.Coughing, 1f, true);
            el = 0f;
            while (el < afterDur)
            {
                float u = Mathf.Clamp01(el / afterDur);
                float s = EaseInOutCubic(u);
                leftGuard.position = Vector3.Lerp(leftEnd, leftStart, s);
                rightGuard.position = Vector3.Lerp(rightEnd, rightStart, s);
                if (body != null) body.localPosition = bodyOrigPos;
                StepPosedChairs();
                for (int i = 0; i < ozoneWisps.Count; i++)
                {
                    var w = ozoneWisps[i];
                    float cyc = (el * 1.4f + w.phase) % 1f;
                    w.tr.position = w.basePos + new Vector3(Mathf.Sin(el * 6f + i) * 0.12f, cyc * 0.95f, 0f);
                    w.tr.localScale = Vector3.one * Mathf.Lerp(0.12f, 0.36f, cyc);
                    Color wc = new Color(0.68f, 0.88f, 1f, (1f - cyc) * 0.48f);
                    w.mat.color = wc; if (w.mat.HasProperty("_BaseColor")) w.mat.SetColor("_BaseColor", wc);
                }
                el += Dt;
                yield return null;
            }

            foreach (var w in ozoneWisps) if (w.tr != null) DestroyObj(w.tr.gameObject);
            RestoreSavedTransforms();
            DestroyObj(leftGuard.gameObject);
            DestroyObj(rightGuard.gameObject);
            DestroyObj(skeleton.gameObject);
            DestroyObj(xrayAura);

            if (counterSwapped && actorChair != null && targetChair != null)
            {
                Vector3 widePos = new Vector3(0f, 6.2f, -11.0f);
                yield return GlideCameraTo(widePos, Quaternion.LookRotation((new Vector3(0f, 1.1f, 0f) - widePos).normalized), 48f, 0.22f);
                yield return SwapChairsVisual(r, actorChair, targetChair, null);
            }
            yield return EaseCameraBack(0.30f);
        }

        private static void UpdateJaggedArc(GameObject[,] cores, GameObject[,] halos, int arcIdx, int segs,
            Vector3 start, Vector3 end, float jitter, System.Random rng)
        {
            Vector3 prev = start;
            for (int s = 0; s < segs; s++)
            {
                float u = (s + 1) / (float)segs;
                Vector3 next = Vector3.Lerp(start, end, u);
                if (s < segs - 1)
                {
                    next += new Vector3(
                        ((float)rng.NextDouble() * 2f - 1f) * jitter,
                        ((float)rng.NextDouble() * 2f - 1f) * jitter,
                        ((float)rng.NextDouble() * 2f - 1f) * jitter);
                }
                float w = 0.017f + (float)rng.NextDouble() * 0.014f;
                UpdateBeam(cores[arcIdx, s], prev, next, w);
                UpdateBeam(halos[arcIdx, s], prev, next, w * 3.1f);
                prev = next;
            }
        }

        // ============================================================
        // 10. HỒI CHIỀU TRỜI MƯA — Rolling dark storm clouds + Sculpted 8-panel umbrellas pop open over
        //     ALL alive players + dense slanted rain curtains & splash ripples -> MASSIVE branching
        //     sky-to-ground lightning bolt + blinding flash + charred smoking umbrella & soot-face victim!
        // ============================================================
        private IEnumerator AnimRainLightningStrike(Transform r, RocketChair3D[] aliveChairs, RocketChair3D struckChair, RocketAudioManager audio)
        {
            SaveCamera();
            bool largeTable = aliveChairs != null && aliveChairs.Length > 4;
            Vector3 widePos = largeTable ? new Vector3(0f, 7.0f, -14.8f) : new Vector3(0f, 5.4f, -11.4f);
            Quaternion wideRot = Quaternion.LookRotation((new Vector3(0f, 1.85f, 0.15f) - widePos).normalized);
            yield return GlideCameraTo(widePos, wideRot, largeTable ? 54f : 48f, 0.26f);

            Color stormBg = new Color(0.025f, 0.038f, 0.075f);
            if (_cam != null) _cam.backgroundColor = stormBg;
            if (audio != null) audio.PlayAmbient("rain_storm", 0.92f);

            // Rolling 3D dark storm clouds drifting overhead across the arena!
            Transform clouds = new GameObject("StormClouds").transform;
            clouds.SetParent(r, false);
            for (int c = 0; c < 14; c++)
            {
                float cx = (c % 7 - 3) * 2.4f + (c % 2) * 0.6f;
                float cz = (c / 7 - 0.5f) * 4.5f;
                CreateSphere(clouds, "Cloud_" + c, new Vector3(cx, 6.8f + (c % 3) * 0.45f, cz),
                    new Vector3(3.4f + (c % 3) * 0.7f, 1.35f, 2.8f),
                    c % 2 == 0 ? new Color(0.14f, 0.16f, 0.24f) : new Color(0.19f, 0.22f, 0.30f), false);
            }

            // Sculpted 8-panel colorful umbrellas pop open with crisp elastic spring as ALL alive plushies lift their right arm!
            if (audio != null) audio.PlayMicro("umbrella_open_pop", 1.0f);
            Color[] colors = { new Color(0.22f, 0.68f, 0.98f), new Color(0.96f, 0.32f, 0.32f), new Color(0.24f, 0.84f, 0.52f), new Color(0.98f, 0.76f, 0.20f) };
            var umbrellas = new List<(Transform umb, RocketChair3D owner)>();
            Transform victimUmbrella = null;
            for (int i = 0; i < aliveChairs.Length; i++)
            {
                if (aliveChairs[i] == null) continue;
                SetChairPose(aliveChairs[i], ZodiacPose.HoldUmbrella, 1f, true);
                aliveChairs[i].TriggerSquash(0.08f);
                Transform umb = BuildUmbrella(r, aliveChairs[i].transform.position + Vector3.up * 2.55f, colors[i % colors.Length]);
                umb.localScale = new Vector3(0.12f, 1f, 0.12f);
                umbrellas.Add((umb, aliveChairs[i]));
                if (aliveChairs[i] == struckChair) victimUmbrella = umb;
            }

            // 54 dense slanted translucent rain streaks + 12 floor splash rings!
            var rainDrops = new List<Transform>();
            for (int i = 0; i < 54; i++)
            {
                Vector3 rp = new Vector3((i % 9 - 4) * 1.65f + (i % 3) * 0.35f, 0.5f + (i % 6) * 1.25f, (i / 9 - 2.5f) * 1.9f);
                rainDrops.Add(CreateGlassBox(r, "Rain_" + i, rp, new Vector3(0.032f, 0.92f, 0.032f),
                    new Color(0.72f, 0.88f, 1f, 0.58f)).transform);
                rainDrops[i].rotation = Quaternion.Euler(0f, 0f, 11f);
            }
            var rainRipples = new List<(Transform tr, float phase)>();
            for (int i = 0; i < 10; i++)
            {
                float a = (i / 10f) * Mathf.PI * 2f;
                GameObject rp = CreateGlassCylinder(r, "RainRip_" + i, new Vector3(Mathf.Cos(a) * 3.8f, 0.04f, Mathf.Sin(a) * 2.8f),
                    new Vector3(0.2f, 0.01f, 0.2f), new Color(0.75f, 0.92f, 1f, 0.45f));
                rainRipples.Add((rp.transform, i * 0.19f));
            }

            float rainDur = 1.42f;
            float el = 0f;
            while (el < rainDur)
            {
                // Pop-open spring on umbrellas during first 0.32s + gentle wind sway in each player's raised paw!
                float uPop = Mathf.Clamp01(el / 0.32f);
                float umbW = Mathf.Lerp(0.12f, 1.0f, EaseOutBack(uPop, 1.55f));
                for (int i = 0; i < umbrellas.Count; i++)
                {
                    if (umbrellas[i].umb == null) continue;
                    umbrellas[i].umb.localScale = new Vector3(umbW, 1f, umbW);
                    umbrellas[i].umb.rotation = Quaternion.Euler(Mathf.Sin(el * 3.2f + i) * 4.5f, 0f, Mathf.Cos(el * 2.8f + i) * 5.5f);
                }
                StepPosedChairs();

                clouds.position = new Vector3(Mathf.Sin(el * 0.8f) * 0.65f, 0f, 0f);
                foreach (Transform rd in rainDrops)
                {
                    rd.position += new Vector3(-2.4f, -13.5f, 0f) * Dt;
                    if (rd.position.y < 0.1f) rd.position = new Vector3(rd.position.x + 1.2f, 7.6f, rd.position.z);
                }
                for (int i = 0; i < rainRipples.Count; i++)
                {
                    float cyc = (el * 2.2f + rainRipples[i].phase) % 1f;
                    float rs = Mathf.Lerp(0.15f, 0.95f, cyc);
                    rainRipples[i].tr.localScale = new Vector3(rs, 0.01f, rs);
                }

                // Tense pre-strike sky rumble flicker!
                if (_cam != null)
                {
                    bool preFlash = (el > 0.92f && el < 0.99f);
                    _cam.backgroundColor = preFlash ? new Color(0.24f, 0.28f, 0.42f) : stormBg;
                }
                el += Dt;
                yield return null;
            }

            // MASSIVE BRANCHING HIGH-VOLTAGE LIGHTNING STRIKE "ĐOÀNG!" ON THE UNLUCKY PLAYER!
            if (struckChair != null)
            {
                if (audio != null) audio.Play("thunder_strike", 1.0f);
                Vector3 hitTop = struckChair.transform.position + Vector3.up * 2.55f;
                Vector3 skyTop = hitTop + new Vector3(0.45f, 5.8f, 0f);

                // Blinding real lightning PointLight!
                GameObject lGo = new GameObject("ThunderLight");
                lGo.transform.SetParent(r, false);
                lGo.transform.position = hitTop + Vector3.up * 1.2f;
                Light tLight = lGo.AddComponent<Light>();
                tLight.type = LightType.Point;
                tLight.color = new Color(0.92f, 0.97f, 1f);
                tLight.range = 18f;
                tLight.intensity = 15f;

                Transform bolt = BuildLightningBolt(r, skyTop, hitTop);
                GameObject strikeRing = CreateGlassCylinder(r, "ThunderRing", hitTop, new Vector3(0.5f, 0.05f, 0.5f), new Color(1f, 0.96f, 0.45f, 0.86f));
                GameObject popTxt = SpawnWorldPopText(r, "ĐOÀNG! BỐC 5 LÁ!", hitTop + Vector3.up * 1.25f, new Color(1f, 0.95f, 0.28f));

                // Char the struck umbrella black & briefly char victim's face with rising smoke!
                if (victimUmbrella != null)
                {
                    foreach (Renderer ren in victimUmbrella.GetComponentsInChildren<Renderer>())
                        ren.sharedMaterial = GetMat(new Color(0.08f, 0.08f, 0.10f), false);
                }
                Transform vBody = struckChair.CharacterHolder ?? struckChair.ChairAssembly;
                SaveTransform(vBody);
                ApplyCharredSootFace(vBody);
                SpawnBurst(r, hitTop, new Color(1f, 0.95f, 0.42f), 16, 2.2f, unlit: true);

                float strikeDur = 1.15f;
                el = 0f;
                while (el < strikeDur)
                {
                    float u = el / strikeDur;
                    bool boltOn = el < 0.46f && (Mathf.FloorToInt(el * 28f) % 2 == 0 || el < 0.16f);
                    bolt.gameObject.SetActive(boltOn);
                    tLight.intensity = boltOn ? 15f : Mathf.Lerp(5f, 0f, u);
                    if (_cam != null)
                    {
                        _cam.backgroundColor = boltOn ? new Color(0.52f, 0.58f, 0.78f) : stormBg;
                        float sh = Mathf.Pow(1f - Mathf.Clamp01(el / 0.55f), 1.6f);
                        _cam.transform.position = widePos + new Vector3(Mathf.Sin(el * 95f) * 0.26f, Mathf.Cos(el * 110f) * 0.24f, 0f) * sh;
                    }
                    float rSc = Mathf.Lerp(0.5f, 4.2f, Mathf.Clamp01(el / 0.48f));
                    strikeRing.SetActive(el < 0.48f);
                    strikeRing.transform.localScale = new Vector3(rSc, 0.05f, rSc);
                    if (el < 0.58f) SetChairPose(struckChair, ZodiacPose.ElectricSpasm, 1f, el == 0f);
                    else SetChairPose(struckChair, ZodiacPose.Coughing, 1f, false);
                    if (el == 0f) struckChair.TriggerSquash(-0.22f);
                    if (victimUmbrella != null && el > 0.20f)
                        victimUmbrella.rotation = Quaternion.Euler(Mathf.Lerp(0f, 24f, EaseOutCubic(u)), 0f, Mathf.Lerp(0f, -18f, EaseOutCubic(u)));
                    StepPosedChairs();
                    el += Dt;
                    yield return null;
                }
                DestroyObj(bolt.gameObject);
                DestroyObj(strikeRing);
                DestroyObj(lGo);
                DestroyObj(popTxt);
                RestoreSavedTransforms();
            }
            if (_cam != null) _cam.backgroundColor = _savedCamBg;
            yield return EaseCameraBack(0.32f);
        }

        // ============================================================
        // 11. AI BIẾT GÌ ĐÂU — Hero close-up on 3 Random Comedy Skits!
        //     0 = glowing smartphone + floating 3D notes ♪♫ while whistling away,
        //     1 = stomach-rumble wave rings + frantic dust-cloud sprint off-stage & back,
        //     2 = hilarious springy arm-flailing goofy dance with bouncing comic stars!
        // ============================================================
        private IEnumerator AnimAiBietGiDau(Transform r, RocketChair3D chair, int variant, RocketAudioManager audio)
        {
            if (chair == null) yield break;
            SaveCamera();
            int v = ((variant % 3) + 3) % 3;
            Transform body = chair.CharacterHolder ?? chair.ChairAssembly;
            SaveTransform(body);
            Vector3 p = chair.transform.position;
            Vector3 fwd = chair.transform.forward;
            Vector3 right = chair.transform.right;

            Vector3 heroCamPos = p + fwd * 4.45f + right * 0.65f + Vector3.up * 2.05f;
            Quaternion heroCamRot = Quaternion.LookRotation((p + Vector3.up * 1.42f - heroCamPos).normalized);
            yield return GlideCameraTo(heroCamPos, heroCamRot, 46f, 0.24f);

            if (v == 0)
            {
                // Glowing smartphone lifted right up to plush character's ear while head turns casually away whistling!
                if (audio != null) audio.PlayMicro("phone_ring_short", 0.96f);
                SetChairPose(chair, ZodiacPose.PhoneWhistle, 1f, true);
                Vector3 phoneFallback = p + right * 0.56f + fwd * 0.22f + Vector3.up * 1.62f;
                Transform phone = new GameObject("SmartPhone").transform;
                phone.SetParent(r, false);
                phone.position = GetHandWorldPos(chair, true, phoneFallback);
                phone.rotation = chair.transform.rotation * Quaternion.Euler(0f, -20f, -14f);
                CreateBox(phone, "Case", Vector3.zero, new Vector3(0.06f, 0.36f, 0.20f), new Color(0.14f, 0.16f, 0.22f), false);
                CreateBox(phone, "Screen", new Vector3(-0.032f, 0f, 0f), new Vector3(0.01f, 0.30f, 0.16f), new Color(0.38f, 0.88f, 1f), true);

                GameObject txt = SpawnWorldPopText(r, "Alo? ♪ ♫", p + Vector3.up * 2.52f, new Color(0.55f, 0.95f, 1f));
                float ringEl = 0f;
                while (ringEl < 0.44f)
                {
                    StepPosedChairs();
                    phone.position = Vector3.Lerp(GetHandWorldPos(chair, true, phoneFallback) + right * 0.14f + fwd * 0.12f + Vector3.up * 0.10f, phoneFallback + right * 0.10f, 0.30f);
                    phone.localRotation = chair.transform.rotation * Quaternion.Euler(0f, -20f, -14f + Mathf.Sin(ringEl * 65f) * 10f);
                    ringEl += Dt;
                    yield return null;
                }
                if (audio != null) audio.Play("whistle_skip", 0.96f);
                var notes = new List<Transform>();
                for (int n = 0; n < 4; n++)
                {
                    GameObject nt = SpawnWorldPopText(r, n % 2 == 0 ? "♪" : "♫", p + Vector3.up * 1.85f, n % 2 == 0 ? new Color(1f, 0.90f, 0.32f) : new Color(0.45f, 0.95f, 1f));
                    notes.Add(nt.transform);
                }
                float el = 0f;
                while (el < 1.55f)
                {
                    StepPosedChairs();
                    phone.position = Vector3.Lerp(GetHandWorldPos(chair, true, phoneFallback) + right * 0.14f + fwd * 0.12f + Vector3.up * 0.10f, phoneFallback + right * 0.10f, 0.25f);
                    if (_cam != null) _cam.transform.position = heroCamPos + OrganicCamDrift(el, 0.025f);
                    for (int n = 0; n < notes.Count; n++)
                    {
                        float cyc = (el * 0.85f + n * 0.25f) % 1f;
                        notes[n].position = p + right * (0.25f + cyc * 0.75f + Mathf.Sin(el * 6f + n) * 0.15f) + Vector3.up * (1.75f + cyc * 1.15f);
                        notes[n].localScale = Vector3.one * Mathf.Sin(cyc * Mathf.PI);
                    }
                    el += Dt;
                    yield return null;
                }
                DestroyObj(phone.gameObject);
                DestroyObj(txt);
                foreach (Transform nt in notes) if (nt != null) DestroyObj(nt.gameObject);
            }
            else if (v == 1)
            {
                // Pulsing stomach rumble wave rings -> both paws clutch belly tightly -> frantic articulated running sprint!
                if (audio != null) audio.PlayMicro("stomach_growl", 1.0f);
                SetChairPose(chair, ZodiacPose.BellyAche, 1f, true);
                chair.TriggerSquash(-0.14f);
                GameObject txt = SpawnWorldPopText(r, "Ọc ọc! Đau bụng quá!!", p + Vector3.up * 2.52f, new Color(1f, 0.82f, 0.30f));
                GameObject rumbleRing = CreateGlassCylinder(r, "RumbleRing", p + fwd * 0.42f + Vector3.up * 1.15f,
                    new Vector3(0.3f, 0.04f, 0.3f), new Color(0.65f, 0.95f, 0.32f, 0.72f), chair.transform.rotation * Quaternion.Euler(90f, 0f, 0f));
                float el = 0f;
                while (el < 0.60f)
                {
                    float rs = 0.25f + ((el * 3.5f) % 1f) * 1.15f;
                    rumbleRing.transform.localScale = new Vector3(rs, 0.04f, rs);
                    StepPosedChairs();
                    el += Dt;
                    yield return null;
                }
                DestroyObj(rumbleRing);

                if (audio != null) audio.Play("cartoon_run", 1.0f);
                SetChairPose(chair, ZodiacPose.Running, 1.1f, true);
                Vector3 awayLocal = new Vector3(0f, 0.65f, -5.8f);
                int lastStep = -1;
                el = 0f;
                while (el < 0.70f)
                {
                    float u = EaseInOutCubic(el / 0.70f);
                    if (body != null)
                    {
                        body.localPosition = Vector3.Lerp(new Vector3(0f, 0.65f, 0.04f), awayLocal, u) + Vector3.up * Mathf.Abs(Mathf.Sin(el * 22f)) * 0.22f;
                        body.localRotation = Quaternion.Euler(0f, 180f, 0f);
                        int st = Mathf.FloorToInt(u * 5f);
                        if (st != lastStep) { lastStep = st; SpawnDustPuff(r, body.position + Vector3.down * 0.45f, 0.32f); }
                    }
                    StepPosedChairs();
                    el += Dt;
                    yield return null;
                }
                yield return WaitSec(0.30f);
                el = 0f;
                while (el < 0.66f)
                {
                    float u = EaseInOutCubic(el / 0.66f);
                    if (body != null)
                    {
                        body.localPosition = Vector3.Lerp(awayLocal, new Vector3(0f, 0.65f, 0.04f), u) + Vector3.up * Mathf.Abs(Mathf.Sin(el * 22f)) * 0.20f;
                        body.localRotation = Quaternion.identity;
                    }
                    StepPosedChairs();
                    el += Dt;
                    yield return null;
                }
                chair.TriggerSquash(-0.14f);
                DestroyObj(txt);
            }
            else
            {
                // Hilarious articulated limb-flailing & ear-flopping goofy dance + orbiting comic "?" marks!
                if (audio != null) audio.Play("goofy_boing", 1.0f);
                SetChairPose(chair, ZodiacPose.GoofyDance, 1f, true);
                GameObject txt = SpawnWorldPopText(r, "Ai biết gì đâu~", p + Vector3.up * 2.52f, new Color(0.95f, 0.70f, 1f));
                var qMarks = new List<Transform>();
                for (int q = 0; q < 4; q++)
                    qMarks.Add(SpawnWorldPopText(r, "?", p + Vector3.up * 1.9f, q % 2 == 0 ? new Color(1f, 0.88f, 0.30f) : new Color(0.95f, 0.55f, 1f)).transform);

                float el = 0f;
                while (el < 1.75f)
                {
                    StepPosedChairs();
                    if (_cam != null) _cam.transform.position = heroCamPos + OrganicCamDrift(el, 0.028f);
                    for (int q = 0; q < qMarks.Count; q++)
                    {
                        float a = el * 3.8f + q * (Mathf.PI * 0.5f);
                        qMarks[q].position = p + new Vector3(Mathf.Cos(a) * 0.85f, 1.85f + Mathf.Sin(el * 7f + q) * 0.22f, Mathf.Sin(a) * 0.65f);
                    }
                    el += Dt;
                    yield return null;
                }
                DestroyObj(txt);
                foreach (Transform qm in qMarks) if (qm != null) DestroyObj(qm.gameObject);
            }
            RestoreSavedTransforms();
            yield return EaseCameraBack(0.30f);
        }

        // ============================================================
        // 12. ĂN MÀY — Ceramic begging bowl + sparkling pleading puppy-eye stars -> card drops ->
        //              shaking pixel-mosaic censored hand + red [BEEP!] shockwave!
        // ============================================================
        private IEnumerator AnimAnMay(Transform r, RocketChair3D actorChair, RocketChair3D targetChair, int phase, RocketAudioManager audio)
        {
            if (actorChair == null || targetChair == null) yield break;
            Vector3 a = actorChair.transform.position;
            Vector3 t = targetChair.transform.position;

            // Detailed ceramic begging bowl with rim & shiny coin inside!
            Transform plate = new GameObject("BegBowl").transform;
            plate.SetParent(r, false);
            plate.position = a + actorChair.transform.forward * 1.15f + Vector3.up * 1.15f;
            CreateCylinder(plate, "DishOuter", Vector3.zero, new Vector3(0.84f, 0.04f, 0.84f), new Color(0.95f, 0.93f, 0.88f), false);
            CreateCylinder(plate, "DishRim", new Vector3(0f, 0.045f, 0f), new Vector3(0.76f, 0.03f, 0.76f), new Color(0.28f, 0.56f, 0.84f), false);
            CreateCylinder(plate, "DishCenter", new Vector3(0f, 0.055f, 0f), new Vector3(0.64f, 0.025f, 0.64f), new Color(0.98f, 0.98f, 0.96f), false);

            if (phase == 0 || phase == 1)
            {
                if (audio != null) audio.Play("coin_plate", 0.98f);
                SetChairPose(actorChair, ZodiacPose.Begging, 1f, true);
                actorChair.TriggerSquash(0.10f);
                GameObject askTxt = SpawnWorldPopText(r, "Xin 1 lá nha :D", a + actorChair.transform.forward * 0.55f + Vector3.up * 2.55f, new Color(1f, 0.88f, 0.36f));
                var puppySparkles = SpawnOrbitSparkles(r, a + Vector3.up * 1.75f, 8);
                Vector3 plateFallback = a + actorChair.transform.forward * 1.10f + Vector3.up * 1.15f;
                float el = 0f;
                while (el < 0.98f)
                {
                    StepPosedChairs();
                    Vector3 handsMid = (GetHandWorldPos(actorChair, false, plateFallback) + GetHandWorldPos(actorChair, true, plateFallback)) * 0.5f;
                    plate.position = Vector3.Lerp(handsMid + actorChair.transform.forward * 0.28f + Vector3.up * 0.06f, plateFallback, 0.30f);
                    UpdateOrbitSparkles(puppySparkles, a + Vector3.up * 1.65f, el, 1f);
                    el += Dt;
                    yield return null;
                }
                DestroyObj(askTxt);
                foreach (Transform sp in puppySparkles) if (sp != null) DestroyObj(sp.gameObject);
                if (phase == 1) yield break;
            }

            // Card drops from angry target onto the begging bowl with golden sparkle!
            SetChairPose(targetChair, ZodiacPose.AngryScowl, 1f, true);
            GameObject card = CreateBox(r, "GiftCard", t + Vector3.up * 1.25f, new Vector3(0.58f, 0.05f, 0.84f), new Color(0.96f, 0.86f, 0.48f), true);
            yield return ArcMove(card, t + Vector3.up * 1.25f, plate.position + Vector3.up * 0.10f, 1.35f, 0.68f);

            // Pixel-censored cartoon hand pops up angrily shaking with red [BEEP!] & shock ring!
            if (audio != null) audio.PlayMicro("censor_beep", 1.0f);
            Transform censored = BuildCensoredMiddleFinger(r, t + Vector3.up * 2.25f, targetChair.transform.rotation);
            GameObject beepTxt = SpawnWorldPopText(r, "[BEEP!]", t + Vector3.up * 3.10f, new Color(1f, 0.34f, 0.34f));
            GameObject beepRing = CreateGlassCylinder(r, "BeepRing", t + Vector3.up * 2.55f, new Vector3(0.3f, 0.04f, 0.3f), new Color(1f, 0.24f, 0.24f, 0.72f), Quaternion.Euler(90f, 0f, 0f));

            float bel = 0f;
            while (bel < 1.15f)
            {
                float u = bel / 1.15f;
                censored.localScale = Vector3.one * (bel < 0.2f ? Mathf.Lerp(0.2f, 1.2f, bel / 0.2f) : 1.05f);
                censored.rotation = targetChair.transform.rotation * Quaternion.Euler(0f, 0f, Mathf.Sin(bel * 32f) * 10f);
                float rSc = Mathf.Lerp(0.35f, 2.2f, Mathf.Clamp01(u * 2f));
                beepRing.SetActive(u < 0.5f);
                beepRing.transform.localScale = new Vector3(rSc, 0.04f, rSc);
                bel += Dt;
                yield return null;
            }
            DestroyObj(censored.gameObject);
            DestroyObj(beepTxt);
            DestroyObj(beepRing);
        }

        // ============================================================
        // 13. NHẮM MẮT CHỌN BỪA — Violet magician rune circle + pitch-black shadow-flame fanning cards ->
        //                         mysterious shuffle -> chosen card flashes gold & zips to player!
        // ============================================================
        private IEnumerator AnimNhamMatChonBua(Transform r, RocketChair3D actorChair, RocketChair3D targetChair, int phase, RocketAudioManager audio)
        {
            if (actorChair == null || targetChair == null) yield break;
            Vector3 a = actorChair.transform.position + actorChair.transform.forward * 1.45f + Vector3.up * 1.65f;
            Vector3 t = targetChair.transform.position + Vector3.up * 1.35f;

            Transform runeCircle = BuildTimeRing(r, actorChair.transform.position + Vector3.up * 1.55f + actorChair.transform.forward * 0.65f, new Color(0.76f, 0.32f, 1f));
            runeCircle.localScale = Vector3.one * 0.72f;

            GameObject[] darkCards = new GameObject[4];
            for (int i = 0; i < 4; i++)
            {
                darkCards[i] = CreateBox(r, "BlackCard_" + i, phase == 2 ? a + actorChair.transform.right * ((i - 1.5f) * 0.68f) : t,
                    new Vector3(0.56f, 0.055f, 0.84f), new Color(0.06f, 0.05f, 0.10f), true);
                CreateBox(darkCards[i].transform, "Border", Vector3.zero, new Vector3(1.06f, 0.7f, 1.05f), new Color(0.68f, 0.26f, 1f), true);
            }

            if (phase == 0 || phase == 1)
            {
                if (audio != null)
                {
                    audio.Play("peek_chime", 0.94f);
                    audio.PlayMicro("magic_whoosh_cards", 0.96f);
                }
                SetChairPose(actorChair, ZodiacPose.CastingMagic, 1f, true);
                SetChairPose(targetChair, ZodiacPose.CowerFear, 0.7f, true);
                actorChair.TriggerSquash(0.12f);
                SpawnBurst(r, actorChair.transform.position + Vector3.up * 1.55f, new Color(0.76f, 0.34f, 1f), 14, 1.25f, unlit: true);

                float el = 0f;
                while (el < 0.88f)
                {
                    float u = EaseInOutCubic(el / 0.88f);
                    StepPosedChairs();
                    runeCircle.Rotate(0f, Dt * 260f, 0f);
                    for (int i = 0; i < 4; i++)
                    {
                        Vector3 fan = a + actorChair.transform.right * ((i - 1.5f) * 0.68f) + Vector3.up * (Mathf.Sin((i / 3f) * Mathf.PI) * 0.18f);
                        darkCards[i].transform.position = Vector3.Lerp(t, fan, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 0.95f;
                        darkCards[i].transform.rotation = actorChair.transform.rotation * Quaternion.Euler(72f, 0f, (1.5f - i) * 10f);
                    }
                    el += Dt;
                    yield return null;
                }
                // Mysterious back-and-forth shadow shuffle!
                el = 0f;
                while (el < 0.55f)
                {
                    runeCircle.Rotate(0f, Dt * 340f, 0f);
                    for (int i = 0; i < 4; i++)
                    {
                        float sway = Mathf.Sin(el * 12f + i * 1.4f) * 0.20f;
                        darkCards[i].transform.position = a + actorChair.transform.right * ((i - 1.5f) * 0.68f + sway) + Vector3.up * (0.12f + Mathf.Cos(el * 10f + i) * 0.10f);
                    }
                    el += Dt;
                    yield return null;
                }
                if (phase == 1) yield break;
            }

            // Chosen card flashes blazing gold & zooms to player while the other 3 vanish back!
            darkCards[1].GetComponent<Renderer>().sharedMaterial = GetMat(new Color(1f, 0.86f, 0.22f), true);
            SpawnBurst(r, darkCards[1].transform.position, new Color(1f, 0.88f, 0.30f), 12, 1.0f, unlit: true);
            if (audio != null) audio.PlayMicro("magic_whoosh_cards", 0.92f, 1.15f);
            yield return WaitSec(0.38f);
            float el2 = 0f;
            while (el2 < 0.72f)
            {
                float u = Mathf.SmoothStep(0f, 1f, el2 / 0.72f);
                runeCircle.Rotate(0f, -Dt * 420f, 0f);
                runeCircle.localScale = Vector3.one * Mathf.Lerp(0.72f, 0.05f, u);
                darkCards[1].transform.position = Vector3.Lerp(darkCards[1].transform.position, actorChair.transform.position + Vector3.up * 1.15f, u);
                for (int i = 0; i < 4; i++)
                {
                    if (i == 1) continue;
                    darkCards[i].transform.position = Vector3.Lerp(darkCards[i].transform.position, t, u);
                }
                el2 += Dt;
                yield return null;
            }
        }

        // ============================================================
        // 14. MƯỢN THỌ — Close-up golden Infinity Gauntlet with 5 pulsing Infinity Stones ->
        //                1st SNAP shockwave ("TÁCH!") + golden flash -> card theft ->
        //                2nd SNAP + 3-ring counter-rotating Emerald Time-Rewind Mandala!
        // ============================================================
        private IEnumerator AnimMuonTho(Transform r, RocketChair3D actorChair, RocketChair3D targetChair, int phase, RocketAudioManager audio)
        {
            if (actorChair == null || targetChair == null) yield break;
            SaveCamera();
            Vector3 a = actorChair.transform.position;
            Vector3 t = targetChair.transform.position;
            Vector3 aFwd = actorChair.transform.forward;
            Vector3 aRight = actorChair.transform.right;

            Vector3 gPos = a + aRight * 0.92f + aFwd * 0.45f + Vector3.up * 1.62f;
            Transform gauntlet = BuildInfinityGauntlet(r, gPos, actorChair.transform.rotation);

            if (phase == 0 || phase == 1)
            {
                Vector3 closePos = gPos + aFwd * 3.15f + aRight * 0.55f + Vector3.up * 0.45f;
                yield return GlideCameraTo(closePos, Quaternion.LookRotation((gPos - closePos).normalized), 42f, 0.24f);

                if (audio != null) audio.PlayMicro("gauntlet_clank", 1.0f);
                SetChairPose(actorChair, ZodiacPose.SnapGauntlet, 1f, true);
                actorChair.TriggerSquash(0.10f);
                // Pulse all 5 Infinity Stones brightly in sequence while lifted on RightHandMount!
                float chargeDur = 0.72f;
                float cel = 0f;
                while (cel < chargeDur)
                {
                    float u = cel / chargeDur;
                    StepPosedChairs();
                    Vector3 pawG = Vector3.Lerp(GetHandWorldPos(actorChair, true, gPos) + Vector3.up * 0.16f, gPos, 0.35f);
                    gauntlet.position = pawG + Vector3.up * (Mathf.Sin(u * Mathf.PI) * 0.12f);
                    if (_cam != null) _cam.transform.position = closePos + OrganicCamDrift(cel, 0.022f);
                    for (int s = 0; s < 5; s++)
                    {
                        Transform st = gauntlet.Find("Stone_" + s);
                        if (st == null) continue;
                        float pulse = u * 5f >= s ? (1.25f + Mathf.Sin(cel * 28f + s) * 0.28f) : 0.75f;
                        st.localScale = Vector3.one * (0.13f * pulse);
                    }
                    cel += Dt;
                    yield return null;
                }

                // FIRST SNAP! Golden PointLight + expanding shockwave ring + "TÁCH!"
                if (audio != null) audio.Play("thanos_snap", 1.0f);
                GameObject snapLightGo = new GameObject("SnapLight");
                snapLightGo.transform.SetParent(r, false);
                snapLightGo.transform.position = gPos;
                Light snapLight = snapLightGo.AddComponent<Light>();
                snapLight.type = LightType.Point;
                snapLight.color = new Color(1f, 0.88f, 0.32f);
                snapLight.range = 12f;
                snapLight.intensity = 12f;

                GameObject snapRing = CreateGlassCylinder(r, "SnapRing", gPos, new Vector3(0.3f, 0.04f, 0.3f), new Color(1f, 0.90f, 0.35f, 0.38f), Quaternion.LookRotation((closePos - gPos).normalized) * Quaternion.Euler(90f, 0f, 0f));
                GameObject popTxt = SpawnWorldPopText(r, "TÁCH!", a + Vector3.up * 2.28f, new Color(1f, 0.88f, 0.24f));
                SpawnBurst(r, gPos, new Color(1f, 0.92f, 0.38f), 18, 1.85f, unlit: true);

                float sel = 0f;
                while (sel < 0.56f)
                {
                    float u = sel / 0.56f;
                    snapLight.intensity = (1f - u) * 12f;
                    float rs = Mathf.Lerp(0.35f, 3.8f, u);
                    snapRing.transform.localScale = new Vector3(rs, 0.04f, rs);
                    gauntlet.rotation = actorChair.transform.rotation * Quaternion.Euler(-16f * Mathf.Sin(u * Mathf.PI), 0f, 0f);
                    sel += Dt;
                    yield return null;
                }
                DestroyObj(snapLightGo);
                DestroyObj(snapRing);
                DestroyObj(popTxt);
                if (phase == 1) { yield return EaseCameraBack(0.28f); yield break; }
            }

            // Wide shot for golden card flight + 2nd SNAP Emerald Time-Rewind Mandala!
            Vector3 midPt = (a + t) * 0.5f + Vector3.up * 1.45f;
            ComputeViewerSideCam(midPt, 7.2f, 3.1f, out Vector3 midCamPos, out Quaternion midCamRot);
            yield return GlideCameraTo(midCamPos, midCamRot, 48f, 0.24f);

            GameObject card = CreateBox(r, "SoulCard", t + Vector3.up * 1.35f, new Vector3(0.62f, 0.055f, 0.90f), new Color(1f, 0.84f, 0.22f), true);
            yield return ArcMove(card, t + Vector3.up * 1.35f, a + Vector3.up * 1.25f, 1.55f, 0.62f);

            // SECOND SNAP + 3-RING COUNTER-ROTATING EMERALD TIME-REWIND MANDALA!
            if (audio != null)
            {
                audio.PlayMicro("thanos_snap", 0.96f, 1.06f);
                audio.Play("time_rewind", 1.0f);
            }
            GameObject timeLightGo = new GameObject("TimeRewindLight");
            timeLightGo.transform.SetParent(r, false);
            timeLightGo.transform.position = t + Vector3.up * 1.65f;
            Light timeLight = timeLightGo.AddComponent<Light>();
            timeLight.type = LightType.Point;
            timeLight.color = new Color(0.20f, 1f, 0.56f);
            timeLight.range = 10f;
            timeLight.intensity = 9f;

            Transform ringOuter = BuildTimeRing(r, t + Vector3.up * 1.55f, new Color(0.18f, 0.98f, 0.52f));
            Transform ringMid = BuildTimeRing(r, t + Vector3.up * 1.55f, new Color(0.55f, 1f, 0.72f));
            ringMid.localScale = Vector3.one * 0.72f;
            GameObject rewindPop = SpawnWorldPopText(r, "TUA NGƯỢC THỜI GIAN!", t + Vector3.up * 2.85f, new Color(0.32f, 1f, 0.62f));

            float el = 0f;
            while (el < 1.18f)
            {
                float u = el / 1.18f;
                float env = Mathf.Sin(u * Mathf.PI);
                ringOuter.Rotate(0f, -Dt * 520f, Dt * 60f);
                ringMid.Rotate(0f, Dt * 680f, -Dt * 80f);
                ringOuter.localScale = Vector3.one * Mathf.Lerp(1.75f, 0.18f, u);
                ringMid.localScale = Vector3.one * Mathf.Lerp(1.25f, 0.10f, u);
                timeLight.intensity = 9f * env;
                el += Dt;
                yield return null;
            }
            DestroyObj(timeLightGo);
            DestroyObj(rewindPop);
            yield return EaseCameraBack(0.32f);
        }

        // ============================================================
        // 15. THIÊN NHÃN — Mechanical brass-steel sky eye with sliding shutters & rotating gears
        //     locks onto Draw Deck -> Translucent cyan X-Ray scan cone + sweeping laser plane
        //     illuminates 5 floating hologram card silhouettes!
        // ============================================================
        private IEnumerator AnimThienNhan(Transform r, Vector3 deckPos, RocketAudioManager audio)
        {
            SaveCamera();
            Vector3 eyePos = deckPos + Vector3.up * 4.25f;
            ComputeViewerSideCam(deckPos + Vector3.up * 2.15f, 7.6f, 2.35f, out Vector3 eyeCamPos, out Quaternion eyeCamRot);
            yield return GlideCameraTo(eyeCamPos, eyeCamRot, 50f, 0.26f);

            if (audio != null) audio.PlayMicro("mech_shutter_open", 1.0f);
            Transform eye = BuildMechanicalSkyEye(r, eyePos, deckPos);
            Transform shutterL = eye.Find("ShutterL");
            Transform shutterR = eye.Find("ShutterR");
            Transform gearOuter = eye.Find("OuterGear");
            Transform iris = eye.Find("Iris");
            Transform beam = eye.Find("ScanCone");
            if (beam != null) beam.gameObject.SetActive(false);

            // Real cyan X-ray spotlight effect above the deck!
            GameObject eyeLightGo = new GameObject("SkyEyeLight");
            eyeLightGo.transform.SetParent(r, false);
            eyeLightGo.transform.position = deckPos + Vector3.up * 1.6f;
            Light eyeLight = eyeLightGo.AddComponent<Light>();
            eyeLight.type = LightType.Point;
            eyeLight.color = new Color(0.24f, 0.94f, 1f);
            eyeLight.range = 8f;
            eyeLight.intensity = 0f;

            // Phase 1: Mechanical iris shutters slide dramatically apart (0.48s)
            float openDur = 0.48f;
            float el = 0f;
            while (el < openDur)
            {
                float u = Mathf.SmoothStep(0f, 1f, el / openDur);
                if (shutterL != null) shutterL.localPosition = new Vector3(Mathf.Lerp(-0.28f, -1.05f, u), -0.42f, 0f);
                if (shutterR != null) shutterR.localPosition = new Vector3(Mathf.Lerp(0.28f, 1.05f, u), -0.42f, 0f);
                if (gearOuter != null) gearOuter.Rotate(0f, Dt * 140f, 0f);
                el += Dt;
                yield return null;
            }

            // Phase 2: X-Ray cone fires down + horizontal laser scan plane reveals 5 floating hologram cards!
            if (audio != null) audio.Play("eye_scan", 1.0f);
            if (beam != null) beam.gameObject.SetActive(true);
            GameObject scanPlane = CreateGlassCylinder(r, "XRayScanPlane", deckPos + Vector3.up * 0.2f,
                new Vector3(1.85f, 0.03f, 1.85f), new Color(0.42f, 0.98f, 1f, 0.72f));
            GameObject popTxt = SpawnWorldPopText(r, "THIÊN NHÃN SOI 5 LÁ!", deckPos + Vector3.up * 2.85f, new Color(0.38f, 0.96f, 1f));

            var holoCards = new GameObject[5];
            for (int i = 0; i < 5; i++)
                holoCards[i] = CreateGlassBox(r, "HoloCard_" + i, deckPos + Vector3.up * (0.35f + i * 0.34f),
                    new Vector3(0.88f, 0.04f, 1.24f), new Color(0.34f, 0.95f, 1f, 0.56f));

            el = 0f;
            while (el < 1.80f)
            {
                float u = el / 1.80f;
                if (iris != null) iris.Rotate(0f, Dt * 260f, 0f);
                if (gearOuter != null) gearOuter.Rotate(0f, -Dt * 180f, 0f);
                if (beam != null)
                {
                    float s = 0.92f + Mathf.Sin(el * 20f) * 0.12f;
                    beam.localScale = new Vector3(1.85f * s, 2.05f, 1.85f * s);
                }
                // Sweeping scan laser ring runs smoothly up & down through the 5 hologram cards!
                float scanY = 0.25f + Mathf.PingPong(el * 2.2f, 1.95f);
                scanPlane.transform.position = deckPos + Vector3.up * scanY;
                eyeLight.intensity = 5.5f + Mathf.Sin(el * 22f) * 1.5f;

                for (int i = 0; i < 5; i++)
                {
                    float spread = Mathf.Sin(u * Mathf.PI);
                    holoCards[i].transform.position = deckPos + Vector3.up * (0.38f + i * 0.38f * spread);
                    holoCards[i].transform.rotation = Quaternion.Euler(0f, el * 75f + i * 24f, 0f);
                }
                el += Dt;
                yield return null;
            }
            DestroyObj(eyeLightGo);
            DestroyObj(scanPlane);
            DestroyObj(popTxt);
            yield return EaseCameraBack(0.30f);
        }

        // ============================================================
        // 16. TIẾT LỘ CƠ DUYÊN — Golden cloud & lotus aura -> Ông Bụt waves glowing bamboo staff ->
        //     3 radiant golden cards levitate into a mystical fan with orbiting rune ring & smoothly swap!
        // ============================================================
        private IEnumerator AnimTietLoCoDuyen(Transform r, RocketChair3D actorChair, Vector3 deckPos, RocketAudioManager audio)
        {
            SaveCamera();
            Vector3 butPos = actorChair != null
                ? actorChair.transform.position + actorChair.transform.right * 1.65f
                : deckPos + Vector3.right * 2.2f;
            Quaternion rot = actorChair != null ? actorChair.transform.rotation : Quaternion.identity;

            ComputeViewerSideCam(Vector3.Lerp(deckPos, butPos, 0.45f) + Vector3.up * 1.45f, 7.0f, 2.85f, out Vector3 camP, out Quaternion camR);
            yield return GlideCameraTo(camP, camR, 48f, 0.26f);

            if (audio != null)
            {
                audio.Play("magic_but", 1.0f);
                audio.PlayMicro("magic_whoosh_cards", 0.90f);
            }
            if (actorChair != null) SetChairPose(actorChair, ZodiacPose.LookUpAtSky, 0.8f, true);
            Transform but = BuildOngBut(r, butPos, rot);
            Transform staff = but.Find("BambooStaff");
            Transform halo = but.Find("Halo");
            but.localScale = Vector3.one * 0.1f;

            GameObject butLightGo = new GameObject("ButGoldLight");
            butLightGo.transform.SetParent(r, false);
            butLightGo.transform.position = deckPos + Vector3.up * 1.75f;
            Light butLight = butLightGo.AddComponent<Light>();
            butLight.type = LightType.Point;
            butLight.color = new Color(1f, 0.90f, 0.42f);
            butLight.range = 9f;
            butLight.intensity = 6f;

            Transform deckRune = BuildTimeRing(r, deckPos + Vector3.up * 0.18f, new Color(1f, 0.88f, 0.34f));
            deckRune.localScale = Vector3.one * 0.85f;
            var sparkles = SpawnOrbitSparkles(r, deckPos + Vector3.up * 1.45f, 12);
            GameObject popTxt = SpawnWorldPopText(r, "TIẾT LỘ CƠ DUYÊN!", deckPos + Vector3.up * 2.65f, new Color(1f, 0.92f, 0.38f));

            GameObject[] cards = new GameObject[3];
            Color[] cardCols = { new Color(1f, 0.92f, 0.42f), new Color(0.58f, 0.94f, 1f), new Color(1f, 0.68f, 0.42f) };
            for (int i = 0; i < 3; i++)
                cards[i] = CreateBox(r, "ButCard_" + i, deckPos + Vector3.up * 0.2f, new Vector3(0.66f, 0.055f, 0.96f), cardCols[i], true);

            float dur = 2.30f;
            float el = 0f;
            while (el < dur)
            {
                float u = el / dur;
                float appear = EaseOutBack(Mathf.Clamp01(u / 0.22f), 1.4f);
                float exitFade = u > 0.88f ? Mathf.Lerp(1f, 0.02f, (u - 0.88f) / 0.12f) : 1f;
                but.localScale = Vector3.one * (appear * exitFade);
                but.position = butPos + Vector3.up * (Mathf.Sin(el * 4.5f) * 0.14f);
                StepPosedChairs();
                if (halo != null) halo.Rotate(0f, 0f, Dt * 65f);
                if (staff != null) staff.localRotation = Quaternion.Euler(Mathf.Sin(el * 6f) * 14f, 0f, Mathf.Cos(el * 5f) * 8f);
                deckRune.Rotate(0f, Dt * 160f, 0f);
                UpdateOrbitSparkles(sparkles, deckPos + Vector3.up * 1.55f, el, Mathf.Sin(u * Mathf.PI));

                float lift = Mathf.Sin(u * Mathf.PI) * 1.75f;
                for (int i = 0; i < 3; i++)
                {
                    // Rise into crisp fan -> graceful circular swap -> glide smoothly back!
                    float a = u * Mathf.PI * 2.4f + i * (Mathf.PI * 2f / 3f);
                    float spread = Mathf.Sin(u * Mathf.PI);
                    cards[i].transform.position = deckPos + new Vector3(Mathf.Cos(a) * 1.05f * spread, 0.32f + lift, Mathf.Sin(a) * 0.72f * spread);
                    cards[i].transform.rotation = Quaternion.Euler(65f * spread, el * 90f + i * 120f, 0f);
                }
                el += Dt;
                yield return null;
            }
            DestroyObj(butLightGo);
            DestroyObj(popTxt);
            foreach (Transform sp in sparkles) if (sp != null) DestroyObj(sp.gameObject);
            yield return EaseCameraBack(0.30f);
        }

        // ============================================================
        // 17. CHÔN VÙI KHO BÁU — Banded pirate chest slams -> hinged lid swings open with golden glow ->
        //     treasure map unrolls -> 3D shovel digs throwing dirt clods while chest sinks & secret card dives to deck bottom!
        // ============================================================
        private IEnumerator AnimChonVuiKhoBau(Transform r, RocketChair3D actorChair, Vector3 deckPos, RocketAudioManager audio)
        {
            SaveCamera();
            Vector3 cPos = actorChair != null
                ? actorChair.transform.position + actorChair.transform.forward * 1.45f
                : deckPos + Vector3.right * 1.5f;
            ComputeViewerSideCam(Vector3.Lerp(cPos, deckPos, 0.45f) + Vector3.up * 1.05f, 6.8f, 3.0f, out Vector3 camP, out Quaternion camR);
            yield return GlideCameraTo(camP, camR, 48f, 0.24f);

            Transform chest = BuildTreasureChest(r, cPos + Vector3.up * 4.2f);
            Transform lidPivot = chest.Find("LidPivot");
            float el = 0f;
            while (el < 0.48f)
            {
                float u = Mathf.Clamp01(el / 0.48f);
                chest.position = Vector3.Lerp(cPos + Vector3.up * 4.2f, cPos + Vector3.up * 0.35f, EaseOutBounce(u));
                StepPosedChairs();
                el += Dt;
                yield return null;
            }
            chest.position = cPos + Vector3.up * 0.35f;
            if (audio != null) audio.PlayMicro("booth_slam", 0.92f, 1.12f);
            SpawnBurst(r, cPos + Vector3.up * 0.15f, new Color(0.86f, 0.78f, 0.62f), 10, 1.05f, unlit: false);

            // Hinged lid swings open + golden glow + scroll treasure map with red X unrolls!
            if (audio != null) audio.Play("map_unfold", 1.0f);
            GameObject goldLightGo = new GameObject("ChestGoldLight");
            goldLightGo.transform.SetParent(r, false);
            goldLightGo.transform.position = cPos + Vector3.up * 0.95f;
            Light goldLight = goldLightGo.AddComponent<Light>();
            goldLight.type = LightType.Point;
            goldLight.color = new Color(1f, 0.84f, 0.26f);
            goldLight.range = 7f;
            goldLight.intensity = 6f;

            Transform map = new GameObject("TreasureMap").transform;
            map.SetParent(r, false);
            map.position = cPos + Vector3.up * 1.25f;
            CreateBox(map, "Parchment", Vector3.zero, new Vector3(1.12f, 0.04f, 0.72f), new Color(0.96f, 0.84f, 0.54f), true);
            CreateBox(map, "RedX1", new Vector3(0.22f, 0.03f, 0.05f), new Vector3(0.32f, 0.02f, 0.07f), new Color(0.92f, 0.16f, 0.16f), true, Quaternion.Euler(0f, 45f, 0f));
            CreateBox(map, "RedX2", new Vector3(0.22f, 0.03f, 0.05f), new Vector3(0.32f, 0.02f, 0.07f), new Color(0.92f, 0.16f, 0.16f), true, Quaternion.Euler(0f, -45f, 0f));
            map.localScale = new Vector3(0.1f, 1f, 1f);

            GameObject popTxt = SpawnWorldPopText(r, "CHÔN XUỐNG ĐÁY!", cPos + Vector3.up * 2.25f, new Color(1f, 0.86f, 0.34f));

            el = 0f;
            while (el < 0.72f)
            {
                float u = EaseOutBack(Mathf.Clamp01(el / 0.72f), 1.35f);
                if (lidPivot != null) lidPivot.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -72f, u), 0f, 0f);
                map.localScale = new Vector3(Mathf.Lerp(0.1f, 1.0f, Mathf.Clamp01(u)), 1f, 1f);
                map.position = cPos + Vector3.up * (1.15f + Mathf.Sin(el * 5f) * 0.08f);
                StepPosedChairs();
                el += Dt;
                yield return null;
            }

            // 3D Shovel digs tossing flying dirt clods while chest sinks & secret card dives under deck bottom!
            if (audio != null) audio.PlayMicro("shovel_dig_dirt", 1.0f);
            Transform shovel = new GameObject("DigShovel").transform;
            shovel.SetParent(r, false);
            shovel.position = cPos + Vector3.right * 0.85f + Vector3.up * 0.95f;
            CreateCylinder(shovel, "Handle", new Vector3(0f, 0.35f, 0f), new Vector3(0.06f, 0.55f, 0.06f), new Color(0.58f, 0.36f, 0.16f), false);
            CreateBox(shovel, "Blade", new Vector3(0f, -0.25f, 0f), new Vector3(0.28f, 0.36f, 0.05f), new Color(0.68f, 0.72f, 0.78f), false);

            GameObject secretCard = CreateBox(r, "BuriedCard", deckPos + Vector3.up * 0.52f, new Vector3(0.66f, 0.055f, 0.96f), new Color(0.36f, 0.84f, 1f), true);
            GameObject dirt = CreateSphere(r, "DirtMound", cPos + Vector3.up * 0.05f, new Vector3(0.2f, 0.1f, 0.2f), new Color(0.40f, 0.26f, 0.14f), false);

            var clods = new List<(Transform tr, Vector3 orig, Vector3 vel, float delay, float life)>();
            for (int i = 0; i < 14; i++)
            {
                float a = (i / 14f) * Mathf.PI * 2f;
                GameObject cl = CreateBox(r, "DirtClod_" + i, cPos + Vector3.up * 0.25f, Vector3.one * 0.14f, new Color(0.38f, 0.24f, 0.12f), false);
                cl.SetActive(false);
                clods.Add((cl.transform, cPos + Vector3.up * 0.25f, new Vector3(Mathf.Cos(a) * 1.8f, 2.2f + (i % 3) * 0.55f, Mathf.Sin(a) * 1.8f), (i % 5) * 0.20f, 0.52f));
            }

            el = 0f;
            while (el < 1.35f)
            {
                float u = el / 1.35f;
                if (lidPivot != null) lidPivot.localRotation = Quaternion.Euler(Mathf.Lerp(-72f, 0f, Mathf.Clamp01(u * 2.5f)), 0f, 0f);
                chest.position = Vector3.Lerp(cPos + Vector3.up * 0.35f, cPos + Vector3.down * 0.45f, u);
                dirt.transform.localScale = Vector3.Lerp(new Vector3(0.3f, 0.15f, 0.3f), new Vector3(1.65f, 0.58f, 1.65f), u);
                map.localScale = Vector3.one * Mathf.Lerp(1f, 0.02f, Mathf.Clamp01(u * 1.6f));
                shovel.rotation = Quaternion.Euler(0f, 0f, 25f + Mathf.Sin(el * 18f) * 32f);
                goldLight.intensity = 6f * (1f - u);

                // Secret card gracefully arcs outward & dives straight underneath the bottom of the Draw Deck!
                float diveX = Mathf.Sin(u * Mathf.PI) * 0.95f;
                secretCard.transform.position = Vector3.Lerp(deckPos + Vector3.up * 0.52f, deckPos + Vector3.down * 0.18f, u) + Vector3.right * diveX;
                UpdatePhysicsDroplets(clods, el, -10f);
                el += Dt;
                yield return null;
            }
            DestroyObj(shovel.gameObject);
            DestroyObj(goldLightGo);
            DestroyObj(popTxt);
            foreach (var cl in clods) if (cl.tr != null) DestroyObj(cl.tr.gameObject);
            yield return EaseCameraBack(0.30f);
        }

        // ============================================================
        // 18. ĐẢO CHIỀU — Single-sided arena (1 table + 4 players, NO clones!):
        //                 Ground turns into a shimmering mirror/water surface, then the ground,
        //                 table, players, AND CAMERA flip 180° TOGETHER while the sky/horizon
        //                 sweeps 180° around them — ending with a reversed direction ring!
        // ============================================================
        private IEnumerator AnimDaoChieu(Transform r, Vector3 deckPos, RocketAudioManager audio)
        {
            SaveCamera();
            Transform stage = _stageRoot;
            if (stage != null) SaveTransform(stage);

            // Also save directional lights so lighting stays consistent & seamless at 180° -> 0° handoff!
            Transform keyLight = transform.Find("KeyLight");
            Transform fillLight = transform.Find("FillLight");
            if (keyLight != null) SaveTransform(keyLight);
            if (fillLight != null) SaveTransform(fillLight);
            Quaternion origKeyRot = keyLight != null ? keyLight.localRotation : Quaternion.identity;
            Quaternion origFillRot = fillLight != null ? fillLight.localRotation : Quaternion.identity;

            // Compute horizontal flip axis along camera forward so 180° flip works identically from ALL 4 seats!
            Vector3 flipAxis = _cam != null
                ? Vector3.ProjectOnPlane(_savedCamRot * Vector3.forward, Vector3.up).normalized
                : Vector3.forward;
            if (flipAxis.sqrMagnitude < 0.01f) flipAxis = Vector3.forward;
            Vector3 camRight = Vector3.Cross(Vector3.up, flipAxis).normalized;

            // 1. World-space sky/horizon reference RIGHT IN CAMERA VIEW (fixed in world space so you unmistakably
            //    watch the entire horizon, glowing pillars, sky ring & moon sweep 180° around you as you + the table flip!)
            Transform skyRef = new GameObject("WorldHorizonRef").transform;
            skyRef.SetParent(r, false);
            // Bright horizon pillars & floating golden-cyan sky beacons framing the far edge of the arena (clearly visible in FOV!)
            for (int i = 0; i < 16; i++)
            {
                float a = (i / 16f) * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                // Upper sky pillars (warm gold/cyan) & lower mirror pillars (deep violet/magenta) so the 180° inversion is unmistakable!
                CreateBox(skyRef, "TopPillar_" + i, dir * 13.8f + Vector3.up * 3.8f,
                    new Vector3(0.45f, 7.2f, 0.45f), i % 2 == 0 ? new Color(1f, 0.84f, 0.28f) : new Color(0.32f, 0.88f, 1f), true);
                CreateSphere(skyRef, "TopBeacon_" + i, dir * 13.8f + Vector3.up * 7.6f,
                    Vector3.one * 0.85f, new Color(1f, 0.94f, 0.56f), true);
                CreateBox(skyRef, "BotPillar_" + i, dir * 13.8f + Vector3.down * 3.8f,
                    new Vector3(0.45f, 7.2f, 0.45f), i % 2 == 0 ? new Color(0.76f, 0.34f, 1f) : new Color(0.24f, 0.56f, 1f), true);
                CreateSphere(skyRef, "BotBeacon_" + i, dir * 13.8f + Vector3.down * 7.6f,
                    Vector3.one * 0.85f, new Color(0.86f, 0.48f, 1f), true);
            }
            // Equatorial glowing horizon ring right around y = 0 + glowing moon clearly visible behind seat 2!
            for (int i = 0; i < 24; i++)
            {
                float a = (i / 24f) * Mathf.PI * 2f;
                CreateBox(skyRef, "EqRing_" + i, new Vector3(Mathf.Cos(a) * 13.8f, 0f, Mathf.Sin(a) * 13.8f),
                    new Vector3(0.35f, 0.22f, 1.85f), Color.white, true, Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f));
            }
            CreateSphere(skyRef, "SkyMoon", flipAxis * 14.5f + camRight * 4.2f + Vector3.up * 5.2f, Vector3.one * 2.4f, new Color(1f, 0.95f, 0.62f), true);

            // 2. Single-sided mirror/water overlay attached to the arena floor (ONLY 1 side — NO clones!)
            Transform mirrorParent = stage != null ? stage : r;
            GameObject mirrorRootGo = new GameObject("MirrorWaterSurface180");
            mirrorRootGo.transform.SetParent(mirrorParent, false);
            if (stage != null) _extraObjects.Add(mirrorRootGo);
            Transform mr = mirrorRootGo.transform;

            Material waterMat = GetMirrorWaterMat(new Color(0.22f, 0.78f, 0.98f, 0.78f));
            GameObject waterPlane = CreateCylinder(mr, "WaterMirrorPlane", new Vector3(0f, 0.015f, 0f), new Vector3(1.0f, 0.03f, 1.0f), Color.white, false);
            waterPlane.GetComponent<Renderer>().sharedMaterial = waterMat;

            GameObject[] ripples = new GameObject[4];
            for (int i = 0; i < ripples.Length; i++)
            {
                ripples[i] = CreateCylinder(mr, "Ripple_" + i, new Vector3(0f, 0.035f + i * 0.004f, 0f),
                    new Vector3(0.5f, 0.012f, 0.5f), new Color(0.80f, 0.98f, 1f), true);
            }

            // PHASE 1 (0.00 - 0.72s): Ground turns into shimmering mirror/water surface with ripples!
            if (audio != null) audio.PlayMicro("water_ripple_mirror", 1.0f);
            float el = 0f;
            while (el < 0.72f)
            {
                float u = Mathf.SmoothStep(0f, 1f, el / 0.72f);
                float diam = Mathf.Lerp(1.5f, 24.4f, u);
                waterPlane.transform.localScale = new Vector3(diam, 0.03f, diam);
                skyRef.localScale = Vector3.one * Mathf.Lerp(0.15f, 1f, u);

                for (int i = 0; i < ripples.Length; i++)
                {
                    float ru = (u * 1.8f + i * 0.25f) % 1f;
                    float rd = Mathf.Lerp(1.2f, 24.6f, ru);
                    ripples[i].transform.localScale = new Vector3(rd, 0.012f, rd);
                }
                el += Dt;
                yield return null;
            }

            // PHASE 2 (0.72 - 2.08s): STAGE (1-sided ground + table + 4 players) & CAMERA FLIP 180° TOGETHER!
            if (audio != null) audio.Play("mirror_flip", 1.0f);
            bool switchedTint = false;
            el = 0f;
            while (el < 1.36f)
            {
                float u = el / 1.36f;
                float eased = Mathf.SmoothStep(0f, 1f, u);
                float stageAngle = eased * 180f;
                float camAngle = stageAngle - Mathf.Sin(eased * Mathf.PI) * 36f;

                Quaternion qStage = Quaternion.AngleAxis(stageAngle, flipAxis);
                Quaternion qCam = Quaternion.AngleAxis(camAngle, flipAxis);

                if (stage != null)
                {
                    stage.localPosition = Vector3.zero;
                    stage.localRotation = qStage;
                }
                if (keyLight != null) keyLight.localRotation = qStage * origKeyRot;
                if (fillLight != null) fillLight.localRotation = qStage * origFillRot;

                if (_cam != null)
                {
                    float pull = 1f + Mathf.Sin(eased * Mathf.PI) * 0.24f;
                    _cam.transform.position = qCam * (_savedCamPos * pull);
                    _cam.transform.rotation = qCam * _savedCamRot;
                    _cam.fieldOfView = _savedCamFov + Mathf.Sin(eased * Mathf.PI) * 11f;
                }

                // Shift mirror-water hue at midpoint (90°) from aqua-cyan to reversed violet-blue!
                if (!switchedTint && eased >= 0.50f)
                {
                    switchedTint = true;
                    Color revCol = new Color(0.56f, 0.44f, 0.98f, 0.80f);
                    waterMat.color = revCol;
                    if (waterMat.HasProperty("_BaseColor")) waterMat.SetColor("_BaseColor", revCol);
                }

                for (int i = 0; i < ripples.Length; i++)
                {
                    float ru = (u * 2.2f + i * 0.25f) % 1f;
                    float rd = Mathf.Lerp(2.0f, 24.6f, ru);
                    ripples[i].transform.localScale = new Vector3(rd, 0.012f, rd);
                }

                el += Dt;
                yield return null;
            }

            // Settle cleanly at exact 180° (stage, camera, lights all aligned at 180° -> 100% upright!)
            Quaternion q180 = Quaternion.AngleAxis(180f, flipAxis);
            if (stage != null) stage.localRotation = q180;
            if (keyLight != null) keyLight.localRotation = q180 * origKeyRot;
            if (fillLight != null) fillLight.localRotation = q180 * origFillRot;
            if (_cam != null)
            {
                _cam.transform.position = q180 * _savedCamPos;
                _cam.transform.rotation = q180 * _savedCamRot;
                _cam.fieldOfView = _savedCamFov;
            }

            // PHASE 3 (1.56 - 2.20s): Water ripples recede + Giant Reversed Direction Arrow Ring sweeps around the 4 chairs!
            if (audio != null) audio.PlayMicro("water_ripple_mirror", 0.90f, 1.18f);
            Transform arrowRing = new GameObject("ReversedDirectionRing").transform;
            arrowRing.SetParent(mirrorParent, false);
            if (stage != null) _extraObjects.Add(arrowRing.gameObject);
            arrowRing.localPosition = new Vector3(0f, 1.05f, 0f);
            for (int i = 0; i < 16; i++)
            {
                float a = (i / 16f) * Mathf.PI * 2f;
                bool isArrowHead = (i % 4 == 0);
                Vector3 segPos = new Vector3(Mathf.Cos(a) * 6.8f, 0f, Mathf.Sin(a) * 6.8f);
                Quaternion tangent = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                CreateBox(arrowRing, "DirSeg_" + i, segPos,
                    isArrowHead ? new Vector3(0.75f, 0.14f, 1.15f) : new Vector3(0.28f, 0.10f, 1.25f),
                    isArrowHead ? new Color(1f, 0.84f, 0.22f) : new Color(0.55f, 0.90f, 1f), true, tangent);
            }

            GameObject popGo = new GameObject("DaoChieuPop");
            popGo.transform.SetParent(mirrorParent, false);
            if (stage != null) _extraObjects.Add(popGo);
            popGo.transform.localPosition = new Vector3(0f, 3.85f, 0f);
            TextMesh tm = popGo.AddComponent<TextMesh>();
            tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.text = "ĐẢO CHIỀU! ↻ ↔ ↺";
            tm.fontSize = 52;
            tm.characterSize = 0.06f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            tm.color = new Color(1f, 0.88f, 0.26f);
            if (_cam != null)
                popGo.transform.rotation = Quaternion.LookRotation(popGo.transform.position - _cam.transform.position, _cam.transform.up);

            el = 0f;
            while (el < 0.96f)
            {
                float u = el / 0.96f;
                arrowRing.Rotate(0f, -Dt * 300f, 0f, Space.Self);
                arrowRing.localScale = Vector3.one * Mathf.Lerp(0.88f, 1.08f, Mathf.Sin(u * Mathf.PI));

                float shrink = Mathf.Lerp(24.4f, 0.2f, Mathf.SmoothStep(0f, 1f, u));
                waterPlane.transform.localScale = new Vector3(shrink, 0.025f, shrink);
                for (int i = 0; i < ripples.Length; i++) ripples[i].transform.localScale = Vector3.zero;
                skyRef.localScale = Vector3.one * Mathf.Lerp(1f, 0.01f, Mathf.Clamp01((u - 0.35f) / 0.65f));
                el += Dt;
                yield return null;
            }
            // RestoreAllModifiedState() seamlessly hands (180°, 180°, 180°) back to (0°, 0°, 0°) with ZERO jump!
        }

        private Material GetMirrorWaterMat(Color color)
        {
            Material m = new Material(_litShader) { color = color };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.82f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.98f);
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 2990;
            _materials.Add(m);
            return m;
        }

        // ============================================================
        // 19. XÁO TRỘN TƯƠNG LAI — Glowing golden celestial clockface + 16 cards erupt into a twin-helix
        //     golden tornado vortex spinning around fast clock hands -> snap-slam back into deck!
        // ============================================================
        private IEnumerator AnimXaoTronTuongLai(Transform r, Vector3 deckPos, RocketAudioManager audio)
        {
            SaveCamera();
            ComputeViewerSideCam(deckPos + Vector3.up * 1.45f, 6.4f, 2.75f, out Vector3 camP, out Quaternion camR);
            yield return GlideCameraTo(camP, camR, 48f, 0.24f);

            if (audio != null)
            {
                audio.PlayMicro("clock_tick_fast", 1.0f);
                audio.Play("card_shuffle", 0.96f);
            }

            GameObject clockLightGo = new GameObject("ClockGoldLight");
            clockLightGo.transform.SetParent(r, false);
            clockLightGo.transform.position = deckPos + Vector3.up * 1.65f;
            Light clockLight = clockLightGo.AddComponent<Light>();
            clockLight.type = LightType.Point;
            clockLight.color = new Color(1f, 0.85f, 0.30f);
            clockLight.range = 8f;
            clockLight.intensity = 6f;

            Transform clock = BuildTimeRing(r, deckPos + Vector3.up * 1.55f, new Color(1f, 0.84f, 0.24f));
            Transform handH = clock.Find("HandH");
            Transform handM = clock.Find("HandM");
            GameObject popTxt = SpawnWorldPopText(r, "XÁO TRỘN TƯƠNG LAI!", deckPos + Vector3.up * 2.85f, new Color(1f, 0.88f, 0.30f));

            const int cardN = 16;
            GameObject[] orbitCards = new GameObject[cardN];
            for (int i = 0; i < cardN; i++)
                orbitCards[i] = CreateBox(r, "OrbCard_" + i, deckPos, new Vector3(0.54f, 0.045f, 0.78f),
                    i % 2 == 0 ? new Color(1f, 0.90f, 0.56f) : new Color(0.96f, 0.52f, 0.26f), true);

            float dur = 2.05f;
            float el = 0f;
            while (el < dur)
            {
                float u = el / dur;
                float env = Mathf.Sin(u * Mathf.PI);
                float spread = env * 1.85f;
                clock.Rotate(0f, Dt * 210f, 0f);
                clock.localScale = Vector3.one * (0.4f + env * 0.95f);
                if (handH != null) handH.Rotate(0f, Dt * 420f, 0f);
                if (handM != null) handM.Rotate(0f, Dt * 1100f, 0f);
                clockLight.intensity = 7f * env;

                for (int i = 0; i < cardN; i++)
                {
                    float helix = (i % 2 == 0 ? 1f : -1f);
                    float a = u * Mathf.PI * 5.2f * helix + i * (Mathf.PI * 2f / cardN);
                    float y = 0.25f + (i / (float)cardN) * 2.15f * env;
                    orbitCards[i].transform.position = deckPos + new Vector3(Mathf.Cos(a) * spread, y, Mathf.Sin(a) * spread);
                    orbitCards[i].transform.rotation = Quaternion.Euler(45f * env, -a * Mathf.Rad2Deg, 25f * env * helix);
                }
                el += Dt;
                yield return null;
            }

            // Golden shockwave ring as all 16 cards snap cleanly back into deck!
            GameObject snapRing = CreateGlassCylinder(r, "ShuffleSnapRing", deckPos + Vector3.up * 0.15f,
                new Vector3(0.4f, 0.03f, 0.4f), new Color(1f, 0.88f, 0.32f, 0.80f));
            float sel = 0f;
            while (sel < 0.34f)
            {
                float su = sel / 0.34f;
                float rs = Mathf.Lerp(0.5f, 3.2f, su);
                snapRing.transform.localScale = new Vector3(rs, 0.03f, rs);
                sel += Dt;
                yield return null;
            }
            DestroyObj(snapRing);
            DestroyObj(clockLightGo);
            DestroyObj(popTxt);
            yield return EaseCameraBack(0.28f);
        }

        // ============================================================
        // 20. MÒ KIM ĐÁY BỂ — Spider-Man 🤟 wrist pose shoots triple-strand braided silk web with web-splat
        //     rings underneath Draw Deck, builds elastic pull tension & whips glowing bottom card straight back!
        // ============================================================
        private IEnumerator AnimMoKimDayBe(Transform r, RocketChair3D actorChair, Vector3 deckPos, RocketAudioManager audio)
        {
            SaveCamera();
            Vector3 handPos = actorChair != null
                ? actorChair.transform.position + actorChair.transform.forward * 0.65f + Vector3.up * 1.42f
                : new Vector3(0f, 1.42f, -3.55f);
            Vector3 botDeck = deckPos + Vector3.down * 0.14f;
            Vector3 dirToDeck = (botDeck - handPos).normalized;

            ComputeViewerSideCam(Vector3.Lerp(handPos, botDeck, 0.50f) + Vector3.up * 0.65f, 6.2f, 2.55f, out Vector3 camP, out Quaternion camR);
            yield return GlideCameraTo(camP, camR, 48f, 0.22f);

            // Spider-Man 🤟 wrist pose tracked directly onto actor's pointing plush arm!
            if (actorChair != null) { SetChairPose(actorChair, ZodiacPose.Pointing, 1f, true); actorChair.TriggerSquash(0.12f); }
            StepPosedChairs();
            handPos = Vector3.Lerp(GetHandWorldPos(actorChair, true, handPos), handPos, 0.35f);
            Transform webHand = BuildWebShooterHand(r, handPos, Quaternion.LookRotation(dirToDeck));
            if (audio != null) audio.PlayMicro("spider_thwip", 1.0f);

            // Triple-strand braided silk web beams!
            GameObject webMain = CreateBeam(r, "SpiderWebMain", handPos, handPos, 0.055f, Color.white);
            GameObject webStrandA = CreateBeam(r, "SpiderWebA", handPos, handPos, 0.028f, new Color(0.92f, 0.96f, 1f));
            GameObject webStrandB = CreateBeam(r, "SpiderWebB", handPos, handPos, 0.028f, new Color(0.92f, 0.96f, 1f));
            GameObject botCard = CreateBox(r, "BottomCard", botDeck, new Vector3(0.68f, 0.06f, 0.98f), new Color(0.28f, 0.96f, 0.62f), true);

            // Shoot braided silk web straight under the deck (0.44s)
            float el = 0f;
            while (el < 0.44f)
            {
                float u = el / 0.44f;
                Vector3 tip = Vector3.Lerp(handPos, botDeck, u);
                UpdateBeam(webMain, handPos, tip, 0.052f);
                Vector3 side = Vector3.Cross(dirToDeck, Vector3.up).normalized;
                UpdateBeam(webStrandA, handPos + side * 0.06f, tip + side * (Mathf.Sin(u * 14f) * 0.08f) + Vector3.up * 0.05f, 0.026f);
                UpdateBeam(webStrandB, handPos - side * 0.06f, tip - side * (Mathf.Cos(u * 14f) * 0.08f) - Vector3.up * 0.05f, 0.026f);
                el += Dt;
                yield return null;
            }

            // Crisp sticky web-splat radial burst right onto the bottom card!
            GameObject splatRing = CreateGlassCylinder(r, "WebSplat", botDeck + Vector3.up * 0.04f,
                new Vector3(0.95f, 0.025f, 0.95f), new Color(0.96f, 0.98f, 1f, 0.82f));
            SpawnBurst(r, botDeck, Color.white, 10, 0.95f, unlit: true);
            GameObject popTxt = SpawnWorldPopText(r, "THWIP! RÚT ĐÁY!", botDeck + Vector3.up * 1.55f, new Color(0.42f, 0.98f, 0.72f));
            yield return WaitSec(0.32f);

            // Elastic whip yank — card spirals swiftly out from underneath into player's hand!
            if (audio != null) audio.Play("spider_web", 0.98f);
            DestroyObj(splatRing);
            el = 0f;
            while (el < 0.78f)
            {
                float u = Mathf.SmoothStep(0f, 1f, el / 0.78f);
                Vector3 cur = Vector3.Lerp(botDeck, handPos, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 0.75f;
                botCard.transform.position = cur;
                botCard.transform.Rotate(0f, 540f * Dt, 320f * Dt);
                UpdateBeam(webMain, handPos, cur, 0.048f * (1f - u * 0.5f));
                UpdateBeam(webStrandA, handPos, cur + Vector3.up * 0.04f, 0.022f);
                UpdateBeam(webStrandB, handPos, cur - Vector3.up * 0.04f, 0.022f);
                el += Dt;
                yield return null;
            }
            DestroyObj(webHand.gameObject);
            DestroyObj(popTxt);
            yield return EaseCameraBack(0.28f);
        }

        private Transform BuildWebShooterHand(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("WebShooterHand").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;
            Color suitRed = new Color(0.88f, 0.14f, 0.18f);
            CreateSphere(g, "Palm", Vector3.zero, new Vector3(0.32f, 0.24f, 0.30f), suitRed, false);
            CreateCylinder(g, "IndexF", new Vector3(-0.12f, 0.06f, 0.28f), new Vector3(0.08f, 0.22f, 0.08f), suitRed, false, Quaternion.Euler(84f, 0f, 12f));
            CreateCylinder(g, "PinkyF", new Vector3(0.12f, 0.06f, 0.26f), new Vector3(0.075f, 0.20f, 0.075f), suitRed, false, Quaternion.Euler(84f, 0f, -12f));
            CreateSphere(g, "Nozzle", new Vector3(0f, -0.06f, 0.16f), Vector3.one * 0.11f, Color.white, true);
            return g;
        }

        // ============================================================
        // 21. DECK REFILL TRAPDOOR — Hydraulic hatch opens hole & pushes brand-new full deck up from underneath!
        // ============================================================
        private IEnumerator AnimDeckRefillTrapdoor(Transform r, Vector3 deckPos, RocketAudioManager audio)
        {
            if (audio != null) audio.PlayMicro("hatch_hydraulic_open", 1.0f);
            Vector3 holeCenter = new Vector3(deckPos.x, 0.77f, deckPos.z);

            GameObject rim = CreateCylinder(r, "TrapdoorRim", holeCenter, new Vector3(1.85f, 0.04f, 1.85f), new Color(0.92f, 0.72f, 0.24f), false);
            GameObject hole = CreateCylinder(r, "TrapdoorHole", holeCenter + Vector3.up * 0.01f, new Vector3(0.1f, 0.045f, 0.1f), new Color(0.02f, 0.02f, 0.04f), true);
            Transform newDeck = new GameObject("FreshDeckStack").transform;
            newDeck.SetParent(r, false);
            for (int i = 0; i < 6; i++)
                CreateBox(newDeck, "Card_" + i, new Vector3(0f, i * 0.065f, 0f), new Vector3(0.98f, 0.058f, 1.38f),
                    i == 5 ? new Color(1f, 0.78f, 0.26f) : new Color(0.86f, 0.26f, 0.20f), false);
            newDeck.position = holeCenter + Vector3.down * 1.4f;
            SpawnWorldPopText(r, "BỘ BÀI MỚI!", holeCenter + Vector3.up * 1.65f, new Color(1f, 0.86f, 0.28f));

            // 1. Open hole (0.60s)
            float el = 0f;
            while (el < 0.60f)
            {
                float u = el / 0.60f;
                hole.transform.localScale = new Vector3(Mathf.Lerp(0.1f, 1.65f, u), 0.045f, Mathf.Lerp(0.1f, 1.65f, u));
                el += Dt;
                yield return null;
            }
            if (audio != null) audio.Play("table_trapdoor", 1.0f);
            // 2. Push fresh full deck straight up from under the table with crisp EaseOutBack settle (1.05s)
            el = 0f;
            while (el < 1.05f)
            {
                float u = EaseOutBack(Mathf.Clamp01(el / 1.05f), 1.35f);
                newDeck.position = Vector3.Lerp(holeCenter + Vector3.down * 1.25f, holeCenter + Vector3.up * 0.05f, u);
                StepPosedChairs();
                el += Dt;
                yield return null;
            }
            yield return ExpandBurst(r, holeCenter + Vector3.up * 0.45f, new Color(1f, 0.86f, 0.28f), 14, 1.5f, 0.55f);
            // 3. Close trapdoor smoothly (0.48s)
            el = 0f;
            while (el < 0.48f)
            {
                float u = 1f - el / 0.48f;
                hole.transform.localScale = new Vector3(Mathf.Lerp(0.05f, 1.65f, u), 0.045f, Mathf.Lerp(0.05f, 1.65f, u));
                rim.transform.localScale = new Vector3(Mathf.Lerp(0.05f, 1.85f, u), 0.04f, Mathf.Lerp(0.05f, 1.85f, u));
                el += Dt;
                yield return null;
            }
        }

        // ============================================================
        // SHARED MOTION & PROP BUILDERS
        // ============================================================
        private IEnumerator SwapChairsVisual(Transform r, RocketChair3D a, RocketChair3D b, RocketAudioManager audio)
        {
            if (audio != null) audio.Play("swap_whoosh", 1.0f);
            SaveTransform(a.transform);
            SaveTransform(b.transform);
            Vector3 pA = a.transform.position, pB = b.transform.position;
            Quaternion rA = a.transform.rotation, rB = b.transform.rotation;

            SpawnWorldPopText(r, "HOÁN ĐỔI THÂN PHẬN!", (pA + pB) * 0.5f + Vector3.up * 3.1f, new Color(0.95f, 0.42f, 1f));
            float el = 0f;
            while (el < 0.82f)
            {
                float u = Mathf.SmoothStep(0f, 1f, el / 0.82f);
                a.transform.position = Vector3.Lerp(pA, pB, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 1.2f;
                b.transform.position = Vector3.Lerp(pB, pA, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 1.2f;
                a.transform.rotation = Quaternion.Slerp(rA, rB, u);
                b.transform.rotation = Quaternion.Slerp(rB, rA, u);
                el += Dt;
                yield return null;
            }
            a.transform.position = pB; a.transform.rotation = rB;
            b.transform.position = pA; b.transform.rotation = rA;
        }

        private Transform BuildFrostedShowerBooth(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("FrostedShowerBooth").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;

            Color frame = new Color(0.76f, 0.80f, 0.86f);
            Color glass = new Color(0.74f, 0.90f, 0.96f, 0.46f);

            // Base tray & roof cap
            CreateBox(g, "FloorTray", new Vector3(0f, 0.08f, 0f), new Vector3(1.55f, 0.16f, 1.55f), Color.white, false);
            CreateBox(g, "Roof", new Vector3(0f, 2.48f, 0f), new Vector3(1.58f, 0.12f, 1.58f), frame, false);

            // 4 corner aluminum posts
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                CreateBox(g, "Post", new Vector3(sx * 0.72f, 1.28f, sz * 0.72f), new Vector3(0.09f, 2.38f, 0.09f), frame, false);

            // 4 frosted translucent glass walls!
            CreateGlassBox(g, "GlassFront", new Vector3(0f, 1.28f, 0.72f), new Vector3(1.36f, 2.24f, 0.04f), glass);
            CreateGlassBox(g, "GlassBack", new Vector3(0f, 1.28f, -0.72f), new Vector3(1.36f, 2.24f, 0.04f), glass);
            CreateGlassBox(g, "GlassLeft", new Vector3(-0.72f, 1.28f, 0f), new Vector3(0.04f, 2.24f, 1.36f), glass);
            CreateGlassBox(g, "GlassRight", new Vector3(0.72f, 1.28f, 0f), new Vector3(0.04f, 2.24f, 1.36f), glass);

            // Overhead chrome showerhead + spraying cyan water jets!
            CreateCylinder(g, "ShowerHead", new Vector3(0f, 2.28f, -0.15f), new Vector3(0.32f, 0.06f, 0.32f), frame, false);
            Transform spray = new GameObject("WaterSpray").transform;
            spray.SetParent(g, false);
            spray.localPosition = new Vector3(0f, 2.20f, -0.15f);
            for (int i = 0; i < 7; i++)
            {
                float a = (i / 7f) * Mathf.PI * 2f;
                CreateBox(spray, "Jet_" + i, new Vector3(Mathf.Cos(a) * 0.22f, -0.85f, Mathf.Sin(a) * 0.22f),
                    new Vector3(0.035f, 1.65f, 0.035f), new Color(0.42f, 0.88f, 1f), true);
            }

            // Dark moving silhouette visible through frosted glass!
            Transform sil = new GameObject("ScrubSilhouette").transform;
            sil.SetParent(g, false);
            sil.localPosition = new Vector3(0f, 0.92f, 0f);
            Color dark = new Color(0.14f, 0.18f, 0.24f);
            CreateSphere(sil, "Head", new Vector3(0f, 0.62f, 0f), Vector3.one * 0.48f, dark, false);
            CreateSphere(sil, "Body", Vector3.zero, new Vector3(0.58f, 0.74f, 0.48f), dark, false);
            CreateBox(sil, "ArmL", new Vector3(-0.42f, 0.24f, 0.12f), new Vector3(0.16f, 0.42f, 0.16f), dark, false, Quaternion.Euler(0f, 0f, -35f));
            CreateBox(sil, "ArmR", new Vector3(0.42f, 0.24f, 0.12f), new Vector3(0.16f, 0.42f, 0.16f), dark, false, Quaternion.Euler(0f, 0f, 35f));
            return g;
        }

        private Transform BuildVintageStandingFan(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("VintageStandingFan").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;

            Color retroMint = new Color(0.72f, 0.84f, 0.78f);   // Quạt đứng Điện Cơ Thống Nhất / Senko vintage mint-grey
            Color darkTeal = new Color(0.22f, 0.36f, 0.38f);
            Color chrome = new Color(0.84f, 0.88f, 0.90f);
            Color bladeCol = new Color(0.18f, 0.68f, 0.82f);
            Color cageWire = new Color(0.32f, 0.36f, 0.40f);

            // Heavy stepped vintage pedestal base + sloped control console + 4 tactile speed buttons (0/1/2/3 MAX)
            CreateCylinder(g, "BaseBottom", new Vector3(0f, 0.05f, 0f), new Vector3(0.86f, 0.05f, 0.86f), darkTeal, false);
            CreateCylinder(g, "BaseTop", new Vector3(0f, 0.11f, -0.02f), new Vector3(0.70f, 0.05f, 0.70f), retroMint, false);
            CreateBox(g, "ButtonConsole", new Vector3(0f, 0.16f, 0.24f), new Vector3(0.36f, 0.07f, 0.18f), darkTeal, false, Quaternion.Euler(14f, 0f, 0f));
            CreateBox(g, "Btn0", new Vector3(-0.11f, 0.20f, 0.27f), new Vector3(0.055f, 0.04f, 0.06f), Color.white, true);
            CreateBox(g, "Btn1", new Vector3(-0.036f, 0.20f, 0.27f), new Vector3(0.055f, 0.04f, 0.06f), new Color(0.42f, 0.82f, 0.96f), true);
            CreateBox(g, "Btn2", new Vector3(0.036f, 0.20f, 0.27f), new Vector3(0.055f, 0.04f, 0.06f), new Color(1f, 0.84f, 0.26f), true);
            CreateBox(g, "Btn3", new Vector3(0.11f, 0.205f, 0.27f), new Vector3(0.058f, 0.048f, 0.06f), new Color(0.96f, 0.24f, 0.20f), true);

            // Coiled power cord trailing out back of base
            for (int c = 0; c < 4; c++)
                CreateBox(g, "Cord_" + c, new Vector3(Mathf.Sin(c * 1.4f) * 0.12f, 0.03f, -0.44f - c * 0.14f),
                    new Vector3(0.045f, 0.03f, 0.16f), new Color(0.12f, 0.12f, 0.14f), false, Quaternion.Euler(0f, Mathf.Cos(c * 1.4f) * 28f, 0f));

            // Telescopic stand pole + height lock collar + side wingnut
            Transform poleGroup = new GameObject("PoleGroup").transform;
            poleGroup.SetParent(g, false);
            CreateCylinder(poleGroup, "OuterPole", new Vector3(0f, 0.56f, 0f), new Vector3(0.11f, 0.44f, 0.11f), retroMint, false);
            CreateCylinder(poleGroup, "LockCollar", new Vector3(0f, 0.98f, 0f), new Vector3(0.15f, 0.06f, 0.15f), darkTeal, false);
            CreateBox(poleGroup, "WingNut", new Vector3(0.10f, 0.98f, 0f), new Vector3(0.08f, 0.04f, 0.04f), chrome, false);
            CreateCylinder(poleGroup, "ChromeInnerPole", new Vector3(0f, 1.24f, 0f), new Vector3(0.07f, 0.26f, 0.07f), chrome, false);

            // Rattling motor head + oscillation pin + dense circular wire guard + red-gold center emblem + 3 pitched blades!
            Transform head = new GameObject("FanHead").transform;
            head.SetParent(g, false);
            head.localPosition = new Vector3(0f, 1.50f, 0f);

            // Rounded motor housing + rear dome + oscillation pull-knob on top!
            CreateCylinder(head, "MotorBody", new Vector3(0f, 0f, -0.22f), new Vector3(0.34f, 0.22f, 0.34f), retroMint, false, Quaternion.Euler(90f, 0f, 0f));
            CreateSphere(head, "MotorRearDome", new Vector3(0f, 0f, -0.40f), new Vector3(0.32f, 0.32f, 0.20f), darkTeal, false);
            CreateCylinder(head, "OscPin", new Vector3(0f, 0.21f, -0.26f), new Vector3(0.045f, 0.07f, 0.045f), chrome, false);
            CreateSphere(head, "OscKnob", new Vector3(0f, 0.28f, -0.26f), Vector3.one * 0.08f, new Color(0.92f, 0.28f, 0.22f), false);

            // Dense circular wire cage (16 outer rim segments + 12 radial spokes + front/back depth rings!)
            const int rimSegs = 16;
            const float cageR = 0.56f;
            for (int i = 0; i < rimSegs; i++)
            {
                float a = (i / (float)rimSegs) * Mathf.PI * 2f;
                float segLen = (2f * Mathf.PI * cageR / rimSegs) * 1.12f;
                Quaternion rimRot = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
                CreateBox(head, "FrontRim_" + i, new Vector3(Mathf.Cos(a) * cageR, Mathf.Sin(a) * cageR, 0.14f),
                    new Vector3(0.032f, segLen, 0.032f), chrome, false, rimRot);
                CreateBox(head, "RearRim_" + i, new Vector3(Mathf.Cos(a) * cageR, Mathf.Sin(a) * cageR, -0.02f),
                    new Vector3(0.028f, segLen, 0.028f), cageWire, false, rimRot);
                if (i % 2 == 0)
                {
                    CreateBox(head, "MidRing_" + i, new Vector3(Mathf.Cos(a) * 0.32f, Mathf.Sin(a) * 0.32f, 0.17f),
                        new Vector3(0.022f, 0.27f, 0.022f), cageWire, false, rimRot);
                }
            }
            for (int i = 0; i < 12; i++)
            {
                float a = (i / 12f) * Mathf.PI * 2f;
                Quaternion spRot = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
                CreateBox(head, "FrontSpoke_" + i, new Vector3(Mathf.Cos(a) * 0.28f, Mathf.Sin(a) * 0.28f, 0.16f),
                    new Vector3(0.54f, 0.018f, 0.018f), cageWire, false, spRot);
                if (i % 2 == 0)
                    CreateBox(head, "CageDepth_" + i, new Vector3(Mathf.Cos(a) * cageR, Mathf.Sin(a) * cageR, 0.06f),
                        new Vector3(0.024f, 0.024f, 0.17f), cageWire, false);
            }

            // Iconic Vietnamese retro fan front center emblem (red circle + gold ring)
            CreateCylinder(head, "FrontBadgeRim", new Vector3(0f, 0f, 0.18f), new Vector3(0.22f, 0.016f, 0.22f), new Color(1f, 0.84f, 0.25f), true, Quaternion.Euler(90f, 0f, 0f));
            CreateCylinder(head, "FrontBadgeRed", new Vector3(0f, 0f, 0.192f), new Vector3(0.17f, 0.014f, 0.17f), new Color(0.88f, 0.16f, 0.14f), true, Quaternion.Euler(90f, 0f, 0f));

            // 3 wide curved fan blades + translucent cyan high-RPM motion blur disc!
            Transform blades = new GameObject("Blades").transform;
            blades.SetParent(head, false);
            blades.localPosition = new Vector3(0f, 0f, 0.07f);
            CreateSphere(blades, "Spinner", Vector3.zero, Vector3.one * 0.17f, Color.white, false);
            for (int i = 0; i < 3; i++)
            {
                Transform bPivot = new GameObject("BP_" + i).transform;
                bPivot.SetParent(blades, false);
                bPivot.localRotation = Quaternion.Euler(0f, 0f, i * 120f);
                CreateBox(bPivot, "BladeRoot", new Vector3(0f, 0.17f, 0f), new Vector3(0.16f, 0.22f, 0.028f), bladeCol, true, Quaternion.Euler(0f, 22f, 0f));
                CreateSphere(bPivot, "BladePaddle", new Vector3(0.02f, 0.34f, 0f), new Vector3(0.28f, 0.34f, 0.032f), bladeCol, true);
            }
            GameObject blurDisc = CreateGlassCylinder(head, "BladeBlurDisc", new Vector3(0f, 0f, 0.08f),
                new Vector3(0.98f, 0.015f, 0.98f), new Color(0.40f, 0.88f, 1f, 0.36f), Quaternion.Euler(90f, 0f, 0f));
            blurDisc.SetActive(false);

            return g;
        }

        private Transform BuildDoraemonBellyPocket(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("DoraemonBellyPocket").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;

            // Classic white 4D belly pouch + bright cyan rim + glowing portal beam + orbiting rings!
            CreateSphere(g, "PocketWhite", Vector3.zero, new Vector3(0.58f, 0.42f, 0.18f), Color.white, true);
            CreateBox(g, "PocketTopLip", new Vector3(0f, 0.14f, 0.02f), new Vector3(0.56f, 0.08f, 0.20f), new Color(0.12f, 0.68f, 1f), true);
            CreateSphere(g, "PortalGlow", new Vector3(0f, 0.16f, 0.08f), new Vector3(0.46f, 0.18f, 0.24f), new Color(0.55f, 0.95f, 1f), true);

            GameObject beam = CreateGlassCylinder(g, "MagicBeam", new Vector3(0f, 0.72f, 0.10f),
                new Vector3(0.42f, 0.72f, 0.42f), new Color(0.45f, 0.92f, 1f, 0.42f));
            beam.transform.localScale = Vector3.one * 0.1f;

            Transform rings = new GameObject("MagicRings").transform;
            rings.SetParent(g, false);
            rings.localPosition = new Vector3(0f, 0.24f, 0.08f);
            for (int i = 0; i < 3; i++)
                CreateGlassCylinder(rings, "Ring_" + i, new Vector3(0f, i * 0.22f, 0f),
                    new Vector3(0.55f + i * 0.18f, 0.018f, 0.55f + i * 0.18f),
                    i % 2 == 0 ? new Color(0.40f, 0.92f, 1f, 0.65f) : new Color(1f, 0.92f, 0.42f, 0.65f));

            return g;
        }

        private Transform BuildWindVortexStreams(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("WindVortex").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;

            // 6 sleek translucent cyan-white wind ribbons + 4 expanding air pressure rings shooting forward!
            for (int i = 0; i < 6; i++)
            {
                float a = (i / 6f) * Mathf.PI * 2f;
                CreateGlassCylinder(g, "WindStreak_" + i,
                    new Vector3(Mathf.Cos(a) * 0.28f, Mathf.Sin(a) * 0.28f, 0.45f + (i % 3) * 0.35f),
                    new Vector3(0.055f, 0.32f, 0.055f),
                    i % 2 == 0 ? new Color(0.72f, 0.96f, 1f, 0.68f) : new Color(1f, 1f, 1f, 0.58f),
                    Quaternion.Euler(90f, 0f, 0f));
            }
            for (int i = 0; i < 4; i++)
            {
                CreateGlassCylinder(g, "WindRing_" + i,
                    new Vector3(0f, 0f, 0.35f + i * 0.34f),
                    new Vector3(0.58f + i * 0.12f, 0.02f, 0.58f + i * 0.12f),
                    new Color(0.68f, 0.95f, 1f, 0.38f),
                    Quaternion.Euler(90f, 0f, 0f));
            }
            g.gameObject.SetActive(false);
            return g;
        }

        private static void UpdateWindVortexStreams(Transform vortex, float t, float intensity)
        {
            if (vortex == null) return;
            for (int i = 0; i < 6; i++)
            {
                Transform st = vortex.Find("WindStreak_" + i);
                if (st == null) continue;
                float cyc = (t * 3.8f + i * 0.17f) % 1f;
                float a = (i / 6f) * Mathf.PI * 2f + t * 9.5f;
                float rad = Mathf.Lerp(0.18f, 0.48f, cyc);
                st.localPosition = new Vector3(Mathf.Cos(a) * rad, Mathf.Sin(a) * rad, Mathf.Lerp(0.18f, 1.55f, cyc));
                st.localScale = new Vector3(0.05f * intensity, (0.24f + cyc * 0.28f) * intensity, 0.05f * intensity);
            }
            for (int i = 0; i < 4; i++)
            {
                Transform rg = vortex.Find("WindRing_" + i);
                if (rg == null) continue;
                float cyc = (t * 3.2f + i * 0.25f) % 1f;
                rg.localPosition = new Vector3(0f, 0f, Mathf.Lerp(0.15f, 1.55f, cyc));
                float rSc = Mathf.Lerp(0.45f, 1.15f, cyc) * intensity;
                rg.localScale = new Vector3(rSc, 0.018f, rSc);
            }
        }

        private Transform BuildRoaringJetInferno(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform f = new GameObject("RoaringJetInferno").transform;
            f.SetParent(parent, false);
            f.position = pos;
            f.rotation = rot;

            // Core white-hot heart + 5 dancing bright-yellow inner tongues + 8 jagged orange-red outer plumes!
            CreateSphere(f, "CoreWhite", new Vector3(0f, 0.25f, 0.08f), new Vector3(0.55f, 0.95f, 0.55f), new Color(1f, 0.98f, 0.80f), true);
            for (int i = 0; i < 5; i++)
            {
                float a = (i / 5f) * Mathf.PI * 2f;
                CreateSphere(f, "InnerYellow_" + i,
                    new Vector3(Mathf.Cos(a) * 0.26f, 0.45f + (i % 2) * 0.35f, Mathf.Sin(a) * 0.26f + 0.12f),
                    new Vector3(0.42f, 1.10f, 0.42f), new Color(1f, 0.86f, 0.16f), true);
            }
            for (int i = 0; i < 8; i++)
            {
                float a = (i / 8f) * Mathf.PI * 2f;
                GameObject pl = CreateSphere(f, "OuterFlame_" + i,
                    new Vector3(Mathf.Cos(a) * 0.46f, 0.55f + (i % 3) * 0.48f, Mathf.Sin(a) * 0.42f + 0.18f),
                    new Vector3(0.52f, 1.38f, 0.52f), i % 2 == 0 ? new Color(1f, 0.34f, 0.05f) : new Color(1f, 0.56f, 0.08f), true);
                pl.transform.localRotation = Quaternion.Euler(14f + (i % 3) * 8f, 0f, -Mathf.Cos(a) * 16f);
            }
            return f;
        }

        private static void AnimateRoaringJetInferno(Transform inferno, float t, float env)
        {
            if (inferno == null) return;
            float basePulse = (0.95f + Mathf.Sin(t * 36f) * 0.18f) * Mathf.Max(0.001f, env);
            inferno.localScale = new Vector3(basePulse, basePulse * (1.15f + Mathf.Cos(t * 28f) * 0.20f), basePulse);
            for (int i = 0; i < 5; i++)
            {
                Transform inner = inferno.Find("InnerYellow_" + i);
                if (inner == null) continue;
                float a = (i / 5f) * Mathf.PI * 2f + t * 5.2f;
                inner.localPosition = new Vector3(Mathf.Cos(a) * 0.25f, 0.48f + Mathf.Abs(Mathf.Sin(t * 22f + i)) * 0.45f, Mathf.Sin(a) * 0.25f + 0.16f);
            }
            for (int i = 0; i < 8; i++)
            {
                Transform outer = inferno.Find("OuterFlame_" + i);
                if (outer == null) continue;
                float a = (i / 8f) * Mathf.PI * 2f - t * 3.8f;
                float stretch = 1.1f + Mathf.Abs(Mathf.Sin(t * 26f + i * 1.1f)) * 0.65f;
                outer.localPosition = new Vector3(Mathf.Cos(a) * 0.48f, 0.55f + (i % 3) * 0.42f + Mathf.Sin(t * 18f + i) * 0.18f, Mathf.Sin(a) * 0.40f + 0.22f);
                outer.localScale = new Vector3(0.48f, 1.25f * stretch, 0.48f);
            }
        }

        private Transform SpawnFireFlare(Transform parent, Vector3 pos, float scale)
        {
            Transform f = BuildRoaringJetInferno(parent, pos, Quaternion.identity);
            f.localScale = Vector3.one * scale;
            return f;
        }

        private Transform BuildWaterBucket(Transform parent, Vector3 pos)
        {
            Transform g = new GameObject("WaterBucket").transform;
            g.SetParent(parent, false);
            g.position = pos;

            Color galvanized = new Color(0.68f, 0.75f, 0.82f);
            Color darkRim = new Color(0.42f, 0.48f, 0.56f);
            Color brassHoop = new Color(0.84f, 0.66f, 0.28f);
            Color woodGrip = new Color(0.56f, 0.34f, 0.16f);

            // Tapered galvanized metal pail (bottom narrow -> top wider) + rolled rim + 2 brass hoops!
            CreateCylinder(g, "PailBottom", new Vector3(0f, -0.16f, 0f), new Vector3(0.60f, 0.20f, 0.60f), galvanized, false);
            CreateCylinder(g, "PailTop", new Vector3(0f, 0.14f, 0f), new Vector3(0.76f, 0.24f, 0.76f), galvanized, false);
            CreateCylinder(g, "TopRim", new Vector3(0f, 0.36f, 0f), new Vector3(0.82f, 0.045f, 0.82f), darkRim, false);
            CreateCylinder(g, "HoopLower", new Vector3(0f, -0.05f, 0f), new Vector3(0.69f, 0.035f, 0.69f), brassHoop, false);
            CreateCylinder(g, "HoopUpper", new Vector3(0f, 0.22f, 0f), new Vector3(0.79f, 0.035f, 0.79f), brassHoop, false);

            // Arched wire bail handle + wooden grip cylinder at top!
            CreateBox(g, "HandleLeft", new Vector3(-0.40f, 0.56f, 0f), new Vector3(0.035f, 0.42f, 0.035f), darkRim, false, Quaternion.Euler(0f, 0f, -14f));
            CreateBox(g, "HandleRight", new Vector3(0.40f, 0.56f, 0f), new Vector3(0.035f, 0.42f, 0.035f), darkRim, false, Quaternion.Euler(0f, 0f, 14f));
            CreateCylinder(g, "HandleTopWire", new Vector3(0f, 0.76f, 0f), new Vector3(0.032f, 0.36f, 0.032f), darkRim, false, Quaternion.Euler(0f, 0f, 90f));
            CreateCylinder(g, "WoodGrip", new Vector3(0f, 0.76f, 0f), new Vector3(0.09f, 0.14f, 0.09f), woodGrip, false, Quaternion.Euler(0f, 0f, 90f));

            // Glossy translucent blue water inside bucket
            CreateGlassCylinder(g, "WaterSurface", new Vector3(0f, 0.30f, 0f), new Vector3(0.68f, 0.04f, 0.68f), new Color(0.24f, 0.78f, 1f, 0.86f));
            return g;
        }

        private Transform BuildWaterfallCascade(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("WaterfallCascade").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;

            // Main translucent cyan waterfall column + bright white foam core + 2 side ribbons soaking BOTH player & rocket!
            CreateGlassCylinder(g, "MainColumn", new Vector3(0f, -1.15f, 0f), new Vector3(0.56f, 1.20f, 0.76f), new Color(0.26f, 0.80f, 1f, 0.68f));
            CreateGlassCylinder(g, "FoamCore", new Vector3(0f, -1.15f, 0.04f), new Vector3(0.32f, 1.18f, 0.42f), new Color(0.84f, 0.97f, 1f, 0.74f));
            CreateGlassCylinder(g, "RocketSheet", new Vector3(0f, -1.05f, -0.46f), new Vector3(0.34f, 1.05f, 0.30f), new Color(0.34f, 0.84f, 1f, 0.62f), Quaternion.Euler(14f, 0f, 0f));
            CreateGlassCylinder(g, "ImpactCrown", new Vector3(0f, -2.05f, -0.10f), new Vector3(1.15f, 0.16f, 1.25f), new Color(0.76f, 0.96f, 1f, 0.62f));
            return g;
        }

        private static void UpdateWaterfallCascade(Transform wf, float t, float env)
        {
            if (wf == null) return;
            float e = Mathf.Max(0.01f, env);
            Transform main = wf.Find("MainColumn");
            Transform foam = wf.Find("FoamCore");
            Transform sheet = wf.Find("RocketSheet");
            Transform crown = wf.Find("ImpactCrown");
            float pulse = 1f + Mathf.Sin(t * 34f) * 0.10f;
            if (main != null) main.localScale = new Vector3(0.56f * e * pulse, 1.22f * Mathf.Clamp01(e * 1.35f), 0.78f * e * pulse);
            if (foam != null) foam.localScale = new Vector3(0.30f * e, 1.20f * Mathf.Clamp01(e * 1.35f), 0.40f * e);
            if (sheet != null) sheet.localScale = new Vector3(0.34f * e * pulse, 1.08f * Mathf.Clamp01(e * 1.35f), 0.30f * e);
            if (crown != null)
            {
                float cSc = (0.95f + Mathf.Abs(Mathf.Sin(t * 28f)) * 0.35f) * e;
                crown.localScale = new Vector3(1.25f * cSc, 0.18f * e, 1.35f * cSc);
            }
        }

        private Transform BuildHandheldFan(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("HandheldFan").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;

            Color bamboo = new Color(0.72f, 0.50f, 0.24f);
            Color brassPin = new Color(0.96f, 0.80f, 0.28f);
            Color crimson = new Color(0.90f, 0.20f, 0.18f);
            Color warmGold = new Color(1f, 0.88f, 0.48f);

            // Brass rivet pivot + dangling crimson tassel at bottom!
            CreateSphere(g, "BrassRivet", Vector3.zero, Vector3.one * 0.085f, brassPin, true);
            CreateCylinder(g, "TasselCord", new Vector3(0f, -0.14f, 0f), new Vector3(0.025f, 0.12f, 0.025f), crimson, true);
            CreateSphere(g, "TasselTip", new Vector3(0f, -0.26f, 0f), new Vector3(0.07f, 0.11f, 0.07f), warmGold, true);

            // Spreadable fan leaf pivot (animates from folded 0.12x -> full 140° ornate fan!)
            Transform leafPivot = new GameObject("FanLeafPivot").transform;
            leafPivot.SetParent(g, false);

            const int ribs = 11;
            for (int i = 0; i < ribs; i++)
            {
                float frac = (i / (float)(ribs - 1)) - 0.5f; // -0.5 .. +0.5
                float deg = -frac * 136f;
                Transform ribP = new GameObject("Rib_" + i).transform;
                ribP.SetParent(leafPivot, false);
                ribP.localRotation = Quaternion.Euler(0f, 0f, deg);

                // Slender bamboo rib radiating cleanly from brass rivet
                CreateBox(ribP, "Bamboo", new Vector3(0f, 0.30f, 0f), new Vector3(0.026f, 0.60f, 0.024f), bamboo, false);

                // Pleated traditional red-and-gold paper fan leaf + golden top arc trim!
                if (i < ribs - 1)
                {
                    Transform panelP = new GameObject("Panel_" + i).transform;
                    panelP.SetParent(leafPivot, false);
                    panelP.localRotation = Quaternion.Euler(0f, 0f, deg - 6.8f);
                    Color panelCol = i % 2 == 0 ? crimson : warmGold;
                    CreateBox(panelP, "Leaf", new Vector3(0f, 0.42f, (i % 2 == 0 ? 0.012f : -0.012f)),
                        new Vector3(0.115f, 0.36f, 0.016f), panelCol, true, Quaternion.Euler(0f, i % 2 == 0 ? 14f : -14f, 0f));
                    CreateBox(panelP, "GoldRim", new Vector3(0f, 0.61f, 0f), new Vector3(0.125f, 0.045f, 0.022f), warmGold, true);
                }
            }
            return g;
        }

        private Transform BuildBreezeArcs(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("BreezeArcs").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;
            for (int i = 0; i < 4; i++)
            {
                CreateGlassBox(g, "Breeze_" + i, new Vector3(0f, (i - 1.5f) * 0.22f, 0f),
                    new Vector3(0.55f, 0.055f, 0.055f), i % 2 == 0 ? new Color(0.76f, 0.96f, 1f, 0.72f) : new Color(1f, 1f, 1f, 0.68f));
            }
            return g;
        }

        private static void UpdateBreezeArcs(Transform arcs, Vector3 center, Quaternion baseRot, float t, float rocketBlend)
        {
            if (arcs == null) return;
            arcs.position = center;
            arcs.rotation = baseRot * Quaternion.Euler(0f, Mathf.Lerp(0f, 180f, rocketBlend), 0f);
            for (int i = 0; i < 4; i++)
            {
                Transform b = arcs.Find("Breeze_" + i);
                if (b == null) continue;
                float cyc = (t * 2.8f + i * 0.25f) % 1f;
                b.localPosition = new Vector3(Mathf.Lerp(0.75f, -0.65f, cyc), (i - 1.5f) * 0.24f + Mathf.Sin(cyc * Mathf.PI * 2f) * 0.08f, 0.25f);
                float w = Mathf.Sin(cyc * Mathf.PI) * 0.62f;
                b.localScale = new Vector3(Mathf.Max(0.01f, w), 0.05f, 0.05f);
            }
        }

        private List<Transform> SpawnOrbitSparkles(Transform parent, Vector3 center, int count)
        {
            var list = new List<Transform>(count);
            for (int i = 0; i < count; i++)
            {
                Color c = i % 2 == 0 ? new Color(1f, 0.95f, 0.45f) : new Color(0.45f, 0.95f, 1f);
                GameObject s = CreateBox(parent, "Sparkle_" + i, center, Vector3.one * 0.10f, c, true, Quaternion.Euler(45f, 45f, 0f));
                list.Add(s.transform);
            }
            return list;
        }

        private static void UpdateOrbitSparkles(List<Transform> list, Vector3 center, float t, float alphaScale)
        {
            float s = Mathf.Clamp01(alphaScale);
            for (int i = 0; i < list.Count; i++)
            {
                Transform tr = list[i];
                if (tr == null) continue;
                float a = (i / (float)list.Count) * Mathf.PI * 2f + t * 5.2f;
                float rad = 0.55f + (i % 3) * 0.24f;
                float y = ((t * 1.4f + i * 0.21f) % 1.2f) - 0.35f;
                tr.position = center + new Vector3(Mathf.Cos(a) * rad, y, Mathf.Sin(a) * rad);
                tr.Rotate(0f, 180f * Dt, 120f * Dt);
                tr.localScale = Vector3.one * (0.07f + Mathf.Abs(Mathf.Sin(t * 12f + i)) * 0.07f) * s;
            }
        }

        private void SpawnDustPuff(Transform parent, Vector3 pos, float size)
        {
            CreateGlassSphere(parent, "FootDust", pos, Vector3.one * size, new Color(0.90f, 0.92f, 0.94f, 0.42f));
        }

        private static void UpdatePhysicsDroplets(
            List<(Transform tr, Vector3 origin, Vector3 vel, float delay, float life)> drops,
            float t, float gravity, bool orientToVelocity = false)
        {
            for (int i = 0; i < drops.Count; i++)
            {
                var d = drops[i];
                if (d.tr == null) continue;
                float age = t - d.delay;
                if (age < 0f || age > d.life)
                {
                    d.tr.gameObject.SetActive(false);
                    continue;
                }
                d.tr.gameObject.SetActive(true);
                Vector3 pos = d.origin + d.vel * age + new Vector3(0f, 0.5f * gravity * age * age, 0f);
                if (pos.y < 0.06f) { pos.y = 0.06f; d.tr.gameObject.SetActive(false); continue; }
                d.tr.position = pos;
                if (orientToVelocity)
                {
                    Vector3 curVel = d.vel + new Vector3(0f, gravity * age, 0f);
                    if (curVel.sqrMagnitude > 0.01f) d.tr.rotation = Quaternion.LookRotation(curVel.normalized);
                }
                float fade = 1f - Mathf.Clamp01((age / d.life - 0.65f) / 0.35f);
                d.tr.localScale = orientToVelocity
                    ? new Vector3(0.085f * fade, 0.085f * fade, 0.22f * fade)
                    : new Vector3(0.11f * fade, 0.16f * fade, 0.11f * fade);
            }
        }

        private static void UpdateRisingSteam(
            List<(Transform tr, Vector3 origin, Vector3 vel, float delay, float life)> puffs, float t)
        {
            for (int i = 0; i < puffs.Count; i++)
            {
                var p = puffs[i];
                if (p.tr == null) continue;
                float age = t - p.delay;
                if (age < 0f || age > p.life)
                {
                    p.tr.gameObject.SetActive(false);
                    continue;
                }
                float u = age / p.life;
                p.tr.gameObject.SetActive(true);
                p.tr.position = p.origin + p.vel * age + new Vector3(Mathf.Sin(t * 7f + i) * 0.12f, 0f, Mathf.Cos(t * 6f + i) * 0.12f);
                float sc = Mathf.Lerp(0.16f, 0.68f, u) * (1f - Mathf.Clamp01((u - 0.65f) / 0.35f));
                p.tr.localScale = Vector3.one * Mathf.Max(0.001f, sc);
            }
        }

        private static void UpdateClingDrips(List<(Transform tr, Vector3 startPos, float phase)> drips, float t)
        {
            for (int i = 0; i < drips.Count; i++)
            {
                var d = drips[i];
                if (d.tr == null) continue;
                d.tr.gameObject.SetActive(true);
                float cyc = (t * 1.45f + d.phase) % 1f;
                d.tr.position = d.startPos + Vector3.down * (cyc * 1.15f);
                d.tr.localScale = new Vector3(0.075f, 0.13f + cyc * 0.06f, 0.075f);
            }
        }

        private void ComputeViewerSideCam(Vector3 focus, float dist, float height, out Vector3 camPos, out Quaternion camRot)
        {
            Vector3 refCam = _camModified ? _savedCamPos : (_cam != null ? _cam.transform.position : new Vector3(0f, 5.8f, -9.2f));
            Vector3 flatDir = new Vector3(refCam.x - focus.x, 0f, refCam.z - focus.z);
            if (flatDir.sqrMagnitude < 0.05f) flatDir = new Vector3(0f, 0f, -1f);
            else flatDir.Normalize();
            // Slight 24° side offset so BOTH character front AND rocket pack behind are framed clearly!
            flatDir = (Quaternion.Euler(0f, 24f, 0f) * flatDir).normalized;
            camPos = focus + flatDir * dist + Vector3.up * height;
            camRot = Quaternion.LookRotation((focus - camPos).normalized);
        }

        private IEnumerator EaseCameraBack(float dur)
        {
            if (_cam == null || !_camModified) yield break;
            Vector3 curPos = _cam.transform.position;
            Quaternion curRot = _cam.transform.rotation;
            float curFov = _cam.fieldOfView;
            float arcLift = Mathf.Min(0.40f, Vector3.Distance(curPos, _savedCamPos) * 0.04f);
            float el = 0f;
            while (el < dur)
            {
                float u = Mathf.Clamp01(el / dur);
                float s = EaseInOutCubic(u);
                _cam.transform.position = Vector3.Lerp(curPos, _savedCamPos, s) + Vector3.up * (Mathf.Sin(u * Mathf.PI) * arcLift);
                _cam.transform.rotation = Quaternion.Slerp(curRot, _savedCamRot, s);
                _cam.fieldOfView = Mathf.Lerp(curFov, _savedCamFov, s);
                StepPosedChairs();
                el += Dt;
                yield return null;
            }
            RestoreCamera();
        }

        private Transform BuildStopSign(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("StopSign").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;
            CreateCylinder(g, "Pole", new Vector3(0f, 1.0f, 0f), new Vector3(0.08f, 1.0f, 0.08f), new Color(0.68f, 0.72f, 0.78f), false);
            // Red octagon approximated with rotated double box + white border!
            CreateBox(g, "OctBorderA", new Vector3(0f, 2.25f, 0f), new Vector3(1.18f, 1.18f, 0.07f), Color.white, true);
            CreateBox(g, "OctBorderB", new Vector3(0f, 2.25f, 0f), new Vector3(1.18f, 1.18f, 0.07f), Color.white, true, Quaternion.Euler(0f, 0f, 45f));
            CreateBox(g, "OctRedA", new Vector3(0f, 2.25f, 0f), new Vector3(1.04f, 1.04f, 0.10f), new Color(0.88f, 0.10f, 0.10f), true);
            CreateBox(g, "OctRedB", new Vector3(0f, 2.25f, 0f), new Vector3(1.04f, 1.04f, 0.10f), new Color(0.88f, 0.10f, 0.10f), true, Quaternion.Euler(0f, 0f, 45f));
            SpawnWorldPopText(g, "STOP", new Vector3(0f, 2.25f, 0.14f), Color.white, local: true);
            return g;
        }

        private Transform BuildPeaceHand(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("PeaceHand").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;
            Color skin = new Color(1.0f, 0.86f, 0.68f);
            Color skinShade = new Color(0.94f, 0.76f, 0.56f);
            Color cuff = new Color(0.95f, 0.96f, 1.0f);

            // Wrist cuff + rounded chibi palm
            CreateCylinder(g, "WristCuff", new Vector3(0f, -0.22f, 0f), new Vector3(0.22f, 0.08f, 0.16f), cuff, false);
            CreateSphere(g, "Palm", Vector3.zero, new Vector3(0.38f, 0.34f, 0.22f), skin, false);

            // Index & Middle fingers raised in unmistakable crisp V peace sign ✌️!
            CreateCylinder(g, "IndexFinger", new Vector3(-0.14f, 0.34f, 0f), new Vector3(0.11f, 0.26f, 0.11f), skin, false, Quaternion.Euler(0f, 0f, 19f));
            CreateSphere(g, "IndexTip", new Vector3(-0.23f, 0.58f, 0f), Vector3.one * 0.115f, skin, false);

            CreateCylinder(g, "MiddleFinger", new Vector3(0.14f, 0.36f, 0f), new Vector3(0.11f, 0.28f, 0.11f), skin, false, Quaternion.Euler(0f, 0f, -19f));
            CreateSphere(g, "MiddleTip", new Vector3(0.24f, 0.61f, 0f), Vector3.one * 0.115f, skin, false);

            // Ring & Pinky fingers curled neatly into palm + thumb folded across!
            CreateSphere(g, "CurledRing", new Vector3(0.11f, 0.02f, 0.10f), new Vector3(0.12f, 0.14f, 0.13f), skinShade, false);
            CreateSphere(g, "CurledPinky", new Vector3(0.20f, -0.02f, 0.08f), new Vector3(0.10f, 0.12f, 0.11f), skinShade, false);
            CreateCylinder(g, "Thumb", new Vector3(0.02f, 0.02f, 0.13f), new Vector3(0.10f, 0.14f, 0.10f), skin, false, Quaternion.Euler(0f, 0f, 68f));
            return g;
        }

        private Transform BuildGiftBox(Transform parent, Vector3 pos)
        {
            Transform g = new GameObject("GiftBox").transform;
            g.SetParent(parent, false);
            g.position = pos;

            Color boxRed = new Color(0.92f, 0.18f, 0.30f);
            Color ribbonGold = new Color(1f, 0.85f, 0.22f);

            // Lower gift box + cross ribbons + dark hollow top cavity
            CreateBox(g, "BoxBase", new Vector3(0f, -0.04f, 0f), new Vector3(0.76f, 0.62f, 0.76f), boxRed, false);
            CreateBox(g, "BoxCavity", new Vector3(0f, 0.26f, 0f), new Vector3(0.64f, 0.04f, 0.64f), new Color(0.10f, 0.05f, 0.06f), true);
            CreateBox(g, "RibbonA", new Vector3(0f, -0.04f, 0f), new Vector3(0.80f, 0.64f, 0.16f), ribbonGold, true);
            CreateBox(g, "RibbonB", new Vector3(0f, -0.04f, 0f), new Vector3(0.16f, 0.64f, 0.80f), ribbonGold, true);

            // Detachable ribboned lid + 4-loop sculpted golden bow!
            Transform lid = new GameObject("GiftLid").transform;
            lid.SetParent(g, false);
            lid.localPosition = new Vector3(0f, 0.36f, 0f);
            CreateBox(lid, "LidCap", Vector3.zero, new Vector3(0.84f, 0.18f, 0.84f), new Color(0.96f, 0.24f, 0.36f), false);
            CreateBox(lid, "LidRibbonA", Vector3.zero, new Vector3(0.88f, 0.20f, 0.16f), ribbonGold, true);
            CreateBox(lid, "LidRibbonB", Vector3.zero, new Vector3(0.16f, 0.20f, 0.88f), ribbonGold, true);
            CreateSphere(lid, "BowCenter", new Vector3(0f, 0.14f, 0f), Vector3.one * 0.14f, ribbonGold, true);
            for (int i = 0; i < 4; i++)
            {
                float a = (i * 90f + 45f) * Mathf.Deg2Rad;
                CreateSphere(lid, "BowLoop_" + i, new Vector3(Mathf.Cos(a) * 0.18f, 0.17f, Mathf.Sin(a) * 0.18f),
                    new Vector3(0.24f, 0.15f, 0.18f), ribbonGold, true);
            }

            // Hidden spring-loaded cartoon round bomb inside the gift box!
            Transform bomb = new GameObject("HiddenBomb").transform;
            bomb.SetParent(g, false);
            bomb.localPosition = new Vector3(0f, 0.15f, 0f);
            CreateSphere(bomb, "BombBody", Vector3.zero, Vector3.one * 0.56f, new Color(0.10f, 0.11f, 0.14f), false);
            CreateCylinder(bomb, "BombCollar", new Vector3(0f, 0.29f, 0f), new Vector3(0.18f, 0.08f, 0.18f), new Color(0.55f, 0.58f, 0.64f), false);
            CreateCylinder(bomb, "BombFuse", new Vector3(0.06f, 0.44f, 0f), new Vector3(0.045f, 0.14f, 0.045f), new Color(0.86f, 0.72f, 0.46f), false, Quaternion.Euler(0f, 0f, -24f));
            CreateSphere(bomb, "FuseSpark", new Vector3(0.13f, 0.56f, 0f), Vector3.one * 0.24f, new Color(1f, 0.84f, 0.18f), true);

            return g;
        }

        private Transform BuildSniperSilhouette(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("SniperSilhouette").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;
            Color shadow = new Color(0.06f, 0.07f, 0.11f);
            Color gunMetal = new Color(0.18f, 0.20f, 0.26f);
            Color concrete = new Color(0.20f, 0.22f, 0.28f);

            // Elevated concrete rooftop parapet ledge + hazard edge strip
            CreateBox(g, "Ledge", new Vector3(0f, -0.68f, 0f), new Vector3(3.6f, 0.42f, 2.4f), concrete, false);
            CreateBox(g, "ParapetWall", new Vector3(0f, -0.26f, 0.95f), new Vector3(3.6f, 0.42f, 0.28f), new Color(0.14f, 0.16f, 0.22f), false);

            // Hooded tactical sniper marksman crouched behind rifle + glowing red tactical visor eye!
            CreateBox(g, "Torso", new Vector3(-0.04f, -0.05f, -0.35f), new Vector3(0.76f, 0.88f, 0.48f), shadow, false, Quaternion.Euler(14f, 0f, 0f));
            CreateBox(g, "Shoulders", new Vector3(-0.04f, 0.26f, -0.22f), new Vector3(0.92f, 0.28f, 0.42f), shadow, false);
            CreateSphere(g, "HoodedHead", new Vector3(0f, 0.56f, -0.22f), new Vector3(0.48f, 0.50f, 0.48f), shadow, false);
            CreateBox(g, "RedVisor", new Vector3(0.06f, 0.56f, 0.01f), new Vector3(0.22f, 0.06f, 0.06f), new Color(1f, 0.16f, 0.14f), true);

            // Recoiling long-barreled anti-materiel sniper rifle with bipod, scope, lens glint, magazine & muzzle brake!
            Transform rifle = new GameObject("RiflePivot").transform;
            rifle.SetParent(g, false);
            CreateBox(rifle, "Stock", new Vector3(0.14f, 0.12f, -0.25f), new Vector3(0.12f, 0.20f, 0.62f), shadow, false);
            CreateBox(rifle, "Receiver", new Vector3(0.14f, 0.18f, 0.26f), new Vector3(0.15f, 0.18f, 0.65f), gunMetal, false);
            CreateBox(rifle, "Mag", new Vector3(0.14f, -0.02f, 0.34f), new Vector3(0.10f, 0.28f, 0.20f), shadow, false, Quaternion.Euler(10f, 0f, 0f));
            CreateCylinder(rifle, "LongBarrel", new Vector3(0.14f, 0.20f, 1.02f), new Vector3(0.065f, 0.58f, 0.065f), gunMetal, false, Quaternion.Euler(90f, 0f, 0f));
            CreateBox(rifle, "MuzzleBrake", new Vector3(0.14f, 0.20f, 1.62f), new Vector3(0.13f, 0.13f, 0.24f), new Color(0.28f, 0.30f, 0.36f), false);
            CreateBox(rifle, "BoltHandle", new Vector3(0.26f, 0.20f, 0.16f), new Vector3(0.14f, 0.05f, 0.05f), new Color(0.75f, 0.78f, 0.82f), false);

            // Tactical scope + glowing crimson front lens glint!
            CreateCylinder(rifle, "ScopeTube", new Vector3(0.14f, 0.38f, 0.34f), new Vector3(0.13f, 0.34f, 0.13f), shadow, false, Quaternion.Euler(90f, 0f, 0f));
            CreateSphere(rifle, "ScopeGlint", new Vector3(0.14f, 0.38f, 0.68f), Vector3.one * 0.15f, new Color(1f, 0.20f, 0.18f), true);

            // Bipod resting on parapet!
            CreateBox(rifle, "BipodL", new Vector3(0.02f, -0.02f, 0.96f), new Vector3(0.04f, 0.38f, 0.04f), gunMetal, false, Quaternion.Euler(0f, 0f, -22f));
            CreateBox(rifle, "BipodR", new Vector3(0.26f, -0.02f, 0.96f), new Vector3(0.04f, 0.38f, 0.04f), gunMetal, false, Quaternion.Euler(0f, 0f, 22f));
            return g;
        }

        private Transform BuildShadowGuard(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("ShadowEnforcer").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;
            Color dark = new Color(0.05f, 0.06f, 0.10f);
            Color collar = new Color(0.11f, 0.13f, 0.20f);

            // Tall menacing trenchcoat shadow figure + wide shoulders + fedora + glowing cyan slit eyes!
            CreateBox(g, "CoatLower", new Vector3(0f, 0.62f, 0f), new Vector3(0.86f, 1.20f, 0.56f), dark, false);
            CreateBox(g, "CoatUpper", new Vector3(0f, 1.56f, 0f), new Vector3(0.96f, 0.72f, 0.54f), dark, false);
            CreateBox(g, "Collar", new Vector3(0f, 1.94f, -0.06f), new Vector3(0.76f, 0.20f, 0.44f), collar, false);
            CreateSphere(g, "Head", new Vector3(0f, 2.24f, 0f), new Vector3(0.52f, 0.54f, 0.52f), dark, false);
            CreateCylinder(g, "HatBrim", new Vector3(0f, 2.48f, 0f), new Vector3(0.92f, 0.045f, 0.92f), dark, false);
            CreateCylinder(g, "HatCrown", new Vector3(0f, 2.62f, 0f), new Vector3(0.54f, 0.14f, 0.54f), dark, false);
            // Eerie glowing cyan eyes peering under brim
            CreateBox(g, "EyeL", new Vector3(-0.11f, 2.28f, 0.24f), new Vector3(0.11f, 0.045f, 0.04f), new Color(0.38f, 0.94f, 1f), true);
            CreateBox(g, "EyeR", new Vector3(0.11f, 2.28f, 0.24f), new Vector3(0.11f, 0.045f, 0.04f), new Color(0.38f, 0.94f, 1f), true);

            // Articulated high-voltage stun baton with twin metal prongs + glowing plasma arc tip!
            Transform batonPivot = new GameObject("BatonPivot").transform;
            batonPivot.SetParent(g, false);
            batonPivot.localPosition = new Vector3(0f, 1.32f, 0.28f);
            CreateCylinder(batonPivot, "Handle", new Vector3(0f, 0f, 0.16f), new Vector3(0.10f, 0.22f, 0.10f), new Color(0.18f, 0.20f, 0.24f), false, Quaternion.Euler(90f, 0f, 0f));
            CreateCylinder(batonPivot, "Shaft", new Vector3(0f, 0f, 0.52f), new Vector3(0.08f, 0.26f, 0.08f), new Color(0.34f, 0.38f, 0.44f), false, Quaternion.Euler(90f, 0f, 0f));
            CreateBox(batonPivot, "ProngL", new Vector3(-0.07f, 0f, 0.80f), new Vector3(0.035f, 0.04f, 0.16f), new Color(0.85f, 0.90f, 0.96f), false);
            CreateBox(batonPivot, "ProngR", new Vector3(0.07f, 0f, 0.80f), new Vector3(0.035f, 0.04f, 0.16f), new Color(0.85f, 0.90f, 0.96f), false);
            CreateSphere(batonPivot, "PlasmaTip", new Vector3(0f, 0f, 0.86f), new Vector3(0.22f, 0.16f, 0.18f), new Color(0.55f, 0.98f, 1f), true);
            return g;
        }

        private Transform BuildCartoonSkeleton(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("CartoonSkeleton").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;
            Color bone = new Color(0.96f, 0.99f, 1f);
            Color socket = new Color(0.06f, 0.34f, 0.72f);

            // Sculpted glowing X-Ray skull + jaw + dark hollow eye sockets + teeth!
            CreateSphere(g, "Skull", new Vector3(0f, 0.58f, 0f), new Vector3(0.62f, 0.58f, 0.58f), bone, true);
            CreateBox(g, "Jaw", new Vector3(0f, 0.30f, 0.10f), new Vector3(0.36f, 0.16f, 0.30f), bone, true);
            CreateSphere(g, "EyeL", new Vector3(-0.15f, 0.62f, 0.26f), new Vector3(0.17f, 0.19f, 0.12f), socket, true);
            CreateSphere(g, "EyeR", new Vector3(0.15f, 0.62f, 0.26f), new Vector3(0.17f, 0.19f, 0.12f), socket, true);
            CreateBox(g, "Nose", new Vector3(0f, 0.48f, 0.28f), new Vector3(0.08f, 0.10f, 0.06f), socket, true);
            for (int t = -2; t <= 2; t++)
                CreateBox(g, "ToothGap_" + t, new Vector3(t * 0.065f, 0.30f, 0.26f), new Vector3(0.022f, 0.11f, 0.03f), socket, true);

            // Spine + clavicles + 4 arched rib pairs + pelvis + raised electrocuted arm bones!
            CreateCylinder(g, "Spine", new Vector3(0f, -0.06f, -0.02f), new Vector3(0.13f, 0.44f, 0.13f), bone, true);
            CreateBox(g, "Clavicle", new Vector3(0f, 0.20f, 0.02f), new Vector3(0.68f, 0.08f, 0.10f), bone, true);
            for (int i = 0; i < 4; i++)
            {
                float w = 0.58f - i * 0.055f;
                CreateBox(g, "Rib_" + i, new Vector3(0f, 0.12f - i * 0.13f, 0.04f), new Vector3(w, 0.065f, 0.26f), bone, true);
            }
            CreateBox(g, "Pelvis", new Vector3(0f, -0.44f, 0f), new Vector3(0.52f, 0.14f, 0.24f), bone, true);

            // Raised shocked arm bones on left & right!
            CreateCylinder(g, "ArmL", new Vector3(-0.46f, 0.10f, 0.06f), new Vector3(0.08f, 0.26f, 0.08f), bone, true, Quaternion.Euler(0f, 0f, 52f));
            CreateCylinder(g, "ArmR", new Vector3(0.46f, 0.10f, 0.06f), new Vector3(0.08f, 0.26f, 0.08f), bone, true, Quaternion.Euler(0f, 0f, -52f));
            return g;
        }

        private Transform BuildUmbrella(Transform parent, Vector3 pos, Color canopyColor)
        {
            Transform g = new GameObject("Umbrella").transform;
            g.SetParent(parent, false);
            g.position = pos;
            Color altCol = Color.Lerp(canopyColor, Color.white, 0.72f);
            Color wood = new Color(0.46f, 0.28f, 0.14f);

            // Sleek shaft + curved wooden J-handle + top ferrule tip!
            CreateCylinder(g, "Shaft", new Vector3(0f, -0.58f, 0f), new Vector3(0.048f, 0.68f, 0.048f), new Color(0.28f, 0.30f, 0.36f), false);
            CreateCylinder(g, "TipFerrule", new Vector3(0f, 0.38f, 0f), new Vector3(0.055f, 0.14f, 0.055f), new Color(0.86f, 0.72f, 0.28f), false);
            CreateCylinder(g, "HandleStem", new Vector3(0.08f, -1.24f, 0f), new Vector3(0.065f, 0.12f, 0.065f), wood, false, Quaternion.Euler(0f, 0f, 65f));
            CreateSphere(g, "HandleHook", new Vector3(0.16f, -1.20f, 0f), Vector3.one * 0.08f, wood, false);

            // 8-panel alternating striped umbrella dome + ribbed underside spokes!
            for (int i = 0; i < 8; i++)
            {
                float a = (i / 8f) * Mathf.PI * 2f;
                Color panelCol = i % 2 == 0 ? canopyColor : altCol;
                CreateSphere(g, "Panel_" + i, new Vector3(Mathf.Cos(a) * 0.42f, 0.08f, Mathf.Sin(a) * 0.42f),
                    new Vector3(0.88f, 0.46f, 0.88f), panelCol, false);
                CreateBox(g, "RibTip_" + i, new Vector3(Mathf.Cos(a) * 0.90f, -0.02f, Mathf.Sin(a) * 0.90f),
                    new Vector3(0.045f, 0.045f, 0.045f), new Color(0.92f, 0.82f, 0.34f), true);
            }
            CreateSphere(g, "CanopyCrown", new Vector3(0f, 0.24f, 0f), new Vector3(0.92f, 0.36f, 0.92f), canopyColor, false);
            return g;
        }

        private Transform BuildLightningBolt(Transform parent, Vector3 top, Vector3 bottom)
        {
            Transform g = new GameObject("LightningBolt").transform;
            g.SetParent(parent, false);
            Material haloMat = GetTransparentMat(new Color(0.55f, 0.92f, 1f, 0.52f));
            Vector3 prev = top;
            for (int i = 1; i <= 7; i++)
            {
                float u = i / 7f;
                Vector3 next = Vector3.Lerp(top, bottom, u) + (i < 7 ? new Vector3((i % 2 == 0 ? 1 : -1) * 0.48f, 0f, (i % 3 - 1) * 0.24f) : Vector3.zero);
                CreateBeam(g, "BoltCore_" + i, prev, next, 0.14f, Color.white);
                GameObject h = CreateBeam(g, "BoltHalo_" + i, prev, next, 0.38f, new Color(1f, 0.96f, 0.42f));
                h.GetComponent<Renderer>().sharedMaterial = haloMat;

                // Side branching lightning fork on mid segments!
                if (i == 3 || i == 5)
                {
                    Vector3 forkEnd = next + new Vector3(i == 3 ? 1.15f : -1.05f, -1.15f, 0.35f);
                    CreateBeam(g, "ForkCore_" + i, next, forkEnd, 0.065f, Color.white);
                    GameObject fh = CreateBeam(g, "ForkHalo_" + i, next, forkEnd, 0.18f, new Color(0.65f, 0.94f, 1f));
                    fh.GetComponent<Renderer>().sharedMaterial = haloMat;
                }
                prev = next;
            }
            return g;
        }

        private Transform BuildCensoredMiddleFinger(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("CensoredHand").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;
            Color[] mosaic = { new Color(0.95f, 0.80f, 0.66f), new Color(0.84f, 0.66f, 0.54f), new Color(0.98f, 0.92f, 0.82f) };
            for (int x = -1; x <= 1; x++)
            for (int y = 0; y < 3; y++)
                CreateBox(g, $"Pix_{x}_{y}", new Vector3(x * 0.22f, y * 0.22f, 0f), new Vector3(0.21f, 0.21f, 0.21f),
                    mosaic[Mathf.Abs(x + y) % mosaic.Length], true);
            CreateBox(g, "PixTop", new Vector3(0f, 0.66f, 0f), new Vector3(0.24f, 0.28f, 0.21f), mosaic[0], true);
            return g;
        }

        private Transform BuildInfinityGauntlet(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("InfinityGauntlet").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;
            Color gold = new Color(0.98f, 0.76f, 0.16f);
            Color darkGold = new Color(0.76f, 0.54f, 0.10f);

            // Sculpted armored golden gauntlet forearm cuff + knuckle plates + articulated fingers!
            CreateCylinder(g, "ForearmCuff", new Vector3(0f, -0.36f, 0f), new Vector3(0.40f, 0.28f, 0.34f), gold, false);
            CreateCylinder(g, "WristTrim", new Vector3(0f, -0.14f, 0f), new Vector3(0.44f, 0.06f, 0.38f), darkGold, false);
            CreateBox(g, "HandPlate", new Vector3(0f, 0.06f, 0f), new Vector3(0.48f, 0.36f, 0.26f), gold, false);
            for (int f = 0; f < 4; f++)
            {
                float fx = (f - 1.5f) * 0.115f;
                CreateCylinder(g, "Finger_" + f, new Vector3(fx, 0.34f, 0.02f), new Vector3(0.085f, 0.14f, 0.09f), gold, false);
            }
            CreateCylinder(g, "Thumb", new Vector3(-0.26f, 0.12f, 0.12f), new Vector3(0.09f, 0.14f, 0.09f), gold, false, Quaternion.Euler(0f, 0f, 48f));

            // 5 glowing faceted Infinity Stones!
            Color[] stones =
            {
                new Color(1f, 0.16f, 0.16f),   // Reality Red
                new Color(0.18f, 0.56f, 1f),   // Space Blue
                new Color(1f, 0.92f, 0.16f),   // Mind Yellow
                new Color(0.78f, 0.22f, 1f),   // Power Purple
                new Color(0.18f, 0.98f, 0.48f) // Time Green
            };
            Vector3[] offs =
            {
                new Vector3(-0.18f, 0.16f, 0.15f),
                new Vector3(-0.06f, 0.18f, 0.15f),
                new Vector3(0.06f, 0.18f, 0.15f),
                new Vector3(0.18f, 0.16f, 0.15f),
                new Vector3(-0.24f, 0.02f, 0.16f)
            };
            for (int i = 0; i < 5; i++)
                CreateSphere(g, "Stone_" + i, offs[i], Vector3.one * 0.13f, stones[i], true);
            return g;
        }

        private Transform BuildMechanicalSkyEye(Transform parent, Vector3 pos, Vector3 targetPos)
        {
            Transform g = new GameObject("MechanicalSkyEye").transform;
            g.SetParent(parent, false);
            g.position = pos;
            Color brass = new Color(0.84f, 0.64f, 0.22f);
            Color steel = new Color(0.28f, 0.32f, 0.38f);

            // Armored brass-steel housing + rotating toothed gear ring + sliding iris shutters!
            CreateSphere(g, "BrassHousing", Vector3.zero, new Vector3(2.45f, 1.25f, 1.45f), brass, false);
            CreateCylinder(g, "SteelBezel", new Vector3(0f, -0.35f, 0f), new Vector3(1.55f, 0.18f, 1.55f), steel, false);

            Transform outerGear = new GameObject("OuterGear").transform;
            outerGear.SetParent(g, false);
            outerGear.localPosition = new Vector3(0f, -0.45f, 0f);
            for (int i = 0; i < 12; i++)
            {
                float a = (i / 12f) * Mathf.PI * 2f;
                CreateBox(outerGear, "Tooth_" + i, new Vector3(Mathf.Cos(a) * 0.92f, 0f, Mathf.Sin(a) * 0.92f),
                    new Vector3(0.16f, 0.12f, 0.16f), brass, false, Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f));
            }

            // Sliding twin mechanical eyelids/shutters
            CreateBox(g, "ShutterL", new Vector3(-0.28f, -0.42f, 0f), new Vector3(0.75f, 0.12f, 1.15f), steel, false);
            CreateBox(g, "ShutterR", new Vector3(0.28f, -0.42f, 0f), new Vector3(0.75f, 0.12f, 1.15f), steel, false);

            Transform iris = CreateCylinder(g, "Iris", new Vector3(0f, -0.56f, 0f), new Vector3(1.18f, 0.12f, 1.18f), new Color(0.22f, 0.92f, 1f), true).transform;
            CreateSphere(iris, "Pupil", new Vector3(0f, -0.25f, 0f), new Vector3(0.45f, 0.45f, 0.45f), Color.white, true);

            GameObject cone = CreateGlassCylinder(g, "ScanCone", (targetPos - pos) * 0.5f, new Vector3(1.85f, 2.05f, 1.85f), new Color(0.24f, 0.94f, 1f, 0.26f));
            return g;
        }

        private Transform BuildOngBut(Transform parent, Vector3 pos, Quaternion rot)
        {
            Transform g = new GameObject("OngBut").transform;
            g.SetParent(parent, false);
            g.position = pos;
            g.rotation = rot;

            // Fluffy multi-puff golden cloud pedestal!
            for (int i = 0; i < 6; i++)
            {
                float a = (i / 6f) * Mathf.PI * 2f;
                CreateSphere(g, "CloudPuff_" + i, new Vector3(Mathf.Cos(a) * 0.52f, 0.22f, Mathf.Sin(a) * 0.42f),
                    new Vector3(0.68f, 0.34f, 0.62f), new Color(1f, 0.97f, 0.86f), true);
            }
            CreateCylinder(g, "GoldRobe", new Vector3(0f, 1.05f, 0f), new Vector3(0.72f, 0.68f, 0.68f), new Color(0.96f, 0.78f, 0.22f), false);
            CreateBox(g, "RobeSash", new Vector3(0f, 0.95f, 0.32f), new Vector3(0.22f, 0.75f, 0.08f), new Color(0.92f, 0.28f, 0.22f), false);
            CreateSphere(g, "Head", new Vector3(0f, 1.92f, 0f), Vector3.one * 0.54f, new Color(0.99f, 0.85f, 0.70f), false);
            CreateSphere(g, "HairBun", new Vector3(0f, 2.26f, -0.05f), Vector3.one * 0.30f, Color.white, false);
            // Layered flowing white beard puffs!
            CreateSphere(g, "BeardTop", new Vector3(0f, 1.66f, 0.24f), new Vector3(0.42f, 0.28f, 0.22f), Color.white, false);
            CreateSphere(g, "BeardMid", new Vector3(0f, 1.44f, 0.28f), new Vector3(0.32f, 0.34f, 0.18f), Color.white, false);
            CreateSphere(g, "BeardTip", new Vector3(0f, 1.22f, 0.28f), new Vector3(0.20f, 0.24f, 0.14f), Color.white, false);

            // Radiant golden sun-halo + glowing bamboo staff with pearl orb!
            Transform halo = new GameObject("Halo").transform;
            halo.SetParent(g, false);
            halo.localPosition = new Vector3(0f, 2.02f, -0.30f);
            CreateGlassCylinder(halo, "HaloDisc", Vector3.zero, new Vector3(1.10f, 0.04f, 1.10f), new Color(1f, 0.92f, 0.38f, 0.68f), Quaternion.Euler(90f, 0f, 0f));
            for (int rIdx = 0; rIdx < 8; rIdx++)
                CreateBox(halo, "Ray_" + rIdx, Vector3.zero, new Vector3(0.08f, 1.38f, 0.03f), new Color(1f, 0.92f, 0.40f), true, Quaternion.Euler(0f, 0f, rIdx * 22.5f));

            Transform staff = new GameObject("BambooStaff").transform;
            staff.SetParent(g, false);
            staff.localPosition = new Vector3(0.56f, 1.25f, 0.18f);
            CreateCylinder(staff, "Pole", Vector3.zero, new Vector3(0.08f, 1.15f, 0.08f), new Color(0.42f, 0.72f, 0.30f), false);
            CreateSphere(staff, "StaffOrb", new Vector3(0f, 1.24f, 0f), Vector3.one * 0.26f, new Color(1f, 0.94f, 0.45f), true);
            return g;
        }

        private Transform BuildTreasureChest(Transform parent, Vector3 pos)
        {
            Transform g = new GameObject("TreasureChest").transform;
            g.SetParent(parent, false);
            g.position = pos;
            Color wood = new Color(0.56f, 0.30f, 0.12f);
            Color gold = new Color(1f, 0.82f, 0.20f);

            CreateBox(g, "Body", Vector3.zero, new Vector3(1.08f, 0.62f, 0.74f), wood, false);
            CreateBox(g, "GoldBandL", new Vector3(-0.36f, 0f, 0f), new Vector3(0.10f, 0.65f, 0.78f), gold, false);
            CreateBox(g, "GoldBandR", new Vector3(0.36f, 0f, 0f), new Vector3(0.10f, 0.65f, 0.78f), gold, false);
            CreateBox(g, "GoldLock", new Vector3(0f, 0.12f, 0.39f), new Vector3(0.22f, 0.24f, 0.08f), gold, true);
            CreateBox(g, "GoldCoins", new Vector3(0f, 0.28f, 0f), new Vector3(0.92f, 0.08f, 0.60f), new Color(1f, 0.88f, 0.26f), true);

            // Articulated hinged lid pivot along the rear top edge!
            Transform lidPivot = new GameObject("LidPivot").transform;
            lidPivot.SetParent(g, false);
            lidPivot.localPosition = new Vector3(0f, 0.31f, -0.37f);
            CreateBox(lidPivot, "LidCap", new Vector3(0f, 0.12f, 0.37f), new Vector3(1.12f, 0.24f, 0.76f), new Color(0.48f, 0.25f, 0.10f), false);
            CreateBox(lidPivot, "LidTrimL", new Vector3(-0.36f, 0.12f, 0.37f), new Vector3(0.11f, 0.26f, 0.79f), gold, false);
            CreateBox(lidPivot, "LidTrimR", new Vector3(0.36f, 0.12f, 0.37f), new Vector3(0.11f, 0.26f, 0.79f), gold, false);
            return g;
        }

        private Transform BuildTimeRing(Transform parent, Vector3 pos, Color col)
        {
            Transform g = new GameObject("TimeRing").transform;
            g.SetParent(parent, false);
            g.position = pos;
            CreateGlassCylinder(g, "ClockFace", Vector3.zero, new Vector3(2.35f, 0.025f, 2.35f), new Color(col.r, col.g, col.b, 0.22f));
            for (int i = 0; i < 12; i++)
            {
                float a = (i / 12f) * Mathf.PI * 2f;
                CreateBox(g, "Tick_" + i, new Vector3(Mathf.Cos(a) * 1.15f, 0.02f, Mathf.Sin(a) * 1.15f),
                    new Vector3(0.14f, 0.08f, 0.26f), col, true, Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f));
            }
            Transform handH = new GameObject("HandH").transform;
            handH.SetParent(g, false);
            CreateBox(handH, "Bar", new Vector3(0.28f, 0.05f, 0f), new Vector3(0.62f, 0.06f, 0.10f), Color.white, true);
            Transform handM = new GameObject("HandM").transform;
            handM.SetParent(g, false);
            CreateBox(handM, "Bar", new Vector3(0f, 0.06f, 0.42f), new Vector3(0.08f, 0.06f, 0.88f), col, true);
            return g;
        }

        private GameObject CreateOilCan(Transform parent, Vector3 pos)
        {
            Transform g = new GameObject("OilCan").transform;
            g.SetParent(parent, false);
            g.position = pos;
            Color red = new Color(0.88f, 0.18f, 0.14f);
            Color gold = new Color(0.98f, 0.80f, 0.20f);
            CreateBox(g, "Body", Vector3.zero, new Vector3(0.56f, 0.68f, 0.38f), red, false);
            CreateBox(g, "Stripe", new Vector3(0f, 0.04f, 0f), new Vector3(0.58f, 0.18f, 0.40f), gold, true);
            CreateCylinder(g, "Cap", new Vector3(0f, 0.38f, 0f), new Vector3(0.20f, 0.08f, 0.20f), gold, false);
            CreateCylinder(g, "Spout", new Vector3(-0.34f, 0.36f, 0f), new Vector3(0.10f, 0.26f, 0.10f), gold, false, Quaternion.Euler(0f, 0f, 52f));
            CreateBox(g, "HandleTop", new Vector3(0.32f, 0.20f, 0f), new Vector3(0.18f, 0.07f, 0.10f), red, false);
            CreateBox(g, "HandleSide", new Vector3(0.39f, 0f, 0f), new Vector3(0.07f, 0.42f, 0.10f), red, false);
            CreateBox(g, "HandleBot", new Vector3(0.32f, -0.20f, 0f), new Vector3(0.18f, 0.07f, 0.10f), red, false);
            return g.gameObject;
        }

        private void SpawnSoapBubbles(Transform parent, Vector3 center, int count, float radius)
        {
            Color[] cols = { new Color(0.75f, 0.96f, 1f, 0.68f), new Color(1f, 0.82f, 0.96f, 0.68f), new Color(0.82f, 1f, 0.92f, 0.68f) };
            for (int i = 0; i < count; i++)
            {
                float a = i * 2.39996f;
                float r = radius * ((i % 4 + 1) / 4f);
                Vector3 p = center + new Vector3(Mathf.Cos(a) * r, (i % 5) * 0.26f - 0.35f, Mathf.Sin(a) * r);
                CreateGlassSphere(parent, "Bubble_" + i, p, Vector3.one * (0.14f + (i % 3) * 0.08f), cols[i % cols.Length]);
            }
        }

        private GameObject SpawnWorldPopText(Transform parent, string text, Vector3 pos, Color color, bool local = false)
        {
            GameObject go = new GameObject("PopText");
            go.transform.SetParent(parent, false);
            if (local) go.transform.localPosition = pos;
            else go.transform.position = pos;
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.text = text;
            tm.fontSize = 52;
            tm.characterSize = 0.06f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            tm.color = color;
            if (!local && _cam != null)
            {
                go.transform.LookAt(_cam.transform.position);
                go.transform.Rotate(0f, 180f, 0f);
            }
            return go;
        }

        private IEnumerator ArcMove(GameObject go, Vector3 start, Vector3 end, float arcHeight, float dur)
        {
            Vector3 baseScale = go != null ? go.transform.localScale : Vector3.one;
            Vector3 prevPos = start;
            float el = 0f;
            while (el < dur)
            {
                float u = Mathf.Clamp01(el / dur);
                float s = EaseInOutCubic(u);
                if (go != null)
                {
                    Vector3 cur = Vector3.Lerp(start, end, s) + Vector3.up * Mathf.Sin(s * Mathf.PI) * arcHeight;
                    Vector3 vel = cur - prevPos;
                    go.transform.position = cur;
                    if (vel.sqrMagnitude > 0.00001f)
                    {
                        Quaternion bank = Quaternion.LookRotation(vel.normalized, Vector3.up) *
                                          Quaternion.Euler(Mathf.Sin(u * Mathf.PI * 2f) * 14f, 0f, Mathf.Sin(u * Mathf.PI * 3f) * 18f);
                        go.transform.rotation = Quaternion.Slerp(go.transform.rotation, bank, 0.35f);
                    }
                    float pop = 1f + Mathf.Sin(u * Mathf.PI) * 0.14f;
                    go.transform.localScale = baseScale * pop;
                    prevPos = cur;
                }
                StepPosedChairs();
                el += Dt;
                yield return null;
            }
            if (go != null)
            {
                go.transform.position = end;
                go.transform.localScale = baseScale;
            }
        }

        private IEnumerator ExpandBurst(Transform root, Vector3 center, Color color, int count, float dist, float dur)
        {
            GameObject[] dots = new GameObject[count];
            Vector3[] dirs = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                float a = (i / (float)count) * Mathf.PI * 2f;
                dirs[i] = new Vector3(Mathf.Cos(a), 0.35f + (i % 3) * 0.25f, Mathf.Sin(a)).normalized;
                dots[i] = CreateSphere(root, "Burst_" + i, center, Vector3.one * 0.24f, color, true);
            }
            float el = 0f;
            while (el < dur)
            {
                float u = el / dur;
                for (int i = 0; i < count; i++)
                {
                    if (dots[i] == null) continue;
                    dots[i].transform.position = center + dirs[i] * dist * u;
                    dots[i].transform.localScale = Vector3.one * Mathf.Lerp(0.24f, 0.03f, u);
                }
                el += Dt;
                yield return null;
            }
        }

        private void SpawnBurst(Transform root, Vector3 center, Color color, int count, float dist, bool unlit)
        {
            for (int i = 0; i < count; i++)
            {
                float a = (i / (float)count) * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0.4f + (i % 3) * 0.2f, Mathf.Sin(a)).normalized;
                CreateSphere(root, "StaticBurst_" + i, center + dir * dist * 0.65f, Vector3.one * 0.20f, color, unlit);
            }
        }

        private GameObject CreateBeam(Transform parent, string name, Vector3 a, Vector3 b, float width, Color col)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.GetComponent<Renderer>().sharedMaterial = GetMat(col, true);
            StripCollider(go);
            UpdateBeam(go, a, b, width);
            return go;
        }

        private static void UpdateBeam(GameObject go, Vector3 a, Vector3 b, float width)
        {
            if (go == null) return;
            Vector3 diff = b - a;
            float len = Mathf.Max(0.01f, diff.magnitude);
            go.transform.position = (a + b) * 0.5f;
            if (diff.sqrMagnitude > 0.0001f) go.transform.rotation = Quaternion.LookRotation(diff.normalized);
            go.transform.localScale = new Vector3(width, width, len);
        }

        private GameObject CreateBox(Transform parent, string name, Vector3 pos, Vector3 scale, Color color, bool unlit, Quaternion? rot = null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = GetMat(color, unlit);
            StripCollider(go);
            return go;
        }

        private GameObject CreateGlassBox(Transform parent, string name, Vector3 pos, Vector3 scale, Color color)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = GetTransparentMat(color);
            StripCollider(go);
            return go;
        }

        private GameObject CreateGlassCylinder(Transform parent, string name, Vector3 pos, Vector3 scale, Color color, Quaternion? rot = null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = GetTransparentMat(color);
            StripCollider(go);
            return go;
        }

        private GameObject CreateGlassSphere(Transform parent, string name, Vector3 pos, Vector3 scale, Color color)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = GetTransparentMat(color);
            StripCollider(go);
            return go;
        }

        private GameObject CreateCylinder(Transform parent, string name, Vector3 pos, Vector3 scale, Color color, bool unlit, Quaternion? rot = null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = GetMat(color, unlit);
            StripCollider(go);
            return go;
        }

        private GameObject CreateSphere(Transform parent, string name, Vector3 pos, Vector3 scale, Color color, bool unlit)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = GetMat(color, unlit);
            StripCollider(go);
            return go;
        }

        private Material GetMat(Color color, bool unlit)
        {
            Material m = new Material(unlit ? _unlitShader : _litShader) { color = color };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            _materials.Add(m);
            return m;
        }

        private Material GetTransparentMat(Color color)
        {
            Material m = new Material(_litShader) { color = color };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f); // Transparent in URP
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);     // Alpha blend
            if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", 0f);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.DisableKeyword("_ALPHATEST_ON");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 3000;
            _materials.Add(m);
            return m;
        }

        // ============================================================
        // SAFE STATE SAVE / RESTORE & CLEANUP
        // ============================================================
        private void SaveCamera()
        {
            if (_cam == null || _camModified) return;
            _camModified = true;
            _savedCamPos = _cam.transform.position;
            _savedCamRot = _cam.transform.rotation;
            _savedCamFov = _cam.fieldOfView;
            _savedCamBg = _cam.backgroundColor;
        }

        private void RestoreCamera()
        {
            if (!_camModified || _cam == null) return;
            _cam.transform.position = _savedCamPos;
            _cam.transform.rotation = _savedCamRot;
            _cam.fieldOfView = _savedCamFov;
            _cam.backgroundColor = _savedCamBg;
            _camModified = false;
        }

        private void SaveTransform(Transform tr)
        {
            if (tr == null) return;
            _savedTransforms.Add((tr, tr.localPosition, tr.localRotation, tr.localScale));
        }

        private void RestoreSavedTransforms()
        {
            for (int i = _savedTransforms.Count - 1; i >= 0; i--)
            {
                var s = _savedTransforms[i];
                if (s.tr == null) continue;
                s.tr.localPosition = s.pos;
                s.tr.localRotation = s.rot;
                s.tr.localScale = s.scale;
                s.tr.gameObject.SetActive(true);
            }
            _savedTransforms.Clear();
        }

        private void HideCharacter(RocketChair3D chair)
        {
            if (chair == null) return;
            chair.SetCharacterVisible(false);
            _hiddenCharacters.Add(chair);
        }

        private void RestoreHiddenCharacters()
        {
            foreach (RocketChair3D c in _hiddenCharacters)
                if (c != null) c.SetCharacterVisible(true);
            _hiddenCharacters.Clear();
        }

        private void RestoreAllModifiedState()
        {
            ClearAllChairPoses();
            RestoreCamera();
            RestoreSavedTransforms();
            RestoreHiddenCharacters();
            for (int i = _savedMaterials.Count - 1; i >= 0; i--)
            {
                var sm = _savedMaterials[i];
                if (sm.ren != null && sm.mat != null)
                {
                    sm.ren.sharedMaterial = sm.mat;
                    sm.ren.enabled = true;
                    sm.ren.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
            }
            _savedMaterials.Clear();
        }

        public void ClearVfx()
        {
            if (_active != null) { StopCoroutine(_active); _active = null; }
            RestoreAllModifiedState();
            ClearChildren();
        }

        private void ClearChildren()
        {
            for (int i = _extraObjects.Count - 1; i >= 0; i--)
                DestroyObj(_extraObjects[i]);
            _extraObjects.Clear();
            if (_vfxRoot == null) return;
            for (int i = _vfxRoot.childCount - 1; i >= 0; i--)
                DestroyObj(_vfxRoot.GetChild(i).gameObject);
        }

        private static void StripCollider(GameObject go)
        {
            Collider c = go.GetComponent<Collider>();
            if (c != null) DestroyObj(c);
        }

        private static void DestroyObj(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }

        private void OnDestroy()
        {
            ClearVfx();
            if (_charBuilder != null) { _charBuilder.Dispose(); _charBuilder = null; }
            foreach (Material m in _materials) DestroyObj(m);
            _materials.Clear();
        }
    }
}
