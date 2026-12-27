using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TikTokBattleChaos.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>
    /// Full v2.0 playable UI + 3D Table View for "Ghế Tên Lửa — 12 Con Giáp".
    /// Supports Offline AI, Online Unity Relay rooms, Direct LAN IP rooms, Room Chat, optional Vivox Voice,
    /// per-player seat-rotated 3D camera perspective, sequential 22-card + cinematic animation queue,
    /// and all interactive popups (Priority Cancel/Counter Reaction Window, Fire Defuse, 3 Steal tiers, 3 Peek tiers).
    /// </summary>
    public sealed class GheTenLuaGameView : MonoBehaviour
    {
        private static readonly Vector3[] SeatPositions =
        {
            new Vector3(0f, 0f, -4.85f),  // Visual Slot 0: Local player (bottom-front — chest POV camera mounted right in front!)
            new Vector3(-3.95f, 0f, 0.45f), // Visual Slot 1: Left opponent
            new Vector3(0f, 0f, 3.45f),   // Visual Slot 2: Top (across table)
            new Vector3(3.95f, 0f, 0.45f) // Visual Slot 3: Right opponent
        };
        private static readonly float[] SeatYaws = { 0f, 108f, 180f, -108f };
        private static readonly Vector3 DeckPos = new Vector3(-1.35f, 0.90f, -0.1f);
        private static readonly Vector3 DiscardPos = new Vector3(1.35f, 0.90f, -0.1f);

        private RocketOnlineSession _session;
        private ZodiacCharacter3DBuilder _charBuilder;
        private RocketCardVfx3D _cardVfx;
        private RocketLaunchCinematic _cinematic;
        private RocketAudioManager _audio;
        private Camera _camera;
        private Shader _litShader;

        // Live snapshots from RocketOnlineSession (identical for Offline & Online!)
        private RocketPublicSnapshot _pub;
        private RocketPrivateSnapshot _priv;

        // 3D Stage references
        private Transform _stageRoot;
        private Transform _chairsRoot;
        private readonly Dictionary<int, RocketChair3D> _chairsByPlayerId = new Dictionary<int, RocketChair3D>();
        private readonly List<GameObject> _floorRings = new List<GameObject>();
        private readonly List<Material> _stageMaterials = new List<Material>();
        private TextMesh _deckLabel;

        // Sequential animation queue
        private readonly Queue<RocketAnimEvent> _animQueue = new Queue<RocketAnimEvent>();
        private int _lastQueuedEventSeq;
        private bool _isBusyAnimating;
        private float _busyTimer;
        private float _localReactionCountdown;

        // UI Panels
        private Canvas _canvas;
        private GameObject _homePanel;
        private GameObject _lobbyPanel;
        private GameObject _showcasePanel;
        private GameObject _gamePanel;
        private GameObject _winnerPanel;

        // Animation Showcase Studio state
        private bool _inShowcaseMode;
        private int _showcaseCamSeatIndex;
        private Text _showcaseStatusText;
        private Text _showcaseCamBtnText;
        private Coroutine _showcaseAutoPlayRoutine;

        // Home UI
        private InputField _nameInput;
        private InputField _roomCodeInput;
        private Text _selectedZodiacDesc;
        private Text _homeStatusText;
        private readonly List<Button> _zodiacButtons = new List<Button>();
        private int _selectedZodiacId = 3; // Default Mão (Mèo)
        private int _lastOfflineBotCount = 3;

        // Online Lobby UI
        private Text _lobbyCodeText;
        private Text _lobbyStatusText;
        private Text _lobbyVoiceText;
        private RectTransform _lobbySlotsRoot;
        private Button _lobbyAddBotBtn;
        private Button _lobbyStartBtn;
        private Text _lobbyChatLog;
        private InputField _lobbyChatInput;
        private readonly List<string> _chatLines = new List<string>();

        // Gameplay HUD UI
        private Text _topInfoText;
        private Text _turnBadgeText;
        private Text _statusBanner;
        private Text _soundToggleText;
        private Text _micToggleText;
        private RectTransform _handContent;
        private Button _drawButton;
        private Text _drawButtonText;
        private readonly Text[] _opponentPills = new Text[3];
        private GameObject _ingameChatPanel;
        private Text _ingameChatLog;
        private InputField _ingameChatInput;

        // Interactive Popups (v2.0)
        private GameObject _reactionBanner;
        private Text _reactionBannerText;
        private Button _reactCancelBtn;
        private Text _reactCancelBtnText;
        private Button _reactCounterBtn;
        private Text _reactCounterBtnText;

        private GameObject _firePromptPanel;
        private Text _firePromptText;
        private Button _fireUseDefuseBtn;
        private Text _fireTakeFuseBtnText;

        private GameObject _targetPickerPanel;
        private Text _targetPickerTitle;
        private RectTransform _targetButtonList;
        private int _pendingTargetCardId = -1;

        private GameObject _choicePopupPanel;
        private Text _choicePopupTitle;
        private Text _choicePopupSubtitle;
        private RectTransform _choicePopupGrid;
        private GameObject _choicePopupFooter;
        private Button _choiceConfirmBtn;
        private Text _choiceConfirmBtnText;

        private GameObject _winnerPlayAgainBtnObj;
        private Text _winnerTitleText;

        // Local working order for Ông Bụt (Tiết lộ cơ duyên)
        private int[] _butOrderIds = Array.Empty<int>();
        private int _lastButSignature = -1;
        private bool _initialized;

        public RocketOnlineSession Session => _session;
        public RocketChairGameEngine HostEngine => _session != null ? _session.HostEngine : null;
        public RocketChair3D GetChair(int playerId) => _chairsByPlayerId.TryGetValue(playerId, out var c) ? c : null;
        public RocketCardVfx3D CardVfx => _cardVfx;
        public Transform StageRoot => _stageRoot;
        public int LocalPlayerId => _session != null ? _session.LocalPlayerId : 0;

        private void Start()
        {
            InitializeAll();
            ShowHome();
        }

        public void InitializeAll()
        {
            if (_initialized) return;
            _initialized = true;

            _charBuilder = new ZodiacCharacter3DBuilder();
            _litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            SetupCamera();
            SetupLighting();
            Build3DArena();

            _audio = gameObject.GetComponent<RocketAudioManager>() ?? gameObject.AddComponent<RocketAudioManager>();
            _audio.EnsureSources();

            _cardVfx = gameObject.GetComponent<RocketCardVfx3D>() ?? gameObject.AddComponent<RocketCardVfx3D>();
            _cardVfx.EnsureInit();

            _cinematic = gameObject.GetComponent<RocketLaunchCinematic>() ?? gameObject.AddComponent<RocketLaunchCinematic>();
            _cinematic.Initialize(_camera, _audio);

            _session = gameObject.GetComponent<RocketOnlineSession>() ?? gameObject.AddComponent<RocketOnlineSession>();
            _session.EnsureInitialized();
            _session.PublicSnapshotReceived += OnPublicSnapshot;
            _session.PrivateSnapshotReceived += OnPrivateSnapshot;
            _session.StatusChanged += OnSessionStatus;
            _session.ChatReceived += OnChatReceived;
            _session.VoiceChanged += OnVoiceChanged;

            EnsureEventSystem();
            BuildUI();
        }

        private void Update()
        {
            if (!_initialized || !UnityEngine.Application.isPlaying) return;

            // Smooth local ReactionWindow timer display
            if (_pub != null && (RocketInteractionKind)_pub.InteractionKind == RocketInteractionKind.ReactionWindow && _localReactionCountdown > 0f)
            {
                _localReactionCountdown = Mathf.Max(0f, _localReactionCountdown - Time.deltaTime);
                UpdateReactionBannerCaption();
            }

            // Safety watchdog so animations/cinematics can never freeze turns
            if (_isBusyAnimating)
            {
                _busyTimer += Time.deltaTime;
                bool active = (_cardVfx != null && _cardVfx.IsPlaying) || (_cinematic != null && _cinematic.IsPlaying);
                if (!active || _busyTimer > 16.0f)
                {
                    if (_busyTimer > 16.0f)
                    {
                        Debug.LogWarning("[GheTenLua] Animation watchdog recovered stuck VFX/cinematic.");
                        if (_cardVfx != null) _cardVfx.ClearVfx();
                        if (_cinematic != null) _cinematic.Stop();
                    }
                    _isBusyAnimating = false;
                    _busyTimer = 0f;
                    SyncAfterAnimStep();
                }
            }

            if (_session != null)
                _session.PauseHostBots = _isBusyAnimating || _animQueue.Count > 0;

            if (_inShowcaseMode) return;

            if (!_isBusyAnimating && _animQueue.Count > 0 && _pub != null && (RocketGamePhase)_pub.Phase != RocketGamePhase.Lobby)
            {
                RocketAnimEvent nextEv = _animQueue.Dequeue();
                PlayQueuedEvent(nextEv);
            }
        }

        // ============================================================
        // PUBLIC CONTROLS & PREVIEW HOOKS
        // ============================================================
        public void ShowHome()
        {
            StopAllCoroutines();
            _showcaseAutoPlayRoutine = null;
            _inShowcaseMode = false;
            _animQueue.Clear();
            _lastQueuedEventSeq = 0;
            _isBusyAnimating = false;
            _busyTimer = 0f;
            if (_cinematic != null) _cinematic.Stop();
            if (_cardVfx != null) _cardVfx.ClearVfx();
            if (_session != null && _session.IsConnected) _session.LeaveRoom();

            _homePanel.SetActive(true);
            _lobbyPanel.SetActive(false);
            if (_showcasePanel != null) _showcasePanel.SetActive(false);
            _gamePanel.SetActive(false);
            _winnerPanel.SetActive(false);
            HideAllPopups();
            BuildHomePreviewChairs();
        }

        public void ShowAnimationShowcase()
        {
            StopAllCoroutines();
            _showcaseAutoPlayRoutine = null;
            _animQueue.Clear();
            _isBusyAnimating = false;
            _busyTimer = 0f;
            if (_cinematic != null) _cinematic.Stop();
            if (_cardVfx != null) _cardVfx.ClearVfx();
            if (_session != null && _session.IsConnected) _session.LeaveRoom();

            _inShowcaseMode = true;
            _showcaseCamSeatIndex = 0;
            _homePanel.SetActive(false);
            _lobbyPanel.SetActive(false);
            _gamePanel.SetActive(false);
            _winnerPanel.SetActive(false);
            HideAllPopups();
            if (_showcasePanel != null) _showcasePanel.SetActive(true);
            SetupShowcaseStage();
            ApplyShowcaseCamera();
            if (_showcaseStatusText != null)
                _showcaseStatusText.text = "Bấm bất kỳ lá bài nào bên dưới để xem trực tiếp hoạt ảnh 3D + âm thanh YouTube ghép chi tiết!";
        }

        public void StartOfflineMatch(string playerName, int zodiacId, int botCount = 3, int? seed = null)
        {
            StopAllCoroutines();
            _animQueue.Clear();
            _lastQueuedEventSeq = 0;
            _isBusyAnimating = false;
            _busyTimer = 0f;
            if (_cinematic != null) _cinematic.Stop();
            if (_cardVfx != null) _cardVfx.ClearVfx();

            _selectedZodiacId = ZodiacCharacterCatalog.Normalize(zodiacId);
            _lastOfflineBotCount = Mathf.Clamp(botCount, 1, 3);
            _session.StartOfflineWithAI(playerName, _selectedZodiacId, _lastOfflineBotCount, seed);
            ResetGameplayCamera();
        }

        public void RefreshFromHostPublic()
        {
            if (_session != null) _session.BroadcastAll();
        }

        public void ShowWinnerForPreview(string winnerName, int winnerZodiacId)
        {
            if (_cardVfx != null) _cardVfx.ClearVfx();
            if (_audio != null && UnityEngine.Application.isPlaying) _audio.PlayWin();
            _homePanel.SetActive(false);
            _lobbyPanel.SetActive(false);
            _gamePanel.SetActive(false);
            HideAllPopups();
            _winnerPanel.SetActive(true);
            _winnerTitleText.text = $"🏆 {winnerName.ToUpperInvariant()} CHIẾN THẮNG!\n({ZodiacCharacterCatalog.AnimalLabel(winnerZodiacId)})";
            if (_winnerPlayAgainBtnObj != null)
                _winnerPlayAgainBtnObj.SetActive(_session == null || _session.IsHost || _session.IsOffline);
        }

        // ============================================================
        // SESSION SNAPSHOT HANDLERS
        // ============================================================
        private void OnPublicSnapshot(RocketPublicSnapshot pub)
        {
            if (pub == null) return;
            _pub = pub;
            _localReactionCountdown = pub.ReactionSecondsLeft;

            // Detect fresh match or reset sequence IDs
            if (pub.RecentEvents == null || pub.RecentEvents.Length == 0)
            {
                _lastQueuedEventSeq = 0;
            }
            else
            {
                int maxSeq = pub.RecentEvents[pub.RecentEvents.Length - 1].SeqId;
                if (maxSeq < _lastQueuedEventSeq)
                {
                    _lastQueuedEventSeq = 0;
                    _animQueue.Clear();
                }

                if (UnityEngine.Application.isPlaying)
                {
                    foreach (RocketAnimEvent ev in pub.RecentEvents)
                    {
                        if (ev.SeqId > _lastQueuedEventSeq)
                        {
                            _lastQueuedEventSeq = ev.SeqId;
                            _animQueue.Enqueue(ev);
                        }
                    }
                }
            }

            RocketGamePhase phase = (RocketGamePhase)pub.Phase;
            if (phase == RocketGamePhase.Lobby)
            {
                if (_session != null && _session.IsConnected && !_session.IsOffline)
                {
                    _homePanel.SetActive(false);
                    _lobbyPanel.SetActive(true);
                    _gamePanel.SetActive(false);
                    _winnerPanel.SetActive(false);
                    HideAllPopups();
                    RefreshLobbyUI();
                    RebuildChairsFromSnapshot();
                }
                return;
            }

            bool enteringGame = !_gamePanel.activeSelf && phase == RocketGamePhase.Playing;
            _homePanel.SetActive(false);
            _lobbyPanel.SetActive(false);

            if (phase == RocketGamePhase.Finished && !_isBusyAnimating && _animQueue.Count == 0)
            {
                RebuildChairsFromSnapshot();
                ShowWinnerForPreview(pub.WinnerName, pub.WinnerZodiacId);
                return;
            }

            if (enteringGame) ResetGameplayCamera();

            if (!_isBusyAnimating)
            {
                _gamePanel.SetActive(true);
                _winnerPanel.SetActive(false);
                RebuildChairsFromSnapshot();
            }
            RefreshGameplayUI();
        }

        private void OnPrivateSnapshot(RocketPrivateSnapshot priv)
        {
            bool playerChanged = _priv == null || (priv != null && _priv.PlayerId != priv.PlayerId);
            _priv = priv;
            if (_pub != null && (RocketGamePhase)_pub.Phase == RocketGamePhase.Playing)
            {
                if (playerChanged && !_isBusyAnimating) RebuildChairsFromSnapshot();
                RefreshGameplayUI();
            }
        }

        private void OnSessionStatus(string msg)
        {
            if (_homeStatusText != null) _homeStatusText.text = msg;
            if (_lobbyStatusText != null) _lobbyStatusText.text = msg;
            if (_statusBanner != null && _gamePanel != null && _gamePanel.activeSelf) _statusBanner.text = msg;
        }

        private void OnChatReceived(RocketChatMessage msg)
        {
            if (msg == null) return;
            _chatLines.Add($"<b>[{ZodiacCharacterCatalog.AnimalLabel(msg.ZodiacId)}] {msg.SenderName}:</b> {msg.Text}");
            if (_chatLines.Count > 14) _chatLines.RemoveAt(0);
            string combined = string.Join("\n", _chatLines);
            if (_lobbyChatLog != null) _lobbyChatLog.text = combined;
            if (_ingameChatLog != null) _ingameChatLog.text = combined;
        }

        private void OnVoiceChanged(bool micOn, string status)
        {
            if (_lobbyVoiceText != null) _lobbyVoiceText.text = status;
            if (_micToggleText != null) _micToggleText.text = micOn ? "MIC: BẬT" : "MIC: TẮT";
        }

        // ============================================================
        // SEQUENTIAL EVENT & CINEMATIC PLAYBACK
        // ============================================================
        private void PlayQueuedEvent(RocketAnimEvent ev)
        {
            RocketAnimEventKind kind = (RocketAnimEventKind)ev.Kind;
            if (kind == RocketAnimEventKind.NormalLaunch || kind == RocketAnimEventKind.OilFireLaunch)
            {
                StartCoroutine(PlayLaunchCinematicRoutine(ev, isParachute: false));
                return;
            }
            if (kind == RocketAnimEventKind.ParachuteRescue)
            {
                StartCoroutine(PlayLaunchCinematicRoutine(ev, isParachute: true));
                return;
            }

            _isBusyAnimating = true;
            _busyTimer = 0f;
            HideAllPopups();
            if (_statusBanner != null && !string.IsNullOrEmpty(ev.Summary))
                _statusBanner.text = ev.Summary;

            RocketChair3D actor = GetChair(ev.ActorId);
            RocketChair3D target = GetChair(ev.TargetId);
            RocketChair3D[] extras = (ev.ExtraTargetIds ?? Array.Empty<int>())
                .Select(GetChair).Where(c => c != null).ToArray();

            _cardVfx.PlayEvent(ev, actor, target, extras, _camera, DeckPos, _audio, () =>
            {
                _isBusyAnimating = false;
                _busyTimer = 0f;
                SyncAfterAnimStep();
            }, _stageRoot);
        }

        private IEnumerator PlayLaunchCinematicRoutine(RocketAnimEvent ev, bool isParachute)
        {
            _isBusyAnimating = true;
            _busyTimer = 0f;
            _gamePanel.SetActive(false);
            HideAllPopups();

            // Guarantee victim chair mesh exists at its rotated visual seat before liftoff!
            if (!_chairsByPlayerId.TryGetValue(ev.ActorId, out RocketChair3D victim) || victim == null)
            {
                int vSlot = VisualSeatForSeatSlot(ev.VictimSeatSlot >= 0 ? ev.VictimSeatSlot : 0);
                GameObject go = new GameObject("VictimCinematicChair");
                go.transform.SetParent(_chairsRoot, false);
                go.transform.position = SeatPositions[vSlot];
                go.transform.rotation = Quaternion.Euler(0f, SeatYaws[vSlot], 0f);
                victim = go.AddComponent<RocketChair3D>();
                victim.Build(ev.VictimZodiacId >= 0 ? ev.VictimZodiacId : 0, RocketChairState.BurningFuse1, _charBuilder);
                _chairsByPlayerId[ev.ActorId] = victim;
            }

            RocketChair3D[] survivors = _chairsByPlayerId.Where(kv => kv.Key != ev.ActorId).Select(kv => kv.Value).ToArray();
            RocketChair3D watcher = survivors.FirstOrDefault();

            if (isParachute)
            {
                yield return _cinematic.PlayParachuteRescue(victim, victim.transform.position, watcher, survivors);
            }
            else
            {
                bool isOilCombo = (RocketAnimEventKind)ev.Kind == RocketAnimEventKind.OilFireLaunch;
                yield return _cinematic.Play(victim, victim.transform.position, watcher, survivors,
                    isOilCombo: isOilCombo, isOilAndPersonFire: ev.IsOilAndPersonFire);
            }

            _isBusyAnimating = false;
            _busyTimer = 0f;
            SyncAfterAnimStep();
        }

        private void SyncAfterAnimStep()
        {
            if (_inShowcaseMode)
            {
                ApplyShowcaseCamera();
                SetupShowcaseStage();
                if (_showcasePanel != null) _showcasePanel.SetActive(true);
                return;
            }
            if (_pub == null) return;
            ResetGameplayCamera();
            RebuildChairsFromSnapshot();
            if ((RocketGamePhase)_pub.Phase == RocketGamePhase.Finished && _animQueue.Count == 0)
            {
                ShowWinnerForPreview(_pub.WinnerName, _pub.WinnerZodiacId);
            }
            else
            {
                _gamePanel.SetActive(true);
                RefreshGameplayUI();
            }
        }

        // ============================================================
        // 3D ARENA & PER-PLAYER ROTATED SEAT PERSPECTIVE
        // ============================================================
        private int VisualSeatForSeatSlot(int seatSlot)
        {
            int localSeat = 0;
            if (_pub != null && _pub.Players != null)
            {
                var lp = _pub.Players.FirstOrDefault(p => p.Id == LocalPlayerId);
                if (lp != null) localSeat = lp.SeatSlot;
            }
            return ((seatSlot - localSeat) % 4 + 4) % 4;
        }

        private void SetupCamera()
        {
            _camera = Camera.main;
            if (_camera == null)
            {
                GameObject camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                _camera = camGo.AddComponent<Camera>();
            }
            _camera.orthographic = false;
            _camera.fieldOfView = 66f;
            _camera.nearClipPlane = 0.12f;
            _camera.farClipPlane = 130f;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.055f, 0.075f, 0.135f);
            ResetGameplayCamera();
        }

        private void ResetGameplayCamera()
        {
            ApplyChestPovCamera(0);
        }

        /// <summary>
        /// Chest-mounted first-person POV camera right in front of the seated player's chest,
        /// looking naturally across the card table at the Draw/Discard decks and all 3 opponents!
        /// </summary>
        private void ApplyChestPovCamera(int seatIdx)
        {
            if (_camera == null) return;
            int s = ((seatIdx % 4) + 4) % 4;
            Vector3 seatPos = SeatPositions[s];
            Vector3 seatFwd = Quaternion.Euler(0f, SeatYaws[s], 0f) * Vector3.forward;
            Vector3 camPos = seatPos + seatFwd * 0.56f + Vector3.up * 1.92f;
            Vector3 lookTarget = new Vector3(0f, 1.04f, -0.10f) + seatFwd * 0.55f;

            _camera.fieldOfView = 64f;
            _camera.backgroundColor = new Color(0.055f, 0.075f, 0.135f);
            _camera.transform.position = camPos;
            _camera.transform.LookAt(lookTarget);

            foreach (var c in _chairsByPlayerId.Values)
                if (c != null) c.FaceBadgeToward(_camera);
            if (_deckLabel != null)
            {
                _deckLabel.transform.LookAt(_camera.transform.position);
                _deckLabel.transform.Rotate(0f, 180f, 0f);
            }
        }

        private void SetupLighting()
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.38f, 0.40f, 0.48f);

            GameObject key = new GameObject("KeyLight");
            key.transform.SetParent(transform, false);
            key.transform.rotation = Quaternion.Euler(46f, -32f, 0f);
            Light l = key.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = new Color(1f, 0.93f, 0.80f);
            l.intensity = 1.55f;
            l.shadows = LightShadows.Soft;

            GameObject fill = new GameObject("FillLight");
            fill.transform.SetParent(transform, false);
            fill.transform.rotation = Quaternion.Euler(22f, 145f, 0f);
            Light f = fill.AddComponent<Light>();
            f.type = LightType.Directional;
            f.color = new Color(0.68f, 0.82f, 1f);
            f.intensity = 0.55f;
            f.shadows = LightShadows.None;
        }

        private void Build3DArena()
        {
            _stageRoot = new GameObject("GheTenLuaStage").transform;
            _stageRoot.SetParent(transform, false);

            AddCyl("ArenaFloor", _stageRoot, new Vector3(0f, -0.22f, 0f), new Vector3(26f, 0.22f, 26f), new Color(0.08f, 0.10f, 0.15f), 0.18f);
            AddCyl("TableRim", _stageRoot, new Vector3(0f, 0.34f, -0.1f), new Vector3(5.8f, 0.38f, 4.4f), new Color(0.30f, 0.15f, 0.08f), 0.25f);
            AddCyl("TableFelt", _stageRoot, new Vector3(0f, 0.72f, -0.1f), new Vector3(5.3f, 0.06f, 3.9f), new Color(0.06f, 0.30f, 0.21f), 0.10f);
            AddCyl("TableGoldTrim", _stageRoot, new Vector3(0f, 0.74f, -0.1f), new Vector3(2.4f, 0.025f, 2.4f), new Color(0.84f, 0.66f, 0.26f), 0.58f);
            AddCyl("TableCenterInner", _stageRoot, new Vector3(0f, 0.76f, -0.1f), new Vector3(2.2f, 0.02f, 2.2f), new Color(0.07f, 0.33f, 0.23f), 0.12f);

            // Tall 96-card Draw Deck stack
            for (int i = 0; i < 6; i++)
                AddBox("DrawDeck_" + i, _stageRoot, DeckPos + new Vector3(-i * 0.015f, i * 0.055f - 0.10f, i * 0.012f),
                    new Vector3(0.95f, 0.052f, 1.35f), new Color(0.88f, 0.28f, 0.20f), 0.25f);

            AddBox("DiscardCard", _stageRoot, DiscardPos + new Vector3(0f, -0.06f, 0f),
                new Vector3(0.95f, 0.055f, 1.35f), new Color(0.95f, 0.90f, 0.78f), 0.25f);

            _deckLabel = CreateWorldText("DeckLabel", "RÚT: 96", DeckPos + new Vector3(0f, 0.88f, 0f), new Color(1f, 0.92f, 0.70f), 0.045f);

            _chairsRoot = new GameObject("RocketChairsRoot").transform;
            _chairsRoot.SetParent(_stageRoot, false);
        }

        private void BuildHomePreviewChairs()
        {
            ClearChairs();
            if (_deckLabel != null) _deckLabel.gameObject.SetActive(false);
            int[] previewIds = { _selectedZodiacId, 2, 4, 11 };
            for (int i = 0; i < 4; i++)
            {
                GameObject go = new GameObject("HomeChair_" + i);
                go.transform.SetParent(_chairsRoot, false);
                go.transform.position = SeatPositions[i];
                go.transform.rotation = Quaternion.Euler(0f, SeatYaws[i], 0f);
                RocketChair3D c = go.AddComponent<RocketChair3D>();
                c.Build(previewIds[i], RocketChairState.Safe, _charBuilder);
                c.FaceBadgeToward(_camera);
                _chairsByPlayerId[i] = c;
            }
            if (_camera != null)
            {
                _camera.transform.position = new Vector3(0f, 5.2f, -10.8f);
                _camera.transform.LookAt(new Vector3(0f, 1.5f, 1.5f));
            }
        }

        private void RebuildChairsFromSnapshot()
        {
            ClearChairs();
            if (_pub == null || _pub.Players == null) return;

            foreach (RocketPlayerPublicSnapshot p in _pub.Players)
            {
                if (p.IsEliminated) continue; // Eliminated players leave an EMPTY seat!
                int vSlot = VisualSeatForSeatSlot(p.SeatSlot);
                GameObject go = new GameObject($"Chair_P{p.Id}_VSlot{vSlot}");
                go.transform.SetParent(_chairsRoot, false);
                go.transform.position = SeatPositions[vSlot];
                go.transform.rotation = Quaternion.Euler(0f, SeatYaws[vSlot], 0f);

                RocketChair3D chair = go.AddComponent<RocketChair3D>();
                chair.Build(p.ZodiacId, RocketChairState.Safe, _charBuilder);
                chair.ApplyGameplayStatus(p.FuseTurns, p.MaxFuseMemory, p.IsOiled);
                chair.FaceBadgeToward(_camera);
                _chairsByPlayerId[p.Id] = chair;

                // Floor indicator ring (cyan if shocked, dark-amber if oiled, gold if active turn!)
                if (p.IsShocked)
                {
                    _floorRings.Add(AddCyl("ShockRing_" + p.Id, _chairsRoot,
                        SeatPositions[vSlot] + new Vector3(0f, 0.05f, 0f),
                        new Vector3(2.15f, 0.045f, 2.15f), new Color(0.24f, 0.88f, 1f), 0.7f));
                }
                else if (p.IsCurrentTurn)
                {
                    _floorRings.Add(AddCyl("TurnRing_" + p.Id, _chairsRoot,
                        SeatPositions[vSlot] + new Vector3(0f, 0.04f, 0f),
                        new Vector3(1.98f, 0.035f, 1.98f), new Color(1f, 0.78f, 0.24f), 0.5f));
                }
            }

            // Subtle natural table gaze: non-active players look toward whoever's turn it currently is,
            // while the active player glances comfortably toward the center Draw Deck!
            Vector3 activeLookPos = DeckPos + Vector3.up * 0.85f;
            int activeTurnId = -1;
            foreach (RocketPlayerPublicSnapshot p in _pub.Players)
            {
                if (!p.IsEliminated && p.IsCurrentTurn && _chairsByPlayerId.TryGetValue(p.Id, out RocketChair3D ac))
                {
                    activeTurnId = p.Id;
                    activeLookPos = ac.transform.position + Vector3.up * 1.45f;
                    break;
                }
            }
            foreach (var kv in _chairsByPlayerId)
            {
                if (kv.Value == null) continue;
                if (kv.Key == activeTurnId)
                    kv.Value.SetGazeTarget(DeckPos + Vector3.up * 0.75f, 0.55f);
                else
                    kv.Value.SetGazeTarget(activeLookPos, 0.68f);
            }

            if (_deckLabel != null)
            {
                _deckLabel.gameObject.SetActive((RocketGamePhase)_pub.Phase == RocketGamePhase.Playing);
                _deckLabel.text = _pub.DeckRefillCount > 0
                    ? $"RÚT: {_pub.DrawPileCount}\n(BỘ #{_pub.DeckRefillCount + 1})"
                    : $"RÚT: {_pub.DrawPileCount}";
                if (_camera != null)
                {
                    _deckLabel.transform.LookAt(_camera.transform.position);
                    _deckLabel.transform.Rotate(0f, 180f, 0f);
                }
            }
        }

        private void ClearChairs()
        {
            _chairsByPlayerId.Clear();
            foreach (GameObject r in _floorRings) SafeDestroy(r);
            _floorRings.Clear();
            if (_chairsRoot != null)
                for (int i = _chairsRoot.childCount - 1; i >= 0; i--)
                    SafeDestroy(_chairsRoot.GetChild(i).gameObject);
        }

        // ============================================================
        // UI BUILDING (Home + Online Lobby + Gameplay HUD + All v2.0 Popups)
        // ============================================================
        private void BuildUI()
        {
            GameObject canvasGo = new GameObject("GheTenLuaCanvas");
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600f, 900f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            BuildHomeUI();
            BuildLobbyUI();
            BuildShowcaseUI();
            BuildGameUI();
            BuildPopupsUI();
            BuildWinnerUI();
        }

        private void BuildHomeUI()
        {
            _homePanel = MakePanel(_canvas.transform, "HomePanel", new Color(0.045f, 0.055f, 0.105f, 0.92f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            MakeText(_homePanel.transform, "Title", "GHẾ TÊN LỬA — 12 CON GIÁP", 52,
                new Vector2(0f, 376f), new Vector2(1280f, 68f), new Color(1f, 0.78f, 0.28f), TextAnchor.MiddleCenter);
            MakeText(_homePanel.transform, "Sub", "v2.0 · 22 Lá Bài · Bộ 96 Lá Ngẫu Nhiên 100% · Chế Độ Online & LAN · Âm Thanh Thực Tế", 18,
                new Vector2(0f, 326f), new Vector2(1280f, 32f), new Color(0.74f, 0.94f, 0.88f), TextAnchor.MiddleCenter);

            _nameInput = MakeInput(_homePanel.transform, "NameInput", "Người chơi", new Vector2(0f, 272f), new Vector2(360f, 44f));

            // 6 x 2 Grid for ALL 12 Con Giáp!
            _zodiacButtons.Clear();
            const float cellW = 196f, cellH = 82f, gapX = 14f, gapY = 12f;
            for (int id = 0; id < ZodiacCharacterCatalog.Count; id++)
            {
                int capturedId = id;
                int row = id / 6;
                int col = id % 6;
                float x = (col - 2.5f) * (cellW + gapX);
                float y = 166f - row * (cellH + gapY);

                Color accent = ZodiacCharacterCatalog.PedestalAccent(id);
                Color btnBg = id == _selectedZodiacId ? Color.Lerp(accent, Color.black, 0.24f) : new Color(0.14f, 0.15f, 0.22f, 0.95f);
                Button b = MakeButton(_homePanel.transform, $"Zodiac_{id}",
                    $"{ZodiacCharacterCatalog.AnimalLabel(id)}\n<size=12>{ZodiacCharacterCatalog.Name(id)}</size>",
                    new Vector2(x, y), new Vector2(cellW, cellH), btnBg, () => SelectZodiac(capturedId));

                GameObject strip = MakePanel(b.transform, "Accent", accent,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -7f), Vector2.zero);
                strip.GetComponent<RectTransform>().offsetMin = new Vector2(0f, -7f);
                strip.GetComponent<RectTransform>().offsetMax = Vector2.zero;
                _zodiacButtons.Add(b);
            }

            _selectedZodiacDesc = MakeText(_homePanel.transform, "Desc",
                $"{ZodiacCharacterCatalog.Name(_selectedZodiacId)}: {ZodiacCharacterCatalog.Description(_selectedZodiacId)}", 18,
                new Vector2(0f, -18f), new Vector2(1060f, 34f), new Color(0.96f, 0.90f, 0.76f), TextAnchor.MiddleCenter);

            // Row 1: Play Offline & Create Online/LAN Rooms
            MakeButton(_homePanel.transform, "Start3AI", "OFFLINE (1 vs 3 AI)",
                new Vector2(-435f, -104f), new Vector2(270f, 64f), new Color(0.84f, 0.30f, 0.20f),
                () => { PlayClick(); StartOfflineMatch(_nameInput.text, _selectedZodiacId, 3); });

            MakeButton(_homePanel.transform, "Start1AI", "ĐẤU NHANH (1 vs 1 AI)",
                new Vector2(-145f, -104f), new Vector2(270f, 64f), new Color(0.20f, 0.56f, 0.42f),
                () => { PlayClick(); StartOfflineMatch(_nameInput.text, _selectedZodiacId, 1); });

            MakeButton(_homePanel.transform, "CreateOnline", "TẠO PHÒNG ONLINE\n<size=12>(Unity Relay)</size>",
                new Vector2(145f, -104f), new Vector2(270f, 64f), new Color(0.18f, 0.46f, 0.80f),
                () => { PlayClick(); _session.CreateOnlineRoom(_nameInput.text, _selectedZodiacId); });

            MakeButton(_homePanel.transform, "CreateLan", "TẠO PHÒNG LAN\n<size=12>(Cổng 7779)</size>",
                new Vector2(435f, -104f), new Vector2(270f, 64f), new Color(0.42f, 0.30f, 0.72f),
                () => { PlayClick(); _session.CreateLanRoom(_nameInput.text, _selectedZodiacId); });

            // Row 2: Join Room by Relay Code or LAN IP + Interactive 22-Animation Showcase button!
            _roomCodeInput = MakeInput(_homePanel.transform, "RoomCodeInput", "", new Vector2(-345f, -196f), new Vector2(410f, 52f),
                placeholder: "Nhập Mã Phòng Relay hoặc IP LAN (vd: 127.0.0.1)");
            MakeButton(_homePanel.transform, "JoinRoomBtn", "VÀO PHÒNG ONLINE / LAN",
                new Vector2(20f, -196f), new Vector2(270f, 52f), new Color(0.24f, 0.60f, 0.54f),
                () => { PlayClick(); _session.JoinOnlineRoom(_nameInput.text, _roomCodeInput.text, _selectedZodiacId); });
            MakeButton(_homePanel.transform, "OpenShowcaseBtn", "XEM & TEST 22 ANIMATION\n<size=11>(77 Âm Thanh YouTube)</size>",
                new Vector2(380f, -196f), new Vector2(380f, 52f), new Color(0.84f, 0.56f, 0.14f),
                () => { PlayClick(); ShowAnimationShowcase(); });

            _homeStatusText = MakeText(_homePanel.transform, "HomeStatus",
                "Mẹo v2.0: Dầu + Lửa = PHÓNG LUÔN không được dập · Dùng Tắm Xà Phòng rửa dầu · Dù Cứu Sinh bung dù ngoài Trái Đất!", 16,
                new Vector2(0f, -296f), new Vector2(1320f, 46f), new Color(0.76f, 0.82f, 0.92f), TextAnchor.MiddleCenter);
        }

        private void BuildShowcaseUI()
        {
            _showcasePanel = MakePanel(_canvas.transform, "ShowcasePanel", new Color(0f, 0f, 0f, 0f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            // Top studio control bar
            GameObject top = MakePanel(_showcasePanel.transform, "ShowTop", new Color(0.05f, 0.06f, 0.12f, 0.90f),
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -68f), Vector2.zero);
            MakeText(top.transform, "Title", "PHÒNG XEM ANIMATION 3D — 22 LÁ BÀI + 77 ÂM THANH YOUTUBE", 20,
                new Vector2(-410f, 0f), new Vector2(720f, 46f), new Color(1f, 0.80f, 0.28f), TextAnchor.MiddleLeft);

            Button camBtn = MakeButton(top.transform, "RotateCamBtn", "GÓC NHÌN: GHẾ 1", new Vector2(125f, 0f), new Vector2(180f, 42f),
                new Color(0.24f, 0.44f, 0.68f), () =>
                {
                    PlayClick();
                    _showcaseCamSeatIndex = (_showcaseCamSeatIndex + 1) % 4;
                    ApplyShowcaseCamera();
                });
            _showcaseCamBtnText = camBtn.GetComponentInChildren<Text>();

            MakeButton(top.transform, "AutoAllBtn", "CHẠY TỰ ĐỘNG TẤT CẢ", new Vector2(335f, 0f), new Vector2(210f, 42f),
                new Color(0.82f, 0.34f, 0.18f), () =>
                {
                    PlayClick();
                    if (_showcaseAutoPlayRoutine != null) { StopCoroutine(_showcaseAutoPlayRoutine); _showcaseAutoPlayRoutine = null; }
                    _showcaseAutoPlayRoutine = StartCoroutine(AutoPlayAllShowcaseRoutine());
                });

            MakeButton(top.transform, "ShowSoundBtn", "TẮT / BẬT ÂM", new Vector2(535f, 0f), new Vector2(150f, 42f),
                new Color(0.18f, 0.42f, 0.46f), ToggleSound);

            MakeButton(top.transform, "BackMenuBtn", "VỀ MENU", new Vector2(705f, 0f), new Vector2(140f, 42f),
                new Color(0.40f, 0.20f, 0.24f), () => { PlayClick(); ShowHome(); });

            // Status caption right under top bar
            GameObject cap = MakePanel(_showcasePanel.transform, "ShowCap", new Color(0.06f, 0.08f, 0.14f, 0.85f),
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-560f, -110f), new Vector2(560f, -72f));
            _showcaseStatusText = MakeText(cap.transform, "CapTxt", "Chọn 1 animation bên dưới!", 17,
                Vector2.zero, new Vector2(1090f, 34f), Color.white, TextAnchor.MiddleCenter);

            // Bottom 7 x 4 button grid covering ALL 28 animations (each button displays Card Name + Function underneath!)
            GameObject tray = MakePanel(_showcasePanel.transform, "ShowTray", new Color(0.04f, 0.05f, 0.10f, 0.93f),
                new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 224f));

            var entries = GetAllShowcaseEntries();
            const int cols = 7;
            const float bw = 216f, bh = 48f, gx = 8f, gy = 6f;
            for (int i = 0; i < entries.Length; i++)
            {
                int idx = i;
                int r = i / cols;
                int c = i % cols;
                float x = (c - (cols - 1) * 0.5f) * (bw + gx);
                float y = 82f - r * (bh + gy);
                string btnLabel = $"<b>{entries[i].label}</b>\n<size=11><color=#FFF2CC>{entries[i].func}</color></size>";
                MakeButton(tray.transform, "AnimBtn_" + i, btnLabel,
                    new Vector2(x, y), new Vector2(bw, bh), entries[i].color, () =>
                    {
                        if (_showcaseAutoPlayRoutine != null) { StopCoroutine(_showcaseAutoPlayRoutine); _showcaseAutoPlayRoutine = null; }
                        PlayShowcaseItem(entries[idx]);
                    });
            }

            _showcasePanel.SetActive(false);
        }

        private struct ShowcaseEntry
        {
            public string label;
            public string func;
            public Color color;
            public RocketAnimEvent ev;
        }

        private ShowcaseEntry[] GetAllShowcaseEntries()
        {
            Color cFire = new Color(0.84f, 0.28f, 0.16f);
            Color cResc = new Color(0.16f, 0.58f, 0.44f);
            Color cAtk = new Color(0.74f, 0.20f, 0.46f);
            Color cCtrl = new Color(0.38f, 0.34f, 0.72f);
            Color cSteal = new Color(0.78f, 0.52f, 0.16f);
            Color cPeek = new Color(0.20f, 0.50f, 0.76f);

            return new[]
            {
                new ShowcaseEntry { label = "1. Đốt Lửa", func = "Châm ngòi 2 vòng (gặp Dầu nổ luôn)", color = cFire, ev = MakeDemoEv(RocketAnimEventKind.DotLuaIgnite, RocketCardType.DotLua, 0, 1, "Đốt Lửa — Camera quay ra sau tên lửa & dây ngòi bùng cháy!") },
                new ShowcaseEntry { label = "2. Đổ Dầu", func = "Phủ dầu (gặp Lửa = phóng ngay)", color = cFire, ev = MakeDemoEv(RocketAnimEventKind.DoDauPour, RocketCardType.DoDau, 0, 3, "Đổ Dầu — Đổ lớp dầu đen lên tên lửa & ghế (chưa cháy)!") },
                new ShowcaseEntry { label = "3. Tắm Xà Phòng", func = "Rửa sạch hoàn toàn lớp dầu", color = cResc, ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.TamXaPhong, 0, 0, "Tắm Xà Phòng — Nhà tắm kính mờ rơi RẦM, bóng tắm + vòi sen + bong bóng!") },
                new ShowcaseEntry { label = "4. Quạt Gió", func = "Trừ 1 vòng ngòi mọi ghế cháy", color = cFire, ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.QuatGio, 0, 1, "Quạt Gió — Túi Doraemon móc quạt đứng cũ bật CẠCH kêu rè, lửa bùng to!", extra: new[]{1, 2}) },
                new ShowcaseEntry { label = "5. Dập Lửa", func = "Tắt lửa (không reset ngòi ngắn)", color = cResc, ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.DapLua, 0, 0, "Dập Lửa — Dội xô nước ướt nhẹp, xèo hơi, lắc người & quạt tay!") },
                new ShowcaseEntry { label = "6. Dù Cứu Sinh", func = "Tự bung dù & đổi ghế mới reset", color = cResc, ev = MakeDemoEv(RocketAnimEventKind.ParachuteRescue, RocketCardType.DuCuuSinh, 1, 1, "Dù Cứu Sinh — Nhảy khỏi ghế ngoài Trái Đất bung dù, rơi BỊCH nhận ghế mới!") },
                new ShowcaseEntry { label = "7. Phóng Tên Lửa", func = "Ngòi chạm 0 -> Nổ pháo hoa", color = cFire, ev = MakeDemoEv(RocketAnimEventKind.NormalLaunch, RocketCardType.DotLua, 1, 1, "Phóng Tên Lửa — 4 góc máy từ mặt đất lên Trái Đất nổ pháo hoa hình Con Giáp!") },

                new ShowcaseEntry { label = "8. Combo Lửa x Dầu", func = "Phóng ngay · Không dập/bung dù", color = cFire, ev = MakeDemoEv(RocketAnimEventKind.OilFireLaunch, RocketCardType.DoDau, 3, 3, "Combo Lửa x Dầu — Cháy cả tên lửa lẫn người, phóng luôn không được dập!", oilBoth: true) },
                new ShowcaseEntry { label = "9. Không pé ơi", func = "Chặn & hủy lá đối thủ đánh", color = cResc, ev = MakeDemoEv(RocketAnimEventKind.CancelMeme, RocketCardType.ChanDon, 0, 1, "Không pé ơi — Nhìn trái nhìn phải, giơ 2 ngón ✌️ rồi dần tàn hình!") },
                new ShowcaseEntry { label = "10. STOP (Biển báo)", func = "Chặn & hủy lá đối thủ đánh", color = new Color(0.86f, 0.14f, 0.14f), ev = MakeDemoEv(RocketAnimEventKind.CancelMeme, RocketCardType.ChanDon, 0, 1, "STOP! — Đóng sầm biển báo đỏ STOP chặn đứng đòn đánh!", variant: 3) },
                new ShowcaseEntry { label = "11. Hoán Đổi Thân Phận", func = "Tráo chỗ dội ngược đòn tấn công", color = cAtk, ev = MakeDemoEv(RocketAnimEventKind.CounterSwapAttack, RocketCardType.NiemVuiNhanDoi, 1, 0, "Phản Đòn — Đổi chỗ ngay lập tức khiến kẻ tấn công tự mở hộp quà nổ đen mặt!", count: 2) },
                new ShowcaseEntry { label = "12. Niềm Vui Nhân Đôi", func = "Người kế đi 2 lượt (cộng dồn)", color = cAtk, ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.NiemVuiNhanDoi, 0, 1, "Niềm vui nhân đôi — Tặng hộp quà mở ra nổ BÙM đen mặt + ho khụ khụ!", count: 2) },
                new ShowcaseEntry { label = "13. Phát Súng Bất Ngờ", func = "Chỉ định bắn 2 lá vào tay họ", color = cAtk, ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.PhatSungBatNgo, 0, 2, "Phát súng bất ngờ — Laser đỏ khóa đầu -> Cam xạ thủ lên đạn PẰNG bắn 2 lá!", count: 2) },
                new ShowcaseEntry { label = "14. Chích Điện", func = "Người kế bốc liên tiếp (50%)", color = cAtk, ev = MakeDemoEv(RocketAnimEventKind.ElectricShockStart, RocketCardType.ChichDien, 0, 1, "Chích điện — 2 bóng đen đứng 2 bên dí dùi cui điện TẸT TẸT nhấp nháy bộ xương!") },

                new ShowcaseEntry { label = "15. Hồi Chiều Trời Mưa", func = "Sét đánh ngẫu nhiên bốc 5 lá!", color = cAtk, ev = MakeDemoEv(RocketAnimEventKind.RainLightningStrike, RocketCardType.HoiChieuTroiMua, 0, 2, "Hồi chiều trời mưa — Cả bàn bật ô che mưa -> Sét đánh ĐOÀNG bắt bốc 5 lá!", extra: new[]{0, 1, 2, 3}, count: 5) },
                new ShowcaseEntry { label = "16. Ai Biết Gì Đâu (#1)", func = "Bỏ lượt không rút (Nghe ĐT)", color = cCtrl, ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.AiBietGiDau, 0, 0, "Ai biết gì đâu (#1) — Giả vờ nghe điện thoại quay mặt huýt sáo!", rnd: 0) },
                new ShowcaseEntry { label = "17. Ai Biết Gì Đâu (#2)", func = "Bỏ lượt không rút (Đau bụng)", color = cCtrl, ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.AiBietGiDau, 0, 0, "Ai biết gì đâu (#2) — Bụng kêu ọc ọc ôm bụng chạy biến ra ngoài rồi chạy lại!", rnd: 1) },
                new ShowcaseEntry { label = "18. Ai Biết Gì Đâu (#3)", func = "Bỏ lượt không rút (Giả ngốc)", color = cCtrl, ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.AiBietGiDau, 0, 0, "Ai biết gì đâu (#3) — Khua tay múa chân giả ngốc!", rnd: 2) },
                new ShowcaseEntry { label = "19. Đảo Chiều", func = "Lật gương 180° đổi vòng đánh", color = cCtrl, ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.DaoChieu, 0, 0, "Đảo Chiều — Mặt đất biến thành mặt gương/nước rồi lật đúng 180° đổi vòng đánh!") },
                new ShowcaseEntry { label = "20. Xáo Trộn Tương Lai", func = "Xáo 100% ngẫu nhiên chồng rút", color = cCtrl, ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.XaoTronTuongLai, 0, 0, "Xáo trộn tương lai — Vòng xoáy đồng hồ thời gian xào tung 96 lá bài!") },
                new ShowcaseEntry { label = "21. Mò Kim Đáy Bể", func = "Bắn tơ nhện rút lá dưới đáy", color = cCtrl, ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.MoKimDayBe, 0, 0, "Mò kim đáy bể — Bắn tơ nhện THWIP dính vào lá đáy chồng bài rồi giật về!") },

                new ShowcaseEntry { label = "22. Ăn Mày", func = "Xin 1 lá (đối thủ tự chọn đưa)", color = cSteal, ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.AnMay, 0, 1, "Ăn mày — Chìa đĩa cười tươi xin bài -> Đối thủ đặt lá & giơ tay che mờ BEEP!") },
                new ShowcaseEntry { label = "23. Nhắm Mắt Chọn Bừa", func = "Rút mù 1 lá đối thủ bị bôi đen", color = cSteal, ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.NhamMatChonBua, 0, 2, "Nhắm mắt chọn bừa — Phép thuật kéo bài bôi đen bay qua chọn bừa rồi bay về!") },
                new ShowcaseEntry { label = "24. Mượn Thọ", func = "Găng Vô Cực xem & chọn 1 lá", color = cSteal, ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.MuonTho, 0, 3, "Mượn thọ — Găng Vô Cực 5 đá sáng búng tay TÁCH chọn lá rồi tua ngược thời gian!") },
                new ShowcaseEntry { label = "25. Thiên Nhãn", func = "Soi lần lượt 5 lá trên cùng", color = cPeek, ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.ThienNhan, 0, 0, "Thiên nhãn — Con mắt cơ khí khổng lồ trên trời chiếu tia X-ray xuyên chồng bài!") },
                new ShowcaseEntry { label = "26. Tiết Lộ Cơ Duyên", func = "Ông Bụt cho xem & xếp 3 lá đầu", color = cPeek, ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.TietLoCoDuyen, 0, 0, "Tiết lộ cơ duyên — Ông Bụt hiện ra bên cạnh nâng 3 lá đỉnh lên sắp xếp!") },
                new ShowcaseEntry { label = "27. Chôn Vùi Kho Báu", func = "Xem 3 lá & chôn 1 xuống đáy", color = cPeek, ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.ChonVuiKhoBau, 0, 0, "Chôn vùi kho báu — Rương rơi, mở bản đồ rồi đào đất chôn, 1 lá trượt xuống đáy!") },
                new ShowcaseEntry { label = "28. Hết Bài Thụt Lỗ", func = "Mở lỗ bàn đẩy bộ 96 lá mới lên", color = new Color(0.84f, 0.62f, 0.16f), ev = MakeDemoEv(RocketAnimEventKind.DeckRefillTrapdoor, RocketCardType.XaoTronTuongLai, 0, -1, "Hết chồng bài — Mặt bàn thụt lỗ tròn đẩy lên bộ bài 96 lá mới tinh!") }
            };
        }

        private static RocketAnimEvent MakeDemoEv(RocketAnimEventKind kind, RocketCardType card, int actor, int target, string summary,
            int variant = 0, int rnd = 0, int count = 0, int[] extra = null, bool oilBoth = false)
        {
            return new RocketAnimEvent
            {
                SeqId = 1,
                Kind = (int)kind,
                CardType = (int)card,
                CardVariant = variant,
                ActorId = actor,
                TargetId = target,
                ExtraTargetIds = extra ?? Array.Empty<int>(),
                VictimZodiacId = actor == 1 ? 11 : (actor == 3 ? 0 : 3),
                VictimSeatSlot = actor,
                RandomVariant = rnd,
                CountValue = count,
                IsOilAndPersonFire = oilBoth,
                Summary = summary
            };
        }

        private void SetupShowcaseStage()
        {
            ClearChairs();
            int[] ids = { _selectedZodiacId, 11, 6, 0 }; // Local zodiac, Hợi (fuse 2), Ngọ (fuse 1), Tý (oiled)
            for (int i = 0; i < 4; i++)
            {
                GameObject go = new GameObject("ShowChair_" + i);
                go.transform.SetParent(_chairsRoot, false);
                go.transform.position = SeatPositions[i];
                go.transform.rotation = Quaternion.Euler(0f, SeatYaws[i], 0f);
                RocketChair3D c = go.AddComponent<RocketChair3D>();
                c.Build(ids[i], RocketChairState.Safe, _charBuilder);
                if (i == 1) c.ApplyGameplayStatus(2, 2, false);
                else if (i == 2) c.ApplyGameplayStatus(1, 1, false);
                else if (i == 3) c.ApplyGameplayStatus(0, 2, true);
                c.FaceBadgeToward(_camera);
                _chairsByPlayerId[i] = c;
            }
            if (_deckLabel != null)
            {
                _deckLabel.gameObject.SetActive(true);
                _deckLabel.text = "RÚT: 96";
            }
        }

        private void ApplyShowcaseCamera()
        {
            if (_camera == null) return;
            ApplyChestPovCamera(_showcaseCamSeatIndex);
            if (_showcaseCamBtnText != null) _showcaseCamBtnText.text = $"GÓC NHÌN: GHẾ {_showcaseCamSeatIndex + 1}";
        }

        private void PlayShowcaseItem(ShowcaseEntry entry)
        {
            if (_cinematic != null) _cinematic.Stop();
            if (_cardVfx != null) _cardVfx.ClearVfx();
            SetupShowcaseStage();
            ApplyShowcaseCamera();
            if (_showcaseStatusText != null) _showcaseStatusText.text = entry.ev.Summary;

            RocketAnimEventKind kind = (RocketAnimEventKind)entry.ev.Kind;
            if (kind == RocketAnimEventKind.NormalLaunch || kind == RocketAnimEventKind.OilFireLaunch || kind == RocketAnimEventKind.ParachuteRescue)
            {
                if (_showcasePanel != null) _showcasePanel.SetActive(false);
                StartCoroutine(PlayLaunchCinematicRoutine(entry.ev, kind == RocketAnimEventKind.ParachuteRescue));
                return;
            }
            PlayQueuedEvent(entry.ev);
        }

        private IEnumerator AutoPlayAllShowcaseRoutine()
        {
            var entries = GetAllShowcaseEntries();
            for (int i = 0; i < entries.Length; i++)
            {
                if (!_inShowcaseMode) yield break;
                PlayShowcaseItem(entries[i]);
                yield return null;
                while (_isBusyAnimating && _inShowcaseMode) yield return null;
                yield return new WaitForSeconds(0.45f);
            }
            _showcaseAutoPlayRoutine = null;
            if (_showcaseStatusText != null) _showcaseStatusText.text = "Đã chạy xong toàn bộ 28 hoạt ảnh 3D + âm thanh YouTube!";
        }

        private void BuildLobbyUI()
        {
            _lobbyPanel = MakePanel(_canvas.transform, "LobbyPanel", new Color(0.045f, 0.06f, 0.115f, 0.92f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            MakeText(_lobbyPanel.transform, "LobbyTitle", "PHÒNG CHỜ ONLINE — GHẾ TÊN LỬA", 40,
                new Vector2(0f, 355f), new Vector2(1000f, 58f), new Color(1f, 0.78f, 0.28f), TextAnchor.MiddleCenter);

            _lobbyCodeText = MakeText(_lobbyPanel.transform, "RoomCodeLbl", "MÃ PHÒNG: ---", 30,
                new Vector2(-90f, 286f), new Vector2(540f, 48f), new Color(0.42f, 0.95f, 0.84f), TextAnchor.MiddleCenter);
            MakeButton(_lobbyPanel.transform, "CopyCodeBtn", "SAO CHÉP MÃ",
                new Vector2(270f, 286f), new Vector2(180f, 44f), new Color(0.22f, 0.48f, 0.68f), () =>
                {
                    PlayClick();
                    if (_session != null && !string.IsNullOrEmpty(_session.RoomCode))
                    {
                        GUIUtility.systemCopyBuffer = _session.RoomCode;
                        OnSessionStatus($"Đã sao chép mã phòng: {_session.RoomCode}");
                    }
                });

            // 4 Player Slots container
            GameObject slotsGo = new GameObject("LobbySlots");
            slotsGo.transform.SetParent(_lobbyPanel.transform, false);
            _lobbySlotsRoot = slotsGo.AddComponent<RectTransform>();
            _lobbySlotsRoot.sizeDelta = new Vector2(1200f, 150f);
            _lobbySlotsRoot.anchoredPosition = new Vector2(0f, 145f);

            // Host / Player Actions
            _lobbyAddBotBtn = MakeButton(_lobbyPanel.transform, "AddBotBtn", "+ THÊM AI VÀO BÀN",
                new Vector2(-300f, 10f), new Vector2(260f, 56f), new Color(0.32f, 0.44f, 0.66f),
                () => { PlayClick(); _session.AddBotToOnlineLobby(); });

            _lobbyStartBtn = MakeButton(_lobbyPanel.transform, "StartOnlineBtn", "BẮT ĐẦU VÁN!",
                new Vector2(0f, 10f), new Vector2(280f, 56f), new Color(0.84f, 0.30f, 0.20f),
                () => { PlayClick(); _session.RequestStartMatch(); });

            MakeButton(_lobbyPanel.transform, "LeaveLobbyBtn", "RỜI PHÒNG",
                new Vector2(300f, 10f), new Vector2(220f, 56f), new Color(0.36f, 0.22f, 0.26f),
                () => { PlayClick(); ShowHome(); });

            // Lobby Chat & Voice box
            GameObject chatBg = MakePanel(_lobbyPanel.transform, "LobbyChatBg", new Color(0.08f, 0.10f, 0.16f, 0.94f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-460f, -320f), new Vector2(460f, -60f));
            _lobbyChatLog = MakeText(chatBg.transform, "ChatLog", "Chat phòng sẵn sàng...", 16,
                new Vector2(0f, 28f), new Vector2(880f, 175f), new Color(0.88f, 0.92f, 0.96f), TextAnchor.UpperLeft);
            _lobbyChatInput = MakeInput(chatBg.transform, "ChatInput", "", new Vector2(-110f, -92f), new Vector2(640f, 44f), placeholder: "Nhắn tin cho cả phòng...");
            MakeButton(chatBg.transform, "SendChatBtn", "GỬI", new Vector2(275f, -92f), new Vector2(110f, 44f), new Color(0.20f, 0.58f, 0.44f), () =>
            {
                _session.SendChat(_lobbyChatInput.text);
                _lobbyChatInput.text = string.Empty;
            });
            MakeButton(chatBg.transform, "LobbyMicBtn", "MIC", new Vector2(395f, -92f), new Vector2(100f, 44f), new Color(0.36f, 0.28f, 0.58f), () => _session.ToggleMic());

            _lobbyVoiceText = MakeText(_lobbyPanel.transform, "VoiceStatus", "Voice: TẮT", 15,
                new Vector2(0f, -352f), new Vector2(900f, 28f), new Color(0.74f, 0.84f, 0.94f), TextAnchor.MiddleCenter);
            _lobbyStatusText = MakeText(_lobbyPanel.transform, "LobbyStatus", "", 16,
                new Vector2(0f, -386f), new Vector2(980f, 30f), new Color(1f, 0.86f, 0.45f), TextAnchor.MiddleCenter);

            _lobbyPanel.SetActive(false);
        }

        private void BuildGameUI()
        {
            _gamePanel = MakePanel(_canvas.transform, "GamePanel", new Color(0f, 0f, 0f, 0f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            // Top HUD bar
            GameObject top = MakePanel(_gamePanel.transform, "TopHUD", new Color(0.05f, 0.06f, 0.11f, 0.88f),
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -72f), Vector2.zero);
            _topInfoText = MakeText(top.transform, "TopInfo", "GHẾ TÊN LỬA v2.0", 20,
                new Vector2(-465f, 0f), new Vector2(620f, 50f), new Color(1f, 0.78f, 0.28f), TextAnchor.MiddleLeft);
            _turnBadgeText = MakeText(top.transform, "TurnBadge", "LƯỢT CỦA BẠN", 21,
                new Vector2(-10f, 0f), new Vector2(390f, 50f), new Color(0.46f, 0.95f, 0.76f), TextAnchor.MiddleCenter);

            MakeButton(top.transform, "ChatToggleBtn", "CHAT", new Vector2(330f, 0f), new Vector2(96f, 44f),
                new Color(0.24f, 0.36f, 0.56f), () => { PlayClick(); if (_ingameChatPanel != null) _ingameChatPanel.SetActive(!_ingameChatPanel.activeSelf); });
            Button micBtn = MakeButton(top.transform, "MicBtn", "MIC: TẮT", new Vector2(442f, 0f), new Vector2(112f, 44f),
                new Color(0.34f, 0.26f, 0.54f), () => { PlayClick(); _session.ToggleMic(); });
            _micToggleText = micBtn.GetComponentInChildren<Text>();
            Button soundBtn = MakeButton(top.transform, "SoundBtn", "ÂM: BẬT", new Vector2(566f, 0f), new Vector2(118f, 44f),
                new Color(0.18f, 0.38f, 0.44f), ToggleSound);
            _soundToggleText = soundBtn.GetComponentInChildren<Text>();
            MakeButton(top.transform, "MenuBtn", "THOÁT", new Vector2(704f, 0f), new Vector2(132f, 44f),
                new Color(0.38f, 0.20f, 0.24f), () => { PlayClick(); ShowHome(); });

            // Floating status action ticker
            GameObject banner = MakePanel(_gamePanel.transform, "StatusBanner", new Color(0.06f, 0.08f, 0.14f, 0.84f),
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-500f, -120f), new Vector2(500f, -78f));
            _statusBanner = MakeText(banner.transform, "BannerText", "Sẵn sàng!", 17,
                Vector2.zero, new Vector2(970f, 36f), Color.white, TextAnchor.MiddleCenter);

            // 3 Opponent Status Pills (Visual Slots 1=Left, 2=Top, 3=Right) — tucked cleanly inside screen edges clear of chest-POV characters & badges!
            Vector2[] pillAnchors =
            {
                new Vector2(-625f, 292f),  // Visual Slot 1 (Left)
                new Vector2(245f, 298f),   // Visual Slot 2 (Top across)
                new Vector2(625f, 292f)    // Visual Slot 3 (Right)
            };
            for (int i = 0; i < 3; i++)
            {
                GameObject pill = MakePanel(_gamePanel.transform, "OppPill_" + i, new Color(0.06f, 0.08f, 0.14f, 0.82f),
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    pillAnchors[i] - new Vector2(138f, 34f), pillAnchors[i] + new Vector2(138f, 34f));
                _opponentPills[i] = MakeText(pill.transform, "Txt", "", 15, Vector2.zero, new Vector2(264f, 62f), Color.white, TextAnchor.MiddleCenter);
                pill.SetActive(false);
            }

            // Compact In-game Chat Drawer (hidden by default)
            _ingameChatPanel = MakePanel(_gamePanel.transform, "IngameChat", new Color(0.05f, 0.07f, 0.13f, 0.92f),
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-410f, -380f), new Vector2(-14f, -82f));
            _ingameChatLog = MakeText(_ingameChatPanel.transform, "Log", "Chat phòng...", 14,
                new Vector2(0f, 28f), new Vector2(372f, 220f), new Color(0.90f, 0.94f, 0.98f), TextAnchor.UpperLeft);
            _ingameChatInput = MakeInput(_ingameChatPanel.transform, "In", "", new Vector2(-46f, -118f), new Vector2(280f, 40f), placeholder: "Nhắn tin...");
            MakeButton(_ingameChatPanel.transform, "Send", "GỬI", new Vector2(142f, -118f), new Vector2(82f, 40f), new Color(0.20f, 0.58f, 0.44f), () =>
            {
                _session.SendChat(_ingameChatInput.text);
                _ingameChatInput.text = string.Empty;
            });
            _ingameChatPanel.SetActive(false);

            // Bottom Hand Tray (spacious 200px height so every card clearly shows Card Name + Function below!)
            GameObject bottom = MakePanel(_gamePanel.transform, "BottomTray", new Color(0.04f, 0.05f, 0.09f, 0.93f),
                new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 200f));

            GameObject handArea = new GameObject("HandArea");
            handArea.transform.SetParent(bottom.transform, false);
            _handContent = handArea.AddComponent<RectTransform>();
            _handContent.anchorMin = Vector2.zero;
            _handContent.anchorMax = Vector2.one;
            _handContent.offsetMin = new Vector2(18f, 12f);
            _handContent.offsetMax = new Vector2(-236f, -12f);

            _drawButton = MakeButton(bottom.transform, "DrawButton", "RÚT BÀI\n(Kết thúc lượt)",
                new Vector2(678f, 0f), new Vector2(204f, 158f), new Color(0.86f, 0.34f, 0.18f), OnDrawClicked);
            _drawButtonText = _drawButton.GetComponentInChildren<Text>();
        }

        private void BuildPopupsUI()
        {
            // 1. PRIORITY REACTION WINDOW BANNER (Cancel 5 memes / Counter 3 swap names!)
            _reactionBanner = MakePanel(_canvas.transform, "ReactionBanner", new Color(0.18f, 0.07f, 0.14f, 0.96f),
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-460f, -252f), new Vector2(460f, -130f));
            _reactionBannerText = MakeText(_reactionBanner.transform, "ReactionText", "ĐANG CHỜ PHẢN ỨNG...", 19,
                new Vector2(0f, 30f), new Vector2(880f, 46f), new Color(1f, 0.88f, 0.36f), TextAnchor.MiddleCenter);
            _reactCancelBtn = MakeButton(_reactionBanner.transform, "ReactCancelBtn", "CHẶN ĐÒN!",
                new Vector2(-240f, -26f), new Vector2(260f, 48f), new Color(0.84f, 0.16f, 0.18f), OnReactCancelClicked);
            _reactCancelBtnText = _reactCancelBtn.GetComponentInChildren<Text>();
            _reactCounterBtn = MakeButton(_reactionBanner.transform, "ReactCounterBtn", "PHẢN ĐÒN!",
                new Vector2(35f, -26f), new Vector2(260f, 48f), new Color(0.66f, 0.22f, 0.80f), OnReactCounterClicked);
            _reactCounterBtnText = _reactCounterBtn.GetComponentInChildren<Text>();
            MakeButton(_reactionBanner.transform, "ReactPassBtn", "BỎ QUA",
                new Vector2(290f, -26f), new Vector2(180f, 48f), new Color(0.30f, 0.32f, 0.38f), () => { PlayClick(); _session.RequestPassReaction(); });

            // 2. DOT LUA PROMPT (respects non-reset MaxFuseMemory!)
            _firePromptPanel = MakePanel(_canvas.transform, "FirePrompt", new Color(0.16f, 0.05f, 0.05f, 0.96f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-355f, -145f), new Vector2(355f, 145f));
            _firePromptText = MakeText(_firePromptPanel.transform, "FireText", "BẠN RÚT TRÚNG ĐỐT LỬA!", 21,
                new Vector2(0f, 68f), new Vector2(660f, 84f), new Color(1f, 0.80f, 0.28f), TextAnchor.MiddleCenter);
            _fireUseDefuseBtn = MakeButton(_firePromptPanel.transform, "UseDefuse", "DẬP LỬA & GIẤU LẠI",
                new Vector2(-155f, -54f), new Vector2(275f, 66f), new Color(0.18f, 0.64f, 0.46f), () =>
                {
                    PlayClick();
                    int maxIdx = _pub != null ? _pub.DrawPileCount : 10;
                    _session.RequestResolveDotLua(true, UnityEngine.Random.Range(0, maxIdx + 1));
                });
            Button takeFuseBtn = MakeButton(_firePromptPanel.transform, "TakeFuse", "CHỊU CHÁY NGÒI",
                new Vector2(155f, -54f), new Vector2(275f, 66f), new Color(0.80f, 0.24f, 0.18f), () =>
                {
                    PlayClick();
                    _session.RequestResolveDotLua(false, 0);
                });
            _fireTakeFuseBtnText = takeFuseBtn.GetComponentInChildren<Text>();

            // 3. TARGET PICKER PANEL
            _targetPickerPanel = MakePanel(_canvas.transform, "TargetPicker", new Color(0.08f, 0.10f, 0.18f, 0.96f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-340f, -175f), new Vector2(340f, 175f));
            _targetPickerTitle = MakeText(_targetPickerPanel.transform, "TargetTitle", "CHỌN MỤC TIÊU", 24,
                new Vector2(0f, 130f), new Vector2(620f, 44f), new Color(1f, 0.80f, 0.30f), TextAnchor.MiddleCenter);
            GameObject listGo = new GameObject("TargetButtons");
            listGo.transform.SetParent(_targetPickerPanel.transform, false);
            _targetButtonList = listGo.AddComponent<RectTransform>();
            _targetButtonList.sizeDelta = new Vector2(620f, 180f);
            _targetButtonList.anchoredPosition = new Vector2(0f, 10f);
            MakeButton(_targetPickerPanel.transform, "CancelTarget", "HỦY",
                new Vector2(0f, -128f), new Vector2(180f, 46f), new Color(0.32f, 0.24f, 0.28f), () => { PlayClick(); _targetPickerPanel.SetActive(false); });

            // 4. UNIVERSAL INTERACTIVE CARD CHOICE POPUP (BegGive / BlindPick / InfinityPick / HeavenEye / ButReorder / TreasureBury!)
            _choicePopupPanel = MakePanel(_canvas.transform, "ChoicePopup", new Color(0.07f, 0.10f, 0.17f, 0.97f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-470f, -210f), new Vector2(470f, 210f));
            _choicePopupTitle = MakeText(_choicePopupPanel.transform, "Title", "LỰA CHỌN", 26,
                new Vector2(0f, 162f), new Vector2(880f, 44f), new Color(1f, 0.84f, 0.32f), TextAnchor.MiddleCenter);
            _choicePopupSubtitle = MakeText(_choicePopupPanel.transform, "Sub", "", 17,
                new Vector2(0f, 118f), new Vector2(880f, 34f), new Color(0.84f, 0.92f, 0.98f), TextAnchor.MiddleCenter);

            GameObject gridGo = new GameObject("ChoiceGrid");
            gridGo.transform.SetParent(_choicePopupPanel.transform, false);
            _choicePopupGrid = gridGo.AddComponent<RectTransform>();
            _choicePopupGrid.sizeDelta = new Vector2(880f, 185f);
            _choicePopupGrid.anchoredPosition = new Vector2(0f, -6f);

            _choicePopupFooter = new GameObject("ChoiceFooter");
            _choicePopupFooter.transform.SetParent(_choicePopupPanel.transform, false);
            RectTransform frt = _choicePopupFooter.AddComponent<RectTransform>();
            frt.sizeDelta = new Vector2(880f, 64f);
            frt.anchoredPosition = new Vector2(0f, -148f);
            _choiceConfirmBtn = MakeButton(_choicePopupFooter.transform, "ConfirmBtn", "TIẾP THEO →",
                Vector2.zero, new Vector2(280f, 54f), new Color(0.20f, 0.62f, 0.46f), null);
            _choiceConfirmBtnText = _choiceConfirmBtn.GetComponentInChildren<Text>();

            HideAllPopups();
        }

        private void BuildWinnerUI()
        {
            _winnerPanel = MakePanel(_canvas.transform, "WinnerPanel", new Color(0.05f, 0.06f, 0.12f, 0.88f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _winnerTitleText = MakeText(_winnerPanel.transform, "WinnerTitle", "CHIẾN THẮNG!", 50,
                new Vector2(0f, 115f), new Vector2(1150f, 175f), new Color(1f, 0.82f, 0.26f), TextAnchor.MiddleCenter);
            Button again = MakeButton(_winnerPanel.transform, "PlayAgain", "CHƠI VÁN MỚI",
                new Vector2(0f, -70f), new Vector2(300f, 70f), new Color(0.24f, 0.64f, 0.44f), () =>
                {
                    PlayClick();
                    if (_session.IsOffline) StartOfflineMatch(_nameInput.text, _selectedZodiacId, _lastOfflineBotCount);
                    else if (_session.IsHost) _session.RequestStartMatch();
                });
            _winnerPlayAgainBtnObj = again.gameObject;
            MakeButton(_winnerPanel.transform, "BackHome", "VỀ MÀN HÌNH CHÍNH",
                new Vector2(0f, -160f), new Vector2(280f, 56f), new Color(0.28f, 0.24f, 0.36f), () => { PlayClick(); ShowHome(); });
            _winnerPanel.SetActive(false);
        }

        // ============================================================
        // REFRESH LOBBY & GAMEPLAY UI
        // ============================================================
        private void RefreshLobbyUI()
        {
            if (_pub == null) return;
            _lobbyCodeText.text = $"MÃ PHÒNG: {(string.IsNullOrEmpty(_pub.RoomCode) ? _session.RoomCode : _pub.RoomCode)}";
            _lobbyStatusText.text = _pub.LastMessage;

            for (int i = _lobbySlotsRoot.childCount - 1; i >= 0; i--)
                SafeDestroy(_lobbySlotsRoot.GetChild(i).gameObject);

            var players = _pub.Players ?? Array.Empty<RocketPlayerPublicSnapshot>();
            for (int i = 0; i < 4; i++)
            {
                float x = (i - 1.5f) * 288f;
                RocketPlayerPublicSnapshot p = i < players.Length ? players[i] : null;
                Color bg = p != null ? Color.Lerp(ZodiacCharacterCatalog.PedestalAccent(p.ZodiacId), Color.black, 0.45f) : new Color(0.12f, 0.14f, 0.20f, 0.88f);
                GameObject card = MakePanel(_lobbySlotsRoot, "Slot_" + i, bg,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(x - 132f, -66f), new Vector2(x + 132f, 66f));
                string txt = p != null
                    ? $"<b>{p.Name}</b>\n{ZodiacCharacterCatalog.AnimalLabel(p.ZodiacId)}\n<size=13>{(p.IsBot ? "AI Bot" : (p.Id == 0 ? "Chủ phòng" : "Người chơi"))}</size>"
                    : "<color=#8899AA>Ghế trống\n(Đang chờ...)</color>";
                MakeText(card.transform, "Txt", txt, 18, Vector2.zero, new Vector2(246f, 118f), Color.white, TextAnchor.MiddleCenter);
            }

            if (_lobbyAddBotBtn != null) _lobbyAddBotBtn.gameObject.SetActive(_session != null && _session.CanAddBot);
            if (_lobbyStartBtn != null)
            {
                _lobbyStartBtn.gameObject.SetActive(_session != null && _session.IsHost);
                _lobbyStartBtn.interactable = players.Length >= 2;
            }
        }

        private void RefreshGameplayUI()
        {
            if (_pub == null || _pub.Players == null) return;

            int myId = LocalPlayerId;
            RocketPlayerPublicSnapshot me = _pub.Players.FirstOrDefault(p => p.Id == myId);
            RocketPlayerPublicSnapshot cur = _pub.Players.FirstOrDefault(p => p.Id == _pub.CurrentPlayerId);
            int alive = _pub.Players.Count(p => !p.IsEliminated);

            string dir = _pub.PlayDirection > 0 ? "↻" : "↺";
            string roomTag = (!_session.IsOffline && !string.IsNullOrEmpty(_pub.RoomCode)) ? $"  |  PHÒNG: {_pub.RoomCode}" : "";
            _topInfoText.text = $"GHẾ TÊN LỬA v2.0  |  {dir}  |  CÒN {alive}/{_pub.Players.Length}  |  RÚT: {_pub.DrawPileCount}{roomTag}";

            bool myTurn = (RocketGamePhase)_pub.Phase == RocketGamePhase.Playing && _pub.CurrentPlayerId == myId && me != null && !me.IsEliminated;
            bool meShocked = me != null && me.IsShocked;

            if (meShocked)
            {
                _turnBadgeText.text = "⚡ BỊ CHÍCH ĐIỆN! BỐC HOẶC CHẶN!";
                _turnBadgeText.color = new Color(0.32f, 0.94f, 1f);
            }
            else if (myTurn)
            {
                string extra = me.TurnsRemaining > 1 ? $" (x{me.TurnsRemaining})" : "";
                string oilTag = me.IsOiled ? " · 🛢DẦU" : "";
                string fuseTag = me.FuseTurns > 0 ? $" · 🔥NGÒI {me.FuseTurns}" : "";
                _turnBadgeText.text = $"LƯỢT CỦA BẠN{extra}{fuseTag}{oilTag}";
                _turnBadgeText.color = new Color(0.46f, 0.96f, 0.72f);
            }
            else
            {
                _turnBadgeText.text = $"LƯỢT: {(cur != null ? cur.Name : "")}";
                _turnBadgeText.color = new Color(1f, 0.82f, 0.42f);
            }

            if (!_isBusyAnimating) _statusBanner.text = _pub.LastMessage;

            // Update 3 opponent HUD pills mapped to visual seats 1, 2, 3!
            for (int i = 0; i < 3; i++)
                if (_opponentPills[i] != null) _opponentPills[i].transform.parent.gameObject.SetActive(false);

            foreach (RocketPlayerPublicSnapshot p in _pub.Players)
            {
                if (p.Id == myId) continue;
                int vSlot = VisualSeatForSeatSlot(p.SeatSlot);
                if (vSlot < 1 || vSlot > 3) continue;
                Text pillTxt = _opponentPills[vSlot - 1];
                if (pillTxt == null) continue;
                pillTxt.transform.parent.gameObject.SetActive(true);
                if (p.IsEliminated)
                {
                    pillTxt.text = $"<color=#8890A0>{p.Name}\n(ĐÃ PHÓNG!)</color>";
                }
                else
                {
                    string st = "";
                    if (p.FuseTurns > 0) st += $" <color=#FF6B4A>NGÒI:{p.FuseTurns}</color>";
                    if (p.IsOiled) st += " <color=#FFB84A>DẦU!</color>";
                    if (p.IsShocked) st += " <color=#4CE8FF>ĐIỆN!</color>";
                    string turnStar = p.IsCurrentTurn ? "▶ " : "";
                    pillTxt.text = $"{turnStar}<b>{p.Name}</b> ({ZodiacCharacterCatalog.AnimalLabel(p.ZodiacId)})\n{p.HandCount} lá{st}";
                }
            }

            // Draw button state
            RocketInteractionKind inter = (RocketInteractionKind)_pub.InteractionKind;
            if (_drawButton != null)
            {
                _drawButton.interactable = myTurn && !_isBusyAnimating && inter == RocketInteractionKind.None;
                _drawButton.GetComponent<Image>().color = meShocked ? new Color(0.16f, 0.56f, 0.82f) : new Color(0.86f, 0.34f, 0.18f);
                _drawButtonText.text = meShocked ? "⚡ BỐC BÀI\n(Chích điện 50%)" : "RÚT BÀI\n(Kết thúc lượt)";
            }

            // Rebuild local player's hand tray
            RebuildHandCards(myTurn, meShocked, inter);

            // Sync all v2.0 interactive popups!
            SyncInteractivePopups(me, inter);
        }

        private void RebuildHandCards(bool myTurn, bool meShocked, RocketInteractionKind inter)
        {
            for (int i = _handContent.childCount - 1; i >= 0; i--)
                SafeDestroy(_handContent.GetChild(i).gameObject);

            if (_priv == null || _priv.Hand == null || _priv.Hand.Length == 0) return;

            int count = _priv.Hand.Length;
            float cardW = Mathf.Clamp((1310f - Mathf.Max(0, count - 1) * 8f) / Mathf.Max(1, count), 112f, 174f);
            float cardH = 160f;
            float totalW = count * cardW + Mathf.Max(0, count - 1) * 8f;
            float startX = -totalW * 0.5f + cardW * 0.5f;

            for (int i = 0; i < count; i++)
            {
                RocketCard c = _priv.Hand[i];
                int cardId = c.Id;
                RocketCardType cardType = c.Type;
                int variant = c.Variant;
                Color bg = RocketCardCatalog.GroupColor(cardType, variant);

                string title = cardType == RocketCardType.ChanDon && variant == 3
                    ? "[ STOP ]"
                    : RocketCardCatalog.DisplayName(cardType, variant);
                string desc = RocketCardCatalog.ShortDesc(cardType, variant);

                Button btn = MakeCardButton(_handContent, $"Card_{cardId}", title, desc,
                    new Vector2(startX + i * (cardW + 8f), 0f), new Vector2(cardW, cardH), bg,
                    isStopCard: cardType == RocketCardType.ChanDon && variant == 3,
                    onClick: () => OnHandCardClicked(cardId, cardType));

                // Determine playability (wait until active/queued animations finish!)
                bool canPlay = false;
                if (!_isBusyAnimating && _animQueue.Count == 0)
                {
                    if (inter == RocketInteractionKind.ReactionWindow)
                    {
                        if (cardType == RocketCardType.ChanDon && _priv.CanReactCancel) canPlay = true;
                        if (cardType == RocketCardType.PhanDon && _priv.CanReactCounter) canPlay = true;
                    }
                    else if (inter == RocketInteractionKind.None && myTurn)
                    {
                        if (meShocked)
                            canPlay = cardType == RocketCardType.ChanDon || cardType == RocketCardType.PhanDon;
                        else
                            canPlay = cardType != RocketCardType.DotLua && cardType != RocketCardType.DoDau &&
                                      cardType != RocketCardType.DuCuuSinh && cardType != RocketCardType.ChanDon &&
                                      cardType != RocketCardType.PhanDon;
                    }
                }
                btn.interactable = canPlay;
            }
        }

        private void SyncInteractivePopups(RocketPlayerPublicSnapshot me, RocketInteractionKind inter)
        {
            _reactionBanner.SetActive(false);
            _firePromptPanel.SetActive(false);
            _choicePopupPanel.SetActive(false);

            if (_isBusyAnimating || _animQueue.Count > 0 || _pub == null) return;
            int myId = LocalPlayerId;

            if (inter == RocketInteractionKind.ReactionWindow)
            {
                bool showReaction = _priv != null && (_priv.CanReactCancel || _priv.CanReactCounter);
                if (showReaction)
                {
                    _reactionBanner.SetActive(true);
                    UpdateReactionBannerCaption();

                    RocketCard firstCancel = _priv.Hand?.FirstOrDefault(c => c.Type == RocketCardType.ChanDon);
                    RocketCard firstCounter = _priv.Hand?.FirstOrDefault(c => c.Type == RocketCardType.PhanDon);

                    _reactCancelBtn.gameObject.SetActive(_priv.CanReactCancel && firstCancel != null);
                    if (firstCancel != null)
                        _reactCancelBtnText.text = $"CHẶN ({RocketCardCatalog.DisplayName(firstCancel)})";

                    _reactCounterBtn.gameObject.SetActive(_priv.CanReactCounter && firstCounter != null);
                    if (firstCounter != null)
                        _reactCounterBtnText.text = $"PHẢN ĐÒN ({RocketCardCatalog.DisplayName(firstCounter)})";
                }
                return;
            }

            if (_pub.InteractionOwnerId != myId) return;

            switch (inter)
            {
                case RocketInteractionKind.FireDefusePrompt:
                {
                    int haveDap = _priv?.Hand?.Count(c => c.Type == RocketCardType.DapLua) ?? 0;
                    int fuseLen = me != null ? me.MaxFuseMemory : 2;
                    _firePromptText.text = fuseLen == 1
                        ? $"BẠN RÚT TRÚNG ĐỐT LỬA!\nNgòi của bạn đã ngắn còn 1 vòng (không reset) — Dập Lửa (có {haveDap}) hay chịu cháy?"
                        : $"BẠN RÚT TRÚNG ĐỐT LỬA!\nDùng Dập Lửa (có {haveDap}) để giấu lại, hoặc chịu Cháy Ngòi {fuseLen} vòng!";
                    _fireUseDefuseBtn.interactable = haveDap > 0;
                    _fireTakeFuseBtnText.text = $"CHỊU CHÁY NGÒI ({fuseLen} vòng)";
                    _firePromptPanel.SetActive(true);
                    break;
                }

                case RocketInteractionKind.BegGiveCard:
                    ShowBegGivePopup();
                    break;

                case RocketInteractionKind.BlindPickCard:
                    ShowBlindPickPopup(_pub.PendingTargetHandCount);
                    break;

                case RocketInteractionKind.InfinityPickCard:
                    ShowInfinityPickPopup(_priv?.PrivateRevealCards);
                    break;

                case RocketInteractionKind.HeavenEyeStep:
                    ShowHeavenEyePopup(_priv?.PrivateRevealCards, _pub.PendingHeavenEyeStep);
                    break;

                case RocketInteractionKind.ButReorder3:
                    ShowButReorderPopup(_priv?.PrivateRevealCards);
                    break;

                case RocketInteractionKind.TreasureBury3:
                    ShowTreasureBuryPopup(_priv?.PrivateRevealCards);
                    break;
            }
        }

        private void UpdateReactionBannerCaption()
        {
            if (_pub == null || _reactionBannerText == null) return;
            string actorName = _pub.Players?.FirstOrDefault(p => p.Id == _pub.PendingActionActorId)?.Name ?? "Đối thủ";
            string targetName = _pub.Players?.FirstOrDefault(p => p.Id == _pub.PendingActionTargetId)?.Name ?? "";
            string cardName = RocketCardCatalog.DisplayName((RocketCardType)_pub.PendingActionCardType, _pub.PendingActionCardVariant);
            string toStr = !string.IsNullOrEmpty(targetName) ? $" → {targetName}" : "";
            string chainStr = _pub.PendingCancelCount > 0 ? $" [Đã chặn {_pub.PendingCancelCount} lần]" : "";
            _reactionBannerText.text = $"⚡ {actorName} sắp đánh [{cardName}]{toStr}{chainStr}  ({Mathf.CeilToInt(_localReactionCountdown)}s)";
        }

        // ============================================================
        // 6 INTERACTIVE STEAL & PEEK POPUPS
        // ============================================================
        private void ShowBegGivePopup()
        {
            var hand = _priv?.Hand ?? Array.Empty<RocketCard>();
            OpenChoicePopup("ĂN MÀY — ĐỐI THỦ CHÌA ĐĨA XIN BÀI!", "Chọn 1 lá từ tay bạn đặt lên đĩa (và tặng họ ngón giữa!)", showFooter: false);
            LayoutChoiceCards(hand.Length, (idx, pos, dim) =>
            {
                RocketCard c = hand[idx];
                int cid = c.Id;
                MakeButton(_choicePopupGrid, "Beg_" + cid, $"<b>{RocketCardCatalog.DisplayName(c)}</b>\n<size=11>{RocketCardCatalog.ShortDesc(c.Type, c.Variant)}</size>",
                    pos, dim, RocketCardCatalog.GroupColor(c.Type, c.Variant), () => { PlayClick(); _session.RequestBegGive(cid); });
            });
        }

        private void ShowBlindPickPopup(int targetHandCount)
        {
            int count = Mathf.Clamp(targetHandCount, 1, 10);
            OpenChoicePopup("NHẮM MẮT CHỌN BỪA!", "Các lá bài đối thủ đã bay tới và bị bôi đen — chọn bừa 1 lá!", showFooter: false);
            LayoutChoiceCards(count, (idx, pos, dim) =>
            {
                int capturedIdx = idx;
                MakeButton(_choicePopupGrid, "Blind_" + idx, $"<size=24><b>? ? ?</b></size>\n<size=12>Lá #{idx + 1}\n(Bôi đen)</size>",
                    pos, dim, new Color(0.08f, 0.08f, 0.12f), () => { PlayClick(); _session.RequestBlindPick(capturedIdx); });
            });
        }

        private void ShowInfinityPickPopup(RocketCard[] revealed)
        {
            var cards = revealed ?? Array.Empty<RocketCard>();
            OpenChoicePopup("MƯỢN THỌ — GĂNG VÔ CỰC!", "Búng tay thấy rõ toàn bộ bài đối thủ — chọn lấy 1 lá bạn muốn!", showFooter: false);
            LayoutChoiceCards(cards.Length, (idx, pos, dim) =>
            {
                RocketCard c = cards[idx];
                int cid = c.Id;
                MakeButton(_choicePopupGrid, "Inf_" + cid, $"<b>{RocketCardCatalog.DisplayName(c)}</b>\n<size=11>{RocketCardCatalog.ShortDesc(c.Type, c.Variant)}</size>",
                    pos, dim, RocketCardCatalog.GroupColor(c.Type, c.Variant), () => { PlayClick(); _session.RequestInfinityPick(cid); });
            });
        }

        private void ShowHeavenEyePopup(RocketCard[] revealed, int step)
        {
            RocketCard card = (revealed != null && revealed.Length > 0) ? revealed[0] : null;
            OpenChoicePopup($"THIÊN NHÃN — XUYÊN THẤU LÁ #{step + 1} / 5", "Con mắt cơ khí chiếu xuyên chồng bài mà không cầm lên!", showFooter: true);
            if (card != null)
            {
                MakeButton(_choicePopupGrid, "EyeCard",
                    $"<size=14>VỊ TRÍ #{step + 1} TỪ TRÊN XUỐNG</size>\n\n<size=22><b>{RocketCardCatalog.DisplayName(card)}</b></size>\n<size=14>{RocketCardCatalog.ShortDesc(card.Type, card.Variant)}</size>",
                    Vector2.zero, new Vector2(360f, 162f), RocketCardCatalog.GroupColor(card.Type, card.Variant), () => { PlayClick(); _session.RequestAdvanceHeavenEye(); });
            }
            _choiceConfirmBtnText.text = step >= 4 ? "XONG ✓" : $"XEM LÁ TIẾP ({step + 2}/5) →";
            _choiceConfirmBtn.onClick.RemoveAllListeners();
            _choiceConfirmBtn.onClick.AddListener(() => { PlayClick(); _session.RequestAdvanceHeavenEye(); });
        }

        private void ShowButReorderPopup(RocketCard[] revealed)
        {
            var cards = revealed ?? Array.Empty<RocketCard>();
            if (cards.Length == 0) return;

            int sig = cards.Aggregate(17, (h, c) => h * 31 + c.Id);
            if (_lastButSignature != sig || _butOrderIds.Length != cards.Length)
            {
                _lastButSignature = sig;
                _butOrderIds = cards.Select(c => c.Id).ToArray();
            }

            OpenChoicePopup("TIẾT LỘ CƠ DUYÊN — ÔNG BỤT!", "Sắp xếp lại thứ tự 3 lá đỉnh (Trái = Rút trước nhất) rồi bấm Xác Nhận!", showFooter: true);
            RenderButOrderCards(cards);
            _choiceConfirmBtnText.text = "XÁC NHẬN THỨ TỰ ✓";
            _choiceConfirmBtn.onClick.RemoveAllListeners();
            _choiceConfirmBtn.onClick.AddListener(() => { PlayClick(); _session.RequestButReorder(_butOrderIds); });
        }

        private void RenderButOrderCards(RocketCard[] cards)
        {
            for (int i = _choicePopupGrid.childCount - 1; i >= 0; i--)
                SafeDestroy(_choicePopupGrid.GetChild(i).gameObject);

            int n = _butOrderIds.Length;
            for (int i = 0; i < n; i++)
            {
                int slot = i;
                RocketCard c = cards.FirstOrDefault(x => x.Id == _butOrderIds[slot]) ?? cards[0];
                float x = (i - (n - 1) * 0.5f) * 260f;
                MakeButton(_choicePopupGrid, "ButSlot_" + i,
                    $"<size=12>VỊ TRÍ #{i + 1}{(i == 0 ? " (ĐỈNH)" : "")}</size>\n<b>{RocketCardCatalog.DisplayName(c)}</b>\n<size=11>{RocketCardCatalog.ShortDesc(c.Type, c.Variant)}</size>",
                    new Vector2(x, 22f), new Vector2(215f, 126f), RocketCardCatalog.GroupColor(c.Type, c.Variant), () =>
                    {
                        PlayClick();
                        int next = (slot + 1) % n;
                        int tmp = _butOrderIds[slot];
                        _butOrderIds[slot] = _butOrderIds[next];
                        _butOrderIds[next] = tmp;
                        RenderButOrderCards(cards);
                    });
                MakeText(_choicePopupGrid, "SwapHint_" + i, "Bấm để đổi chỗ →", 13,
                    new Vector2(x, -62f), new Vector2(200f, 24f), new Color(1f, 0.90f, 0.50f), TextAnchor.MiddleCenter);
            }
        }

        private void ShowTreasureBuryPopup(RocketCard[] revealed)
        {
            var cards = revealed ?? Array.Empty<RocketCard>();
            OpenChoicePopup("CHÔN VÙI KHO BÁU — BẢN ĐỒ 3 LÁ ĐỈNH!", "Chọn 1 lá để bí mật chôn xuống ĐÁY chồng bài (không ai biết)!", showFooter: false);
            LayoutChoiceCards(cards.Length, (idx, pos, dim) =>
            {
                RocketCard c = cards[idx];
                int capturedIdx = idx;
                MakeButton(_choicePopupGrid, "Bury_" + idx,
                    $"<size=12>VỊ TRÍ #{idx + 1} TRÊN BẢN ĐỒ</size>\n<b>{RocketCardCatalog.DisplayName(c)}</b>\n<size=11>Bấm để CHÔN XUỐNG ĐÁY!</size>",
                    pos, dim, Color.Lerp(RocketCardCatalog.GroupColor(c.Type, c.Variant), new Color(0.68f, 0.50f, 0.16f), 0.35f),
                    () => { PlayClick(); _session.RequestTreasureBury(capturedIdx); });
            });
        }

        private void OpenChoicePopup(string title, string subtitle, bool showFooter)
        {
            _choicePopupPanel.SetActive(true);
            _choicePopupTitle.text = title;
            _choicePopupSubtitle.text = subtitle;
            _choicePopupFooter.SetActive(showFooter);
            for (int i = _choicePopupGrid.childCount - 1; i >= 0; i--)
                SafeDestroy(_choicePopupGrid.GetChild(i).gameObject);
        }

        private void LayoutChoiceCards(int count, Action<int, Vector2, Vector2> createSlot)
        {
            if (count <= 0) return;
            float w = Mathf.Clamp((840f - Mathf.Max(0, count - 1) * 12f) / count, 118f, 230f);
            float totalW = count * w + Mathf.Max(0, count - 1) * 12f;
            float startX = -totalW * 0.5f + w * 0.5f;
            for (int i = 0; i < count; i++)
                createSlot(i, new Vector2(startX + i * (w + 12f), 0f), new Vector2(w, 152f));
        }

        // ============================================================
        // USER INPUT ACTIONS
        // ============================================================
        private void SelectZodiac(int id)
        {
            PlayClick();
            _selectedZodiacId = ZodiacCharacterCatalog.Normalize(id);
            for (int i = 0; i < _zodiacButtons.Count; i++)
            {
                Color accent = ZodiacCharacterCatalog.PedestalAccent(i);
                _zodiacButtons[i].GetComponent<Image>().color = i == _selectedZodiacId
                    ? Color.Lerp(accent, Color.black, 0.24f)
                    : new Color(0.14f, 0.15f, 0.22f, 0.95f);
            }
            if (_selectedZodiacDesc != null)
                _selectedZodiacDesc.text = $"{ZodiacCharacterCatalog.Name(_selectedZodiacId)}: {ZodiacCharacterCatalog.Description(_selectedZodiacId)}";
            BuildHomePreviewChairs();
        }

        private void OnHandCardClicked(int cardId, RocketCardType type)
        {
            PlayClick();
            if (_pub == null) return;
            RocketInteractionKind inter = (RocketInteractionKind)_pub.InteractionKind;

            if (inter == RocketInteractionKind.ReactionWindow)
            {
                _session.RequestPlayCard(cardId, -1);
                return;
            }

            if (RocketCardCatalog.NeedsTarget(type))
            {
                int myId = LocalPlayerId;
                var targets = _pub.Players.Where(p => !p.IsEliminated && p.Id != myId).ToList();
                if (targets.Count == 0) return;
                if (targets.Count == 1)
                {
                    _session.RequestPlayCard(cardId, targets[0].Id);
                    return;
                }

                _pendingTargetCardId = cardId;
                _targetPickerTitle.text = $"CHỌN MỤC TIÊU CHO [{RocketCardCatalog.DisplayName(type).ToUpperInvariant()}]";
                for (int i = _targetButtonList.childCount - 1; i >= 0; i--)
                    SafeDestroy(_targetButtonList.GetChild(i).gameObject);

                for (int i = 0; i < targets.Count; i++)
                {
                    RocketPlayerPublicSnapshot t = targets[i];
                    int tid = t.Id;
                    string tags = $" [{t.HandCount} lá]";
                    if (t.FuseTurns > 0) tags += $" [NGÒI {t.FuseTurns}]";
                    if (t.IsOiled) tags += " [DÍNH DẦU]";
                    MakeButton(_targetButtonList, "T_" + tid, $"{t.Name} ({ZodiacCharacterCatalog.AnimalLabel(t.ZodiacId)}){tags}",
                        new Vector2(0f, 54f - i * 58f), new Vector2(560f, 48f),
                        t.FuseTurns > 0 || t.IsOiled ? new Color(0.84f, 0.28f, 0.18f) : new Color(0.22f, 0.38f, 0.58f),
                        () =>
                        {
                            PlayClick();
                            _targetPickerPanel.SetActive(false);
                            _session.RequestPlayCard(_pendingTargetCardId, tid);
                        });
                }
                _targetPickerPanel.SetActive(true);
                return;
            }

            _session.RequestPlayCard(cardId, -1);
        }

        private void OnReactCancelClicked()
        {
            PlayClick();
            RocketCard c = _priv?.Hand?.FirstOrDefault(x => x.Type == RocketCardType.ChanDon);
            if (c != null) _session.RequestPlayCard(c.Id, -1);
        }

        private void OnReactCounterClicked()
        {
            PlayClick();
            RocketCard c = _priv?.Hand?.FirstOrDefault(x => x.Type == RocketCardType.PhanDon);
            if (c != null) _session.RequestPlayCard(c.Id, -1);
        }

        private void OnDrawClicked()
        {
            PlayClick();
            _session.RequestDrawCard();
        }

        private void ToggleSound()
        {
            if (_audio == null) return;
            _audio.SetMuted(!_audio.IsMuted);
            if (_soundToggleText != null) _soundToggleText.text = _audio.IsMuted ? "ÂM: TẮT" : "ÂM: BẬT";
            if (!_audio.IsMuted) _audio.PlayClick();
        }

        private void PlayClick()
        {
            if (_audio != null && UnityEngine.Application.isPlaying) _audio.PlayClick();
        }

        private void HideAllPopups()
        {
            if (_reactionBanner != null) _reactionBanner.SetActive(false);
            if (_firePromptPanel != null) _firePromptPanel.SetActive(false);
            if (_targetPickerPanel != null) _targetPickerPanel.SetActive(false);
            if (_choicePopupPanel != null) _choicePopupPanel.SetActive(false);
            if (_ingameChatPanel != null) _ingameChatPanel.SetActive(false);
        }

        // ============================================================
        // PRIMITIVE & UI HELPERS
        // ============================================================
        private static void EnsureEventSystem()
        {
            if (EventSystem.current == null)
            {
                GameObject go = new GameObject("EventSystem");
                go.AddComponent<EventSystem>();
                go.AddComponent<InputSystemUIInputModule>();
            }
        }

        private GameObject AddCyl(string name, Transform parent, Vector3 pos, Vector3 scale, Color color, float smoothness)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = MakeMat(color, smoothness);
            SafeDestroy(go.GetComponent<Collider>());
            return go;
        }

        private GameObject AddBox(string name, Transform parent, Vector3 pos, Vector3 scale, Color color, float smoothness)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = MakeMat(color, smoothness);
            SafeDestroy(go.GetComponent<Collider>());
            return go;
        }

        private TextMesh CreateWorldText(string name, string text, Vector3 pos, Color color, float charSize)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(_stageRoot, false);
            go.transform.localPosition = pos;
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.text = text;
            tm.fontSize = 48;
            tm.characterSize = charSize;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            tm.color = color;
            return tm;
        }

        private Material MakeMat(Color color, float smoothness)
        {
            Material m = new Material(_litShader) { color = color };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            _stageMaterials.Add(m);
            return m;
        }

        private static GameObject MakePanel(Transform parent, string name, Color bg, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            go.AddComponent<Image>().color = bg;
            return go;
        }

        private static Text MakeText(Transform parent, string name, string content, int size, Vector2 pos, Vector2 dim, Color color, TextAnchor align)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.sizeDelta = dim;
            rt.anchoredPosition = pos;
            Text t = go.AddComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.text = content;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.supportRichText = true;
            t.fontStyle = FontStyle.Bold;
            return t;
        }

        private static Button MakeCardButton(Transform parent, string name, string title, string functionDesc,
            Vector2 pos, Vector2 dim, Color bg, bool isStopCard, Action onClick)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.sizeDelta = dim;
            rt.anchoredPosition = pos;
            go.AddComponent<Image>().color = bg;
            Button btn = go.AddComponent<Button>();
            btn.onClick.AddListener(() => onClick?.Invoke());

            if (isStopCard)
            {
                MakePanel(go.transform, "StopTopBar", Color.white, new Vector2(0.08f, 0.91f), new Vector2(0.92f, 0.96f), Vector2.zero, Vector2.zero);
                MakePanel(go.transform, "StopBotBar", Color.white, new Vector2(0.08f, 0.04f), new Vector2(0.92f, 0.09f), Vector2.zero, Vector2.zero);
            }

            // Top zone: Bold Card Title
            Text titleTxt = MakeText(go.transform, "CardTitle", title, isStopCard ? 20 : 16,
                new Vector2(0f, dim.y * 0.22f), new Vector2(dim.x - 12f, dim.y * 0.38f), Color.white, TextAnchor.MiddleCenter);
            titleTxt.resizeTextForBestFit = true;
            titleTxt.resizeTextMinSize = 11;
            titleTxt.resizeTextMaxSize = isStopCard ? 21 : 17;

            // Subtle dark translucent function panel directly underneath the title!
            GameObject descBox = MakePanel(go.transform, "FuncBox", new Color(0f, 0f, 0f, 0.28f),
                new Vector2(0.05f, isStopCard ? 0.11f : 0.06f), new Vector2(0.95f, 0.52f), Vector2.zero, Vector2.zero);
            Text descTxt = MakeText(descBox.transform, "CardFunc", functionDesc, 13,
                Vector2.zero, new Vector2(dim.x - 18f, dim.y * 0.40f), new Color(1f, 0.96f, 0.84f), TextAnchor.MiddleCenter);
            descTxt.fontStyle = FontStyle.Normal;
            descTxt.resizeTextForBestFit = true;
            descTxt.resizeTextMinSize = 9;
            descTxt.resizeTextMaxSize = 13;

            return btn;
        }

        private static Button MakeButton(Transform parent, string name, string caption, Vector2 pos, Vector2 dim, Color bg, Action onClick)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.sizeDelta = dim;
            rt.anchoredPosition = pos;
            go.AddComponent<Image>().color = bg;
            Button btn = go.AddComponent<Button>();
            btn.onClick.AddListener(() => onClick?.Invoke());

            Text t = MakeText(go.transform, "Text", caption, 16, Vector2.zero, dim - new Vector2(10f, 8f), Color.white, TextAnchor.MiddleCenter);
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 10;
            t.resizeTextMaxSize = 18;
            return btn;
        }

        private static InputField MakeInput(Transform parent, string name, string defaultText, Vector2 pos, Vector2 dim, string placeholder = "")
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.sizeDelta = dim;
            rt.anchoredPosition = pos;
            go.AddComponent<Image>().color = new Color(0.18f, 0.20f, 0.28f, 0.96f);
            InputField field = go.AddComponent<InputField>();
            if (!string.IsNullOrEmpty(placeholder))
            {
                Text ph = MakeText(go.transform, "Placeholder", placeholder, 16, Vector2.zero, dim - new Vector2(22f, 8f), new Color(0.60f, 0.66f, 0.76f), TextAnchor.MiddleCenter);
                field.placeholder = ph;
            }
            Text text = MakeText(go.transform, "Text", defaultText, 18, Vector2.zero, dim - new Vector2(22f, 8f), Color.white, TextAnchor.MiddleCenter);
            field.textComponent = text;
            field.text = defaultText;
            return field;
        }

        private static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }

        private void OnDestroy()
        {
            if (_session != null)
            {
                _session.PublicSnapshotReceived -= OnPublicSnapshot;
                _session.PrivateSnapshotReceived -= OnPrivateSnapshot;
                _session.StatusChanged -= OnSessionStatus;
                _session.ChatReceived -= OnChatReceived;
                _session.VoiceChanged -= OnVoiceChanged;
            }
            ClearChairs();
            if (_charBuilder != null) { _charBuilder.Dispose(); _charBuilder = null; }
            foreach (Material m in _stageMaterials) SafeDestroy(m);
            _stageMaterials.Clear();
        }
    }
}
