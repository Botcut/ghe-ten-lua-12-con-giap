using System.Collections;
using System.Collections.Generic;
using TikTokBattleChaos.Core;
using UnityEngine;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>Builds the card table and player seats as a light-weight 3D scene at runtime.</summary>
    public sealed class ExplodingKittens3DView : MonoBehaviour
    {
        private const float TableTopY = 0.43f;
        private static readonly Vector3[] SeatPositions =
        {
            new Vector3(0f, TableTopY, -3.1f),
            new Vector3(-4.45f, TableTopY, 0f),
            new Vector3(0f, TableTopY, 3.0f),
            new Vector3(4.45f, TableTopY, 0f)
        };
        private readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();
        private readonly List<Transform> _drawDeckCards = new List<Transform>();
        private Transform _stage;
        private Transform _playersRoot;
        private Transform _discardTransform;
        private Transform _activeEffectRoot;
        private MeshRenderer _discardFace;
        private Mesh _effectRingMesh;
        private Camera _camera;
        private Shader _litShader;
        private Shader _unlitShader;
        private Vector3 _discardBasePosition;
        private Quaternion _discardBaseRotation;
        private int _lastTopCardId = int.MinValue;
        private float _cardPulse;
        private Vector3 _drawDeckPosition;
        private Vector3[] _deckBasePositions;
        private Quaternion[] _deckBaseRotations;
        private ExplodingKittensCard[] _peekedCards = System.Array.Empty<ExplodingKittensCard>();
        private Coroutine _activeEffect;

        public void Initialize()
        {
            _camera = Camera.main;
            if (_camera == null)
            {
                GameObject cameraObject = new GameObject("CatGame3DCamera");
                cameraObject.tag = "MainCamera";
                _camera = cameraObject.AddComponent<Camera>();
            }

            CameraController oldController = _camera.GetComponent<CameraController>();
            if (oldController != null) oldController.enabled = false;

            _camera.orthographic = false;
            _camera.fieldOfView = 40f;
            _camera.nearClipPlane = 0.1f;
            _camera.farClipPlane = 100f;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.025f, 0.035f, 0.045f);
            _camera.transform.position = new Vector3(0f, 10f, -13.5f);
            _camera.transform.LookAt(new Vector3(0f, 0.8f, 0f));

            _litShader = Shader.Find("Universal Render Pipeline/Lit");
            if (_litShader == null) _litShader = Shader.Find("Standard");
            _unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (_unlitShader == null) _unlitShader = Shader.Find("Unlit/Texture");
            if (_unlitShader == null) _unlitShader = _litShader;

            RenderSettings.ambientLight = new Color(0.48f, 0.48f, 0.52f);
            _stage = new GameObject("CatGame3DStage").transform;
            _stage.SetParent(transform, false);
            BuildLighting();
            CreateBox("ArenaFloor", _stage, new Vector3(0f, -1.89f, 0f),
                new Vector3(42f, 0.18f, 42f), new Color(0.035f, 0.055f, 0.055f), 0.08f);
            BuildTable();
            BuildCardPiles();
            _playersRoot = new GameObject("CatSeats").transform;
            _playersRoot.SetParent(_stage, false);
        }

        public void SetTopCard(ExplodingKittensCard card)
        {
            if (_discardFace == null) return;
            int cardId = card != null ? card.Id : -1;
            string art = card != null ? CardArtName(card) : "card_back";
            if (cardId != _lastTopCardId)
            {
                _cardPulse = 1f;
                _lastTopCardId = cardId;
            }
            _discardFace.sharedMaterial = card != null && card.Effect == ExplodingKittensEffect.ColorCard
                ? GetColorCardFaceMaterial(Mathf.Clamp(card.ColorId, 0, 3), art)
                : GetTextureMaterial("CardFace_" + art, "CatArt/" + art);
        }

        private void Update()
        {
            if (_discardTransform == null || _cardPulse <= 0f) return;
            float progress = 1f - _cardPulse;
            float arc = Mathf.Sin(progress * Mathf.PI) * 0.34f;
            _discardTransform.localPosition = _discardBasePosition + Vector3.up * arc;
            _discardTransform.localRotation = Quaternion.Euler(0f, -8f + (1f - progress) * 28f, 0f);
            _cardPulse = Mathf.MoveTowards(_cardPulse, 0f, Time.deltaTime * 2.8f);
            if (_cardPulse <= 0f)
            {
                _discardTransform.localPosition = _discardBasePosition;
                _discardTransform.localRotation = _discardBaseRotation;
            }
        }

        public void SetPeekedCards(ExplodingKittensCard[] cards)
        {
            _peekedCards = cards ?? System.Array.Empty<ExplodingKittensCard>();
        }

        private void OnDestroy()
        {
            if (_activeEffect != null) StopCoroutine(_activeEffect);
            if (_activeEffectRoot != null) Destroy(_activeEffectRoot.gameObject);
            foreach (Material material in _materials.Values)
                if (material != null) Destroy(material);
            if (_effectRingMesh != null) Destroy(_effectRingMesh);
        }

        public void PlayCardEffect(ExplodingKittensEffect effect, string actorId, CatPlayerSnapshot[] players,
            int turnDirection, bool blockedByShield = false,
            ExplodingKittensEffect bombEffect = ExplodingKittensEffect.ExplodingCat, int shockTurns = 0)
        {
            if (_stage == null) return;
            Vector3 actor = FindSeat(actorId, players) + new Vector3(0f, 1.2f, 0f);
            Vector3 target = FindNextSeat(actorId, players, turnDirection) + new Vector3(0f, 1.2f, 0f);
            Vector3 tableCenter = new Vector3(0f, TableTopY + 0.13f, 0f);
            Transform root = StartEffectRoot("Card_" + effect);

            switch (effect)
            {
                case ExplodingKittensEffect.Attack:
                    _activeEffect = StartCoroutine(blockedByShield
                        ? AnimateBlockedAttack(root, actor, target)
                        : AnimateAttack(root, actor, target));
                    break;
                case ExplodingKittensEffect.Skip:
                    _activeEffect = StartCoroutine(AnimateSkip(root, actor, target));
                    break;
                case ExplodingKittensEffect.Shuffle:
                    _activeEffect = StartCoroutine(AnimateShuffle(root));
                    break;
                case ExplodingKittensEffect.SeeFuture:
                    _activeEffect = StartCoroutine(AnimateSeeFuture(root));
                    break;
                case ExplodingKittensEffect.ChooseDraw:
                    _activeEffect = StartCoroutine(AnimateChooseDraw(root, actor));
                    break;
                case ExplodingKittensEffect.Favor:
                    _activeEffect = StartCoroutine(AnimateCardTransfer(root, target, actor, "card_back"));
                    break;
                case ExplodingKittensEffect.SwapPaws:
                    _activeEffect = StartCoroutine(AnimateSwap(root, actor, target));
                    break;
                case ExplodingKittensEffect.ExplodingCat:
                    _activeEffect = StartCoroutine(AnimateExplosion(root, actor));
                    break;
                case ExplodingKittensEffect.Defuse:
                    _activeEffect = StartCoroutine(AnimateDefuse(root, actor, tableCenter, bombEffect));
                    break;
                case ExplodingKittensEffect.Reverse:
                    _activeEffect = StartCoroutine(AnimateReverse(root, tableCenter, turnDirection));
                    break;
                case ExplodingKittensEffect.Shield:
                    _activeEffect = StartCoroutine(AnimateShield(root, actor));
                    break;
                case ExplodingKittensEffect.StealTwo:
                    _activeEffect = StartCoroutine(AnimateStealTwo(root, target, actor));
                    break;
                case ExplodingKittensEffect.PassAround:
                    _activeEffect = StartCoroutine(AnimatePassAround(root, players, turnDirection));
                    break;
                case ExplodingKittensEffect.SwapHands:
                    _activeEffect = StartCoroutine(AnimateSwapHands(root, actor, target));
                    break;
                case ExplodingKittensEffect.ShedFur:
                    _activeEffect = StartCoroutine(AnimateShedFur(root, actor, target));
                    break;
                case ExplodingKittensEffect.Scavenge:
                    Vector3 discard = _discardTransform != null
                        ? _discardTransform.position + Vector3.up * 0.24f
                        : tableCenter + Vector3.up * 0.5f;
                    _activeEffect = StartCoroutine(AnimateCardTransfer(root, discard, actor, "card_back"));
                    break;
                case ExplodingKittensEffect.PawSwipe:
                    _activeEffect = StartCoroutine(AnimatePawSwipe(root, target, actor));
                    break;
                case ExplodingKittensEffect.FurStorm:
                    _activeEffect = StartCoroutine(AnimateFurStorm(root, actorId, players));
                    break;
                case ExplodingKittensEffect.SnackTime:
                    _activeEffect = StartCoroutine(AnimateSnackTime(root, actor));
                    break;
                case ExplodingKittensEffect.CounterAttack:
                    _activeEffect = StartCoroutine(AnimateCounterAttack(root, actor, target));
                    break;
                case ExplodingKittensEffect.ElectricShock:
                    _activeEffect = StartCoroutine(AnimateElectricShock(root, actor, target, shockTurns));
                    break;
                case ExplodingKittensEffect.SmokeBomb:
                    _activeEffect = StartCoroutine(AnimateSmokeBomb(root, actor));
                    break;
                case ExplodingKittensEffect.FurBomb:
                    _activeEffect = StartCoroutine(AnimateFurBomb(root, actor));
                    break;
            }
        }

        public void PlayColorCombo(ExplodingKittensEffect effect, string actorId, CatPlayerSnapshot[] players,
            ExplodingKittensCard[] cards, int turnDirection)
        {
            if (_stage == null || cards == null || cards.Length == 0) return;
            Vector3 actor = FindSeat(actorId, players) + Vector3.up * 1.2f;
            Vector3 target = FindNextSeat(actorId, players, turnDirection) + Vector3.up * 1.2f;
            Transform root = StartEffectRoot("ColorCombo_" + effect);
            _activeEffect = StartCoroutine(AnimateColorCombo(root, effect, actor, target, cards));
        }

        public void PlayDrawAnimation(string actorId, CatPlayerSnapshot[] players)
        {
            if (_stage == null) return;
            Vector3 target = FindSeat(actorId, players) + new Vector3(0f, 1.2f, 0f);
            Transform root = StartEffectRoot("Card_Draw");
            _activeEffect = StartCoroutine(AnimateCardTransfer(root,
                _drawDeckPosition + new Vector3(0f, 0.25f, 0f), target, "card_back"));
        }

        private Transform StartEffectRoot(string name)
        {
            RestoreDeckTransform();
            if (_activeEffect != null) StopCoroutine(_activeEffect);
            if (_activeEffectRoot != null) Destroy(_activeEffectRoot.gameObject);
            _activeEffectRoot = new GameObject(name).transform;
            _activeEffectRoot.SetParent(_stage, false);
            return _activeEffectRoot;
        }

        private void RestoreDeckTransform()
        {
            if (_deckBasePositions == null || _deckBaseRotations == null) return;
            int count = Mathf.Min(_drawDeckCards.Count, Mathf.Min(_deckBasePositions.Length, _deckBaseRotations.Length));
            for (int i = 0; i < count; i++)
            {
                if (_drawDeckCards[i] == null) continue;
                _drawDeckCards[i].position = _deckBasePositions[i];
                _drawDeckCards[i].rotation = _deckBaseRotations[i];
            }
            _deckBasePositions = null;
            _deckBaseRotations = null;
        }

        private IEnumerator AnimateAttack(Transform root, Vector3 from, Vector3 to)
        {
            Vector3 start = from + new Vector3(0f, 0.6f, 0f);
            Vector3 end = to + new Vector3(0f, 0.6f, 0f);
            GameObject card = CreateAnimationCard(root, "AttackCard", "card_attack", start);
            GameObject ring = CreateEffectRing(root, "AttackImpact", new Color(1f, 0.27f, 0.08f),
                new Vector3(to.x, TableTopY + 0.06f, to.z));
            float elapsed = 0f;
            const float duration = 0.62f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                card.transform.position = Vector3.Lerp(start, end, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 1.45f;
                card.transform.rotation = Quaternion.Euler(0f, t * 900f, t * 540f);
                float scale = Mathf.Lerp(0.06f, 2.65f, t);
                ring.transform.localScale = new Vector3(scale, 1f, scale);
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, new Vector3(to.x, TableTopY + 0.24f, to.z), new Color(1f, 0.31f, 0.08f), 12, 1.4f, 0.42f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateSkip(Transform root, Vector3 from, Vector3 to)
        {
            Vector3 start = from + Vector3.up * 0.45f;
            Vector3 end = to + Vector3.up * 0.45f;
            GameObject card = CreateAnimationCard(root, "SkipCard", "card_skip", start);
            GameObject ring = CreateEffectRing(root, "SkipWave", new Color(0.23f, 0.65f, 1f),
                new Vector3(to.x, TableTopY + 0.06f, to.z));
            float elapsed = 0f;
            const float duration = 0.54f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                card.transform.position = Vector3.Lerp(start, end, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 1.05f;
                card.transform.rotation = Quaternion.Euler(180f * t, 720f * t, 0f);
                float scale = Mathf.Lerp(0.04f, 2.4f, t);
                ring.transform.localScale = new Vector3(scale, 1f, scale);
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, new Vector3(to.x, TableTopY + 0.2f, to.z), new Color(0.23f, 0.65f, 1f), 9, 1.1f, 0.42f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateBlockedAttack(Transform root, Vector3 from, Vector3 to)
        {
            Vector3 start = from + Vector3.up * 0.55f;
            Vector3 end = to + Vector3.up * 0.55f;
            GameObject card = CreateAnimationCard(root, "BlockedAttackCard", "card_attack", start);
            GameObject shield = CreateEffectRing(root, "ShieldBlock", new Color(0.22f, 0.94f, 0.83f),
                new Vector3(to.x, TableTopY + 0.08f, to.z));
            float elapsed = 0f;
            const float duration = 0.56f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                card.transform.position = Vector3.Lerp(start, end, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.82f;
                card.transform.rotation = Quaternion.Euler(0f, t * 720f, t * 360f);
                float scale = t < 0.72f ? Mathf.Lerp(0.04f, 0.8f, t / 0.72f) : Mathf.Lerp(0.8f, 2.3f, (t - 0.72f) / 0.28f);
                shield.transform.localScale = Vector3.one * scale;
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, new Vector3(to.x, TableTopY + 0.24f, to.z), new Color(0.22f, 0.94f, 0.83f), 10, 1.15f, 0.36f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateReverse(Transform root, Vector3 center, int direction)
        {
            GameObject card = CreateAnimationCard(root, "ReverseCard", "card_shuffle", center + Vector3.up * 0.56f);
            GameObject ring = CreateEffectRing(root, "ReverseWave", new Color(0.62f, 0.4f, 1f),
                new Vector3(center.x, TableTopY + 0.06f, center.z));
            float elapsed = 0f;
            const float duration = 1.05f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                card.transform.position = center + Vector3.up * (0.56f + Mathf.Sin(t * Mathf.PI * 2f) * 0.12f);
                card.transform.rotation = Quaternion.Euler(0f, direction * t * 1080f, Mathf.Sin(t * Mathf.PI * 4f) * 18f);
                ring.transform.localRotation = Quaternion.Euler(0f, direction * t * 450f, 0f);
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.08f, 2.6f, Mathf.Sin(t * Mathf.PI));
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, center + Vector3.up * 0.2f, new Color(0.62f, 0.4f, 1f), 12, 1.45f, 0.4f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateShield(Transform root, Vector3 actor)
        {
            Vector3 floor = new Vector3(actor.x, TableTopY + 0.06f, actor.z);
            GameObject card = CreateAnimationCard(root, "ShieldCard", "card_defuse", actor + Vector3.up * 0.3f);
            GameObject ring = CreateEffectRing(root, "ShieldPulse", new Color(0.22f, 0.94f, 0.83f), floor);
            float elapsed = 0f;
            const float duration = 0.82f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                card.transform.position = actor + Vector3.up * (0.3f + Mathf.Sin(t * Mathf.PI) * 0.72f);
                card.transform.rotation = Quaternion.Euler(0f, t * 450f, Mathf.Sin(t * Mathf.PI * 2f) * 16f);
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.06f, 2.25f, Mathf.Sin(t * Mathf.PI));
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, floor + Vector3.up * 0.18f, new Color(0.22f, 0.94f, 0.83f), 8, 0.82f, 0.38f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateStealTwo(Transform root, Vector3 from, Vector3 to)
        {
            Vector3 start = from + Vector3.up * 0.46f;
            Vector3 end = to + Vector3.up * 0.46f;
            GameObject first = CreateAnimationCard(root, "StolenCardA", "card_back", start);
            GameObject second = CreateAnimationCard(root, "StolenCardB", "card_back", start + Vector3.up * 0.06f);
            GameObject ring = CreateEffectRing(root, "StealTrail", new Color(1f, 0.48f, 0.24f),
                new Vector3((from.x + to.x) * 0.5f, TableTopY + 0.06f, (from.z + to.z) * 0.5f));
            float elapsed = 0f;
            const float duration = 0.74f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                float arc = Mathf.Sin(t * Mathf.PI) * 1.05f;
                first.transform.position = Vector3.Lerp(start, end, t) + Vector3.up * arc;
                second.transform.position = Vector3.Lerp(start + Vector3.up * 0.12f, end + Vector3.up * 0.12f, t) + Vector3.up * arc;
                first.transform.rotation = Quaternion.Euler(0f, t * 540f, Mathf.Sin(t * Mathf.PI) * 12f);
                second.transform.rotation = Quaternion.Euler(0f, -t * 480f, -Mathf.Sin(t * Mathf.PI) * 12f);
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.06f, 1.7f, Mathf.Sin(t * Mathf.PI));
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, end, new Color(1f, 0.48f, 0.24f), 8, 0.82f, 0.34f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimatePassAround(Transform root, CatPlayerSnapshot[] players, int direction)
        {
            var cards = new List<GameObject>();
            var starts = new List<Vector3>();
            var ends = new List<Vector3>();
            if (players != null)
            {
                for (int i = 0; i < players.Length && i < SeatPositions.Length; i++)
                {
                    CatPlayerSnapshot player = players[i];
                    if (player == null || player.IsEliminated || player.CardCount <= 0) continue;
                    string nextId = FindNextClientId(players, i, direction);
                    if (string.IsNullOrEmpty(nextId)) continue;
                    Vector3 start = SeatPositions[i] + Vector3.up * 0.65f;
                    Vector3 end = FindSeat(nextId, players) + Vector3.up * 0.65f;
                    starts.Add(start);
                    ends.Add(end);
                    cards.Add(CreateAnimationCard(root, "PassedCard_" + i, "card_back", start));
                }
            }

            if (cards.Count == 0)
            {
                Destroy(root.gameObject);
                yield break;
            }

            GameObject ring = CreateEffectRing(root, "PassAroundWave", new Color(0.96f, 0.79f, 0.31f),
                new Vector3(0f, TableTopY + 0.06f, 0f));
            float elapsed = 0f;
            const float duration = 0.9f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                float eased = t * t * (3f - 2f * t);
                for (int i = 0; i < cards.Count; i++)
                {
                    cards[i].transform.position = Vector3.Lerp(starts[i], ends[i], eased) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 1.0f;
                    cards[i].transform.rotation = Quaternion.Euler(0f, direction * t * 540f + i * 28f, Mathf.Sin(t * Mathf.PI) * 14f);
                }
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.08f, 2.0f, Mathf.Sin(t * Mathf.PI));
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, new Vector3(0f, TableTopY + 0.2f, 0f), new Color(0.96f, 0.79f, 0.31f), 10, 1.1f, 0.34f);
            Destroy(root.gameObject);
        }

        private string FindNextClientId(CatPlayerSnapshot[] players, int from, int direction)
        {
            if (players == null || players.Length < 2) return null;
            for (int offset = 1; offset < players.Length; offset++)
            {
                int index = ((from + direction * offset) % players.Length + players.Length) % players.Length;
                if (players[index] != null && !players[index].IsEliminated) return players[index].ClientId;
            }
            return null;
        }

        private IEnumerator AnimateShuffle(Transform root)
        {
            if (_drawDeckCards.Count == 0)
            {
                Destroy(root.gameObject);
                yield break;
            }

            _deckBasePositions = new Vector3[_drawDeckCards.Count];
            _deckBaseRotations = new Quaternion[_drawDeckCards.Count];
            for (int i = 0; i < _drawDeckCards.Count; i++)
            {
                _deckBasePositions[i] = _drawDeckCards[i].position;
                _deckBaseRotations[i] = _drawDeckCards[i].rotation;
            }
            GameObject ring = CreateEffectRing(root, "ShuffleSpiral", new Color(0.25f, 0.95f, 0.76f),
                new Vector3(_drawDeckPosition.x, TableTopY + 0.055f, _drawDeckPosition.z));
            float elapsed = 0f;
            const float duration = 0.68f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                float orbit = Mathf.Sin(t * Mathf.PI) * 0.54f;
                float turn = t * 1080f;
                for (int i = 0; i < _drawDeckCards.Count; i++)
                {
                    float angle = (turn + i * 72f) * Mathf.Deg2Rad;
                    _drawDeckCards[i].position = _deckBasePositions[i] + new Vector3(Mathf.Cos(angle) * orbit,
                        Mathf.Sin(t * Mathf.PI) * (0.12f + i * 0.035f), Mathf.Sin(angle) * orbit);
                    _drawDeckCards[i].rotation = _deckBaseRotations[i] * Quaternion.Euler(0f, turn + i * 55f, 0f);
                }
                float scale = Mathf.Lerp(0.05f, 1.8f, t);
                ring.transform.localScale = new Vector3(scale, 1f, scale);
                elapsed += Time.deltaTime;
                yield return null;
            }
            RestoreDeckTransform();
            yield return AnimateBurst(root, _drawDeckPosition + Vector3.up * 0.2f, new Color(0.25f, 0.95f, 0.76f), 9, 0.85f, 0.42f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateSeeFuture(Transform root)
        {
            yield return new WaitForSeconds(0.12f);
            const int count = 3;
            GameObject[] cards = new GameObject[count];
            Vector3[] starts = new Vector3[count];
            Vector3[] ends = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                string art = i < _peekedCards.Length && _peekedCards[i] != null
                    ? CardArtName(_peekedCards[i].Effect)
                    : "card_back";
                starts[i] = _drawDeckPosition + new Vector3(0f, 0.2f + i * 0.035f, 0f);
                ends[i] = new Vector3((i - 1) * 1.05f, TableTopY + 0.78f, 0.15f);
                cards[i] = CreateAnimationCard(root, "FutureCard_" + i, art, starts[i]);
            }
            GameObject ring = CreateEffectRing(root, "FutureGlow", new Color(0.68f, 0.38f, 1f),
                new Vector3(0f, TableTopY + 0.055f, 0.15f));
            float elapsed = 0f;
            const float duration = 0.62f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                float eased = t * t * (3f - 2f * t);
                for (int i = 0; i < count; i++)
                {
                    cards[i].transform.position = Vector3.Lerp(starts[i], ends[i], eased) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.24f;
                    cards[i].transform.rotation = Quaternion.Euler(0f, (i - 1) * 12f, Mathf.Lerp(34f, 0f, eased));
                }
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.05f, 1.9f, t);
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return new WaitForSeconds(0.42f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateChooseDraw(Transform root, Vector3 actor)
        {
            yield return new WaitForSeconds(0.10f);
            const int count = 3;
            var cards = new GameObject[count];
            var starts = new Vector3[count];
            var ends = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                starts[i] = _drawDeckPosition + Vector3.up * (0.20f + i * 0.035f);
                ends[i] = actor + Vector3.right * ((i - 1) * 0.19f) + Vector3.up * 0.18f;
                cards[i] = CreateAnimationCard(root, "ChoiceBack_" + i, "card_back", starts[i]);
            }
            GameObject ring = CreateEffectRing(root, "ChooseDrawGlow", new Color(0.34f, 0.68f, 1f),
                new Vector3((starts[0].x + actor.x) * 0.5f, TableTopY + 0.06f, (starts[0].z + actor.z) * 0.5f));
            float elapsed = 0f;
            const float duration = 0.72f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                float eased = t * t * (3f - 2f * t);
                for (int i = 0; i < count; i++)
                {
                    cards[i].transform.position = Vector3.Lerp(starts[i], ends[i], eased) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.8f;
                    cards[i].transform.rotation = Quaternion.Euler(0f, (i - 1) * 12f + t * 360f, Mathf.Lerp(28f, 0f, eased));
                }
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.08f, 1.5f, Mathf.Sin(t * Mathf.PI));
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, actor, new Color(0.34f, 0.68f, 1f), 8, 0.66f, 0.3f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateCardTransfer(Transform root, Vector3 from, Vector3 to, string art)
        {
            GameObject card = CreateAnimationCard(root, "TransferCard", art, from);
            GameObject ring = CreateEffectRing(root, "TransferTrail", new Color(1f, 0.76f, 0.31f),
                new Vector3((from.x + to.x) * 0.5f, TableTopY + 0.055f, (from.z + to.z) * 0.5f));
            float elapsed = 0f;
            const float duration = 0.72f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                card.transform.position = Vector3.Lerp(from, to, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 1.15f;
                card.transform.rotation = Quaternion.Euler(0f, t * 540f, Mathf.Sin(t * Mathf.PI) * 16f);
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.08f, 1.55f, Mathf.Sin(t * Mathf.PI));
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, to, new Color(1f, 0.76f, 0.31f), 7, 0.65f, 0.36f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateSwap(Transform root, Vector3 actor, Vector3 target)
        {
            Vector3 startA = actor + Vector3.up * 0.3f;
            Vector3 startB = target + Vector3.up * 0.3f;
            GameObject first = CreateAnimationCard(root, "SwapCardA", "card_back", startA);
            GameObject second = CreateAnimationCard(root, "SwapCardB", "card_back", startB);
            GameObject ring = CreateEffectRing(root, "SwapPulse", new Color(0.72f, 0.93f, 0.3f),
                new Vector3(0f, TableTopY + 0.055f, 0f));
            float elapsed = 0f;
            const float duration = 0.78f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                float arc = Mathf.Sin(t * Mathf.PI) * 1.2f;
                first.transform.position = Vector3.Lerp(startA, startB, t) + Vector3.up * arc;
                second.transform.position = Vector3.Lerp(startB, startA, t) + Vector3.up * arc;
                first.transform.rotation = Quaternion.Euler(0f, t * 720f, 0f);
                second.transform.rotation = Quaternion.Euler(0f, -t * 720f, 0f);
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.08f, 1.8f, Mathf.Sin(t * Mathf.PI));
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, new Vector3(0f, TableTopY + 0.22f, 0f), new Color(0.72f, 0.93f, 0.3f), 8, 0.9f, 0.38f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateSwapHands(Transform root, Vector3 actor, Vector3 target)
        {
            const int cardCount = 3;
            var firstHand = new GameObject[cardCount];
            var secondHand = new GameObject[cardCount];
            for (int i = 0; i < cardCount; i++)
            {
                float spread = (i - 1) * 0.2f;
                firstHand[i] = CreateAnimationCard(root, "HandA_" + i, "card_back",
                    actor + Vector3.up * 0.38f + Vector3.right * spread);
                secondHand[i] = CreateAnimationCard(root, "HandB_" + i, "card_back",
                    target + Vector3.up * 0.38f + Vector3.right * spread);
                firstHand[i].transform.rotation = Quaternion.Euler(0f, 0f, (i - 1) * 9f);
                secondHand[i].transform.rotation = Quaternion.Euler(0f, 0f, (1 - i) * 9f);
            }

            GameObject ring = CreateEffectRing(root, "SwapHandsPulse", new Color(0.74f, 0.55f, 1f),
                new Vector3(0f, TableTopY + 0.06f, 0f));
            Vector3[] startA = new Vector3[cardCount];
            Vector3[] startB = new Vector3[cardCount];
            for (int i = 0; i < cardCount; i++)
            {
                startA[i] = firstHand[i].transform.position;
                startB[i] = secondHand[i].transform.position;
            }

            float elapsed = 0f;
            const float duration = 0.94f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                float arc = Mathf.Sin(t * Mathf.PI) * 1.28f;
                for (int i = 0; i < cardCount; i++)
                {
                    float spread = (i - 1) * 0.2f;
                    Vector3 offset = Vector3.right * spread;
                    firstHand[i].transform.position = Vector3.Lerp(startA[i], target + Vector3.up * 0.38f + offset, t) + Vector3.up * arc;
                    secondHand[i].transform.position = Vector3.Lerp(startB[i], actor + Vector3.up * 0.38f + offset, t) + Vector3.up * arc;
                    firstHand[i].transform.rotation = Quaternion.Euler(0f, t * 540f, (i - 1) * 9f + t * 18f);
                    secondHand[i].transform.rotation = Quaternion.Euler(0f, -t * 540f, (1 - i) * 9f - t * 18f);
                }
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.08f, 2.15f, Mathf.Sin(t * Mathf.PI));
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, new Vector3(0f, TableTopY + 0.2f, 0f), new Color(0.74f, 0.55f, 1f), 12, 1.25f, 0.38f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateShedFur(Transform root, Vector3 actor, Vector3 target)
        {
            Vector3 start = actor + Vector3.up * 0.5f;
            Vector3 end = target + Vector3.up * 0.5f;
            GameObject card = CreateAnimationCard(root, "ShedFurCard", "card_attack", start);
            GameObject ring = CreateEffectRing(root, "ShedFurWave", new Color(1f, 0.47f, 0.37f),
                new Vector3(target.x, TableTopY + 0.06f, target.z));
            float elapsed = 0f;
            const float duration = 0.62f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                card.transform.position = Vector3.Lerp(start, end, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 1.22f;
                card.transform.rotation = Quaternion.Euler(t * 360f, t * 720f, Mathf.Sin(t * Mathf.PI) * 24f);
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.05f, 2.15f, t);
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, end, new Color(1f, 0.72f, 0.48f), 13, 1.05f, 0.42f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimatePawSwipe(Transform root, Vector3 target, Vector3 actor)
        {
            Vector3 start = target + Vector3.up * 0.52f;
            Vector3 end = actor + Vector3.up * 0.52f;
            GameObject defuse = CreateAnimationCard(root, "StolenDefuse", "card_defuse", start);
            GameObject ring = CreateEffectRing(root, "PawSwipeTrail", new Color(0.29f, 0.93f, 0.75f),
                new Vector3((start.x + end.x) * 0.5f, TableTopY + 0.06f, (start.z + end.z) * 0.5f));
            float elapsed = 0f;
            const float duration = 0.76f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                float arc = Mathf.Sin(t * Mathf.PI) * 1.32f;
                defuse.transform.position = Vector3.Lerp(start, end, t) + Vector3.up * arc;
                defuse.transform.rotation = Quaternion.Euler(0f, t * 810f, Mathf.Sin(t * Mathf.PI) * 20f);
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.06f, 1.65f, Mathf.Sin(t * Mathf.PI));
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, end, new Color(0.29f, 0.93f, 0.75f), 9, 0.88f, 0.36f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateFurStorm(Transform root, string actorId, CatPlayerSnapshot[] players)
        {
            var cards = new List<GameObject>();
            var starts = new List<Vector3>();
            Vector3 discardPosition = _discardTransform != null
                ? _discardTransform.position + Vector3.up * 0.3f
                : new Vector3(0f, TableTopY + 0.4f, 0f);
            if (players != null)
            {
                for (int i = 0; i < players.Length && i < SeatPositions.Length; i++)
                {
                    CatPlayerSnapshot player = players[i];
                    if (player == null || player.IsEliminated || player.ClientId == actorId || player.CardCount == 0) continue;
                    Vector3 start = SeatPositions[i] + Vector3.up * 0.52f;
                    starts.Add(start);
                    cards.Add(CreateAnimationCard(root, "StormCard_" + i, "card_back", start));
                }
            }
            GameObject vortex = CreateEffectRing(root, "FurStormVortex", new Color(0.81f, 0.58f, 1f),
                new Vector3(0f, TableTopY + 0.08f, 0f));
            float elapsed = 0f;
            const float duration = 1.05f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                for (int i = 0; i < cards.Count; i++)
                {
                    Vector3 orbit = new Vector3(Mathf.Sin(t * Mathf.PI * 4f + i * 1.8f), 0f,
                        Mathf.Cos(t * Mathf.PI * 4f + i * 1.8f)) * (1.5f * (1f - t));
                    cards[i].transform.position = Vector3.Lerp(starts[i], discardPosition, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 1.4f + orbit;
                    cards[i].transform.rotation = Quaternion.Euler(t * 900f, t * 1080f + i * 75f, t * 720f);
                }
                vortex.transform.localRotation = Quaternion.Euler(0f, t * 1080f, 0f);
                vortex.transform.localScale = Vector3.one * Mathf.Lerp(0.08f, 2.7f, Mathf.Sin(t * Mathf.PI));
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, discardPosition, new Color(0.81f, 0.58f, 1f), 18, 1.65f, 0.48f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateSnackTime(Transform root, Vector3 actor)
        {
            Vector3 start = _drawDeckPosition + Vector3.up * 0.34f;
            Vector3 end = actor + Vector3.up * 0.48f;
            GameObject snack = CreateAnimationCard(root, "SnackTimeCard", "card_favor", start);
            GameObject ring = CreateEffectRing(root, "SnackTimeRipple", new Color(1f, 0.71f, 0.24f),
                new Vector3(actor.x, TableTopY + 0.06f, actor.z));
            float elapsed = 0f;
            const float duration = 0.82f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                float arc = Mathf.Sin(t * Mathf.PI) * 1.18f;
                snack.transform.position = Vector3.Lerp(start, end, t) + Vector3.up * arc;
                snack.transform.rotation = Quaternion.Euler(t * 360f, t * 720f, Mathf.Sin(t * Mathf.PI) * 18f);
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.05f, 2.0f, Mathf.Sin(t * Mathf.PI));
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, end, new Color(1f, 0.71f, 0.24f), 8, 0.75f, 0.34f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateCounterAttack(Transform root, Vector3 actor, Vector3 target)
        {
            Vector3 start = actor + Vector3.up * 0.55f;
            Vector3 end = target + Vector3.up * 0.55f;
            GameObject counter = CreateAnimationCard(root, "CounterAttackCard", "card_attack", start);
            GameObject ring = CreateEffectRing(root, "CounterWave", new Color(0.25f, 0.82f, 1f),
                new Vector3(target.x, TableTopY + 0.06f, target.z));
            float elapsed = 0f;
            const float duration = 0.62f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                counter.transform.position = Vector3.Lerp(start, end, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 1.1f;
                counter.transform.rotation = Quaternion.Euler(0f, t * 900f, t * 480f);
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.05f, 2.35f, t);
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, end, new Color(0.25f, 0.82f, 1f), 14, 1.25f, 0.4f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateElectricShock(Transform root, Vector3 actor, Vector3 target, int shockTurns)
        {
            Vector3 start = actor + Vector3.up * 0.55f;
            Vector3 end = target + Vector3.up * 0.55f;
            GameObject card = CreateAnimationCard(root, "ShockCard", "card_attack", start);
            GameObject ring = CreateEffectRing(root, "ElectricField", new Color(0.36f, 0.78f, 1f),
                new Vector3(target.x, TableTopY + 0.07f, target.z));
            if (shockTurns > 0)
            {
                GameObject countObject = new GameObject("ShockDrawCount");
                countObject.transform.SetParent(root, false);
                countObject.transform.position = end + Vector3.up * 1.5f;
                countObject.transform.rotation = _camera != null
                    ? Quaternion.LookRotation(_camera.transform.position - countObject.transform.position)
                    : Quaternion.identity;
                TextMesh countText = countObject.AddComponent<TextMesh>();
                countText.text = "×" + shockTurns;
                countText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                countText.fontSize = 72;
                countText.characterSize = 0.014f;
                countText.anchor = TextAnchor.MiddleCenter;
                countText.alignment = TextAlignment.Center;
                countText.color = new Color(1f, 0.91f, 0.3f);
            }
            GameObject[] bolts = new GameObject[12];
            for (int i = 0; i < bolts.Length; i++)
                bolts[i] = CreateEffectSphere(root, "ElectricArc_" + i, start, 0.12f, i % 2 == 0
                    ? new Color(0.3f, 0.78f, 1f) : new Color(0.95f, 0.93f, 0.5f));
            float elapsed = 0f;
            const float duration = 0.92f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                card.transform.position = Vector3.Lerp(start, end, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 1.1f;
                card.transform.rotation = Quaternion.Euler(t * 360f, t * 900f, Mathf.Sin(t * Mathf.PI * 5f) * 22f);
                for (int i = 0; i < bolts.Length; i++)
                {
                    float boltT = Mathf.Repeat(t * 1.45f + i / (float)bolts.Length, 1f);
                    Vector3 bend = Vector3.right * Mathf.Sin(boltT * Mathf.PI * 8f + i) * 0.24f;
                    bolts[i].transform.position = Vector3.Lerp(start, end, boltT) + Vector3.up * (0.38f + (i % 4) * 0.22f) + bend;
                    float size = 0.04f + Mathf.Abs(Mathf.Sin(t * Mathf.PI * 10f + i)) * 0.12f;
                    bolts[i].transform.localScale = Vector3.one * size;
                }
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.06f, 2.8f, Mathf.Sin(t * Mathf.PI));
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, end, new Color(0.36f, 0.78f, 1f), 18, 1.5f, 0.44f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateSmokeBomb(Transform root, Vector3 actor)
        {
            Vector3 center = new Vector3(actor.x, TableTopY + 0.48f, actor.z);
            GameObject bomb = CreateAnimationCard(root, "SmokeBombCard", "card_shuffle",
                _drawDeckPosition + Vector3.up * 0.26f);
            GameObject ring = CreateEffectRing(root, "SmokeRing", new Color(0.55f, 0.56f, 0.65f),
                new Vector3(actor.x, TableTopY + 0.06f, actor.z));
            GameObject[] smoke = new GameObject[16];
            for (int i = 0; i < smoke.Length; i++)
                smoke[i] = CreateEffectSphere(root, "SmokePuff_" + i, center, 0.16f + (i % 3) * 0.04f,
                    new Color(0.42f, 0.42f, 0.49f));
            float elapsed = 0f;
            const float duration = 0.88f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                bomb.transform.position = Vector3.Lerp(_drawDeckPosition + Vector3.up * 0.26f, center, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.8f;
                bomb.transform.rotation = Quaternion.Euler(t * 180f, t * 540f, t * 360f);
                for (int i = 0; i < smoke.Length; i++)
                {
                    float angle = i * Mathf.PI * 2f / smoke.Length + t * 3.5f;
                    float radius = Mathf.Lerp(0.18f, 1.45f, t) * (0.65f + (i % 3) * 0.2f);
                    smoke[i].transform.position = center + new Vector3(Mathf.Cos(angle) * radius, t * (0.55f + i % 4 * 0.16f), Mathf.Sin(angle) * radius);
                    smoke[i].transform.localScale = Vector3.one * Mathf.Lerp(0.12f, 0.34f, t) * (1f - t * 0.45f);
                }
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.05f, 2.25f, t);
                elapsed += Time.deltaTime;
                yield return null;
            }
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateFurBomb(Transform root, Vector3 actor)
        {
            Vector3 center = new Vector3(actor.x, TableTopY + 0.52f, actor.z);
            GameObject bomb = CreateAnimationCard(root, "FurBombCard", "card_exploding_cat",
                _drawDeckPosition + Vector3.up * 0.28f);
            GameObject ring = CreateEffectRing(root, "FurBombWave", new Color(1f, 0.48f, 0.18f),
                new Vector3(actor.x, TableTopY + 0.06f, actor.z));
            float elapsed = 0f;
            const float duration = 0.62f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                bomb.transform.position = Vector3.Lerp(_drawDeckPosition + Vector3.up * 0.28f, center, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.85f;
                bomb.transform.rotation = Quaternion.Euler(t * 360f, t * 720f, Mathf.Sin(t * Mathf.PI * 4f) * 24f);
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.05f, 2.1f, t);
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, center, new Color(1f, 0.48f, 0.18f), 22, 1.7f, 0.46f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateColorCombo(Transform root, ExplodingKittensEffect effect,
            Vector3 actor, Vector3 target, ExplodingKittensCard[] cards)
        {
            Vector3 center = new Vector3(0f, TableTopY + 0.42f, 0f);
            var animatedCards = new List<GameObject>(cards.Length);
            var starts = new List<Vector3>(cards.Length);
            var ends = new List<Vector3>(cards.Length);
            for (int i = 0; i < cards.Length; i++)
            {
                float spread = (i - (cards.Length - 1) * 0.5f) * 0.27f;
                Vector3 start = actor + Vector3.right * spread + Vector3.up * 0.32f;
                Vector3 end = center + Vector3.right * spread * 1.8f;
                starts.Add(start);
                ends.Add(end);
                animatedCards.Add(CreateColorCardAnimationCard(root, "ComboCard_" + i, cards[i], start));
            }
            Color color = ComboEffectColor(effect);
            GameObject ring = CreateEffectRing(root, "ColorComboRing", color, new Vector3(0f, TableTopY + 0.06f, 0f));
            float elapsed = 0f;
            const float duration = 0.92f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                float eased = t * t * (3f - 2f * t);
                for (int i = 0; i < animatedCards.Count; i++)
                {
                    animatedCards[i].transform.position = Vector3.Lerp(starts[i], ends[i], eased) + Vector3.up * Mathf.Sin(t * Mathf.PI) * (0.75f + i * 0.12f);
                    animatedCards[i].transform.rotation = Quaternion.Euler(0f, t * 540f + i * 35f, Mathf.Sin(t * Mathf.PI) * (12f + i * 3f));
                }
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.06f, 1.7f, Mathf.Sin(t * Mathf.PI));
                ring.transform.localRotation = Quaternion.Euler(0f, t * 270f, 0f);
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, center, color, 10 + cards.Length * 2, 1.0f + cards.Length * 0.14f, 0.34f);
            yield return AnimateColorComboPower(root, effect, actor, target, center, color);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateColorComboPower(Transform root, ExplodingKittensEffect effect,
            Vector3 actor, Vector3 target, Vector3 center, Color color)
        {
            Vector3 focus = effect == ExplodingKittensEffect.SeeFuture ? _drawDeckPosition :
                effect == ExplodingKittensEffect.Shield ? actor : target;
            GameObject ring = CreateEffectRing(root, "ComboPower_" + effect, Color.Lerp(color, Color.white, 0.22f),
                new Vector3(focus.x, TableTopY + 0.07f, focus.z));
            int count = effect == ExplodingKittensEffect.StealTwo ? 2 :
                effect == ExplodingKittensEffect.SwapHands ? 4 :
                effect == ExplodingKittensEffect.Favor ? 1 :
                effect == ExplodingKittensEffect.SeeFuture ? 3 :
                effect == ExplodingKittensEffect.FurStorm ? 8 : 0;
            var powerCards = new List<GameObject>(count);
            var powerStarts = new List<Vector3>(count);
            var powerEnds = new List<Vector3>(count);
            for (int i = 0; i < count; i++)
            {
                Vector3 start = effect == ExplodingKittensEffect.SeeFuture
                    ? _drawDeckPosition + Vector3.up * 0.28f
                    : effect == ExplodingKittensEffect.SwapHands && i >= 2
                        ? actor + Vector3.up * 0.5f : target + Vector3.up * 0.5f;
                Vector3 end = effect == ExplodingKittensEffect.SeeFuture
                    ? center + Vector3.right * (i - 1) * 0.24f
                    : effect == ExplodingKittensEffect.SwapHands && i < 2
                        ? target + Vector3.up * 0.5f
                        : effect == ExplodingKittensEffect.SwapHands
                            ? actor + Vector3.up * 0.5f
                            : effect == ExplodingKittensEffect.FurStorm
                                ? center + new Vector3(Mathf.Cos(i * Mathf.PI / 4f), 0.2f, Mathf.Sin(i * Mathf.PI / 4f)) * 0.8f
                                : actor + Vector3.up * 0.5f;
                powerStarts.Add(start);
                powerEnds.Add(end);
                powerCards.Add(CreateAnimationCard(root, "ComboPowerCard_" + i, "card_back", start));
            }

            float elapsed = 0f;
            const float duration = 0.72f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                float eased = t * t * (3f - 2f * t);
                for (int i = 0; i < powerCards.Count; i++)
                {
                    Vector3 end = powerEnds[i];
                    if (effect == ExplodingKittensEffect.FurStorm)
                    {
                        float orbit = t * Mathf.PI * 3f + i * Mathf.PI * 0.25f;
                        end = center + new Vector3(Mathf.Cos(orbit), Mathf.Sin(orbit) * 0.35f + 0.22f,
                            Mathf.Sin(orbit)) * (1.2f * t);
                    }
                    powerCards[i].transform.position = Vector3.Lerp(powerStarts[i], end, eased) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.6f;
                    powerCards[i].transform.rotation = Quaternion.Euler(t * 360f, (effect == ExplodingKittensEffect.FurStorm ? 1 : -1) * t * 720f + i * 36f, t * 180f);
                }
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.08f, 2.3f, Mathf.Sin(t * Mathf.PI));
                ring.transform.localRotation = Quaternion.Euler(0f, t * 720f, 0f);
                elapsed += Time.deltaTime;
                yield return null;
            }
            if (effect == ExplodingKittensEffect.Shield)
                yield return AnimateBurst(root, actor + Vector3.up * 0.2f, color, 14, 1.35f, 0.42f);
            else if (effect == ExplodingKittensEffect.FurStorm)
                yield return AnimateBurst(root, center, color, 20, 1.7f, 0.44f);
        }

        private GameObject CreateColorCardAnimationCard(Transform parent, string name,
            ExplodingKittensCard cardData, Vector3 position)
        {
            GameObject card = CreateCardBody(parent, name, position, Quaternion.identity);
            int colorId = Mathf.Clamp(cardData.ColorId, 0, 3);
            card.GetComponent<Renderer>().sharedMaterial = GetMaterial("ColorCardBody_" + colorId, CardColorTint(colorId), 0.15f);
            string art = ColorCardArt(colorId);
            MeshRenderer face = AddCardFace(card.transform, name + "Face", art, true);
            face.sharedMaterial = GetColorCardFaceMaterial(colorId, art);
            GameObject numberObject = new GameObject(name + "Number");
            numberObject.transform.SetParent(card.transform, false);
            numberObject.transform.localPosition = new Vector3(0f, 0.032f, 0f);
            numberObject.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            TextMesh number = numberObject.AddComponent<TextMesh>();
            number.text = cardData.Number.ToString();
            number.anchor = TextAnchor.MiddleCenter;
            number.alignment = TextAlignment.Center;
            number.fontSize = 80;
            number.characterSize = 0.011f;
            number.color = Color.white;
            return card;
        }

        private Material GetColorCardFaceMaterial(int colorId, string art)
        {
            string key = "ColorCardFace_" + colorId;
            if (_materials.TryGetValue(key, out Material material)) return material;
            material = new Material(GetTextureMaterial("CardFace_" + art, "CatArt/" + art));
            material.color = Color.Lerp(CardColorTint(colorId), Color.white, 0.42f);
            _materials[key] = material;
            return material;
        }

        private static string ColorCardArt(int colorId)
        {
            switch ((CatCardColor)colorId)
            {
                case CatCardColor.Red: return "portrait_cam_muu_meo";
                case CatCardColor.Blue: return "portrait_muop_ninja";
                case CatCardColor.Green: return "portrait_banh_mi";
                default: return "portrait_phu_thuy";
            }
        }

        private static Color CardColorTint(int colorId)
        {
            switch ((CatCardColor)colorId)
            {
                case CatCardColor.Red: return new Color(0.78f, 0.20f, 0.23f);
                case CatCardColor.Blue: return new Color(0.20f, 0.39f, 0.76f);
                case CatCardColor.Green: return new Color(0.18f, 0.58f, 0.36f);
                default: return new Color(0.85f, 0.65f, 0.16f);
            }
        }

        private static Color ComboEffectColor(ExplodingKittensEffect effect)
        {
            switch (effect)
            {
                case ExplodingKittensEffect.SeeFuture: return new Color(0.62f, 0.45f, 1f);
                case ExplodingKittensEffect.Favor: return new Color(1f, 0.75f, 0.28f);
                case ExplodingKittensEffect.StealTwo: return new Color(1f, 0.43f, 0.22f);
                case ExplodingKittensEffect.Shield: return new Color(0.25f, 0.96f, 0.76f);
                case ExplodingKittensEffect.SwapHands: return new Color(0.76f, 0.55f, 1f);
                default: return new Color(0.9f, 0.54f, 0.31f);
            }
        }

        private IEnumerator AnimateExplosion(Transform root, Vector3 center)
        {
            GameObject bomb = CreateAnimationCard(root, "ExplodingCatCard", "card_exploding_cat",
                _drawDeckPosition + Vector3.up * 0.3f);
            GameObject ring = CreateEffectRing(root, "ExplosionShockwave", new Color(1f, 0.18f, 0.045f),
                new Vector3(center.x, TableTopY + 0.06f, center.z));
            float elapsed = 0f;
            const float duration = 0.46f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                bomb.transform.position = Vector3.Lerp(_drawDeckPosition + Vector3.up * 0.3f, center + Vector3.up * 0.8f, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.7f;
                bomb.transform.rotation = Quaternion.Euler(t * 720f, t * 540f, t * 360f);
                float scale = Mathf.Lerp(0.05f, 3.2f, t);
                ring.transform.localScale = new Vector3(scale, 1f, scale);
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, center + Vector3.up * 0.25f, new Color(1f, 0.22f, 0.035f), 20, 2f, 0.3f);
            yield return AnimateBurst(root, center + Vector3.up * 0.25f, new Color(1f, 0.78f, 0.16f), 10, 1.2f, 0.24f);
            yield return new WaitForSeconds(0.1f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateDefuse(Transform root, Vector3 actor, Vector3 tableCenter,
            ExplodingKittensEffect bombEffect)
        {
            GameObject card = CreateAnimationCard(root, "DefuseCard", "card_defuse", actor);
            GameObject bomb = CreateAnimationCard(root, "DefusedBomb", CardArtName(bombEffect), tableCenter + Vector3.up * 0.7f);
            GameObject ring = CreateEffectRing(root, "DefuseShield", new Color(0.25f, 1f, 0.63f),
                new Vector3(actor.x, TableTopY + 0.06f, actor.z));
            float elapsed = 0f;
            const float duration = 0.78f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                card.transform.position = Vector3.Lerp(actor, actor + Vector3.up * 1.2f, t);
                card.transform.rotation = Quaternion.Euler(0f, t * 540f, Mathf.Sin(t * Mathf.PI) * 12f);
                bomb.transform.position = Vector3.Lerp(tableCenter + Vector3.up * 0.7f,
                    _drawDeckPosition + Vector3.up * 0.28f, t);
                bomb.transform.rotation = Quaternion.Euler(0f, t * 720f, 0f);
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.08f, 2.35f, Mathf.Sin(t * Mathf.PI));
                elapsed += Time.deltaTime;
                yield return null;
            }
            yield return AnimateBurst(root, _drawDeckPosition + Vector3.up * 0.22f, new Color(0.25f, 1f, 0.63f), 8, 0.8f, 0.38f);
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateBurst(Transform root, Vector3 center, Color color, int count, float distance, float duration)
        {
            GameObject[] dots = new GameObject[count];
            Vector3[] directions = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count;
                directions[i] = new Vector3(Mathf.Cos(angle), 0.35f + (i % 3) * 0.18f, Mathf.Sin(angle)).normalized;
                dots[i] = CreateEffectSphere(root, "Spark_" + i, center, 0.16f, color);
            }
            float elapsed = 0f;
            while (elapsed < duration)
            {
                float t = elapsed / duration;
                for (int i = 0; i < count; i++)
                {
                    if (dots[i] == null) continue;
                    dots[i].transform.position = center + directions[i] * distance * t;
                    float size = Mathf.Lerp(0.16f, 0.015f, t);
                    dots[i].transform.localScale = Vector3.one * size;
                }
                elapsed += Time.deltaTime;
                yield return null;
            }
        }

        private Vector3 FindSeat(string clientId, CatPlayerSnapshot[] players)
        {
            if (players != null)
            {
                for (int i = 0; i < players.Length && i < SeatPositions.Length; i++)
                    if (players[i] != null && players[i].ClientId == clientId) return SeatPositions[i];
            }
            return SeatPositions[0];
        }

        private Vector3 FindNextSeat(string clientId, CatPlayerSnapshot[] players, int direction)
        {
            if (players == null || players.Length < 2) return SeatPositions[2];
            int actorIndex = -1;
            for (int i = 0; i < players.Length; i++)
                if (players[i] != null && players[i].ClientId == clientId) { actorIndex = i; break; }
            if (actorIndex < 0) return SeatPositions[2];
            for (int offset = 1; offset < players.Length; offset++)
            {
                int index = ((actorIndex + direction * offset) % players.Length + players.Length) % players.Length;
                if (players[index] != null && !players[index].IsEliminated && index < SeatPositions.Length)
                    return SeatPositions[index];
            }
            return SeatPositions[actorIndex];
        }

        private GameObject CreateAnimationCard(Transform parent, string name, string art, Vector3 position)
        {
            GameObject card = CreateCardBody(parent, name, position, Quaternion.identity);
            AddCardFace(card.transform, name + "Face", art, true);
            return card;
        }

        private GameObject CreateEffectRing(Transform parent, string name, Color color, Vector3 position)
        {
            GameObject ring = new GameObject(name);
            ring.transform.SetParent(parent, false);
            ring.transform.position = position;
            ring.transform.localScale = Vector3.one * 0.05f;
            MeshFilter filter = ring.AddComponent<MeshFilter>();
            filter.sharedMesh = EffectRingMesh();
            ring.AddComponent<MeshRenderer>().sharedMaterial = GetMaterial("EffectRing_" + color, color, 0f);
            return ring;
        }

        private Mesh EffectRingMesh()
        {
            if (_effectRingMesh != null) return _effectRingMesh;
            const int segments = 36;
            const int verticesPerSegment = 4;
            Vector3[] vertices = new Vector3[segments * verticesPerSegment];
            int[] triangles = new int[segments * 12];
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                float nextAngle = (i + 1) * Mathf.PI * 2f / segments;
                int v = i * verticesPerSegment;
                vertices[v] = new Vector3(Mathf.Cos(angle) * 0.85f, 0f, Mathf.Sin(angle) * 0.85f);
                vertices[v + 1] = new Vector3(Mathf.Cos(angle) * 0.64f, 0f, Mathf.Sin(angle) * 0.64f);
                vertices[v + 2] = new Vector3(Mathf.Cos(nextAngle) * 0.85f, 0f, Mathf.Sin(nextAngle) * 0.85f);
                vertices[v + 3] = new Vector3(Mathf.Cos(nextAngle) * 0.64f, 0f, Mathf.Sin(nextAngle) * 0.64f);
                int t = i * 12;
                triangles[t] = v; triangles[t + 1] = v + 1; triangles[t + 2] = v + 2;
                triangles[t + 3] = v + 2; triangles[t + 4] = v + 1; triangles[t + 5] = v + 3;
                triangles[t + 6] = v + 2; triangles[t + 7] = v + 1; triangles[t + 8] = v;
                triangles[t + 9] = v + 3; triangles[t + 10] = v + 1; triangles[t + 11] = v + 2;
            }
            _effectRingMesh = new Mesh { name = "CardEffectRing" };
            _effectRingMesh.vertices = vertices;
            _effectRingMesh.triangles = triangles;
            _effectRingMesh.RecalculateNormals();
            _effectRingMesh.RecalculateBounds();
            return _effectRingMesh;
        }

        private GameObject CreateEffectSphere(Transform parent, string name, Vector3 position, float size, Color color)
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = name;
            sphere.transform.SetParent(parent, false);
            sphere.transform.position = position;
            sphere.transform.localScale = Vector3.one * size;
            sphere.GetComponent<Renderer>().sharedMaterial = GetMaterial("EffectSphere_" + color, color, 0.1f);
            Collider collider = sphere.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            return sphere;
        }

        public void RenderPlayers(CatPlayerSnapshot[] players)
        {
            if (_playersRoot == null) return;
            for (int i = _playersRoot.childCount - 1; i >= 0; i--)
                Destroy(_playersRoot.GetChild(i).gameObject);
            if (players == null) return;

            float[] rotations = { 0f, 90f, 180f, -90f };
            for (int i = 0; i < players.Length && i < SeatPositions.Length; i++)
            {
                CatPlayerSnapshot player = players[i];
                CreateCatSeat(player, i, SeatPositions[i], rotations[i]);
            }
        }

        private void BuildLighting()
        {
            GameObject key = new GameObject("CatGameKeyLight");
            key.transform.SetParent(_stage, false);
            key.transform.rotation = Quaternion.Euler(48f, -28f, 0f);
            Light light = key.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.25f;
            light.color = new Color(1f, 0.88f, 0.72f);
            light.shadows = LightShadows.Soft;

            GameObject fill = new GameObject("CatGameTableFill");
            fill.transform.SetParent(_stage, false);
            fill.transform.position = new Vector3(-2f, 7f, -1f);
            Light fillLight = fill.AddComponent<Light>();
            fillLight.type = LightType.Point;
            fillLight.range = 18f;
            fillLight.intensity = 1.4f;
            fillLight.color = new Color(0.69f, 0.87f, 1f);
        }

        private void BuildTable()
        {
            CreateBox("WalnutTableBase", _stage, new Vector3(0f, -0.02f, 0f),
                new Vector3(13.3f, 0.82f, 9.4f), new Color(0.25f, 0.105f, 0.065f), 0.22f);
            CreateBox("GreenFelt", _stage, new Vector3(0f, 0.405f, 0f),
                new Vector3(12.75f, 0.075f, 8.86f), new Color(0.045f, 0.24f, 0.175f), 0.08f);

            Color gold = new Color(0.72f, 0.48f, 0.22f);
            CreateBox("TrimFront", _stage, new Vector3(0f, 0.45f, -4.34f), new Vector3(12.6f, 0.045f, 0.055f), gold, 0.55f);
            CreateBox("TrimBack", _stage, new Vector3(0f, 0.45f, 4.34f), new Vector3(12.6f, 0.045f, 0.055f), gold, 0.55f);
            CreateBox("TrimLeft", _stage, new Vector3(-6.27f, 0.45f, 0f), new Vector3(0.055f, 0.045f, 8.6f), gold, 0.55f);
            CreateBox("TrimRight", _stage, new Vector3(6.27f, 0.45f, 0f), new Vector3(0.055f, 0.045f, 8.6f), gold, 0.55f);

            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                CreateBox("TableLeg", _stage, new Vector3(x * 5.45f, -0.78f, z * 3.75f),
                    new Vector3(0.82f, 2.05f, 0.82f), new Color(0.19f, 0.075f, 0.05f), 0.18f);
                CreateBox("Foot", _stage, new Vector3(x * 5.45f, -1.79f, z * 3.75f),
                    new Vector3(1.05f, 0.12f, 1.05f), new Color(0.13f, 0.055f, 0.04f), 0.2f);
            }

            CreateCylinder("TableCenterInlay", _stage, new Vector3(0f, 0.453f, 0f),
                new Vector3(2.5f, 0.018f, 2.5f), new Color(0.82f, 0.64f, 0.34f), 0.45f);
            CreateCylinder("TableCenterFelt", _stage, new Vector3(0f, 0.47f, 0f),
                new Vector3(2.38f, 0.018f, 2.38f), new Color(0.055f, 0.26f, 0.18f), 0.12f);
        }

        private void BuildCardPiles()
        {
            Transform deck = new GameObject("DrawDeck3D").transform;
            deck.SetParent(_stage, false);
            Vector3 deckPosition = new Vector3(-1.55f, TableTopY + 0.035f, 0.08f);
            _drawDeckPosition = deckPosition;
            _drawDeckCards.Clear();
            for (int i = 0; i < 5; i++)
            {
                GameObject card = CreateCardBody(deck, "DeckCard_" + i,
                    deckPosition + new Vector3(-i * 0.012f, i * 0.035f, i * -0.012f),
                    Quaternion.Euler(0f, i * 1.4f, 0f));
                _drawDeckCards.Add(card.transform);
                if (i == 4) AddCardFace(card.transform, "CardBackFace", "card_back", true);
            }

            Transform discard = new GameObject("DiscardCard3D").transform;
            discard.SetParent(_stage, false);
            GameObject discardCard = CreateCardBody(discard, "TopDiscard3D",
                new Vector3(1.45f, TableTopY + 0.035f, 0.08f), Quaternion.Euler(0f, -8f, 0f));
            _discardTransform = discardCard.transform;
            _discardBasePosition = _discardTransform.localPosition;
            _discardBaseRotation = _discardTransform.localRotation;
            _discardFace = AddCardFace(discardCard.transform, "TopDiscardFace", "card_back", true);

            CreateWorldLabel("DrawStackLabel", "RÚT", new Vector3(-1.55f, 0.72f, 1.0f), 0.04f);
            CreateWorldLabel("DiscardStackLabel", "BỎ", new Vector3(1.45f, 0.72f, 1.0f), 0.04f);
        }

        private GameObject CreateCardBody(Transform parent, string name, Vector3 position, Quaternion rotation)
        {
            GameObject card = GameObject.CreatePrimitive(PrimitiveType.Cube);
            card.name = name;
            card.transform.SetParent(parent, false);
            card.transform.position = position;
            card.transform.rotation = rotation;
            card.transform.localScale = new Vector3(1.02f, 0.045f, 1.55f);
            card.GetComponent<Renderer>().sharedMaterial = GetMaterial("CardPaper", new Color(0.91f, 0.84f, 0.68f), 0.24f);
            Collider collider = card.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            return card;
        }

        private MeshRenderer AddCardFace(Transform parent, string name, string artName, bool fullCard)
        {
            GameObject face = GameObject.CreatePrimitive(PrimitiveType.Quad);
            face.name = name;
            face.transform.SetParent(parent, false);
            face.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            face.transform.localPosition = new Vector3(0f, 0.024f, 0f);
            face.transform.localScale = fullCard ? new Vector3(0.96f, 1.48f, 1f) : new Vector3(0.94f, 0.94f, 1f);
            Collider collider = face.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            MeshRenderer renderer = face.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = GetTextureMaterial("CardFace_" + artName, "CatArt/" + artName);
            return renderer;
        }

        private void CreateCatSeat(CatPlayerSnapshot player, int seat, Vector3 position, float yaw)
        {
            Transform root = new GameObject("CatSeat_" + seat + "_" + player.DisplayName).transform;
            root.SetParent(_playersRoot, false);
            root.position = position;
            root.rotation = Quaternion.Euler(0f, yaw, 0f);

            Color fur = CharacterColor(player.CharacterId);
            Color furShade = Color.Lerp(fur, Color.black, 0.28f);
            Color accent = CharacterAccent(player.CharacterId);
            float scale = seat == 0 ? 0.74f : 0.68f;

            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "TurnIndicator";
            ring.transform.SetParent(root, false);
            ring.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            ring.transform.localScale = new Vector3(1.5f, 0.018f, 1.05f);
            ring.GetComponent<Renderer>().sharedMaterial = GetMaterial("Seat_" + seat,
                player.IsEliminated ? new Color(0.24f, 0.18f, 0.19f) :
                (player.HasShield ? new Color(0.22f, 0.94f, 0.83f) :
                (player.IsCurrentTurn ? new Color(1f, 0.67f, 0.23f) : new Color(0.34f, 0.47f, 0.39f))), 0.35f);

            CreateSphere(root, "CatBody", new Vector3(0f, 0.58f * scale, 0f),
                new Vector3(0.84f, 1.0f, 0.67f) * scale, furShade);
            CreateSphere(root, "CatChest", new Vector3(0f, 0.69f * scale, 0.31f * scale),
                new Vector3(0.55f, 0.68f, 0.18f) * scale, new Color(0.93f, 0.83f, 0.69f));
            CreateSphere(root, "CatHead", new Vector3(0f, 1.45f * scale, 0.06f),
                new Vector3(1.05f, 0.92f, 0.82f) * scale, fur);
            CreateCone(root, "LeftEar", new Vector3(-0.35f * scale, 2.05f * scale, 0.04f),
                new Vector3(0.34f * scale, 0.68f * scale, 0.34f * scale), fur);
            CreateCone(root, "RightEar", new Vector3(0.35f * scale, 2.05f * scale, 0.04f),
                new Vector3(0.34f * scale, 0.68f * scale, 0.34f * scale), fur);
            CreateCone(root, "LeftEarInner", new Vector3(-0.35f * scale, 2.13f * scale, 0.12f * scale),
                new Vector3(0.15f * scale, 0.42f * scale, 0.12f * scale), new Color(0.88f, 0.48f, 0.50f));
            CreateCone(root, "RightEarInner", new Vector3(0.35f * scale, 2.13f * scale, 0.12f * scale),
                new Vector3(0.15f * scale, 0.42f * scale, 0.12f * scale), new Color(0.88f, 0.48f, 0.50f));

            CreateSphere(root, "LeftEye", new Vector3(-0.23f * scale, 1.51f * scale, 0.43f * scale),
                new Vector3(0.14f, 0.20f, 0.075f) * scale, new Color(0.97f, 0.81f, 0.38f));
            CreateSphere(root, "RightEye", new Vector3(0.23f * scale, 1.51f * scale, 0.43f * scale),
                new Vector3(0.14f, 0.20f, 0.075f) * scale, new Color(0.97f, 0.81f, 0.38f));
            CreateSphere(root, "Nose", new Vector3(0f, 1.32f * scale, 0.49f * scale),
                new Vector3(0.13f, 0.095f, 0.08f) * scale, new Color(0.78f, 0.35f, 0.42f));
            CreateSphere(root, "Collar", new Vector3(0f, 0.98f * scale, 0.05f),
                new Vector3(0.56f, 0.15f, 0.48f) * scale, accent);

            string playerLabel = player.DisplayName + (player.IsBot ? " · AI" : "") +
                (player.IsEliminated ? " · BỊ LOẠI" : string.Empty);
            TextMesh name = CreateWorldLabel("PlayerLabel", playerLabel,
                position + new Vector3(0f, 2.82f * scale, 0f), 0.035f);
            name.transform.SetParent(root, true);
            name.transform.localPosition = new Vector3(0f, 2.82f * scale, 0f);
            if (_camera != null)
                name.transform.LookAt(_camera.transform.position);
            TextMesh cardCount = CreateWorldLabel("CardCountLabel", "BÀI: " + player.TotalCardCount,
                position + new Vector3(0f, 2.34f * scale, 0f), 0.03f);
            cardCount.color = new Color(0.79f, 0.91f, 1f);
            cardCount.transform.SetParent(root, true);
            cardCount.transform.localPosition = new Vector3(0f, 2.34f * scale, 0f);
            if (_camera != null)
                cardCount.transform.LookAt(_camera.transform.position);
        }

        private void CreateBox(string name, Transform parent, Vector3 position, Vector3 scale, Color color, float smoothness)
        {
            GameObject item = GameObject.CreatePrimitive(PrimitiveType.Cube);
            item.name = name;
            item.transform.SetParent(parent, false);
            item.transform.localPosition = position;
            item.transform.localScale = scale;
            item.GetComponent<Renderer>().sharedMaterial = GetMaterial(name + color, color, smoothness);
        }

        private void CreateCylinder(string name, Transform parent, Vector3 position, Vector3 scale, Color color, float smoothness)
        {
            GameObject item = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            item.name = name;
            item.transform.SetParent(parent, false);
            item.transform.localPosition = position;
            item.transform.localScale = scale;
            item.GetComponent<Renderer>().sharedMaterial = GetMaterial(name + color, color, smoothness);
        }

        private void CreateSphere(Transform parent, string name, Vector3 position, Vector3 scale, Color color)
        {
            GameObject item = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            item.name = name;
            item.transform.SetParent(parent, false);
            item.transform.localPosition = position;
            item.transform.localScale = scale;
            item.GetComponent<Renderer>().sharedMaterial = GetMaterial(name + color, color, 0.24f);
            Collider collider = item.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
        }

        private void CreateCone(Transform parent, string name, Vector3 position, Vector3 scale, Color color)
        {
            GameObject item = new GameObject(name);
            item.transform.SetParent(parent, false);
            item.transform.localPosition = position;
            item.transform.localScale = scale;
            MeshFilter filter = item.AddComponent<MeshFilter>();
            filter.sharedMesh = ConeMesh();
            item.AddComponent<MeshRenderer>().sharedMaterial = GetMaterial(name + color, color, 0.24f);
        }

        private Mesh ConeMesh()
        {
            const int sides = 14;
            Vector3[] vertices = new Vector3[sides + 2];
            int[] triangles = new int[sides * 6];
            vertices[0] = new Vector3(0f, 1f, 0f);
            vertices[1] = Vector3.zero;
            for (int i = 0; i < sides; i++)
            {
                float angle = (i / (float)sides) * Mathf.PI * 2f;
                vertices[i + 2] = new Vector3(Mathf.Cos(angle) * 0.5f, 0f, Mathf.Sin(angle) * 0.5f);
            }
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                int t = i * 6;
                triangles[t] = 0;
                triangles[t + 1] = i + 2;
                triangles[t + 2] = next + 2;
                triangles[t + 3] = 1;
                triangles[t + 4] = next + 2;
                triangles[t + 5] = i + 2;
            }
            Mesh mesh = new Mesh { name = "CatEarCone" };
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private TextMesh CreateWorldLabel(string name, string value, Vector3 position, float characterSize)
        {
            GameObject label = new GameObject(name);
            label.transform.SetParent(_stage, false);
            label.transform.position = position;
            TextMesh text = label.AddComponent<TextMesh>();
            text.text = value;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 40;
            text.characterSize = characterSize;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontStyle = FontStyle.Bold;
            text.color = new Color(1f, 0.91f, 0.70f);
            return text;
        }

        private Material GetMaterial(string key, Color color, float smoothness)
        {
            if (_materials.TryGetValue(key, out Material material)) return material;
            material = new Material(_litShader) { color = color };
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            _materials[key] = material;
            return material;
        }

        private Material GetTextureMaterial(string key, string resourcePath)
        {
            if (_materials.TryGetValue(key, out Material material)) return material;
            Sprite sprite = Resources.Load<Sprite>(resourcePath);
            Texture texture = sprite != null ? sprite.texture : Texture2D.whiteTexture;
            material = new Material(_unlitShader);
            material.mainTexture = texture;
            _materials[key] = material;
            return material;
        }

        private static string CardArtName(ExplodingKittensEffect effect)
        {
            switch (effect)
            {
                case ExplodingKittensEffect.Attack: return "card_attack";
                case ExplodingKittensEffect.Skip: return "card_skip";
                case ExplodingKittensEffect.Shuffle: return "card_shuffle";
                case ExplodingKittensEffect.SeeFuture: return "card_see_future";
                case ExplodingKittensEffect.Favor: return "card_favor";
                case ExplodingKittensEffect.SwapPaws: return "card_swap_paws";
                case ExplodingKittensEffect.ExplodingCat: return "card_exploding_cat";
                case ExplodingKittensEffect.Defuse: return "card_defuse";
                case ExplodingKittensEffect.CounterAttack: return "card_attack";
                case ExplodingKittensEffect.ElectricShock: return "card_attack";
                case ExplodingKittensEffect.SmokeBomb: return "card_shuffle";
                case ExplodingKittensEffect.FurBomb: return "card_exploding_cat";
                case ExplodingKittensEffect.ChooseDraw: return "card_see_future";
                case ExplodingKittensEffect.SwapHands: return "card_swap_paws";
                case ExplodingKittensEffect.ShedFur: return "card_attack";
                case ExplodingKittensEffect.Scavenge: return "card_see_future";
                case ExplodingKittensEffect.PawSwipe: return "card_defuse";
                case ExplodingKittensEffect.FurStorm: return "card_shuffle";
                case ExplodingKittensEffect.SnackTime: return "card_favor";
                case ExplodingKittensEffect.Reverse: return "card_shuffle";
                case ExplodingKittensEffect.Shield: return "card_defuse";
                case ExplodingKittensEffect.StealTwo: return "card_favor";
                case ExplodingKittensEffect.PassAround: return "card_swap_paws";
                default: return "card_back";
            }
        }

        private static string CardArtName(ExplodingKittensCard card)
        {
            if (card == null) return "card_back";
            return card.Effect == ExplodingKittensEffect.ColorCard
                ? ColorCardArt(Mathf.Clamp(card.ColorId, 0, 3))
                : CardArtName(card.Effect);
        }

        private static Color CharacterColor(int id)
        {
            switch (id)
            {
                case 1: return new Color(0.18f, 0.20f, 0.30f);
                case 2: return new Color(0.88f, 0.67f, 0.42f);
                case 3: return new Color(0.77f, 0.82f, 0.81f);
                case 4: return new Color(0.27f, 0.24f, 0.37f);
                case 5: return new Color(0.67f, 0.69f, 0.76f);
                default: return new Color(0.89f, 0.48f, 0.22f);
            }
        }

        private static Color CharacterAccent(int id)
        {
            switch (id)
            {
                case 1: return new Color(0.72f, 0.17f, 0.23f);
                case 2: return new Color(0.70f, 0.43f, 0.25f);
                case 3: return new Color(0.28f, 0.63f, 0.75f);
                case 4: return new Color(0.49f, 0.31f, 0.72f);
                case 5: return new Color(0.37f, 0.42f, 0.73f);
                default: return new Color(0.27f, 0.63f, 0.43f);
            }
        }
    }
}
