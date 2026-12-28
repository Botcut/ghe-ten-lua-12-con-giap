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
        private RocketAutoUpdater _updater;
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
        private Transform _tableRim;
        private Transform _tableFelt;
        private Transform _tableGoldTrim;
        private Transform _tableCenterInner;
        private Material _discardArtMat;
        private Material _discardBaseMat;
        private readonly Dictionary<int, RocketChair3D> _chairsByPlayerId = new Dictionary<int, RocketChair3D>();
        private readonly Dictionary<int, (int zodiacId, int vSlot, int totalSeats)> _chairMetaByPlayerId = new Dictionary<int, (int, int, int)>();
        private readonly List<GameObject> _floorRings = new List<GameObject>();
        private GameObject _turnRingObj;
        private readonly List<Material> _stageMaterials = new List<Material>();
        private TextMesh _deckLabel;

        // Sequential animation queue & online responsiveness state
        private readonly Queue<RocketAnimEvent> _animQueue = new Queue<RocketAnimEvent>();
        private int _lastQueuedEventSeq;
        private bool _isBusyAnimating;
        private float _busyTimer;
        private float _localReactionCountdown;
        private float _pendingCmdGuardTimer;
        private int _lastDisplayedPing = -99;

        // UI Panels
        private Canvas _canvas;
        private RectTransform _safeRoot;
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

        private const string PrefPlayerName = "GheTenLua_PlayerName";
        private const string PrefZodiacId = "GheTenLua_ZodiacId";
        private static readonly string[] FunRandomNames =
        {
            "Mèo Tên Lửa", "Rồng Hỏa Tiễn", "Hổ Hổ Báo", "Heo Mũm Mĩm",
            "Chuột Siêu Quậy", "Gà Sấm Sét", "Khỉ Lật Kèo", "Dê Bông Xù",
            "Chó Trung Thành", "Trâu Cày Cuốc", "Rắn Lạnh Lùng", "Ngựa Phi Đại",
            "Vua Né Lửa", "Thánh Dù Bay", "Trùm Xà Phòng", "Xạ Thủ Bắn Tỉa",
            "Ông Bụt May Mắn", "Ăn Mày Pro"
        };

        // Home UI
        private string _savedPlayerName = "Người chơi";
        private InputField _nameInput;
        private InputField _roomCodeInput;
        private Text _selectedZodiacDesc;
        private Text _homeStatusText;
        private GameObject _nameModalPanel;
        private InputField _nameModalInput;
        private Text _nameModalCountText;
        private Text _nameModalErrorText;
        private GameObject _nameModalCloseBtn;
        private Button _homeUpdateBtn;
        private Text _homeUpdateBtnText;
        private Image _homeUpdateBtnBorder;
        private GameObject _updateModalPanel;
        private Text _updateVersionText;
        private Text _updateNotesText;
        private Text _updateStatusText;
        private GameObject _updateProgressRoot;
        private RectTransform _updateProgressFill;
        private Text _updateProgressText;
        private Button _updateDownloadBtn;
        private Text _updateDownloadBtnText;
        private Button _updateLaterBtn;
        private Text _updateLaterBtnText;
        private readonly List<Button> _zodiacButtons = new List<Button>();
        private readonly List<Image> _zodiacBorders = new List<Image>();
        private readonly List<(int count, Button btn, Image border)> _presetCountBtns = new List<(int, Button, Image)>();
        private Text _playerCountText;
        private Text _playMainBtnText;
        private Text _createOnlineBtnText;
        private Text _createLanBtnText;
        private int _selectedZodiacId = 3; // Default Mão (Mèo)
        private int _selectedPlayerCount = 4; // Freely selectable 2..10 players!
        private int _lastOfflineBotCount = 3;

        // Online Lobby UI
        private Text _lobbyTitleText;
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
        private Image _turnBadgeBg;
        private Text _statusBanner;
        private Text _soundToggleText;
        private Text _micToggleText;
        private Image _micBtnBg;
        private Text _lobbyMicBtnText;
        private Image _lobbyMicBtnBg;
        private ScrollRect _handScrollRect;
        private RectTransform _handContent;
        private Button _drawButton;
        private Text _drawButtonText;
        private Image _drawButtonBorder;
        private readonly Text[] _opponentPills = new Text[3];
        private readonly Image[] _opponentBorders = new Image[3];
        private GameObject _multiOppStripObj;
        private RectTransform _multiOppStripContent;
        private GameObject _ingameChatPanel;
        private Text _ingameChatLog;
        private InputField _ingameChatInput;
        private int _selectedHandCardId = -1;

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

            // Prompt first-time players to choose a fun name (skip in headless/smoke test runs!)
            if (UnityEngine.Application.isPlaying && !UnityEngine.Application.isBatchMode)
            {
                if (string.IsNullOrWhiteSpace(PlayerPrefs.GetString(PrefPlayerName, string.Empty)))
                    OpenNameModal(allowCancel: false);
                // Silently check GitHub Releases for a newer version on startup!
                if (_updater != null)
                    _updater.CheckForUpdates(isManual: false);
            }
        }

        public void InitializeAll()
        {
            if (_initialized) return;
            _initialized = true;
            ConfigureMobileRuntime();
            LoadSavedProfile();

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
            _session.StateBundleReceived += OnStateBundle;
            _session.StatusChanged += OnSessionStatus;
            _session.ChatReceived += OnChatReceived;
            _session.VoiceChanged += OnVoiceChanged;
            _session.VoiceSpeakingChanged += OnVoiceSpeakingChanged;

            _updater = gameObject.GetComponent<RocketAutoUpdater>() ?? gameObject.AddComponent<RocketAutoUpdater>();
            _updater.CheckCompleted += OnUpdateCheckCompleted;
            _updater.CheckFailed += OnUpdateCheckFailed;
            _updater.DownloadProgress += OnUpdateDownloadProgress;
            _updater.StatusMessage += OnUpdateStatusMessage;
            _updater.BusyChanged += OnUpdateBusyChanged;

            EnsureEventSystem();
            BuildUI();
        }

        private void Update()
        {
            if (!_initialized || !UnityEngine.Application.isPlaying) return;

            // Expire brief optimistic double-tap guard if server rejected silently
            if (_pendingCmdGuardTimer > 0f)
            {
                _pendingCmdGuardTimer -= Time.unscaledDeltaTime;
                if (_pendingCmdGuardTimer <= 0f)
                    RefreshGameplayUI();
            }

            // Refresh top info pill cleanly when live Online Ping changes
            if (_session != null && !_session.IsOffline && _gamePanel != null && _gamePanel.activeSelf && _session.PingMs != _lastDisplayedPing)
            {
                _lastDisplayedPing = _session.PingMs;
                UpdateTopInfoText();
            }

            // Smooth local ReactionWindow timer display for BOTH reactors and waiting players!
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
                // Fast catch-up: if remote client fell 3+ events behind, skip minor old CardDraw arcs so it stays synced live!
                while (_animQueue.Count > 2 && (RocketAnimEventKind)_animQueue.Peek().Kind == RocketAnimEventKind.CardDraw)
                    _animQueue.Dequeue();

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
            _pendingCmdGuardTimer = 0f;
            _lastDisplayedPing = -99;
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
            if (_nameModalPanel != null) _nameModalPanel.SetActive(false);
            if (_updateModalPanel != null) _updateModalPanel.SetActive(false);
            _animQueue.Clear();
            _lastQueuedEventSeq = 0;
            _isBusyAnimating = false;
            _busyTimer = 0f;
            _pendingCmdGuardTimer = 0f;
            _lastDisplayedPing = -99;
            if (_cinematic != null) _cinematic.Stop();
            if (_cardVfx != null) _cardVfx.ClearVfx();

            _selectedZodiacId = ZodiacCharacterCatalog.Normalize(zodiacId);
            _lastOfflineBotCount = Mathf.Clamp(botCount, 1, RocketChairGameEngine.MaxSupportedPlayers - 1);
            _selectedPlayerCount = _lastOfflineBotCount + 1;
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
        // SESSION SNAPSHOT HANDLERS (Single atomic pass -> zero double rebuilds!)
        // ============================================================
        private void OnStateBundle(RocketPublicSnapshot pub, RocketPrivateSnapshot priv)
        {
            if (pub == null) return;
            _pendingCmdGuardTimer = 0f; // Server replied -> unlock immediately!
            bool playerChanged = priv != null && (_priv == null || _priv.PlayerId != priv.PlayerId);
            _pub = pub;
            if (priv != null) _priv = priv;
            _localReactionCountdown = pub.ReactionSecondsLeft;

            // Detect fresh match or reset sequence IDs
            if (pub.RecentEvents == null || pub.RecentEvents.Length == 0)
            {
                _lastQueuedEventSeq = 0;
                ResetDiscardPileArt();
            }
            else
            {
                int maxSeq = pub.RecentEvents[pub.RecentEvents.Length - 1].SeqId;
                if (maxSeq < _lastQueuedEventSeq)
                {
                    _lastQueuedEventSeq = 0;
                    _animQueue.Clear();
                    ResetDiscardPileArt();
                }

                // Keep 3D discard pile artwork synced with the most recently played card!
                for (int i = pub.RecentEvents.Length - 1; i >= 0; i--)
                {
                    RocketAnimEvent ev = pub.RecentEvents[i];
                    RocketAnimEventKind k = (RocketAnimEventKind)ev.Kind;
                    if (k == RocketAnimEventKind.CardEffect ||
                        k == RocketAnimEventKind.CancelMeme ||
                        k == RocketAnimEventKind.CounterSwapAttack ||
                        k == RocketAnimEventKind.DotLuaIgnite ||
                        k == RocketAnimEventKind.DoDauPour ||
                        k == RocketAnimEventKind.ElectricShockStart ||
                        k == RocketAnimEventKind.RainLightningStrike)
                    {
                        UpdateDiscardPileArt((RocketCardType)ev.CardType, ev.CardVariant);
                        break;
                    }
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

            if (enteringGame || playerChanged) ResetGameplayCamera();

            if (!_isBusyAnimating)
            {
                _gamePanel.SetActive(true);
                _winnerPanel.SetActive(false);
                RebuildChairsFromSnapshot();
            }
            RefreshGameplayUI();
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
            if (_lobbyMicBtnText != null) _lobbyMicBtnText.text = micOn ? "MIC: BẬT" : "MIC";
            Color micCol = micOn ? new Color(0.16f, 0.62f, 0.42f) : new Color(0.34f, 0.24f, 0.56f);
            if (_micBtnBg != null) _micBtnBg.color = micCol;
            if (_lobbyMicBtnBg != null) _lobbyMicBtnBg.color = micCol;
        }

        private void OnVoiceSpeakingChanged(bool localSpeaking, string speakerLabel)
        {
            bool micOn = _session != null && _session.IsMicEnabled;
            if (micOn)
            {
                Color activeCol = localSpeaking ? new Color(0.24f, 0.78f, 0.46f) : new Color(0.16f, 0.62f, 0.42f);
                if (_micBtnBg != null) _micBtnBg.color = activeCol;
                if (_lobbyMicBtnBg != null) _lobbyMicBtnBg.color = activeCol;
                if (_micToggleText != null) _micToggleText.text = localSpeaking ? "MIC: NÓI!" : "MIC: BẬT";
                if (_lobbyMicBtnText != null) _lobbyMicBtnText.text = localSpeaking ? "ĐANG NÓI" : "MIC: BẬT";
            }
            if (_lobbyVoiceText != null)
            {
                _lobbyVoiceText.text = !string.IsNullOrEmpty(speakerLabel)
                    ? speakerLabel
                    : (micOn ? "Mic: BẬT (đang sẵn sàng nói)" : "Mic: TẮT");
            }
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
                int seatTotal = ActiveSeatCount();
                int vSlot = VisualSeatForSeatSlot(ev.VictimSeatSlot >= 0 ? ev.VictimSeatSlot : 0);
                GetSeatPose(vSlot, seatTotal, out Vector3 vPos, out float vYaw);
                GameObject go = new GameObject("VictimCinematicChair");
                go.transform.SetParent(_chairsRoot, false);
                go.transform.position = vPos;
                go.transform.rotation = Quaternion.Euler(0f, vYaw, 0f);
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
        // 3D ARENA & DYNAMIC 2..10-PLAYER CIRCULAR SEAT PERSPECTIVE
        // ============================================================
        private int ActiveSeatCount()
        {
            if (_inShowcaseMode) return 4;
            if (_pub != null && _pub.Players != null && _pub.Players.Length >= 2)
                return Mathf.Clamp(_pub.Players.Length, 2, RocketChairGameEngine.MaxSupportedPlayers);
            return Mathf.Clamp(_selectedPlayerCount, 2, RocketChairGameEngine.MaxSupportedPlayers);
        }

        private static void GetSeatPose(int visualSlot, int totalSeats, out Vector3 pos, out float yaw)
        {
            int n = Mathf.Clamp(totalSeats, 2, RocketChairGameEngine.MaxSupportedPlayers);
            int s = ((visualSlot % n) + n) % n;

            // Cozy hand-tuned 2..4 seat layout matching our verified camera framing
            if (n == 2)
            {
                pos = s == 0 ? SeatPositions[0] : SeatPositions[2];
                yaw = s == 0 ? SeatYaws[0] : SeatYaws[2];
                return;
            }
            if (n <= 4)
            {
                pos = SeatPositions[s];
                yaw = SeatYaws[s];
                return;
            }

            // Dynamic spacious ellipse for 5..10 players so chairs & rockets never collide!
            float t = (n - 4) / 6f; // 0 at 4p -> 1 at 10p
            float rx = Mathf.Lerp(4.55f, 7.10f, t);
            float rz = Mathf.Lerp(4.40f, 6.35f, t);
            Vector3 center = new Vector3(0f, 0f, -0.10f);

            // Visual Slot 0 sits at bottom-front (-90°), others arrange clockwise around the table
            float angleDeg = -90f - (360f * s / n);
            float rad = angleDeg * Mathf.Deg2Rad;
            pos = new Vector3(Mathf.Cos(rad) * rx, 0f, center.z + Mathf.Sin(rad) * rz);
            Vector3 toCenter = (center - pos);
            toCenter.y = 0f;
            yaw = toCenter.sqrMagnitude > 0.001f ? Quaternion.LookRotation(toCenter.normalized).eulerAngles.y : 0f;
        }

        private void UpdateTableScaleForSeatCount(int totalSeats)
        {
            float scale = totalSeats <= 4 ? 1f : Mathf.Lerp(1.06f, 1.52f, (Mathf.Clamp(totalSeats, 4, 10) - 4) / 6f);
            if (_tableRim != null) _tableRim.localScale = new Vector3(5.8f * scale, 0.38f, 4.4f * scale);
            if (_tableFelt != null) _tableFelt.localScale = new Vector3(5.3f * scale, 0.06f, 3.9f * scale);
            if (_tableGoldTrim != null) _tableGoldTrim.localScale = new Vector3(2.4f * Mathf.Lerp(1f, scale, 0.55f), 0.025f, 2.4f * Mathf.Lerp(1f, scale, 0.55f));
            if (_tableCenterInner != null) _tableCenterInner.localScale = new Vector3(2.2f * Mathf.Lerp(1f, scale, 0.55f), 0.02f, 2.2f * Mathf.Lerp(1f, scale, 0.55f));
        }

        private int VisualSeatForSeatSlot(int seatSlot)
        {
            int n = ActiveSeatCount();
            int localSeat = 0;
            if (_pub != null && _pub.Players != null)
            {
                var lp = _pub.Players.FirstOrDefault(p => p.Id == LocalPlayerId);
                if (lp != null) localSeat = lp.SeatSlot;
            }
            return ((seatSlot - localSeat) % n + n) % n;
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
            int totalSeats = ActiveSeatCount();
            GetSeatPose(seatIdx, totalSeats, out Vector3 seatPos, out float seatYaw);
            Vector3 seatFwd = Quaternion.Euler(0f, seatYaw, 0f) * Vector3.forward;
            float wideT = totalSeats <= 4 ? 0f : Mathf.Clamp01((totalSeats - 4) / 6f);
            Vector3 camPos = seatPos + seatFwd * Mathf.Lerp(0.56f, 0.42f, wideT) + Vector3.up * Mathf.Lerp(1.92f, 2.45f, wideT);
            Vector3 lookTarget = new Vector3(0f, Mathf.Lerp(1.04f, 1.15f, wideT), -0.10f) + seatFwd * 0.55f;

            _camera.fieldOfView = Mathf.Lerp(64f, 70f, wideT);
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

            AddCyl("ArenaFloor", _stageRoot, new Vector3(0f, -0.22f, 0f), new Vector3(32f, 0.22f, 32f), new Color(0.08f, 0.10f, 0.15f), 0.18f);
            _tableRim = AddCyl("TableRim", _stageRoot, new Vector3(0f, 0.34f, -0.1f), new Vector3(5.8f, 0.38f, 4.4f), new Color(0.30f, 0.15f, 0.08f), 0.25f).transform;
            _tableFelt = AddCyl("TableFelt", _stageRoot, new Vector3(0f, 0.72f, -0.1f), new Vector3(5.3f, 0.06f, 3.9f), new Color(0.06f, 0.30f, 0.21f), 0.10f).transform;
            _tableGoldTrim = AddCyl("TableGoldTrim", _stageRoot, new Vector3(0f, 0.74f, -0.1f), new Vector3(2.4f, 0.025f, 2.4f), new Color(0.84f, 0.66f, 0.26f), 0.58f).transform;
            _tableCenterInner = AddCyl("TableCenterInner", _stageRoot, new Vector3(0f, 0.76f, -0.1f), new Vector3(2.2f, 0.02f, 2.2f), new Color(0.07f, 0.33f, 0.23f), 0.12f).transform;

            // Tall Draw Deck stack with ornate Rocket Chair 12-Con-Giáp CardBack artwork on top!
            for (int i = 0; i < 6; i++)
                AddBox("DrawDeck_" + i, _stageRoot, DeckPos + new Vector3(-i * 0.015f, i * 0.055f - 0.10f, i * 0.012f),
                    new Vector3(0.95f, 0.052f, 1.35f), i == 5 ? new Color(0.11f, 0.15f, 0.27f) : new Color(0.76f, 0.22f, 0.18f), 0.28f);

            AddTableCardArtQuad("DrawDeckTopArt",
                DeckPos + new Vector3(-5 * 0.015f, 5 * 0.055f - 0.10f + 0.029f, 5 * 0.012f),
                new Vector3(0.86f, 0.86f, 1f), CardArtCatalog.GetCardBackTexture());

            GameObject discardBase = AddBox("DiscardCard", _stageRoot, DiscardPos + new Vector3(0f, -0.06f, 0f),
                new Vector3(0.95f, 0.055f, 1.35f), new Color(0.16f, 0.20f, 0.30f), 0.28f);
            _discardBaseMat = discardBase.GetComponent<Renderer>().sharedMaterial;

            _discardArtMat = AddTableCardArtQuad("DiscardTopArt",
                DiscardPos + new Vector3(0f, -0.06f + 0.031f, 0f),
                new Vector3(0.86f, 0.86f, 1f), CardArtCatalog.GetCardBackTexture());

            _deckLabel = CreateWorldText("DeckLabel", "RÚT: 96", DeckPos + new Vector3(0f, 0.88f, 0f), new Color(1f, 0.92f, 0.70f), 0.045f);

            _chairsRoot = new GameObject("RocketChairsRoot").transform;
            _chairsRoot.SetParent(_stageRoot, false);
        }

        private void BuildHomePreviewChairs()
        {
            ClearChairs();
            if (_deckLabel != null) _deckLabel.gameObject.SetActive(false);
            int total = Mathf.Clamp(_selectedPlayerCount, 2, RocketChairGameEngine.MaxSupportedPlayers);
            UpdateTableScaleForSeatCount(total);
            var ids = new List<int> { _selectedZodiacId };
            for (int z = 0; z < 12 && ids.Count < total; z++)
                if (z != _selectedZodiacId) ids.Add(z);

            for (int i = 0; i < total; i++)
            {
                GetSeatPose(i, total, out Vector3 sPos, out float sYaw);
                GameObject go = new GameObject("HomeChair_" + i);
                go.transform.SetParent(_chairsRoot, false);
                go.transform.position = sPos;
                go.transform.rotation = Quaternion.Euler(0f, sYaw, 0f);
                RocketChair3D c = go.AddComponent<RocketChair3D>();
                c.Build(ids[i], RocketChairState.Safe, _charBuilder);
                c.FaceBadgeToward(_camera);
                _chairsByPlayerId[i] = c;
            }
            if (_camera != null)
            {
                float backZ = total <= 4 ? -10.8f : Mathf.Lerp(-11.2f, -15.4f, (total - 4) / 6f);
                float camY = total <= 4 ? 5.2f : Mathf.Lerp(5.4f, 7.2f, (total - 4) / 6f);
                _camera.transform.position = new Vector3(0f, camY, backZ);
                _camera.transform.LookAt(new Vector3(0f, 1.4f, 0.8f));
            }
        }

        /// <summary>
        /// Smart in-place 3D chair synchronization: reuses existing fluffy plushies & rocket chairs
        /// across turns (zero 150-600ms online rebuild hitch!) and ONLY creates/destroys chairs
        /// when players actually join, change zodiac/seat, or get eliminated.
        /// </summary>
        private void RebuildChairsFromSnapshot()
        {
            if (_pub == null || _pub.Players == null)
            {
                ClearChairs();
                return;
            }

            int seatTotal = ActiveSeatCount();
            UpdateTableScaleForSeatCount(seatTotal);

            var aliveIds = new HashSet<int>();
            foreach (RocketPlayerPublicSnapshot p in _pub.Players)
                if (!p.IsEliminated) aliveIds.Add(p.Id);

            // 1. Remove ONLY eliminated / departed players (or stale chairs from Home/Showcase)
            var toRemove = new List<int>();
            foreach (var kv in _chairsByPlayerId)
            {
                if (!aliveIds.Contains(kv.Key) || kv.Value == null)
                    toRemove.Add(kv.Key);
            }
            foreach (int rid in toRemove)
            {
                if (_chairsByPlayerId.TryGetValue(rid, out RocketChair3D dead) && dead != null)
                    SafeDestroy(dead.gameObject);
                _chairsByPlayerId.Remove(rid);
                _chairMetaByPlayerId.Remove(rid);
            }

            // Clear temporary shock rings (lightweight, rare)
            foreach (GameObject r in _floorRings) SafeDestroy(r);
            _floorRings.Clear();
            bool turnRingPlaced = false;

            // 2. Reuse existing chairs in-place; build ONLY missing or changed chairs!
            foreach (RocketPlayerPublicSnapshot p in _pub.Players)
            {
                if (p.IsEliminated) continue;
                int vSlot = VisualSeatForSeatSlot(p.SeatSlot);
                GetSeatPose(vSlot, seatTotal, out Vector3 sPos, out float sYaw);

                bool canReuse = _chairsByPlayerId.TryGetValue(p.Id, out RocketChair3D chair) && chair != null &&
                                _chairMetaByPlayerId.TryGetValue(p.Id, out var meta) &&
                                meta.zodiacId == p.ZodiacId && meta.vSlot == vSlot && meta.totalSeats == seatTotal;

                if (!canReuse)
                {
                    if (chair != null) SafeDestroy(chair.gameObject);
                    GameObject go = new GameObject($"Chair_P{p.Id}_VSlot{vSlot}");
                    go.transform.SetParent(_chairsRoot, false);
                    go.transform.position = sPos;
                    go.transform.rotation = Quaternion.Euler(0f, sYaw, 0f);

                    chair = go.AddComponent<RocketChair3D>();
                    chair.Build(p.ZodiacId, RocketChairState.Safe, _charBuilder);
                    _chairsByPlayerId[p.Id] = chair;
                    _chairMetaByPlayerId[p.Id] = (p.ZodiacId, vSlot, seatTotal);
                }
                else
                {
                    chair.transform.position = sPos;
                    chair.transform.rotation = Quaternion.Euler(0f, sYaw, 0f);
                }

                chair.ApplyGameplayStatus(p.FuseTurns, p.MaxFuseMemory, p.IsOiled);
                chair.SetPlayerNameTag(p.Name, visible: p.Id != LocalPlayerId, highlightTurn: p.IsCurrentTurn);
                chair.FaceBadgeToward(_camera);

                if (p.IsShocked)
                {
                    _floorRings.Add(AddCyl("ShockRing_" + p.Id, _chairsRoot,
                        sPos + new Vector3(0f, 0.05f, 0f),
                        new Vector3(2.15f, 0.045f, 2.15f), new Color(0.24f, 0.88f, 1f), 0.7f));
                }
                else if (p.IsCurrentTurn)
                {
                    if (_turnRingObj == null)
                    {
                        _turnRingObj = AddCyl("ActiveTurnRing", _chairsRoot,
                            sPos + new Vector3(0f, 0.04f, 0f),
                            new Vector3(1.98f, 0.035f, 1.98f), new Color(1f, 0.78f, 0.24f), 0.5f);
                    }
                    else
                    {
                        _turnRingObj.SetActive(true);
                        _turnRingObj.transform.localPosition = sPos + new Vector3(0f, 0.04f, 0f);
                    }
                    turnRingPlaced = true;
                }
            }

            if (_turnRingObj != null && !turnRingPlaced)
                _turnRingObj.SetActive(false);

            // Subtle natural table gaze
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
            _chairMetaByPlayerId.Clear();
            foreach (GameObject r in _floorRings) SafeDestroy(r);
            _floorRings.Clear();
            if (_turnRingObj != null) { SafeDestroy(_turnRingObj); _turnRingObj = null; }
            if (_chairsRoot != null)
                for (int i = _chairsRoot.childCount - 1; i >= 0; i--)
                    SafeDestroy(_chairsRoot.GetChild(i).gameObject);
        }

        // ============================================================
        // MOBILE & PC RUNTIME SETUP (Smooth 60fps + background ticking!)
        // ============================================================
        private static void ConfigureMobileRuntime()
        {
            if (!UnityEngine.Application.isPlaying) return;
            UnityEngine.Application.runInBackground = true;
            UnityEngine.Application.targetFrameRate = 60;
            if (UnityEngine.Application.isMobilePlatform)
            {
                Screen.autorotateToLandscapeLeft = true;
                Screen.autorotateToLandscapeRight = true;
                Screen.autorotateToPortrait = false;
                Screen.autorotateToPortraitUpsideDown = false;
                Screen.orientation = ScreenOrientation.AutoRotation;
                Screen.sleepTimeout = SleepTimeout.NeverSleep;
                Input.multiTouchEnabled = true;
            }
        }

        private void BuildUI()
        {
            GameObject canvasGo = new GameObject("GheTenLuaCanvas");
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600f, 900f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.55f;
            canvasGo.AddComponent<GraphicRaycaster>();

            // SafeArea container protects all HUD & touch buttons from phone camera notches & home gesture bars!
            GameObject safeGo = new GameObject("SafeAreaRoot");
            safeGo.transform.SetParent(_canvas.transform, false);
            _safeRoot = safeGo.AddComponent<RectTransform>();
            _safeRoot.anchorMin = Vector2.zero;
            _safeRoot.anchorMax = Vector2.one;
            _safeRoot.offsetMin = Vector2.zero;
            _safeRoot.offsetMax = Vector2.zero;
            safeGo.AddComponent<SafeAreaFitter>().Apply();

            BuildHomeUI();
            BuildLobbyUI();
            BuildShowcaseUI();
            BuildGameUI();
            BuildPopupsUI();
            BuildWinnerUI();
            BuildNameModalUI();
            BuildUpdateModalUI();
        }

        private void BuildHomeUI()
        {
            // Full-bleed translucent dark backdrop so the live 3D fluffy Zodiac plushies remain visible!
            _homePanel = MakePanel(_canvas.transform, "HomePanel", new Color(0.035f, 0.048f, 0.095f, 0.76f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            GameObject safe = new GameObject("HomeSafe");
            safe.transform.SetParent(_homePanel.transform, false);
            RectTransform srt = safe.AddComponent<RectTransform>();
            srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one;
            srt.offsetMin = Vector2.zero; srt.offsetMax = Vector2.zero;
            safe.AddComponent<SafeAreaFitter>().Apply();

            // Clean Top Title Header + Top-Right Auto-Update Version Pill
            GameObject header = MakePanel(safe.transform, "HomeHeader", new Color(0f, 0f, 0f, 0f),
                new Vector2(0.03f, 0.85f), new Vector2(0.97f, 0.98f), Vector2.zero, Vector2.zero);
            Text titleTxt = MakeStretchText(header.transform, "Title", "GHẾ TÊN LỬA — 12 CON GIÁP", 44,
                new Vector2(0.16f, 0.36f), new Vector2(0.84f, 1f), new Color(1f, 0.82f, 0.30f), TextAnchor.MiddleCenter);
            titleTxt.resizeTextForBestFit = true; titleTxt.resizeTextMinSize = 24; titleTxt.resizeTextMaxSize = 46;
            Text subTxt = MakeStretchText(header.transform, "Sub", "22 Lá Bài · 2–10 Người Chơi · Chơi PC & Điện Thoại · Offline AI · Online & LAN", 18,
                new Vector2(0.10f, 0f), new Vector2(0.90f, 0.38f), new Color(0.76f, 0.94f, 0.90f), TextAnchor.MiddleCenter);
            subTxt.resizeTextForBestFit = true; subTxt.resizeTextMinSize = 11; subTxt.resizeTextMaxSize = 18;

            _homeUpdateBtn = MakeAnchoredButton(header.transform, "UpdateBtn",
                $"v{RocketUpdateLogic.CurrentAppVersion} · CẬP NHẬT",
                new Vector2(0.845f, 0.42f), new Vector2(1f, 0.90f),
                new Color(0.14f, 0.22f, 0.36f, 0.95f), OnHomeUpdateButtonClicked, radius: 14, fontSize: 13);
            _homeUpdateBtnText = _homeUpdateBtn.GetComponentInChildren<Text>();
            _homeUpdateBtnBorder = UiRoundedStyle.AddBorder(_homeUpdateBtn.transform, new Color(0.45f, 0.78f, 1f, 0.48f), 14, 2);

            // LEFT CARD (52%): Clean 4 x 3 Rounded Grid of ALL 12 Con Giáp!
            GameObject leftCard = MakeRoundedPanel(safe.transform, "ZodiacCard", new Color(0.07f, 0.09f, 0.16f, 0.90f),
                new Vector2(0.03f, 0.11f), new Vector2(0.54f, 0.83f), Vector2.zero, Vector2.zero, 24,
                new Color(1f, 0.84f, 0.42f, 0.22f));
            MakeStretchText(leftCard.transform, "ZodiacHdr", "CHỌN NHÂN VẬT 12 CON GIÁP", 20,
                new Vector2(0.03f, 0.89f), new Vector2(0.97f, 0.98f), new Color(1f, 0.86f, 0.46f), TextAnchor.MiddleLeft);

            GameObject gridHost = new GameObject("ZodiacGrid");
            gridHost.transform.SetParent(leftCard.transform, false);
            RectTransform grt = gridHost.AddComponent<RectTransform>();
            grt.anchorMin = new Vector2(0.03f, 0.15f);
            grt.anchorMax = new Vector2(0.97f, 0.87f);
            grt.offsetMin = Vector2.zero; grt.offsetMax = Vector2.zero;

            _zodiacButtons.Clear();
            _zodiacBorders.Clear();
            for (int id = 0; id < ZodiacCharacterCatalog.Count; id++)
            {
                int capturedId = id;
                int row = id / 4;
                int col = id % 4;
                float x0 = col * 0.25f + 0.008f;
                float x1 = (col + 1) * 0.25f - 0.008f;
                float y1 = 1f - row * (1f / 3f) - 0.018f;
                float y0 = 1f - (row + 1) * (1f / 3f) + 0.018f;

                Color accent = ZodiacCharacterCatalog.PedestalAccent(id);
                bool sel = id == _selectedZodiacId;
                Color btnBg = sel ? Color.Lerp(accent, Color.black, 0.24f) : new Color(0.13f, 0.15f, 0.24f, 0.96f);
                Button b = MakeAnchoredButton(gridHost.transform, $"Zodiac_{id}",
                    $"<b>{ZodiacCharacterCatalog.AnimalLabel(id)}</b>\n<size=13>{ZodiacCharacterCatalog.Name(id)}</size>",
                    new Vector2(x0, y0), new Vector2(x1, y1), btnBg, () => SelectZodiac(capturedId), radius: 16);

                // Vibrant top color bar inside rounded button
                GameObject strip = MakeRoundedPanel(b.transform, "Accent", accent,
                    new Vector2(0.10f, 0.87f), new Vector2(0.90f, 0.95f), Vector2.zero, Vector2.zero, 6);
                strip.GetComponent<Image>().raycastTarget = false;
                Image bdr = UiRoundedStyle.AddBorder(b.transform, sel ? new Color(1f, 0.86f, 0.30f, 1f) : new Color(1f, 1f, 1f, 0.10f), 16, sel ? 4 : 2);
                _zodiacButtons.Add(b);
                _zodiacBorders.Add(bdr);
            }

            // Selected character description pill at bottom of Left Card
            GameObject descPill = MakeRoundedPanel(leftCard.transform, "DescPill", new Color(0.05f, 0.07f, 0.12f, 0.86f),
                new Vector2(0.03f, 0.025f), new Vector2(0.97f, 0.13f), Vector2.zero, Vector2.zero, 14);
            _selectedZodiacDesc = MakeStretchText(descPill.transform, "Desc",
                $"<b>{ZodiacCharacterCatalog.Name(_selectedZodiacId)}</b> — {ZodiacCharacterCatalog.Description(_selectedZodiacId)}", 16,
                new Vector2(0.03f, 0.05f), new Vector2(0.97f, 0.95f), new Color(1f, 0.93f, 0.78f), TextAnchor.MiddleCenter);
            _selectedZodiacDesc.resizeTextForBestFit = true; _selectedZodiacDesc.resizeTextMinSize = 11; _selectedZodiacDesc.resizeTextMaxSize = 17;

            // RIGHT CARD (41%): Player Name + Freely Selectable Player Count (2..10) + Big Primary Play CTA + Online/LAN!
            GameObject rightCard = MakeRoundedPanel(safe.transform, "PlayCard", new Color(0.07f, 0.09f, 0.16f, 0.90f),
                new Vector2(0.56f, 0.11f), new Vector2(0.97f, 0.83f), Vector2.zero, Vector2.zero, 24,
                new Color(1f, 0.84f, 0.42f, 0.22f));

            MakeStretchText(rightCard.transform, "NameLbl", "TÊN NGƯỜI CHƠI (LƯU TỰ ĐỘNG)", 14,
                new Vector2(0.05f, 0.91f), new Vector2(0.95f, 0.97f), new Color(0.76f, 0.84f, 0.94f), TextAnchor.MiddleLeft);
            _nameInput = MakeAnchoredInput(rightCard.transform, "NameInput", _savedPlayerName,
                new Vector2(0.05f, 0.81f), new Vector2(0.625f, 0.905f), "Nhập tên của bạn...", maxChars: 18);
            _nameInput.onEndEdit.AddListener(val => ApplyAndSavePlayerName(val, notifySession: false));

            MakeAnchoredButton(rightCard.transform, "RandomNameBtn", "GỢI Ý",
                new Vector2(0.64f, 0.81f), new Vector2(0.785f, 0.905f), new Color(0.28f, 0.34f, 0.52f),
                () => { PlayClick(); ApplyAndSavePlayerName(PickRandomFunName(), notifySession: false); }, radius: 12, fontSize: 13);
            MakeAnchoredButton(rightCard.transform, "OpenRenameBtn", "ĐỔI TÊN",
                new Vector2(0.80f, 0.81f), new Vector2(0.95f, 0.905f), new Color(0.20f, 0.50f, 0.72f),
                () => { PlayClick(); OpenNameModal(allowCancel: true); }, radius: 12, fontSize: 13);

            // PLAYER COUNT SELECTOR (2 .. 10 players — [-] N [+] + quick chips 2, 4, 6, 8, 10!)
            GameObject cntBox = MakeRoundedPanel(rightCard.transform, "PlayerCountBox", new Color(0.05f, 0.07f, 0.13f, 0.90f),
                new Vector2(0.05f, 0.675f), new Vector2(0.95f, 0.79f), Vector2.zero, Vector2.zero, 16,
                new Color(1f, 0.82f, 0.34f, 0.34f));
            MakeStretchText(cntBox.transform, "CntLbl", "SỐ NGƯỜI CHƠI (2–10)", 13,
                new Vector2(0.03f, 0.56f), new Vector2(0.54f, 0.96f), new Color(1f, 0.86f, 0.44f), TextAnchor.MiddleLeft);

            // [-]  4  [+] stepper on left half
            MakeAnchoredButton(cntBox.transform, "CntMinus", "−",
                new Vector2(0.03f, 0.10f), new Vector2(0.145f, 0.54f), new Color(0.24f, 0.28f, 0.40f),
                () => SelectPlayerCount(_selectedPlayerCount - 1), radius: 10, fontSize: 20);
            _playerCountText = MakeStretchText(cntBox.transform, "CntValue", $"{_selectedPlayerCount} NGƯỜI", 17,
                new Vector2(0.155f, 0.08f), new Vector2(0.395f, 0.56f), Color.white, TextAnchor.MiddleCenter);
            MakeAnchoredButton(cntBox.transform, "CntPlus", "+",
                new Vector2(0.405f, 0.10f), new Vector2(0.52f, 0.54f), new Color(0.24f, 0.28f, 0.40f),
                () => SelectPlayerCount(_selectedPlayerCount + 1), radius: 10, fontSize: 20);

            // Quick 1-tap preset chips (2, 4, 6, 8, 10) on right half
            _presetCountBtns.Clear();
            int[] presets = { 2, 4, 6, 8, 10 };
            for (int pi = 0; pi < presets.Length; pi++)
            {
                int val = presets[pi];
                float px0 = 0.545f + pi * 0.088f;
                float px1 = px0 + 0.080f;
                bool active = val == _selectedPlayerCount;
                Button pb = MakeAnchoredButton(cntBox.transform, "Preset_" + val, val.ToString(),
                    new Vector2(px0, 0.14f), new Vector2(px1, 0.86f),
                    active ? new Color(0.88f, 0.56f, 0.14f) : new Color(0.16f, 0.19f, 0.28f),
                    () => SelectPlayerCount(val), radius: 10, fontSize: 15);
                Image pbdr = UiRoundedStyle.AddBorder(pb.transform,
                    active ? new Color(1f, 0.90f, 0.38f, 1f) : new Color(1f, 1f, 1f, 0.14f), 10, active ? 3 : 2);
                _presetCountBtns.Add((val, pb, pbdr));
            }

            // GIANT Primary CTA button (reflects chosen player count!)
            Button playMainBtn = MakeAnchoredButton(rightCard.transform, "StartOffline",
                $"▶  CHƠI NGAY (1 vs {_selectedPlayerCount - 1} AI)",
                new Vector2(0.05f, 0.525f), new Vector2(0.95f, 0.655f),
                new Color(0.90f, 0.32f, 0.18f),
                () => { PlayClick(); StartOfflineMatch(GetCurrentPlayerName(), _selectedZodiacId, _selectedPlayerCount - 1); }, radius: 18, fontSize: 22);
            UiRoundedStyle.AddBorder(playMainBtn.transform, new Color(1f, 0.86f, 0.42f, 0.85f), 18, 3);
            _playMainBtnText = playMainBtn.GetComponentInChildren<Text>();

            // Secondary row: Quick 10-player Party Mode + 28 Animation Studio
            MakeAnchoredButton(rightCard.transform, "Start10Party",
                "ĐẠI CHIẾN 10 NGƯỜI",
                new Vector2(0.05f, 0.405f), new Vector2(0.485f, 0.505f),
                new Color(0.18f, 0.58f, 0.44f),
                () => { PlayClick(); SelectPlayerCount(10); StartOfflineMatch(GetCurrentPlayerName(), _selectedZodiacId, 9); }, radius: 14, fontSize: 16);

            MakeAnchoredButton(rightCard.transform, "OpenShowcaseBtn",
                "XEM 28 ANIMATION",
                new Vector2(0.515f, 0.405f), new Vector2(0.95f, 0.505f),
                new Color(0.84f, 0.56f, 0.14f),
                () => { PlayClick(); ShowAnimationShowcase(); }, radius: 14, fontSize: 16);

            // Clean Online / LAN Group Card
            GameObject netBox = MakeRoundedPanel(rightCard.transform, "OnlineBox", new Color(0.05f, 0.07f, 0.13f, 0.88f),
                new Vector2(0.05f, 0.035f), new Vector2(0.95f, 0.385f), Vector2.zero, Vector2.zero, 18,
                new Color(0.36f, 0.74f, 1f, 0.24f));
            MakeStretchText(netBox.transform, "NetHdr", "CHƠI ONLINE / LAN CÙNG BẠN BÈ (TỐI ĐA 10 NGƯỜI)", 14,
                new Vector2(0.04f, 0.80f), new Vector2(0.96f, 0.96f), new Color(0.55f, 0.88f, 1f), TextAnchor.MiddleLeft);

            Button createOnlineBtn = MakeAnchoredButton(netBox.transform, "CreateOnline",
                $"TẠO PHÒNG ONLINE\n<size=11>({_selectedPlayerCount} người · Unity Relay)</size>",
                new Vector2(0.04f, 0.43f), new Vector2(0.485f, 0.77f),
                new Color(0.16f, 0.46f, 0.82f),
                () => { PlayClick(); _session.CreateOnlineRoom(GetCurrentPlayerName(), _selectedZodiacId, _selectedPlayerCount); }, radius: 14, fontSize: 15);
            _createOnlineBtnText = createOnlineBtn.GetComponentInChildren<Text>();

            Button createLanBtn = MakeAnchoredButton(netBox.transform, "CreateLan",
                $"TẠO PHÒNG LAN\n<size=11>({_selectedPlayerCount} người · Cùng Wi-Fi)</size>",
                new Vector2(0.515f, 0.43f), new Vector2(0.96f, 0.77f),
                new Color(0.40f, 0.30f, 0.74f),
                () => { PlayClick(); _session.CreateLanRoom(GetCurrentPlayerName(), _selectedZodiacId, _selectedPlayerCount); }, radius: 14, fontSize: 15);
            _createLanBtnText = createLanBtn.GetComponentInChildren<Text>();

            _roomCodeInput = MakeAnchoredInput(netBox.transform, "RoomCodeInput", "",
                new Vector2(0.04f, 0.07f), new Vector2(0.64f, 0.37f), "Nhập Mã Phòng hoặc IP Wi-Fi...", maxChars: 32);
            MakeAnchoredButton(netBox.transform, "JoinRoomBtn", "VÀO PHÒNG",
                new Vector2(0.66f, 0.07f), new Vector2(0.96f, 0.37f),
                new Color(0.20f, 0.62f, 0.54f),
                () => { PlayClick(); _session.JoinOnlineRoom(GetCurrentPlayerName(), _roomCodeInput.text, _selectedZodiacId); }, radius: 14, fontSize: 16);

            // Compact Bottom Tip Pill
            GameObject tipBar = MakeRoundedPanel(safe.transform, "HomeTip", new Color(0.06f, 0.08f, 0.14f, 0.82f),
                new Vector2(0.03f, 0.02f), new Vector2(0.97f, 0.085f), Vector2.zero, Vector2.zero, 14);
            _homeStatusText = MakeStretchText(tipBar.transform, "HomeStatus",
                "Mẹo: Chạm 1 lần vào lá bài để xem kỹ, chạm lần 2 để ĐÁNH · Dầu + Lửa = PHÓNG LUÔN · Dù Cứu Sinh tự bung ngoài Trái Đất!", 15,
                new Vector2(0.02f, 0.05f), new Vector2(0.98f, 0.95f), new Color(0.84f, 0.90f, 0.96f), TextAnchor.MiddleCenter);
            _homeStatusText.resizeTextForBestFit = true; _homeStatusText.resizeTextMinSize = 11; _homeStatusText.resizeTextMaxSize = 16;
        }

        private void BuildShowcaseUI()
        {
            _showcasePanel = MakePanel(_safeRoot, "ShowcasePanel", new Color(0f, 0f, 0f, 0f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            // Sleek Edge-Anchored Top Studio Bar (adapts cleanly to any phone or desktop width!)
            GameObject top = MakePanel(_showcasePanel.transform, "ShowTop", new Color(0.04f, 0.05f, 0.10f, 0.86f),
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -66f), Vector2.zero);

            Text showTitle = MakeStretchText(top.transform, "Title", "PHÒNG XEM 28 ANIMATION 3D", 20,
                new Vector2(0.015f, 0.10f), new Vector2(0.38f, 0.90f), new Color(1f, 0.82f, 0.30f), TextAnchor.MiddleLeft);
            showTitle.resizeTextForBestFit = true; showTitle.resizeTextMinSize = 14; showTitle.resizeTextMaxSize = 21;

            GameObject rightBtns = new GameObject("TopBtns");
            rightBtns.transform.SetParent(top.transform, false);
            RectTransform rbrt = rightBtns.AddComponent<RectTransform>();
            rbrt.anchorMin = new Vector2(0.39f, 0.12f); rbrt.anchorMax = new Vector2(0.985f, 0.88f);
            rbrt.offsetMin = Vector2.zero; rbrt.offsetMax = Vector2.zero;
            HorizontalLayoutGroup hlg = rightBtns.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f; hlg.childControlWidth = true; hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = true;

            Button camBtn = MakeLayoutButton(rightBtns.transform, "RotateCamBtn", "GÓC NHÌN: GHẾ 1",
                new Color(0.22f, 0.44f, 0.70f), () =>
                {
                    PlayClick();
                    _showcaseCamSeatIndex = (_showcaseCamSeatIndex + 1) % 4;
                    ApplyShowcaseCamera();
                });
            _showcaseCamBtnText = camBtn.GetComponentInChildren<Text>();

            MakeLayoutButton(rightBtns.transform, "AutoAllBtn", "CHẠY TẤT CẢ",
                new Color(0.84f, 0.34f, 0.18f), () =>
                {
                    PlayClick();
                    if (_showcaseAutoPlayRoutine != null) { StopCoroutine(_showcaseAutoPlayRoutine); _showcaseAutoPlayRoutine = null; }
                    _showcaseAutoPlayRoutine = StartCoroutine(AutoPlayAllShowcaseRoutine());
                });

            MakeLayoutButton(rightBtns.transform, "ShowSoundBtn", "ÂM THANH",
                new Color(0.18f, 0.44f, 0.48f), ToggleSound);

            MakeLayoutButton(rightBtns.transform, "BackMenuBtn", "VỀ MENU",
                new Color(0.46f, 0.20f, 0.24f), () => { PlayClick(); ShowHome(); });

            // Clean Caption Pill
            GameObject cap = MakeRoundedPanel(_showcasePanel.transform, "ShowCap", new Color(0.05f, 0.07f, 0.13f, 0.86f),
                new Vector2(0.08f, 1f), new Vector2(0.92f, 1f), new Vector2(0f, -112f), new Vector2(0f, -72f), 16,
                new Color(1f, 1f, 1f, 0.14f));
            _showcaseStatusText = MakeStretchText(cap.transform, "CapTxt", "Vuốt & chạm bất kỳ lá bài nào bên dưới để xem animation 3D!", 16,
                new Vector2(0.02f, 0.05f), new Vector2(0.98f, 0.95f), Color.white, TextAnchor.MiddleCenter);
            _showcaseStatusText.resizeTextForBestFit = true; _showcaseStatusText.resizeTextMinSize = 11; _showcaseStatusText.resizeTextMaxSize = 17;

            // Touch-Scrollable Bottom Showcase Grid (big readable rounded buttons on BOTH phone & PC!)
            GameObject tray = MakePanel(_showcasePanel.transform, "ShowTray", new Color(0.03f, 0.04f, 0.09f, 0.90f),
                new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 224f));

            ScrollRect sr = CreateScrollView(tray.transform, "ShowScroll",
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(12f, 8f), new Vector2(-12f, -8f),
                horizontal: false, vertical: true, out RectTransform content);
            GridLayoutGroup grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(216f, 54f);
            grid.spacing = new Vector2(8f, 8f);
            grid.childAlignment = TextAnchor.UpperCenter;
            grid.padding = new RectOffset(4, 4, 4, 4);
            ContentSizeFitter csf = content.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var entries = GetAllShowcaseEntries();
            for (int i = 0; i < entries.Length; i++)
            {
                int idx = i;
                string btnLabel = $"<b>{entries[i].label}</b>\n<size=11><color=#FFF4D2>{entries[i].func}</color></size>";
                MakeLayoutButton(content, "AnimBtn_" + i, btnLabel, entries[i].color, () =>
                {
                    if (_showcaseAutoPlayRoutine != null) { StopCoroutine(_showcaseAutoPlayRoutine); _showcaseAutoPlayRoutine = null; }
                    PlayShowcaseItem(entries[idx]);
                }, radius: 12);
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
            UpdateTableScaleForSeatCount(4);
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
            _lobbyPanel = MakePanel(_canvas.transform, "LobbyPanel", new Color(0.035f, 0.05f, 0.105f, 0.88f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            GameObject safe = new GameObject("LobbySafe");
            safe.transform.SetParent(_lobbyPanel.transform, false);
            RectTransform srt = safe.AddComponent<RectTransform>();
            srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one;
            srt.offsetMin = Vector2.zero; srt.offsetMax = Vector2.zero;
            safe.AddComponent<SafeAreaFitter>().Apply();

            _lobbyTitleText = MakeStretchText(safe.transform, "LobbyTitle", "PHÒNG CHỜ ONLINE — GHẾ TÊN LỬA", 32,
                new Vector2(0.05f, 0.89f), new Vector2(0.95f, 0.97f), new Color(1f, 0.82f, 0.30f), TextAnchor.MiddleCenter);

            // Room Code Banner + Copy Code + Live Rename Button!
            GameObject codeBar = MakeRoundedPanel(safe.transform, "RoomCodeBar", new Color(0.08f, 0.11f, 0.20f, 0.94f),
                new Vector2(0.14f, 0.79f), new Vector2(0.86f, 0.88f), Vector2.zero, Vector2.zero, 18,
                new Color(0.38f, 0.92f, 0.82f, 0.45f));
            _lobbyCodeText = MakeStretchText(codeBar.transform, "RoomCodeLbl", "MÃ PHÒNG: ---", 26,
                new Vector2(0.03f, 0.08f), new Vector2(0.56f, 0.92f), new Color(0.45f, 0.96f, 0.86f), TextAnchor.MiddleCenter);
            _lobbyCodeText.resizeTextForBestFit = true; _lobbyCodeText.resizeTextMinSize = 16; _lobbyCodeText.resizeTextMaxSize = 28;
            MakeAnchoredButton(codeBar.transform, "CopyCodeBtn", "SAO CHÉP MÃ",
                new Vector2(0.58f, 0.14f), new Vector2(0.78f, 0.86f), new Color(0.20f, 0.50f, 0.74f), () =>
                {
                    PlayClick();
                    if (_session != null && !string.IsNullOrEmpty(_session.RoomCode))
                    {
                        GUIUtility.systemCopyBuffer = _session.RoomCode;
                        OnSessionStatus($"Đã sao chép mã phòng: {_session.RoomCode}");
                    }
                }, radius: 14, fontSize: 15);
            MakeAnchoredButton(codeBar.transform, "LobbyRenameBtn", "ĐỔI TÊN",
                new Vector2(0.795f, 0.14f), new Vector2(0.975f, 0.86f), new Color(0.78f, 0.52f, 0.14f),
                () => { PlayClick(); OpenNameModal(allowCancel: true); }, radius: 14, fontSize: 15);

            // Dynamic 2..10 Player Slots Container (clean 1-row or 2-row GridLayout!)
            GameObject slotsGo = new GameObject("LobbySlots");
            slotsGo.transform.SetParent(safe.transform, false);
            _lobbySlotsRoot = slotsGo.AddComponent<RectTransform>();
            _lobbySlotsRoot.anchorMin = new Vector2(0.04f, 0.53f);
            _lobbySlotsRoot.anchorMax = new Vector2(0.96f, 0.77f);
            _lobbySlotsRoot.offsetMin = Vector2.zero; _lobbySlotsRoot.offsetMax = Vector2.zero;
            GridLayoutGroup slotGrid = slotsGo.AddComponent<GridLayoutGroup>();
            slotGrid.cellSize = new Vector2(268f, 92f);
            slotGrid.spacing = new Vector2(10f, 10f);
            slotGrid.childAlignment = TextAnchor.MiddleCenter;

            // Host / Player Actions Row
            GameObject actRow = new GameObject("LobbyActions");
            actRow.transform.SetParent(safe.transform, false);
            RectTransform art = actRow.AddComponent<RectTransform>();
            art.anchorMin = new Vector2(0.14f, 0.45f); art.anchorMax = new Vector2(0.86f, 0.535f);
            art.offsetMin = Vector2.zero; art.offsetMax = Vector2.zero;
            HorizontalLayoutGroup ahlg = actRow.AddComponent<HorizontalLayoutGroup>();
            ahlg.spacing = 14f; ahlg.childControlWidth = true; ahlg.childControlHeight = true;
            ahlg.childForceExpandWidth = true; ahlg.childForceExpandHeight = true;

            _lobbyAddBotBtn = MakeLayoutButton(actRow.transform, "AddBotBtn", "+ THÊM AI VÀO BÀN",
                new Color(0.28f, 0.44f, 0.68f), () => { PlayClick(); _session.AddBotToOnlineLobby(); }, radius: 16);
            _lobbyStartBtn = MakeLayoutButton(actRow.transform, "StartOnlineBtn", "▶ BẮT ĐẦU VÁN!",
                new Color(0.88f, 0.30f, 0.18f), () => { PlayClick(); _session.RequestStartMatch(); }, radius: 16);
            MakeLayoutButton(actRow.transform, "LeaveLobbyBtn", "RỜI PHÒNG",
                new Color(0.42f, 0.20f, 0.24f), () => { PlayClick(); ShowHome(); }, radius: 16);

            // Lobby Chat & Voice Box
            GameObject chatBg = MakeRoundedPanel(safe.transform, "LobbyChatBg", new Color(0.07f, 0.09f, 0.16f, 0.94f),
                new Vector2(0.14f, 0.11f), new Vector2(0.86f, 0.42f), Vector2.zero, Vector2.zero, 18,
                new Color(1f, 1f, 1f, 0.14f));
            _lobbyChatLog = MakeStretchText(chatBg.transform, "ChatLog", "Chat phòng sẵn sàng...", 16,
                new Vector2(0.03f, 0.30f), new Vector2(0.97f, 0.94f), new Color(0.90f, 0.94f, 0.98f), TextAnchor.UpperLeft);
            _lobbyChatInput = MakeAnchoredInput(chatBg.transform, "ChatInput", "",
                new Vector2(0.03f, 0.06f), new Vector2(0.71f, 0.26f), "Nhắn tin cho cả phòng...");
            MakeAnchoredButton(chatBg.transform, "SendChatBtn", "GỬI",
                new Vector2(0.73f, 0.06f), new Vector2(0.85f, 0.26f), new Color(0.20f, 0.60f, 0.44f), () =>
                {
                    _session.SendChat(_lobbyChatInput.text);
                    _lobbyChatInput.text = string.Empty;
                }, radius: 12, fontSize: 16);
            Button lobbyMicBtn = MakeAnchoredButton(chatBg.transform, "LobbyMicBtn", "MIC",
                new Vector2(0.87f, 0.06f), new Vector2(0.97f, 0.26f), new Color(0.38f, 0.28f, 0.62f), () => { PlayClick(); _session.ToggleMic(); }, radius: 12, fontSize: 15);
            _lobbyMicBtnBg = lobbyMicBtn.GetComponent<Image>();
            _lobbyMicBtnText = lobbyMicBtn.GetComponentInChildren<Text>();

            _lobbyVoiceText = MakeStretchText(safe.transform, "VoiceStatus", "Voice: TẮT", 15,
                new Vector2(0.05f, 0.055f), new Vector2(0.95f, 0.10f), new Color(0.74f, 0.86f, 0.96f), TextAnchor.MiddleCenter);
            _lobbyStatusText = MakeStretchText(safe.transform, "LobbyStatus", "", 16,
                new Vector2(0.05f, 0.01f), new Vector2(0.95f, 0.055f), new Color(1f, 0.86f, 0.42f), TextAnchor.MiddleCenter);

            _lobbyPanel.SetActive(false);
        }

        private void BuildGameUI()
        {
            _gamePanel = MakePanel(_safeRoot, "GamePanel", new Color(0f, 0f, 0f, 0f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            // 1. Sleek Gradient Top HUD Bar (edge-anchored: Left Info Pill | Center Turn Pill | Right Action Buttons!)
            GameObject topGrad = MakePanel(_gamePanel.transform, "TopGrad", new Color(0.03f, 0.04f, 0.08f, 0.84f),
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -72f), Vector2.zero);
            Image tgImg = topGrad.GetComponent<Image>();
            tgImg.sprite = UiRoundedStyle.GetVerticalGradientSprite(solidAtBottom: false);
            tgImg.raycastTarget = false;

            // Left compact match stats pill
            GameObject infoPill = MakeRoundedPanel(_gamePanel.transform, "TopInfoPill", new Color(0.06f, 0.08f, 0.15f, 0.88f),
                new Vector2(0.012f, 1f), new Vector2(0.32f, 1f), new Vector2(0f, -60f), new Vector2(0f, -10f), 20,
                new Color(1f, 0.84f, 0.40f, 0.25f));
            _topInfoText = MakeStretchText(infoPill.transform, "TopInfo", "↻ · 4/4 · RÚT: 96", 17,
                new Vector2(0.04f, 0.05f), new Vector2(0.96f, 0.95f), new Color(1f, 0.84f, 0.36f), TextAnchor.MiddleCenter);
            _topInfoText.resizeTextForBestFit = true; _topInfoText.resizeTextMinSize = 12; _topInfoText.resizeTextMaxSize = 18;

            // Center prominent Turn Badge pill
            GameObject turnPill = MakeRoundedPanel(_gamePanel.transform, "TurnPill", new Color(0.08f, 0.16f, 0.14f, 0.92f),
                new Vector2(0.34f, 1f), new Vector2(0.66f, 1f), new Vector2(0f, -62f), new Vector2(0f, -8f), 22,
                new Color(0.42f, 0.95f, 0.72f, 0.60f));
            _turnBadgeBg = turnPill.GetComponent<Image>();
            _turnBadgeText = MakeStretchText(turnPill.transform, "TurnBadge", "LƯỢT CỦA BẠN", 20,
                new Vector2(0.04f, 0.05f), new Vector2(0.96f, 0.95f), new Color(0.48f, 0.98f, 0.76f), TextAnchor.MiddleCenter);
            _turnBadgeText.resizeTextForBestFit = true; _turnBadgeText.resizeTextMinSize = 13; _turnBadgeText.resizeTextMaxSize = 21;

            // Right utility buttons (HorizontalLayoutGroup -> NEVER clips on phones!)
            GameObject utilRow = new GameObject("TopUtilityBtns");
            utilRow.transform.SetParent(_gamePanel.transform, false);
            RectTransform urt = utilRow.AddComponent<RectTransform>();
            urt.anchorMin = new Vector2(0.68f, 1f); urt.anchorMax = new Vector2(0.988f, 1f);
            urt.offsetMin = new Vector2(0f, -60f); urt.offsetMax = new Vector2(0f, -10f);
            HorizontalLayoutGroup uhlg = utilRow.AddComponent<HorizontalLayoutGroup>();
            uhlg.spacing = 8f; uhlg.childControlWidth = true; uhlg.childControlHeight = true;
            uhlg.childForceExpandWidth = true; uhlg.childForceExpandHeight = true;

            MakeLayoutButton(utilRow.transform, "ChatToggleBtn", "CHAT", new Color(0.20f, 0.36f, 0.58f),
                () => { PlayClick(); if (_ingameChatPanel != null) _ingameChatPanel.SetActive(!_ingameChatPanel.activeSelf); }, radius: 14);
            Button micBtn = MakeLayoutButton(utilRow.transform, "MicBtn", "MIC: TẮT", new Color(0.34f, 0.24f, 0.56f),
                () => { PlayClick(); _session.ToggleMic(); }, radius: 14);
            _micBtnBg = micBtn.GetComponent<Image>();
            _micToggleText = micBtn.GetComponentInChildren<Text>();
            Button soundBtn = MakeLayoutButton(utilRow.transform, "SoundBtn", "ÂM: BẬT", new Color(0.16f, 0.42f, 0.46f),
                ToggleSound, radius: 14);
            _soundToggleText = soundBtn.GetComponentInChildren<Text>();
            MakeLayoutButton(utilRow.transform, "MenuBtn", "THOÁT", new Color(0.46f, 0.18f, 0.22f),
                () => { PlayClick(); ShowHome(); }, radius: 14);

            // 2. Clean Floating Action Ticker Pill
            GameObject banner = MakeRoundedPanel(_gamePanel.transform, "StatusBanner", new Color(0.05f, 0.07f, 0.13f, 0.82f),
                new Vector2(0.20f, 1f), new Vector2(0.80f, 1f), new Vector2(0f, -108f), new Vector2(0f, -70f), 16,
                new Color(1f, 1f, 1f, 0.14f));
            _statusBanner = MakeStretchText(banner.transform, "BannerText", "Sẵn sàng!", 16,
                new Vector2(0.02f, 0.05f), new Vector2(0.98f, 0.95f), Color.white, TextAnchor.MiddleCenter);
            _statusBanner.resizeTextForBestFit = true; _statusBanner.resizeTextMinSize = 11; _statusBanner.resizeTextMaxSize = 17;

            // 3. Edge-Anchored Opponent Status Pills (Visual Slots 1=Left, 2=Top-Right-of-Center, 3=Right)
            //    Tucked neatly in the upper sky margins clear of plush ears/hats on BOTH 16:9 desktop & 20:9 phones!
            Vector2[] oppMin = { new Vector2(0f, 0.80f), new Vector2(0.5f, 1f), new Vector2(1f, 0.80f) };
            Vector2[] oppMax = { new Vector2(0f, 0.80f), new Vector2(0.5f, 1f), new Vector2(1f, 0.80f) };
            Vector2[] oppOffMin = { new Vector2(14f, -32f), new Vector2(126f, -178f), new Vector2(-246f, -32f) };
            Vector2[] oppOffMax = { new Vector2(246f, 32f), new Vector2(362f, -116f), new Vector2(-14f, 32f) };
            for (int i = 0; i < 3; i++)
            {
                GameObject pill = MakeRoundedPanel(_gamePanel.transform, "OppPill_" + i, new Color(0.06f, 0.08f, 0.15f, 0.86f),
                    oppMin[i], oppMax[i], oppOffMin[i], oppOffMax[i], 16);
                _opponentBorders[i] = UiRoundedStyle.AddBorder(pill.transform, new Color(1f, 1f, 1f, 0.18f), 16, 3);
                _opponentPills[i] = MakeStretchText(pill.transform, "Txt", "", 15,
                    new Vector2(0.04f, 0.06f), new Vector2(0.96f, 0.94f), Color.white, TextAnchor.MiddleCenter);
                _opponentPills[i].resizeTextForBestFit = true; _opponentPills[i].resizeTextMinSize = 11; _opponentPills[i].resizeTextMaxSize = 15;
                pill.SetActive(false);
            }

            // 3b. Compact Touch-Scrollable Opponent Strip for 5..10 Player Matches (zero clutter over 3D plush circle!)
            _multiOppStripObj = MakeRoundedPanel(_gamePanel.transform, "MultiOppStrip", new Color(0.04f, 0.06f, 0.11f, 0.72f),
                new Vector2(0.015f, 1f), new Vector2(0.985f, 1f), new Vector2(0f, -168f), new Vector2(0f, -114f), 16,
                new Color(1f, 1f, 1f, 0.10f));
            CreateScrollView(_multiOppStripObj.transform, "OppStripScroll",
                Vector2.zero, Vector2.one, new Vector2(8f, 4f), new Vector2(-8f, -4f),
                horizontal: true, vertical: false, out _multiOppStripContent);
            HorizontalLayoutGroup ohlg = _multiOppStripContent.gameObject.AddComponent<HorizontalLayoutGroup>();
            ohlg.spacing = 6f;
            ohlg.padding = new RectOffset(6, 6, 2, 2);
            ohlg.childAlignment = TextAnchor.MiddleCenter;
            ohlg.childControlWidth = false; ohlg.childControlHeight = false;
            ohlg.childForceExpandWidth = false; ohlg.childForceExpandHeight = false;
            ContentSizeFitter ocsf = _multiOppStripContent.gameObject.AddComponent<ContentSizeFitter>();
            ocsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            ocsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
            _multiOppStripObj.SetActive(false);

            // 4. Compact Rounded In-Game Chat Drawer
            _ingameChatPanel = MakeRoundedPanel(_gamePanel.transform, "IngameChat", new Color(0.05f, 0.07f, 0.14f, 0.94f),
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-416f, -396f), new Vector2(-14f, -76f), 18,
                new Color(0.40f, 0.75f, 1f, 0.35f));
            _ingameChatLog = MakeStretchText(_ingameChatPanel.transform, "Log", "Chat phòng...", 14,
                new Vector2(0.04f, 0.22f), new Vector2(0.96f, 0.95f), new Color(0.92f, 0.95f, 0.99f), TextAnchor.UpperLeft);
            _ingameChatInput = MakeAnchoredInput(_ingameChatPanel.transform, "In", "",
                new Vector2(0.04f, 0.05f), new Vector2(0.74f, 0.19f), "Nhắn tin...");
            MakeAnchoredButton(_ingameChatPanel.transform, "Send", "GỬI",
                new Vector2(0.76f, 0.05f), new Vector2(0.96f, 0.19f), new Color(0.20f, 0.60f, 0.44f), () =>
                {
                    _session.SendChat(_ingameChatInput.text);
                    _ingameChatInput.text = string.Empty;
                }, radius: 10, fontSize: 15);
            _ingameChatPanel.SetActive(false);

            // 5. Soft-Gradient Bottom Hand Dock + Smooth Touch-Scrollable Illustrated Card Hand + Right-Edge Giant Draw Button!
            GameObject bottom = MakePanel(_gamePanel.transform, "BottomTray", new Color(0.03f, 0.04f, 0.08f, 0.92f),
                new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 246f));
            Image botImg = bottom.GetComponent<Image>();
            botImg.sprite = UiRoundedStyle.GetVerticalGradientSprite(solidAtBottom: true);
            botImg.raycastTarget = false;

            // Touch-swipeable horizontal ScrollRect for hand cards (works effortlessly with 3 OR 12+ cards on phones!)
            _handScrollRect = CreateScrollView(bottom.transform, "HandScroll",
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(14f, 6f), new Vector2(-226f, -2f),
                horizontal: true, vertical: false, out _handContent);
            HorizontalLayoutGroup handHlg = _handContent.gameObject.AddComponent<HorizontalLayoutGroup>();
            handHlg.spacing = 10f;
            handHlg.padding = new RectOffset(10, 10, 20, 6);
            handHlg.childAlignment = TextAnchor.LowerCenter;
            handHlg.childControlWidth = false;
            handHlg.childControlHeight = false;
            handHlg.childForceExpandWidth = false;
            handHlg.childForceExpandHeight = false;
            ContentSizeFitter handCsf = _handContent.gameObject.AddComponent<ContentSizeFitter>();
            handCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            handCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            // Giant Right-Edge Thumb-Friendly DRAW Button (with Rocket Chair CardBack emblem!)
            GameObject drawGo = new GameObject("DrawButton");
            drawGo.transform.SetParent(bottom.transform, false);
            RectTransform drt = drawGo.AddComponent<RectTransform>();
            drt.anchorMin = new Vector2(1f, 0f);
            drt.anchorMax = new Vector2(1f, 0f);
            drt.offsetMin = new Vector2(-214f, 14f);
            drt.offsetMax = new Vector2(-14f, 210f);
            Image dImg = drawGo.AddComponent<Image>();
            UiRoundedStyle.ApplyRounded(dImg, new Color(0.88f, 0.34f, 0.16f), 22);
            _drawButtonBorder = UiRoundedStyle.AddBorder(drawGo.transform, new Color(1f, 0.88f, 0.42f, 0.85f), 22, 4);
            _drawButton = drawGo.AddComponent<Button>();
            _drawButton.onClick.AddListener(OnDrawClicked);

            Sprite backSp = CardArtCatalog.GetCardBackSprite();
            if (backSp != null)
            {
                GameObject dArt = new GameObject("DrawDeckArt");
                dArt.transform.SetParent(drawGo.transform, false);
                RectTransform dart = dArt.AddComponent<RectTransform>();
                dart.anchorMin = new Vector2(0.5f, 0.67f);
                dart.anchorMax = new Vector2(0.5f, 0.67f);
                dart.sizeDelta = new Vector2(78f, 78f);
                Image dArtImg = dArt.AddComponent<Image>();
                dArtImg.sprite = backSp;
                dArtImg.preserveAspect = true;
                dArtImg.raycastTarget = false;
                UiRoundedStyle.AddBorder(dArt.transform, new Color(1f, 0.90f, 0.45f, 0.72f), 10, 2);
            }

            _drawButtonText = MakeStretchText(drawGo.transform, "Text", "<b>RÚT BÀI</b>\n<size=13>(Kết thúc lượt)</size>", 20,
                new Vector2(0.06f, 0.06f), new Vector2(0.94f, backSp != null ? 0.44f : 0.92f), Color.white, TextAnchor.MiddleCenter);
            _drawButtonText.resizeTextForBestFit = true; _drawButtonText.resizeTextMinSize = 12; _drawButtonText.resizeTextMaxSize = 20;
        }

        private void BuildPopupsUI()
        {
            // 1. PRIORITY REACTION WINDOW BANNER (big touch buttons!)
            _reactionBanner = MakeRoundedPanel(_safeRoot, "ReactionBanner", new Color(0.16f, 0.06f, 0.12f, 0.96f),
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-460f, -264f), new Vector2(460f, -118f), 22,
                new Color(1f, 0.42f, 0.48f, 0.85f));
            _reactionBannerText = MakeStretchText(_reactionBanner.transform, "ReactionText", "ĐANG CHỜ PHẢN ỨNG...", 20,
                new Vector2(0.03f, 0.56f), new Vector2(0.97f, 0.94f), new Color(1f, 0.90f, 0.36f), TextAnchor.MiddleCenter);
            _reactionBannerText.resizeTextForBestFit = true; _reactionBannerText.resizeTextMinSize = 14; _reactionBannerText.resizeTextMaxSize = 21;

            GameObject reactRow = new GameObject("ReactBtnRow");
            reactRow.transform.SetParent(_reactionBanner.transform, false);
            RectTransform rrt = reactRow.AddComponent<RectTransform>();
            rrt.anchorMin = new Vector2(0.04f, 0.10f); rrt.anchorMax = new Vector2(0.96f, 0.52f);
            rrt.offsetMin = Vector2.zero; rrt.offsetMax = Vector2.zero;
            HorizontalLayoutGroup rhlg = reactRow.AddComponent<HorizontalLayoutGroup>();
            rhlg.spacing = 12f; rhlg.childControlWidth = true; rhlg.childControlHeight = true;
            rhlg.childForceExpandWidth = true; rhlg.childForceExpandHeight = true;

            _reactCancelBtn = MakeLayoutButton(reactRow.transform, "ReactCancelBtn", "CHẶN ĐÒN!", new Color(0.86f, 0.16f, 0.18f), OnReactCancelClicked, radius: 14);
            _reactCancelBtnText = _reactCancelBtn.GetComponentInChildren<Text>();
            _reactCounterBtn = MakeLayoutButton(reactRow.transform, "ReactCounterBtn", "PHẢN ĐÒN!", new Color(0.68f, 0.22f, 0.84f), OnReactCounterClicked, radius: 14);
            _reactCounterBtnText = _reactCounterBtn.GetComponentInChildren<Text>();
            MakeLayoutButton(reactRow.transform, "ReactPassBtn", "BỎ QUA", new Color(0.28f, 0.30f, 0.38f), () => { PlayClick(); _session.RequestPassReaction(); }, radius: 14);

            // 2. DOT LUA PROMPT (big unmistakable touch buttons + fiery DotLua emblem!)
            _firePromptPanel = MakeRoundedPanel(_safeRoot, "FirePrompt", new Color(0.16f, 0.05f, 0.05f, 0.97f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-390f, -165f), new Vector2(390f, 165f), 24,
                new Color(1f, 0.44f, 0.18f, 0.90f));
            Sprite fireSp = CardArtCatalog.GetSprite(RocketCardType.DotLua);
            if (fireSp != null)
            {
                GameObject fIcon = new GameObject("FirePromptIcon");
                fIcon.transform.SetParent(_firePromptPanel.transform, false);
                RectTransform firt = fIcon.AddComponent<RectTransform>();
                firt.anchorMin = new Vector2(0.12f, 0.69f); firt.anchorMax = new Vector2(0.12f, 0.69f);
                firt.sizeDelta = new Vector2(104f, 104f);
                Image fiImg = fIcon.AddComponent<Image>();
                fiImg.sprite = fireSp; fiImg.preserveAspect = true; fiImg.raycastTarget = false;
                UiRoundedStyle.AddBorder(fIcon.transform, new Color(1f, 0.72f, 0.25f, 0.92f), 12, 3);
            }
            _firePromptText = MakeStretchText(_firePromptPanel.transform, "FireText", "BẠN RÚT TRÚNG ĐỐT LỬA!", 21,
                new Vector2(fireSp != null ? 0.23f : 0.05f, 0.45f), new Vector2(0.95f, 0.92f), new Color(1f, 0.84f, 0.32f), TextAnchor.MiddleCenter);
            _firePromptText.resizeTextForBestFit = true; _firePromptText.resizeTextMinSize = 15; _firePromptText.resizeTextMaxSize = 22;
            _fireUseDefuseBtn = MakeAnchoredButton(_firePromptPanel.transform, "UseDefuse", "DẬP LỬA & GIẤU LẠI",
                new Vector2(0.05f, 0.10f), new Vector2(0.485f, 0.38f), new Color(0.16f, 0.66f, 0.46f), () =>
                {
                    PlayClick();
                    int maxIdx = _pub != null ? _pub.DrawPileCount : 10;
                    _session.RequestResolveDotLua(true, UnityEngine.Random.Range(0, maxIdx + 1));
                }, radius: 16, fontSize: 18);
            Button takeFuseBtn = MakeAnchoredButton(_firePromptPanel.transform, "TakeFuse", "CHỊU CHÁY NGÒI",
                new Vector2(0.515f, 0.10f), new Vector2(0.95f, 0.38f), new Color(0.84f, 0.24f, 0.18f), () =>
                {
                    PlayClick();
                    _session.RequestResolveDotLua(false, 0);
                }, radius: 16, fontSize: 18);
            _fireTakeFuseBtnText = takeFuseBtn.GetComponentInChildren<Text>();

            // 3. TARGET PICKER PANEL (Vertical ScrollView -> comfortably lists up to 9 opponents on phone & PC!)
            _targetPickerPanel = MakeRoundedPanel(_safeRoot, "TargetPicker", new Color(0.07f, 0.09f, 0.17f, 0.97f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-370f, -230f), new Vector2(370f, 230f), 24,
                new Color(1f, 0.82f, 0.32f, 0.72f));
            _targetPickerTitle = MakeStretchText(_targetPickerPanel.transform, "TargetTitle", "CHỌN MỤC TIÊU", 22,
                new Vector2(0.04f, 0.84f), new Vector2(0.96f, 0.96f), new Color(1f, 0.84f, 0.32f), TextAnchor.MiddleCenter);
            _targetPickerTitle.resizeTextForBestFit = true; _targetPickerTitle.resizeTextMinSize = 14; _targetPickerTitle.resizeTextMaxSize = 23;
            CreateScrollView(_targetPickerPanel.transform, "TargetScroll",
                new Vector2(0.05f, 0.21f), new Vector2(0.95f, 0.82f), Vector2.zero, Vector2.zero,
                horizontal: false, vertical: true, out _targetButtonList);
            VerticalLayoutGroup tvlg = _targetButtonList.gameObject.AddComponent<VerticalLayoutGroup>();
            tvlg.spacing = 8f; tvlg.padding = new RectOffset(4, 4, 4, 4);
            tvlg.childControlWidth = true; tvlg.childControlHeight = false;
            tvlg.childForceExpandWidth = true; tvlg.childForceExpandHeight = false;
            ContentSizeFitter tcsf = _targetButtonList.gameObject.AddComponent<ContentSizeFitter>();
            tcsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            MakeAnchoredButton(_targetPickerPanel.transform, "CancelTarget", "HỦY",
                new Vector2(0.32f, 0.04f), new Vector2(0.68f, 0.17f), new Color(0.34f, 0.22f, 0.26f),
                () => { PlayClick(); _targetPickerPanel.SetActive(false); }, radius: 14, fontSize: 17);

            // 4. UNIVERSAL INTERACTIVE CARD CHOICE POPUP (Scrollable Horizontal Row -> illustrated cards!)
            _choicePopupPanel = MakeRoundedPanel(_safeRoot, "ChoicePopup", new Color(0.06f, 0.09f, 0.16f, 0.97f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-520f, -252f), new Vector2(520f, 252f), 26,
                new Color(1f, 0.84f, 0.36f, 0.65f));
            _choicePopupTitle = MakeStretchText(_choicePopupPanel.transform, "Title", "LỰA CHỌN", 25,
                new Vector2(0.04f, 0.84f), new Vector2(0.96f, 0.96f), new Color(1f, 0.86f, 0.34f), TextAnchor.MiddleCenter);
            _choicePopupTitle.resizeTextForBestFit = true; _choicePopupTitle.resizeTextMinSize = 16; _choicePopupTitle.resizeTextMaxSize = 26;
            _choicePopupSubtitle = MakeStretchText(_choicePopupPanel.transform, "Sub", "", 16,
                new Vector2(0.04f, 0.75f), new Vector2(0.96f, 0.84f), new Color(0.84f, 0.92f, 0.98f), TextAnchor.MiddleCenter);
            _choicePopupSubtitle.resizeTextForBestFit = true; _choicePopupSubtitle.resizeTextMinSize = 12; _choicePopupSubtitle.resizeTextMaxSize = 17;

            CreateScrollView(_choicePopupPanel.transform, "ChoiceScroll",
                new Vector2(0.03f, 0.20f), new Vector2(0.97f, 0.74f), Vector2.zero, Vector2.zero,
                horizontal: true, vertical: false, out _choicePopupGrid);
            HorizontalLayoutGroup chlg = _choicePopupGrid.gameObject.AddComponent<HorizontalLayoutGroup>();
            chlg.spacing = 12f;
            chlg.padding = new RectOffset(14, 14, 6, 6);
            chlg.childAlignment = TextAnchor.MiddleCenter;
            chlg.childControlWidth = false; chlg.childControlHeight = false;
            chlg.childForceExpandWidth = false; chlg.childForceExpandHeight = false;
            ContentSizeFitter ccsf = _choicePopupGrid.gameObject.AddComponent<ContentSizeFitter>();
            ccsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            ccsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            _choicePopupFooter = new GameObject("ChoiceFooter");
            _choicePopupFooter.transform.SetParent(_choicePopupPanel.transform, false);
            RectTransform frt = _choicePopupFooter.AddComponent<RectTransform>();
            frt.anchorMin = new Vector2(0.28f, 0.04f); frt.anchorMax = new Vector2(0.72f, 0.19f);
            frt.offsetMin = Vector2.zero; frt.offsetMax = Vector2.zero;
            _choiceConfirmBtn = MakeAnchoredButton(_choicePopupFooter.transform, "ConfirmBtn", "TIẾP THEO →",
                Vector2.zero, Vector2.one, new Color(0.18f, 0.64f, 0.46f), null, radius: 16, fontSize: 19);
            _choiceConfirmBtnText = _choiceConfirmBtn.GetComponentInChildren<Text>();

            HideAllPopups();
        }

        private void BuildWinnerUI()
        {
            _winnerPanel = MakePanel(_canvas.transform, "WinnerPanel", new Color(0.04f, 0.05f, 0.11f, 0.88f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            GameObject winCard = MakeRoundedPanel(_winnerPanel.transform, "WinCard", new Color(0.08f, 0.10f, 0.18f, 0.96f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-420f, -210f), new Vector2(420f, 210f), 28,
                new Color(1f, 0.84f, 0.30f, 0.85f));
            _winnerTitleText = MakeStretchText(winCard.transform, "WinnerTitle", "CHIẾN THẮNG!", 40,
                new Vector2(0.06f, 0.50f), new Vector2(0.94f, 0.92f), new Color(1f, 0.84f, 0.28f), TextAnchor.MiddleCenter);
            _winnerTitleText.resizeTextForBestFit = true; _winnerTitleText.resizeTextMinSize = 22; _winnerTitleText.resizeTextMaxSize = 44;
            Button again = MakeAnchoredButton(winCard.transform, "PlayAgain", "▶  CHƠI VÁN MỚI",
                new Vector2(0.18f, 0.26f), new Vector2(0.82f, 0.45f), new Color(0.20f, 0.66f, 0.44f), () =>
                {
                    PlayClick();
                    if (_session.IsOffline) StartOfflineMatch(GetCurrentPlayerName(), _selectedZodiacId, _lastOfflineBotCount);
                    else if (_session.IsHost) _session.RequestStartMatch();
                }, radius: 18, fontSize: 22);
            _winnerPlayAgainBtnObj = again.gameObject;
            MakeAnchoredButton(winCard.transform, "BackHome", "VỀ MÀN HÌNH CHÍNH",
                new Vector2(0.22f, 0.07f), new Vector2(0.78f, 0.22f), new Color(0.28f, 0.24f, 0.38f),
                () => { PlayClick(); ShowHome(); }, radius: 14, fontSize: 17);
            _winnerPanel.SetActive(false);
        }

        private void BuildNameModalUI()
        {
            _nameModalPanel = MakePanel(_canvas.transform, "NameModalOverlay", new Color(0.02f, 0.03f, 0.07f, 0.84f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            GameObject card = MakeRoundedPanel(_nameModalPanel.transform, "NameModalCard", new Color(0.08f, 0.10f, 0.19f, 0.98f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-360f, -195f), new Vector2(360f, 195f), 26,
                new Color(1f, 0.84f, 0.34f, 0.82f));

            Text title = MakeStretchText(card.transform, "ModalTitle", "ĐẶT TÊN NGƯỜI CHƠI", 28,
                new Vector2(0.06f, 0.78f), new Vector2(0.94f, 0.94f), new Color(1f, 0.84f, 0.32f), TextAnchor.MiddleCenter);
            title.resizeTextForBestFit = true; title.resizeTextMinSize = 18; title.resizeTextMaxSize = 30;

            Text sub = MakeStretchText(card.transform, "ModalSub",
                "Tên hiển thị trên nhân vật 3D, phòng Online/LAN và bảng chiến thắng (tối đa 18 ký tự)", 14,
                new Vector2(0.06f, 0.65f), new Vector2(0.94f, 0.77f), new Color(0.78f, 0.88f, 0.96f), TextAnchor.MiddleCenter);
            sub.fontStyle = FontStyle.Normal;
            sub.resizeTextForBestFit = true; sub.resizeTextMinSize = 11; sub.resizeTextMaxSize = 15;

            _nameModalInput = MakeAnchoredInput(card.transform, "ModalNameInput", _savedPlayerName,
                new Vector2(0.07f, 0.44f), new Vector2(0.93f, 0.61f), "Nhập tên của bạn...", maxChars: 18);
            _nameModalInput.onValueChanged.AddListener(UpdateNameModalCounter);
            _nameModalInput.onSubmit.AddListener(_ => ConfirmNameModal());

            _nameModalCountText = MakeStretchText(card.transform, "CharCount", "0/18 ký tự", 13,
                new Vector2(0.68f, 0.35f), new Vector2(0.93f, 0.43f), new Color(0.68f, 0.76f, 0.86f), TextAnchor.MiddleRight);
            _nameModalCountText.fontStyle = FontStyle.Normal;

            _nameModalErrorText = MakeStretchText(card.transform, "ModalError", "", 13,
                new Vector2(0.07f, 0.35f), new Vector2(0.67f, 0.43f), new Color(1f, 0.44f, 0.40f), TextAnchor.MiddleLeft);

            // Random funny nickname + Confirm + optional Close buttons!
            MakeAnchoredButton(card.transform, "ModalRandBtn", "★ TÊN NGẪU NHIÊN",
                new Vector2(0.07f, 0.19f), new Vector2(0.47f, 0.33f), new Color(0.28f, 0.36f, 0.56f), () =>
                {
                    PlayClick();
                    string rnd = PickRandomFunName();
                    _nameModalInput.text = rnd;
                    UpdateNameModalCounter(rnd);
                }, radius: 14, fontSize: 15);

            Button confirmBtn = MakeAnchoredButton(card.transform, "ModalConfirmBtn", "✓ LƯU TÊN",
                new Vector2(0.50f, 0.19f), new Vector2(0.93f, 0.33f), new Color(0.18f, 0.64f, 0.44f),
                ConfirmNameModal, radius: 14, fontSize: 17);
            UiRoundedStyle.AddBorder(confirmBtn.transform, new Color(0.60f, 1f, 0.80f, 0.75f), 14, 2);

            Button closeBtn = MakeAnchoredButton(card.transform, "ModalCloseBtn", "ĐÓNG",
                new Vector2(0.34f, 0.045f), new Vector2(0.66f, 0.155f), new Color(0.28f, 0.24f, 0.34f),
                () => { PlayClick(); _nameModalPanel.SetActive(false); }, radius: 12, fontSize: 14);
            _nameModalCloseBtn = closeBtn.gameObject;

            _nameModalPanel.SetActive(false);
        }

        private void LoadSavedProfile()
        {
            string stored = PlayerPrefs.GetString(PrefPlayerName, string.Empty);
            string clean = RocketChairGameEngine.SanitizePlayerName(stored);
            _savedPlayerName = string.IsNullOrEmpty(clean) ? "Người chơi" : clean;
            if (PlayerPrefs.HasKey(PrefZodiacId))
                _selectedZodiacId = ZodiacCharacterCatalog.Normalize(PlayerPrefs.GetInt(PrefZodiacId, 3));
        }

        private string GetCurrentPlayerName()
        {
            string typed = _nameInput != null ? _nameInput.text : _savedPlayerName;
            string clean = RocketChairGameEngine.SanitizePlayerName(typed);
            if (string.IsNullOrEmpty(clean)) clean = _savedPlayerName;
            if (string.IsNullOrEmpty(clean)) clean = "Người chơi";
            ApplyAndSavePlayerName(clean, notifySession: false);
            return clean;
        }

        private void ApplyAndSavePlayerName(string rawName, bool notifySession)
        {
            string clean = RocketChairGameEngine.SanitizePlayerName(rawName);
            if (string.IsNullOrEmpty(clean)) return;
            _savedPlayerName = clean;
            if (_nameInput != null && _nameInput.text != clean) _nameInput.text = clean;
            if (UnityEngine.Application.isPlaying)
            {
                PlayerPrefs.SetString(PrefPlayerName, clean);
                PlayerPrefs.Save();
            }
            if (notifySession && _session != null && _session.IsConnected && !_session.IsOffline)
                _session.RequestRename(clean);
            if (_homeStatusText != null && _homePanel != null && _homePanel.activeSelf)
                _homeStatusText.text = $"Đã lưu tên của bạn: <b>{clean}</b>!";
        }

        private string PickRandomFunName()
        {
            string pick = FunRandomNames[UnityEngine.Random.Range(0, FunRandomNames.Length)];
            if (pick == _savedPlayerName && FunRandomNames.Length > 1)
                pick = FunRandomNames[(Array.IndexOf(FunRandomNames, pick) + 1) % FunRandomNames.Length];
            return pick;
        }

        public void OpenNameModal(bool allowCancel = true)
        {
            if (_nameModalPanel == null) return;
            string cur = _nameInput != null && !string.IsNullOrWhiteSpace(_nameInput.text) ? _nameInput.text : _savedPlayerName;
            if (cur == "Người chơi" && !allowCancel) cur = string.Empty;
            _nameModalInput.text = cur;
            UpdateNameModalCounter(cur);
            if (_nameModalErrorText != null) _nameModalErrorText.text = string.Empty;
            if (_nameModalCloseBtn != null) _nameModalCloseBtn.SetActive(allowCancel);
            _nameModalPanel.SetActive(true);
            _nameModalPanel.transform.SetAsLastSibling();
            if (UnityEngine.Application.isPlaying && !UnityEngine.Application.isMobilePlatform)
                _nameModalInput.ActivateInputField();
        }

        private void UpdateNameModalCounter(string text)
        {
            int len = RocketChairGameEngine.SanitizePlayerName(text).Length;
            if (_nameModalCountText != null) _nameModalCountText.text = $"{len}/18 ký tự";
            if (_nameModalErrorText != null && len > 0) _nameModalErrorText.text = string.Empty;
        }

        private void ConfirmNameModal()
        {
            PlayClick();
            string clean = RocketChairGameEngine.SanitizePlayerName(_nameModalInput != null ? _nameModalInput.text : string.Empty);
            if (string.IsNullOrEmpty(clean))
            {
                if (_nameModalErrorText != null) _nameModalErrorText.text = "Hãy nhập tên (hoặc bấm Tên Ngẫu Nhiên)!";
                return;
            }
            ApplyAndSavePlayerName(clean, notifySession: true);
            if (_nameModalPanel != null) _nameModalPanel.SetActive(false);
        }

        // ============================================================
        // AUTO-UPDATER UI MODAL (PC Auto-Replace & Android APK Installer)
        // ============================================================
        private void BuildUpdateModalUI()
        {
            _updateModalPanel = MakePanel(_canvas.transform, "UpdateModalOverlay", new Color(0.02f, 0.03f, 0.07f, 0.86f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            GameObject card = MakeRoundedPanel(_updateModalPanel.transform, "UpdateModalCard", new Color(0.07f, 0.10f, 0.19f, 0.98f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-410f, -245f), new Vector2(410f, 245f), 26,
                new Color(0.38f, 0.94f, 0.72f, 0.82f));

            Text title = MakeStretchText(card.transform, "UpdTitle", "CÓ BẢN CẬP NHẬT MỚI!", 28,
                new Vector2(0.05f, 0.84f), new Vector2(0.95f, 0.96f), new Color(0.45f, 0.98f, 0.74f), TextAnchor.MiddleCenter);
            title.resizeTextForBestFit = true; title.resizeTextMinSize = 18; title.resizeTextMaxSize = 30;

            GameObject verPill = MakeRoundedPanel(card.transform, "VerPill", new Color(0.05f, 0.07f, 0.13f, 0.92f),
                new Vector2(0.06f, 0.73f), new Vector2(0.94f, 0.83f), Vector2.zero, Vector2.zero, 12,
                new Color(1f, 0.84f, 0.34f, 0.38f));
            _updateVersionText = MakeStretchText(verPill.transform, "VerTxt",
                $"Hiện tại: v{RocketUpdateLogic.CurrentAppVersion}  →  Bản mới: v2.2.0", 16,
                new Vector2(0.04f, 0.06f), new Vector2(0.96f, 0.94f), new Color(1f, 0.88f, 0.42f), TextAnchor.MiddleCenter);
            _updateVersionText.resizeTextForBestFit = true; _updateVersionText.resizeTextMinSize = 12; _updateVersionText.resizeTextMaxSize = 17;

            GameObject notesBox = MakeRoundedPanel(card.transform, "NotesBox", new Color(0.05f, 0.07f, 0.13f, 0.88f),
                new Vector2(0.06f, 0.36f), new Vector2(0.94f, 0.70f), Vector2.zero, Vector2.zero, 14,
                new Color(1f, 1f, 1f, 0.12f));
            _updateNotesText = MakeStretchText(notesBox.transform, "NotesTxt", "", 15,
                new Vector2(0.04f, 0.06f), new Vector2(0.96f, 0.94f), new Color(0.90f, 0.94f, 0.98f), TextAnchor.UpperLeft);
            _updateNotesText.fontStyle = FontStyle.Normal;
            _updateNotesText.resizeTextForBestFit = true; _updateNotesText.resizeTextMinSize = 11; _updateNotesText.resizeTextMaxSize = 15;

            // Live Download Progress Bar
            _updateProgressRoot = MakeRoundedPanel(card.transform, "ProgressBg", new Color(0.04f, 0.06f, 0.11f, 0.95f),
                new Vector2(0.06f, 0.25f), new Vector2(0.94f, 0.335f), Vector2.zero, Vector2.zero, 10,
                new Color(0.38f, 0.82f, 1f, 0.40f));
            GameObject fillGo = MakeRoundedPanel(_updateProgressRoot.transform, "ProgressFill", new Color(0.20f, 0.72f, 0.50f, 1f),
                new Vector2(0f, 0f), new Vector2(0.01f, 1f), Vector2.zero, Vector2.zero, 10);
            _updateProgressFill = fillGo.GetComponent<RectTransform>();
            _updateProgressText = MakeStretchText(_updateProgressRoot.transform, "ProgressTxt", "0%", 14,
                new Vector2(0.03f, 0f), new Vector2(0.97f, 1f), Color.white, TextAnchor.MiddleCenter);
            _updateProgressRoot.SetActive(false);

            _updateStatusText = MakeStretchText(card.transform, "StatusTxt", "", 13,
                new Vector2(0.06f, 0.185f), new Vector2(0.94f, 0.245f), new Color(0.76f, 0.92f, 1f), TextAnchor.MiddleCenter);
            _updateStatusText.resizeTextForBestFit = true; _updateStatusText.resizeTextMinSize = 10; _updateStatusText.resizeTextMaxSize = 14;

            _updateDownloadBtn = MakeAnchoredButton(card.transform, "UpdDownloadBtn", "TẢI & CẬP NHẬT NGAY",
                new Vector2(0.06f, 0.045f), new Vector2(0.50f, 0.17f), new Color(0.16f, 0.64f, 0.44f), () =>
                {
                    PlayClick();
                    if (_updater != null) _updater.StartDownloadAndInstall();
                }, radius: 14, fontSize: 16);
            UiRoundedStyle.AddBorder(_updateDownloadBtn.transform, new Color(0.60f, 1f, 0.80f, 0.80f), 14, 2);
            _updateDownloadBtnText = _updateDownloadBtn.GetComponentInChildren<Text>();

            MakeAnchoredButton(card.transform, "UpdBrowserBtn", "MỞ TRANG TẢI",
                new Vector2(0.52f, 0.045f), new Vector2(0.75f, 0.17f), new Color(0.18f, 0.44f, 0.74f), () =>
                {
                    PlayClick();
                    if (_updater != null) _updater.OpenReleasePageFallback();
                }, radius: 14, fontSize: 14);

            _updateLaterBtn = MakeAnchoredButton(card.transform, "UpdLaterBtn", "ĐỂ SAU",
                new Vector2(0.77f, 0.045f), new Vector2(0.94f, 0.17f), new Color(0.32f, 0.24f, 0.34f), () =>
                {
                    PlayClick();
                    if (_updater != null && _updater.IsDownloading)
                        _updater.CancelDownload();
                    else if (_updateModalPanel != null)
                        _updateModalPanel.SetActive(false);
                }, radius: 14, fontSize: 14);
            _updateLaterBtnText = _updateLaterBtn.GetComponentInChildren<Text>();

            _updateModalPanel.SetActive(false);
        }

        private void OnHomeUpdateButtonClicked()
        {
            PlayClick();
            if (_updater == null) return;
            if (_updater.HasAvailableUpdate)
            {
                OpenUpdateModal(_updater.LatestInfo);
                return;
            }
            _updater.CheckForUpdates(isManual: true);
        }

        private void OnUpdateCheckCompleted(RocketReleaseInfo info, bool isManual)
        {
            if (info == null) return;
            if (info.IsNewer)
            {
                if (_homeUpdateBtn != null)
                    _homeUpdateBtn.GetComponent<Image>().color = new Color(0.16f, 0.62f, 0.42f, 0.98f);
                if (_homeUpdateBtnBorder != null)
                    _homeUpdateBtnBorder.color = new Color(1f, 0.90f, 0.36f, 1f);
                if (_homeUpdateBtnText != null)
                    _homeUpdateBtnText.text = $"▲ BẢN MỚI v{info.NormalizedVersion}!";

                // Open modal automatically when on Home screen (and Name Modal isn't blocking first-time setup!)
                bool canPopup = isManual || (_homePanel != null && _homePanel.activeSelf &&
                    (_nameModalPanel == null || !_nameModalPanel.activeSelf));
                if (canPopup) OpenUpdateModal(info);
            }
            else if (isManual)
            {
                if (_homeStatusText != null)
                    _homeStatusText.text = $"Bạn đang dùng bản mới nhất <b>v{RocketUpdateLogic.CurrentAppVersion}</b>!";
            }
        }

        private void OnUpdateCheckFailed(string err, bool isManual)
        {
            if (isManual && _homeStatusText != null)
                _homeStatusText.text = $"Không kiểm tra được cập nhật ({err}).";
        }

        private void OnUpdateDownloadProgress(float pct, long gotBytes, long totalBytes)
        {
            if (_updateProgressRoot != null && !_updateProgressRoot.activeSelf)
                _updateProgressRoot.SetActive(true);
            if (_updateProgressFill != null)
                _updateProgressFill.anchorMax = new Vector2(Mathf.Clamp(pct, 0.02f, 1f), 1f);
            if (_updateProgressText != null)
            {
                int percent = Mathf.RoundToInt(pct * 100f);
                string sizeStr = totalBytes > 0
                    ? $" ({RocketUpdateLogic.FormatBytes(gotBytes)} / {RocketUpdateLogic.FormatBytes(totalBytes)})"
                    : "";
                _updateProgressText.text = $"Đang tải: {percent}%{sizeStr}";
            }
        }

        private void OnUpdateStatusMessage(string msg)
        {
            if (_updateStatusText != null) _updateStatusText.text = msg;
            if (_homeStatusText != null && _homePanel != null && _homePanel.activeSelf)
                _homeStatusText.text = msg;
        }

        private void OnUpdateBusyChanged(bool busy)
        {
            bool downloading = _updater != null && _updater.IsDownloading;
            if (_updateDownloadBtn != null) _updateDownloadBtn.interactable = !downloading;
            if (_updateDownloadBtnText != null) _updateDownloadBtnText.text = downloading ? "ĐANG TẢI..." : "TẢI & CẬP NHẬT NGAY";
            if (_updateLaterBtnText != null) _updateLaterBtnText.text = downloading ? "HỦY TẢI" : "ĐỂ SAU";
            if (!downloading && _updateProgressRoot != null && (_updater == null || !_updater.IsDownloading))
            {
                if (_homeUpdateBtn != null) _homeUpdateBtn.interactable = !busy;
            }
        }

        public void OpenUpdateModal(RocketReleaseInfo info)
        {
            if (_updateModalPanel == null || info == null) return;
            string sizePart = info.AssetSizeBytes > 0 ? $"  ({RocketUpdateLogic.FormatBytes(info.AssetSizeBytes)})" : "";
            _updateVersionText.text = $"Hiện tại: v{RocketUpdateLogic.CurrentAppVersion}   →   Mới nhất: v{info.NormalizedVersion}{sizePart}";
            _updateNotesText.text = info.ReleaseNotes;
            if (_updateStatusText != null)
                _updateStatusText.text = UnityEngine.Application.platform == RuntimePlatform.Android
                    ? "Bấm tải để cài bản APK mới trực tiếp trên điện thoại!"
                    : "Bấm tải để game tự cập nhật & khởi động lại tự động!";
            if (_updateProgressRoot != null) _updateProgressRoot.SetActive(false);
            if (_updateDownloadBtn != null) _updateDownloadBtn.interactable = true;
            if (_updateDownloadBtnText != null) _updateDownloadBtnText.text = "TẢI & CẬP NHẬT NGAY";
            if (_updateLaterBtnText != null) _updateLaterBtnText.text = "ĐỂ SAU";
            _updateModalPanel.SetActive(true);
            _updateModalPanel.transform.SetAsLastSibling();
        }

        public void ShowUpdateModalForPreview()
        {
            OpenUpdateModal(new RocketReleaseInfo
            {
                TagName = "v2.2.0",
                NormalizedVersion = "2.2.0",
                Title = "Ghế Tên Lửa — 12 Con Giáp v2.2.0",
                ReleaseNotes = "• Cơ chế tự cập nhật 1 chạm trên cả PC (tự tải, giải nén & khởi động lại) và Android (tự mở trình cài APK).\n• Hỗ trợ Chặn Phản Đòn (5 giây) và chuỗi Khôi phục Phản Đòn.\n• Bộ 24 hình ảnh lá bài minh họa sắc nét & bảng tên 3D cho 2–10 người chơi.",
                AssetName = "GheTenLua_Mobile.apk",
                AssetSizeBytes = 64560000,
                IsNewer = true
            });
            OnUpdateDownloadProgress(0.64f, 41318400, 64560000);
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
            int maxSlots = Mathf.Clamp(_pub.MaxRoomPlayers > 0 ? _pub.MaxRoomPlayers : (_session != null ? _session.RoomMaxPlayers : _selectedPlayerCount),
                RocketChairGameEngine.MinSupportedPlayers, RocketChairGameEngine.MaxSupportedPlayers);
            if (_lobbyTitleText != null)
                _lobbyTitleText.text = $"PHÒNG CHỜ ONLINE ({players.Length}/{maxSlots} NGƯỜI)";

            GridLayoutGroup slotGrid = _lobbySlotsRoot.GetComponent<GridLayoutGroup>();
            if (slotGrid != null)
            {
                bool twoRows = maxSlots > 5;
                int cols = twoRows ? Mathf.CeilToInt(maxSlots / 2f) : maxSlots;
                float cw = Mathf.Clamp((1380f - (cols - 1) * 10f) / Mathf.Max(1, cols), 220f, 310f);
                slotGrid.cellSize = new Vector2(cw, twoRows ? 88f : 138f);
            }

            for (int i = 0; i < maxSlots; i++)
            {
                RocketPlayerPublicSnapshot p = i < players.Length ? players[i] : null;
                Color bg = p != null ? Color.Lerp(ZodiacCharacterCatalog.PedestalAccent(p.ZodiacId), Color.black, 0.44f) : new Color(0.10f, 0.12f, 0.19f, 0.88f);
                GameObject card = new GameObject("Slot_" + i);
                card.transform.SetParent(_lobbySlotsRoot, false);
                card.AddComponent<RectTransform>();
                Image img = card.AddComponent<Image>();
                UiRoundedStyle.ApplyRounded(img, bg, 16);
                UiRoundedStyle.AddBorder(card.transform, p != null ? new Color(1f, 0.86f, 0.42f, 0.55f) : new Color(1f, 1f, 1f, 0.14f), 16, 3);
                string roleTag = p != null
                    ? (p.IsBot ? "AI Bot" : (p.Id == LocalPlayerId ? (p.Id == 0 ? "Chủ phòng · Bạn" : "Bạn") : (p.Id == 0 ? "Chủ phòng" : "Người chơi")))
                    : "";
                string txt = p != null
                    ? $"<b>{p.Name}</b>\n{ZodiacCharacterCatalog.AnimalLabel(p.ZodiacId)}\n<size=12>{roleTag}</size>"
                    : $"<color=#8899AA>Ghế #{i + 1}\n(Đang chờ...)</color>";
                Text t = MakeStretchText(card.transform, "Txt", txt, 16, new Vector2(0.05f, 0.06f), new Vector2(0.95f, 0.94f), Color.white, TextAnchor.MiddleCenter);
                t.resizeTextForBestFit = true; t.resizeTextMinSize = 11; t.resizeTextMaxSize = 17;
            }

            if (_lobbyAddBotBtn != null) _lobbyAddBotBtn.gameObject.SetActive(_session != null && _session.CanAddBot);
            if (_lobbyStartBtn != null)
            {
                _lobbyStartBtn.gameObject.SetActive(_session != null && _session.IsHost);
                _lobbyStartBtn.interactable = players.Length >= 2;
            }
        }

        private void UpdateTopInfoText()
        {
            if (_pub == null || _pub.Players == null || _topInfoText == null) return;
            int alive = _pub.Players.Count(p => !p.IsEliminated);
            string dir = _pub.PlayDirection > 0 ? "VÒNG XUÔI" : "VÒNG NGƯỢC";
            string roomTag = (!_session.IsOffline && !string.IsNullOrEmpty(_pub.RoomCode)) ? $" · {_pub.RoomCode}" : "";
            string pingTag = (!_session.IsOffline && _session.PingMs >= 0) ? $" · ⚡{_session.PingMs}ms" : "";
            _topInfoText.text = $"{dir} · {alive}/{_pub.Players.Length} · RÚT: {_pub.DrawPileCount}{roomTag}{pingTag}";
        }

        private void RefreshGameplayUI()
        {
            if (_pub == null || _pub.Players == null) return;

            int myId = LocalPlayerId;
            RocketPlayerPublicSnapshot me = _pub.Players.FirstOrDefault(p => p.Id == myId);
            RocketPlayerPublicSnapshot cur = _pub.Players.FirstOrDefault(p => p.Id == _pub.CurrentPlayerId);
            UpdateTopInfoText();

            bool myTurn = (RocketGamePhase)_pub.Phase == RocketGamePhase.Playing && _pub.CurrentPlayerId == myId && me != null && !me.IsEliminated;
            bool meShocked = me != null && me.IsShocked;

            if (meShocked)
            {
                _turnBadgeText.text = "⚡ CHÍCH ĐIỆN! BỐC HOẶC CHẶN!";
                _turnBadgeText.color = new Color(0.45f, 0.96f, 1f);
                if (_turnBadgeBg != null) _turnBadgeBg.color = new Color(0.06f, 0.18f, 0.28f, 0.94f);
            }
            else if (myTurn)
            {
                string extra = me.TurnsRemaining > 1 ? $" (x{me.TurnsRemaining})" : "";
                string oilTag = me.IsOiled ? " · DẦU" : "";
                string fuseTag = me.FuseTurns > 0 ? $" · NGÒI {me.FuseTurns}" : "";
                _turnBadgeText.text = $"★ LƯỢT CỦA {me.Name.ToUpperInvariant()}{extra}{fuseTag}{oilTag}";
                _turnBadgeText.color = new Color(0.48f, 0.98f, 0.74f);
                if (_turnBadgeBg != null) _turnBadgeBg.color = new Color(0.08f, 0.22f, 0.16f, 0.94f);
            }
            else
            {
                _turnBadgeText.text = $"LƯỢT: {(cur != null ? cur.Name : "")}";
                _turnBadgeText.color = new Color(1f, 0.84f, 0.42f);
                if (_turnBadgeBg != null) _turnBadgeBg.color = new Color(0.12f, 0.10f, 0.18f, 0.92f);
            }

            if (!_isBusyAnimating) _statusBanner.text = _pub.LastMessage;

            // Update opponent HUD:
            //   - 2..4 players: sleek spatial Left / Top / Right edge cards
            //   - 5..10 players: compact touch-scrollable top strip showing ALL up to 9 opponents cleanly!
            for (int i = 0; i < 3; i++)
                if (_opponentPills[i] != null) _opponentPills[i].transform.parent.gameObject.SetActive(false);

            bool useMultiStrip = _pub.Players.Length > 4;
            if (_multiOppStripObj != null) _multiOppStripObj.SetActive(useMultiStrip);

            if (useMultiStrip && _multiOppStripContent != null)
            {
                for (int i = _multiOppStripContent.childCount - 1; i >= 0; i--)
                    SafeDestroy(_multiOppStripContent.GetChild(i).gameObject);

                var orderedOpps = _pub.Players
                    .Where(p => p.Id != myId)
                    .OrderBy(p => VisualSeatForSeatSlot(p.SeatSlot))
                    .ToList();

                float chipWidth = orderedOpps.Count >= 8 ? 156f : 176f;
                foreach (RocketPlayerPublicSnapshot p in orderedOpps)
                {
                    GameObject chip = new GameObject("OppChip_" + p.Id);
                    chip.transform.SetParent(_multiOppStripContent, false);
                    RectTransform crt = chip.AddComponent<RectTransform>();
                    crt.sizeDelta = new Vector2(chipWidth, 44f);
                    LayoutElement le = chip.AddComponent<LayoutElement>();
                    le.preferredWidth = chipWidth; le.preferredHeight = 44f;

                    Color bg = p.IsEliminated
                        ? new Color(0.10f, 0.11f, 0.15f, 0.65f)
                        : (p.IsCurrentTurn ? new Color(0.16f, 0.18f, 0.10f, 0.94f) : new Color(0.08f, 0.10f, 0.18f, 0.90f));
                    Image img = chip.AddComponent<Image>();
                    UiRoundedStyle.ApplyRounded(img, bg, 12);
                    Color bCol = p.IsEliminated ? new Color(0.4f, 0.4f, 0.45f, 0.25f)
                        : (p.IsCurrentTurn ? new Color(1f, 0.84f, 0.28f, 0.96f)
                        : (p.FuseTurns > 0 ? new Color(1f, 0.36f, 0.20f, 0.86f) : new Color(1f, 1f, 1f, 0.18f)));
                    UiRoundedStyle.AddBorder(chip.transform, bCol, 12, p.IsCurrentTurn ? 3 : 2);

                    string txt;
                    if (p.IsEliminated)
                        txt = $"<color=#8890A0>{p.Name} (PHÓNG)</color>";
                    else
                    {
                        string st = "";
                        if (p.FuseTurns > 0) st += $" <color=#FF6B4A>N{p.FuseTurns}</color>";
                        if (p.IsOiled) st += " <color=#FFB84A>DẦU</color>";
                        if (p.IsShocked) st += " <color=#4CE8FF>ĐIỆN</color>";
                        string star = p.IsCurrentTurn ? "▶ " : "";
                        txt = $"{star}<b>{p.Name}</b>\n<size=11>{p.HandCount} lá{st}</size>";
                    }
                    Text ct = MakeStretchText(chip.transform, "Txt", txt, 13, new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f), Color.white, TextAnchor.MiddleCenter);
                    ct.resizeTextForBestFit = true; ct.resizeTextMinSize = 10; ct.resizeTextMaxSize = 13;
                }
            }
            else
            {
                foreach (RocketPlayerPublicSnapshot p in _pub.Players)
                {
                    if (p.Id == myId) continue;
                    int vSlot = VisualSeatForSeatSlot(p.SeatSlot);
                    // For 2-player duel, map opponent cleanly to Top pill (slot 2 -> index 1)
                    int pillIdx = _pub.Players.Length == 2 ? 1 : (vSlot - 1);
                    if (pillIdx < 0 || pillIdx > 2) continue;
                    Text pillTxt = _opponentPills[pillIdx];
                    if (pillTxt == null) continue;
                    pillTxt.transform.parent.gameObject.SetActive(true);
                    Image bdr = _opponentBorders[pillIdx];
                    if (bdr != null)
                    {
                        bdr.color = p.IsEliminated ? new Color(0.4f, 0.4f, 0.45f, 0.25f)
                            : (p.IsCurrentTurn ? new Color(1f, 0.84f, 0.28f, 0.95f)
                            : (p.FuseTurns > 0 ? new Color(1f, 0.36f, 0.20f, 0.80f) : new Color(1f, 1f, 1f, 0.18f)));
                    }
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
            }

            // Draw button state
            RocketInteractionKind inter = (RocketInteractionKind)_pub.InteractionKind;
            if (_drawButton != null)
            {
                bool canDraw = myTurn && !_isBusyAnimating && _pendingCmdGuardTimer <= 0f && inter == RocketInteractionKind.None;
                _drawButton.interactable = canDraw;
                _drawButton.GetComponent<Image>().color = !canDraw
                    ? new Color(0.24f, 0.25f, 0.30f, 0.78f)
                    : (meShocked ? new Color(0.14f, 0.56f, 0.86f) : new Color(0.90f, 0.34f, 0.16f));
                if (_drawButtonBorder != null)
                    _drawButtonBorder.color = canDraw ? new Color(1f, 0.88f, 0.42f, 0.95f) : new Color(1f, 1f, 1f, 0.12f);
                _drawButtonText.text = meShocked
                    ? "<b>⚡ BỐC BÀI</b>\n<size=13>(Chích điện 50%)</size>"
                    : "<b>RÚT BÀI</b>\n<size=13>(Kết thúc lượt)</size>";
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

            if (_priv == null || _priv.Hand == null || _priv.Hand.Length == 0)
            {
                _selectedHandCardId = -1;
                return;
            }

            // Clear selection if that card is no longer in hand
            if (_selectedHandCardId >= 0 && !_priv.Hand.Any(x => x.Id == _selectedHandCardId))
                _selectedHandCardId = -1;

            int count = _priv.Hand.Length;
            const float cardW = 160f;
            const float cardH = 212f;

            for (int i = 0; i < count; i++)
            {
                RocketCard c = _priv.Hand[i];
                int cardId = c.Id;
                RocketCardType cardType = c.Type;
                int variant = c.Variant;
                Color bg = RocketCardCatalog.GroupColor(cardType, variant);

                // Determine playability (wait until active/queued animations finish!)
                bool canPlay = false;
                if (!_isBusyAnimating && _animQueue.Count == 0 && _pendingCmdGuardTimer <= 0f)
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

                bool isSelected = canPlay && (_selectedHandCardId == cardId);

                string title = cardType == RocketCardType.ChanDon && variant == 3
                    ? "[ STOP ]"
                    : RocketCardCatalog.DisplayName(cardType, variant);
                string desc = RocketCardCatalog.ShortDesc(cardType, variant);
                Sprite artSprite = CardArtCatalog.GetSprite(cardType, variant);

                Button btn = MakeCardButton(_handContent, $"Card_{cardId}", title, desc, artSprite,
                    Vector2.zero, new Vector2(cardW, cardH), bg,
                    isStopCard: cardType == RocketCardType.ChanDon && variant == 3,
                    onClick: () => OnHandCardClicked(cardId, cardType),
                    canPlay: canPlay,
                    isSelected: isSelected);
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
                    {
                        string cancelPrefix = _pub.PendingCounterActorId >= 0
                            ? (_pub.PendingCounterCancelCount % 2 == 1 ? "KHÔI PHỤC PHẢN ĐÒN" : "CHẶN PHẢN ĐÒN")
                            : (_pub.PendingCancelCount % 2 == 1 ? "KHÔI PHỤC" : "CHẶN");
                        _reactCancelBtnText.text = $"{cancelPrefix} ({RocketCardCatalog.DisplayName(firstCancel)})";
                    }

                    _reactCounterBtn.gameObject.SetActive(_priv.CanReactCounter && firstCounter != null);
                    if (firstCounter != null)
                        _reactCounterBtnText.text = $"PHẢN ĐÒN ({RocketCardCatalog.DisplayName(firstCounter)})";
                }
                else
                {
                    UpdateReactionBannerCaption();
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
            if (_pub == null) return;
            int sec = Mathf.Max(1, Mathf.CeilToInt(_localReactionCountdown));
            bool isCounterPending = _pub.PendingCounterActorId >= 0;
            if (isCounterPending)
            {
                string counterName = _pub.Players?.FirstOrDefault(p => p.Id == _pub.PendingCounterActorId)?.Name ?? "Đối thủ";
                string counterCard = RocketCardCatalog.DisplayName(RocketCardType.PhanDon, _pub.PendingCounterCardVariant);
                string chainStr = _pub.PendingCounterCancelCount > 0 ? $" [Đã chặn Phản Đòn {_pub.PendingCounterCancelCount} lần]" : "";
                if (_reactionBanner != null && _reactionBanner.activeSelf && _reactionBannerText != null)
                    _reactionBannerText.text = $"⚡ {counterName} vừa PHẢN ĐÒN [{counterCard}]!{chainStr}  ({sec}s)";
                else if (_statusBanner != null)
                    _statusBanner.text = $"⏳ {counterName} vừa tung PHẢN ĐÒN [{counterCard}] — chờ Chặn Phản Đòn ({sec}s)...";
                return;
            }

            string actorName = _pub.Players?.FirstOrDefault(p => p.Id == _pub.PendingActionActorId)?.Name ?? "Đối thủ";
            string targetName = _pub.Players?.FirstOrDefault(p => p.Id == _pub.PendingActionTargetId)?.Name ?? "";
            string cardName = RocketCardCatalog.DisplayName((RocketCardType)_pub.PendingActionCardType, _pub.PendingActionCardVariant);
            string toStr = !string.IsNullOrEmpty(targetName) ? $" → {targetName}" : "";
            string actChainStr = _pub.PendingCancelCount > 0 ? $" [Đã chặn {_pub.PendingCancelCount} lần]" : "";
            if (_reactionBanner != null && _reactionBanner.activeSelf && _reactionBannerText != null)
            {
                _reactionBannerText.text = $"⚡ {actorName} sắp đánh [{cardName}]{toStr}{actChainStr}  ({sec}s)";
            }
            else if (_statusBanner != null)
            {
                // Instant clear feedback for the card player & spectators so the ReactionWindow NEVER feels like online lag!
                _statusBanner.text = $"⏳ {actorName} đã tung [{cardName}]{toStr} — chờ đối thủ Chặn / Phản Đòn ({sec}s)...";
            }
        }

        // ============================================================
        // 6 INTERACTIVE STEAL & PEEK POPUPS (ALL WITH ILLUSTRATED CARD ART!)
        // ============================================================
        private void ShowBegGivePopup()
        {
            var hand = _priv?.Hand ?? Array.Empty<RocketCard>();
            OpenChoicePopup("ĂN MÀY — ĐỐI THỦ CHÌA ĐĨA XIN BÀI!", "Chọn 1 lá từ tay bạn đặt lên đĩa (và tặng họ ngón giữa!)", showFooter: false);
            LayoutChoiceCards(hand.Length, (idx, pos, dim) =>
            {
                RocketCard c = hand[idx];
                int cid = c.Id;
                MakePopupArtCard(_choicePopupGrid, "Beg_" + cid, null, RocketCardCatalog.DisplayName(c),
                    RocketCardCatalog.ShortDesc(c.Type, c.Variant), CardArtCatalog.GetSprite(c),
                    RocketCardCatalog.GroupColor(c.Type, c.Variant), Color.white, dim,
                    () => { PlayClick(); _session.RequestBegGive(cid); });
            });
        }

        private void ShowBlindPickPopup(int targetHandCount)
        {
            int count = Mathf.Clamp(targetHandCount, 1, 10);
            OpenChoicePopup("NHẮM MẮT CHỌN BỪA!", "Các lá bài đối thủ đã bay tới và bị bôi đen — chọn bừa 1 lá!", showFooter: false);
            LayoutChoiceCards(count, (idx, pos, dim) =>
            {
                int capturedIdx = idx;
                MakePopupArtCard(_choicePopupGrid, "Blind_" + idx, $"LÁ #{idx + 1}", "? ? ?",
                    "Bôi đen — Chọn bừa!", CardArtCatalog.GetCardBackSprite(),
                    new Color(0.08f, 0.08f, 0.13f), new Color(0.32f, 0.34f, 0.44f, 0.92f), dim,
                    () => { PlayClick(); _session.RequestBlindPick(capturedIdx); });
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
                MakePopupArtCard(_choicePopupGrid, "Inf_" + cid, null, RocketCardCatalog.DisplayName(c),
                    RocketCardCatalog.ShortDesc(c.Type, c.Variant), CardArtCatalog.GetSprite(c),
                    RocketCardCatalog.GroupColor(c.Type, c.Variant), Color.white, dim,
                    () => { PlayClick(); _session.RequestInfinityPick(cid); });
            });
        }

        private void ShowHeavenEyePopup(RocketCard[] revealed, int step)
        {
            RocketCard card = (revealed != null && revealed.Length > 0) ? revealed[0] : null;
            OpenChoicePopup($"THIÊN NHÃN — XUYÊN THẤU LÁ #{step + 1} / 5", "Con mắt cơ khí chiếu xuyên chồng bài mà không cầm lên!", showFooter: true);
            if (card != null)
            {
                MakePopupArtCard(_choicePopupGrid, "EyeCard", $"VỊ TRÍ #{step + 1} TỪ TRÊN XUỐNG",
                    RocketCardCatalog.DisplayName(card), RocketCardCatalog.ShortDesc(card.Type, card.Variant),
                    CardArtCatalog.GetSprite(card), RocketCardCatalog.GroupColor(card.Type, card.Variant),
                    Color.white, new Vector2(280f, 236f), () => { PlayClick(); _session.RequestAdvanceHeavenEye(); });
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
                MakePopupArtCard(_choicePopupGrid, "ButSlot_" + i,
                    $"VỊ TRÍ #{i + 1}{(i == 0 ? " (ĐỈNH)" : "")}",
                    RocketCardCatalog.DisplayName(c),
                    "<color=#FFE580>Chạm để đổi chỗ →</color>",
                    CardArtCatalog.GetSprite(c),
                    RocketCardCatalog.GroupColor(c.Type, c.Variant), Color.white,
                    new Vector2(216f, 224f), () =>
                    {
                        PlayClick();
                        int next = (slot + 1) % n;
                        int tmp = _butOrderIds[slot];
                        _butOrderIds[slot] = _butOrderIds[next];
                        _butOrderIds[next] = tmp;
                        RenderButOrderCards(cards);
                    });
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
                MakePopupArtCard(_choicePopupGrid, "Bury_" + idx,
                    $"VỊ TRÍ #{idx + 1} BẢN ĐỒ",
                    RocketCardCatalog.DisplayName(c),
                    "Bấm để CHÔN XUỐNG ĐÁY!",
                    CardArtCatalog.GetSprite(c),
                    Color.Lerp(RocketCardCatalog.GroupColor(c.Type, c.Variant), new Color(0.68f, 0.50f, 0.16f), 0.30f),
                    Color.white, dim,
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
            float w = count <= 4 ? 186f : 164f;
            const float h = 224f;
            for (int i = 0; i < count; i++)
            {
                int before = _choicePopupGrid.childCount;
                createSlot(i, Vector2.zero, new Vector2(w, h));
                if (_choicePopupGrid.childCount > before)
                {
                    GameObject added = _choicePopupGrid.GetChild(_choicePopupGrid.childCount - 1).gameObject;
                    LayoutElement le = added.GetComponent<LayoutElement>() ?? added.AddComponent<LayoutElement>();
                    le.preferredWidth = w;
                    le.preferredHeight = h;
                }
            }
        }

        // ============================================================
        // USER INPUT ACTIONS
        // ============================================================
        public void SelectPlayerCount(int count)
        {
            PlayClick();
            _selectedPlayerCount = Mathf.Clamp(count, RocketChairGameEngine.MinSupportedPlayers, RocketChairGameEngine.MaxSupportedPlayers);
            if (_playerCountText != null) _playerCountText.text = $"{_selectedPlayerCount} NGƯỜI";
            if (_playMainBtnText != null) _playMainBtnText.text = $"▶  CHƠI NGAY (1 vs {_selectedPlayerCount - 1} AI)";
            if (_createOnlineBtnText != null) _createOnlineBtnText.text = $"TẠO PHÒNG ONLINE\n<size=11>({_selectedPlayerCount} người · Unity Relay)</size>";
            if (_createLanBtnText != null) _createLanBtnText.text = $"TẠO PHÒNG LAN\n<size=11>({_selectedPlayerCount} người · Cùng Wi-Fi)</size>";
            for (int i = 0; i < _presetCountBtns.Count; i++)
            {
                var item = _presetCountBtns[i];
                bool active = item.count == _selectedPlayerCount;
                if (item.btn != null)
                    item.btn.GetComponent<Image>().color = active ? new Color(0.88f, 0.56f, 0.14f) : new Color(0.16f, 0.19f, 0.28f);
                if (item.border != null)
                {
                    item.border.color = active ? new Color(1f, 0.90f, 0.38f, 1f) : new Color(1f, 1f, 1f, 0.14f);
                    item.border.sprite = UiRoundedStyle.GetOutlineSprite(10, active ? 3 : 2);
                }
            }
            if (_homePanel != null && _homePanel.activeSelf)
                BuildHomePreviewChairs();
        }

        private void SelectZodiac(int id)
        {
            PlayClick();
            _selectedZodiacId = ZodiacCharacterCatalog.Normalize(id);
            if (UnityEngine.Application.isPlaying)
            {
                PlayerPrefs.SetInt(PrefZodiacId, _selectedZodiacId);
                PlayerPrefs.Save();
            }
            for (int i = 0; i < _zodiacButtons.Count; i++)
            {
                bool sel = i == _selectedZodiacId;
                Color accent = ZodiacCharacterCatalog.PedestalAccent(i);
                _zodiacButtons[i].GetComponent<Image>().color = sel
                    ? Color.Lerp(accent, Color.black, 0.24f)
                    : new Color(0.13f, 0.15f, 0.24f, 0.96f);
                if (i < _zodiacBorders.Count && _zodiacBorders[i] != null)
                {
                    _zodiacBorders[i].color = sel ? new Color(1f, 0.86f, 0.30f, 1f) : new Color(1f, 1f, 1f, 0.10f);
                    _zodiacBorders[i].sprite = UiRoundedStyle.GetOutlineSprite(16, sel ? 4 : 2);
                }
            }
            if (_selectedZodiacDesc != null)
                _selectedZodiacDesc.text = $"<b>{ZodiacCharacterCatalog.Name(_selectedZodiacId)}</b> — {ZodiacCharacterCatalog.Description(_selectedZodiacId)}";
            BuildHomePreviewChairs();
        }

        private void OnHandCardClicked(int cardId, RocketCardType type)
        {
            PlayClick();
            if (_pub == null) return;
            RocketInteractionKind inter = (RocketInteractionKind)_pub.InteractionKind;

            // In ReactionWindow, fire immediately on 1st tap for fast reflexes!
            if (inter == RocketInteractionKind.ReactionWindow)
            {
                _selectedHandCardId = -1;
                SendOptimisticCommand($"⚡ Đang tung [{RocketCardCatalog.DisplayName(type)}]...");
                _session.RequestPlayCard(cardId, -1);
                return;
            }

            // Mobile-safe Two-Tap play: 1st tap selects & lifts the card showing full description,
            // 2nd tap on the same card plays it (prevents accidental mis-taps while swiping hand on phone!).
            if (_selectedHandCardId != cardId)
            {
                _selectedHandCardId = cardId;
                RocketCard selCard = _priv?.Hand?.FirstOrDefault(x => x.Id == cardId);
                if (selCard != null && _statusBanner != null)
                    _statusBanner.text = $"<b>{RocketCardCatalog.DisplayName(selCard)}</b>: {RocketCardCatalog.ShortDesc(selCard.Type, selCard.Variant)} — <i>Chạm lần nữa để ĐÁNH!</i>";
                RefreshGameplayUI();
                return;
            }

            _selectedHandCardId = -1;

            if (RocketCardCatalog.NeedsTarget(type))
            {
                int myId = LocalPlayerId;
                var targets = _pub.Players.Where(p => !p.IsEliminated && p.Id != myId).ToList();
                if (targets.Count == 0) return;
                if (targets.Count == 1)
                {
                    SendOptimisticCommand($"⚡ Đang tung [{RocketCardCatalog.DisplayName(type)}]...");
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
                    string tags = $" · {t.HandCount} lá";
                    if (t.FuseTurns > 0) tags += $" · NGÒI {t.FuseTurns}";
                    if (t.IsOiled) tags += " · DÍNH DẦU";
                    Button tb = MakeLayoutButton(_targetButtonList, "T_" + tid, $"<b>{t.Name}</b> ({ZodiacCharacterCatalog.AnimalLabel(t.ZodiacId)}){tags}",
                        t.FuseTurns > 0 || t.IsOiled ? new Color(0.86f, 0.28f, 0.18f) : new Color(0.20f, 0.40f, 0.62f),
                        () =>
                        {
                            PlayClick();
                            _targetPickerPanel.SetActive(false);
                            SendOptimisticCommand($"⚡ Đang tung [{RocketCardCatalog.DisplayName(type)}] → {t.Name}...");
                            _session.RequestPlayCard(_pendingTargetCardId, tid);
                        }, radius: 14);
                    LayoutElement tle = tb.gameObject.AddComponent<LayoutElement>();
                    tle.preferredHeight = 54f;
                    tle.minHeight = 52f;
                }
                _targetPickerPanel.SetActive(true);
                return;
            }

            SendOptimisticCommand($"⚡ Đang tung [{RocketCardCatalog.DisplayName(type)}]...");
            _session.RequestPlayCard(cardId, -1);
        }

        private void SendOptimisticCommand(string statusText)
        {
            if (!_session.IsOffline && !_session.IsHost)
            {
                _pendingCmdGuardTimer = 0.55f;
                if (_statusBanner != null) _statusBanner.text = statusText;
                if (_drawButton != null) _drawButton.interactable = false;
            }
        }

        private void OnReactCancelClicked()
        {
            PlayClick();
            RocketCard c = _priv?.Hand?.FirstOrDefault(x => x.Type == RocketCardType.ChanDon);
            if (c != null)
            {
                SendOptimisticCommand($"⚡ Đang CHẶN bằng [{RocketCardCatalog.DisplayName(c)}]...");
                _session.RequestPlayCard(c.Id, -1);
            }
        }

        private void OnReactCounterClicked()
        {
            PlayClick();
            RocketCard c = _priv?.Hand?.FirstOrDefault(x => x.Type == RocketCardType.PhanDon);
            if (c != null)
            {
                SendOptimisticCommand($"⚡ Đang PHẢN ĐÒN bằng [{RocketCardCatalog.DisplayName(c)}]...");
                _session.RequestPlayCard(c.Id, -1);
            }
        }

        private void OnDrawClicked()
        {
            PlayClick();
            SendOptimisticCommand("⚡ Đang rút bài...");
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
            if (_nameModalPanel != null) _nameModalPanel.SetActive(false);
            if (_updateModalPanel != null) _updateModalPanel.SetActive(false);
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

        private Material AddTableCardArtQuad(string name, Vector3 pos, Vector3 scale, Texture2D tex)
        {
            GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = name;
            q.transform.SetParent(_stageRoot, false);
            q.transform.localPosition = pos;
            q.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            q.transform.localScale = scale;
            SafeDestroy(q.GetComponent<Collider>());

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Transparent") ?? _litShader;
            Material m = new Material(unlit);
            m.color = Color.white;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 3000;
            if (tex != null)
            {
                m.mainTexture = tex;
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            }
            q.GetComponent<Renderer>().sharedMaterial = m;
            _stageMaterials.Add(m);
            return m;
        }

        private void ResetDiscardPileArt()
        {
            Texture2D back = CardArtCatalog.GetCardBackTexture();
            if (_discardArtMat != null && back != null)
            {
                _discardArtMat.mainTexture = back;
                if (_discardArtMat.HasProperty("_BaseMap")) _discardArtMat.SetTexture("_BaseMap", back);
            }
            if (_discardBaseMat != null)
            {
                Color c = new Color(0.16f, 0.20f, 0.30f);
                _discardBaseMat.color = c;
                if (_discardBaseMat.HasProperty("_BaseColor")) _discardBaseMat.SetColor("_BaseColor", c);
            }
        }

        private void UpdateDiscardPileArt(RocketCardType type, int variant)
        {
            Texture2D tex = CardArtCatalog.GetTexture(type, variant);
            if (_discardArtMat != null && tex != null)
            {
                _discardArtMat.mainTexture = tex;
                if (_discardArtMat.HasProperty("_BaseMap")) _discardArtMat.SetTexture("_BaseMap", tex);
            }
            if (_discardBaseMat != null)
            {
                Color c = Color.Lerp(RocketCardCatalog.GroupColor(type, variant), Color.white, 0.12f);
                _discardBaseMat.color = c;
                if (_discardBaseMat.HasProperty("_BaseColor")) _discardBaseMat.SetColor("_BaseColor", c);
            }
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

        private static GameObject MakeRoundedPanel(Transform parent, string name, Color bg, Vector2 min, Vector2 max,
            Vector2 offsetMin, Vector2 offsetMax, int radius = 20, Color? borderColor = null)
        {
            GameObject go = MakePanel(parent, name, bg, min, max, offsetMin, offsetMax);
            UiRoundedStyle.ApplyRounded(go.GetComponent<Image>(), bg, radius);
            if (borderColor.HasValue)
                UiRoundedStyle.AddBorder(go.transform, borderColor.Value, radius, 3);
            return go;
        }

        private static Text MakeStretchText(Transform parent, string name, string content, int size,
            Vector2 anchorMin, Vector2 anchorMax, Color color, TextAnchor align)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Text t = go.AddComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.text = content;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.supportRichText = true;
            t.fontStyle = FontStyle.Bold;
            t.raycastTarget = false;
            return t;
        }

        private static Button MakeAnchoredButton(Transform parent, string name, string caption,
            Vector2 anchorMin, Vector2 anchorMax, Color bg, Action onClick, int radius = 16, int fontSize = 17)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Image img = go.AddComponent<Image>();
            UiRoundedStyle.ApplyRounded(img, bg, radius);
            Button btn = go.AddComponent<Button>();
            btn.onClick.AddListener(() => onClick?.Invoke());

            Text t = MakeStretchText(go.transform, "Text", caption, fontSize,
                new Vector2(0.05f, 0.08f), new Vector2(0.95f, 0.92f), Color.white, TextAnchor.MiddleCenter);
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 11;
            t.resizeTextMaxSize = fontSize;
            return btn;
        }

        private static Button MakeLayoutButton(Transform parent, string name, string caption, Color bg, Action onClick, int radius = 14)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            Image img = go.AddComponent<Image>();
            UiRoundedStyle.ApplyRounded(img, bg, radius);
            UiRoundedStyle.AddBorder(go.transform, new Color(1f, 1f, 1f, 0.14f), radius, 2);
            Button btn = go.AddComponent<Button>();
            btn.onClick.AddListener(() => onClick?.Invoke());

            Text t = MakeStretchText(go.transform, "Text", caption, 16,
                new Vector2(0.05f, 0.08f), new Vector2(0.95f, 0.92f), Color.white, TextAnchor.MiddleCenter);
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 10;
            t.resizeTextMaxSize = 17;
            return btn;
        }

        private static InputField MakeAnchoredInput(Transform parent, string name, string defaultText,
            Vector2 anchorMin, Vector2 anchorMax, string placeholder = "", int maxChars = 64)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Image img = go.AddComponent<Image>();
            UiRoundedStyle.ApplyRounded(img, new Color(0.14f, 0.17f, 0.26f, 0.96f), 14);
            UiRoundedStyle.AddBorder(go.transform, new Color(0.65f, 0.80f, 1f, 0.34f), 14, 2);

            InputField field = go.AddComponent<InputField>();
            field.targetGraphic = img;
            field.characterLimit = maxChars;
            field.lineType = InputField.LineType.SingleLine;
            field.keyboardType = TouchScreenKeyboardType.Default;
            field.shouldHideMobileInput = false;
            field.customCaretColor = true;
            field.caretColor = new Color(1f, 0.88f, 0.36f, 1f);
            field.caretWidth = 3;
            field.selectionColor = new Color(0.30f, 0.66f, 1f, 0.42f);

            if (!string.IsNullOrEmpty(placeholder))
            {
                Text ph = MakeStretchText(go.transform, "Placeholder", placeholder, 15,
                    new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.92f), new Color(0.60f, 0.68f, 0.78f), TextAnchor.MiddleLeft);
                ph.fontStyle = FontStyle.Normal;
                ph.supportRichText = false;
                field.placeholder = ph;
            }
            Text text = MakeStretchText(go.transform, "Text", defaultText, 17,
                new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.92f), Color.white, TextAnchor.MiddleLeft);
            text.supportRichText = false; // Required by Unity InputField so typing & caret work reliably on PC & Android!
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            field.textComponent = text;
            field.text = defaultText;
            return field;
        }

        private static ScrollRect CreateScrollView(Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax,
            bool horizontal, bool vertical, out RectTransform content)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin; rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin; rt.offsetMax = offsetMax;

            ScrollRect sr = go.AddComponent<ScrollRect>();
            sr.horizontal = horizontal;
            sr.vertical = vertical;
            sr.movementType = ScrollRect.MovementType.Elastic;
            sr.elasticity = 0.12f;
            sr.inertia = true;
            sr.decelerationRate = 0.18f;
            sr.scrollSensitivity = 36f;

            GameObject viewport = new GameObject("Viewport");
            viewport.transform.SetParent(go.transform, false);
            RectTransform vrt = viewport.AddComponent<RectTransform>();
            vrt.anchorMin = Vector2.zero; vrt.anchorMax = Vector2.one;
            vrt.offsetMin = Vector2.zero; vrt.offsetMax = Vector2.zero;
            Image vImg = viewport.AddComponent<Image>();
            vImg.color = new Color(1f, 1f, 1f, 0.005f); // invisible raycast catcher for touch drag!
            viewport.AddComponent<RectMask2D>();
            sr.viewport = vrt;

            GameObject contentGo = new GameObject("Content");
            contentGo.transform.SetParent(viewport.transform, false);
            content = contentGo.AddComponent<RectTransform>();
            if (horizontal && !vertical)
            {
                content.anchorMin = new Vector2(0.5f, 0f);
                content.anchorMax = new Vector2(0.5f, 1f);
                content.pivot = new Vector2(0.5f, 0.5f);
                content.offsetMin = Vector2.zero;
                content.offsetMax = Vector2.zero;
            }
            else
            {
                content.anchorMin = new Vector2(0f, 1f);
                content.anchorMax = new Vector2(1f, 1f);
                content.pivot = new Vector2(0.5f, 1f);
                content.offsetMin = Vector2.zero;
                content.offsetMax = Vector2.zero;
            }
            sr.content = content;
            return sr;
        }

        private static Button MakeCardButton(Transform parent, string name, string title, string functionDesc, Sprite artSprite,
            Vector2 pos, Vector2 dim, Color bg, bool isStopCard, Action onClick, bool canPlay = true, bool isSelected = false)
        {
            GameObject slot = new GameObject(name + "_Slot");
            slot.transform.SetParent(parent, false);
            RectTransform srt = slot.AddComponent<RectTransform>();
            srt.sizeDelta = dim;
            LayoutElement le = slot.AddComponent<LayoutElement>();
            le.preferredWidth = dim.x;
            le.preferredHeight = dim.y;

            GameObject go = new GameObject(name);
            go.transform.SetParent(slot.transform, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            // Selected card lifts up clearly (+16px); playable cards lift slightly (+4px); unplayable cards settle dimmed!
            rt.anchoredPosition = new Vector2(0f, isSelected ? 16f : (canPlay ? 4f : -4f));
            if (isSelected) rt.localScale = Vector3.one * 1.05f;

            Color cardCol = canPlay ? bg : Color.Lerp(bg, new Color(0.10f, 0.11f, 0.15f), 0.56f);
            cardCol.a = canPlay ? 0.99f : 0.78f;
            Image cardImg = go.AddComponent<Image>();
            UiRoundedStyle.ApplyRounded(cardImg, cardCol, 18);

            // Crisp luminous border: bright gold when selected, soft gold when playable, subtle grey when locked
            Color borderCol = isSelected
                ? new Color(1f, 0.92f, 0.30f, 1f)
                : (canPlay ? new Color(1f, 0.90f, 0.55f, 0.78f) : new Color(1f, 1f, 1f, 0.16f));
            UiRoundedStyle.AddBorder(go.transform, borderCol, 18, isSelected ? 5 : (canPlay ? 3 : 2));

            Button btn = go.AddComponent<Button>();
            btn.onClick.AddListener(() => onClick?.Invoke());

            // Top confirmation badge when selected for mobile two-tap play!
            if (isSelected)
            {
                GameObject tag = MakeRoundedPanel(go.transform, "TapAgainTag", new Color(1f, 0.84f, 0.22f, 1f),
                    new Vector2(0.06f, 0.89f), new Vector2(0.94f, 1.04f), Vector2.zero, Vector2.zero, 10);
                tag.GetComponent<Image>().raycastTarget = false;
                Text tagTxt = MakeStretchText(tag.transform, "TagTxt", "▲ CHẠM ĐỂ ĐÁNH!", 11,
                    Vector2.zero, Vector2.one, new Color(0.10f, 0.08f, 0.06f), TextAnchor.MiddleCenter);
                tagTxt.resizeTextForBestFit = true; tagTxt.resizeTextMinSize = 9; tagTxt.resizeTextMaxSize = 12;
            }
            else if (isStopCard)
            {
                GameObject tb = MakeRoundedPanel(go.transform, "StopTopBar", Color.white,
                    new Vector2(0.14f, 0.93f), new Vector2(0.86f, 0.965f), Vector2.zero, Vector2.zero, 4);
                tb.GetComponent<Image>().raycastTarget = false;
            }

            // 1. Bold Card Title Strip at top!
            Text titleTxt = MakeStretchText(go.transform, "CardTitle", title, isStopCard ? 16 : 14,
                new Vector2(0.05f, 0.785f), new Vector2(0.95f, 0.95f), Color.white, TextAnchor.MiddleCenter);
            titleTxt.resizeTextForBestFit = true;
            titleTxt.resizeTextMinSize = 10;
            titleTxt.resizeTextMaxSize = isStopCard ? 17 : 15;

            // 2. Center Illustrated Artwork Frame (pixel-exact square with inner rim!)
            if (artSprite != null)
            {
                float artSide = Mathf.Min(dim.x * 0.64f, dim.y * 0.46f);
                GameObject artBack = new GameObject("ArtFrame");
                artBack.transform.SetParent(go.transform, false);
                RectTransform abrt = artBack.AddComponent<RectTransform>();
                abrt.anchorMin = new Vector2(0.5f, 0.545f);
                abrt.anchorMax = new Vector2(0.5f, 0.545f);
                abrt.sizeDelta = new Vector2(artSide + 6f, artSide + 6f);
                Image abImg = artBack.AddComponent<Image>();
                UiRoundedStyle.ApplyRounded(abImg, new Color(0f, 0f, 0f, 0.36f), 13);
                abImg.raycastTarget = false;

                GameObject artGo = new GameObject("CardArt");
                artGo.transform.SetParent(artBack.transform, false);
                RectTransform artRt = artGo.AddComponent<RectTransform>();
                artRt.anchorMin = new Vector2(0.5f, 0.5f);
                artRt.anchorMax = new Vector2(0.5f, 0.5f);
                artRt.sizeDelta = new Vector2(artSide, artSide);
                Image artImg = artGo.AddComponent<Image>();
                artImg.sprite = artSprite;
                artImg.preserveAspect = true;
                artImg.color = canPlay ? Color.white : new Color(0.58f, 0.60f, 0.66f, 0.88f);
                artImg.raycastTarget = false;

                Color frameRim = isSelected
                    ? new Color(1f, 0.92f, 0.35f, 0.95f)
                    : (canPlay ? new Color(1f, 0.95f, 0.78f, 0.55f) : new Color(1f, 1f, 1f, 0.14f));
                UiRoundedStyle.AddBorder(artGo.transform, frameRim, 11, 2);
            }

            // 3. Rounded Dark Translucent Function Box underneath!
            GameObject descBox = MakeRoundedPanel(go.transform, "FuncBox", new Color(0f, 0f, 0f, 0.40f),
                new Vector2(0.05f, 0.04f), new Vector2(0.95f, 0.295f), Vector2.zero, Vector2.zero, 11);
            descBox.GetComponent<Image>().raycastTarget = false;
            Text descTxt = MakeStretchText(descBox.transform, "CardFunc", functionDesc, 11,
                new Vector2(0.04f, 0.05f), new Vector2(0.96f, 0.95f), new Color(1f, 0.96f, 0.86f), TextAnchor.MiddleCenter);
            descTxt.fontStyle = FontStyle.Normal;
            descTxt.resizeTextForBestFit = true;
            descTxt.resizeTextMinSize = 9;
            descTxt.resizeTextMaxSize = 11;

            return btn;
        }

        private static Button MakePopupArtCard(Transform parent, string name, string topBadge, string title,
            string footerDesc, Sprite artSprite, Color bg, Color artTint, Vector2 dim, Action onClick)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.sizeDelta = dim;
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredWidth = dim.x;
            le.preferredHeight = dim.y;

            Image img = go.AddComponent<Image>();
            UiRoundedStyle.ApplyRounded(img, bg, 18);
            UiRoundedStyle.AddBorder(go.transform, new Color(1f, 0.90f, 0.55f, 0.70f), 18, 3);
            Button btn = go.AddComponent<Button>();
            btn.onClick.AddListener(() => onClick?.Invoke());

            bool hasTopBadge = !string.IsNullOrEmpty(topBadge);
            if (hasTopBadge)
            {
                GameObject tb = MakeRoundedPanel(go.transform, "TopBadge", new Color(0f, 0f, 0f, 0.44f),
                    new Vector2(0.08f, 0.86f), new Vector2(0.92f, 0.96f), Vector2.zero, Vector2.zero, 8);
                tb.GetComponent<Image>().raycastTarget = false;
                Text bt = MakeStretchText(tb.transform, "BadgeTxt", topBadge, 11,
                    new Vector2(0.04f, 0f), new Vector2(0.96f, 1f), new Color(1f, 0.90f, 0.42f), TextAnchor.MiddleCenter);
                bt.resizeTextForBestFit = true; bt.resizeTextMinSize = 9; bt.resizeTextMaxSize = 12;
            }

            // Bold Card Title
            Text tt = MakeStretchText(go.transform, "Title", title, 15,
                new Vector2(0.05f, hasTopBadge ? 0.735f : 0.80f), new Vector2(0.95f, hasTopBadge ? 0.855f : 0.95f),
                Color.white, TextAnchor.MiddleCenter);
            tt.resizeTextForBestFit = true; tt.resizeTextMinSize = 11; tt.resizeTextMaxSize = 17;

            // Illustrated Square Artwork
            if (artSprite != null)
            {
                float side = Mathf.Min(dim.x * 0.62f, dim.y * (hasTopBadge ? 0.43f : 0.48f));
                GameObject frame = new GameObject("ArtFrame");
                frame.transform.SetParent(go.transform, false);
                RectTransform frt = frame.AddComponent<RectTransform>();
                frt.anchorMin = new Vector2(0.5f, hasTopBadge ? 0.51f : 0.55f);
                frt.anchorMax = new Vector2(0.5f, hasTopBadge ? 0.51f : 0.55f);
                frt.sizeDelta = new Vector2(side + 6f, side + 6f);
                Image fImg = frame.AddComponent<Image>();
                UiRoundedStyle.ApplyRounded(fImg, new Color(0f, 0f, 0f, 0.36f), 12);
                fImg.raycastTarget = false;

                GameObject art = new GameObject("Art");
                art.transform.SetParent(frame.transform, false);
                RectTransform artRt = art.AddComponent<RectTransform>();
                artRt.anchorMin = new Vector2(0.5f, 0.5f);
                artRt.anchorMax = new Vector2(0.5f, 0.5f);
                artRt.sizeDelta = new Vector2(side, side);
                Image aImg = art.AddComponent<Image>();
                aImg.sprite = artSprite;
                aImg.preserveAspect = true;
                aImg.color = artTint;
                aImg.raycastTarget = false;
                UiRoundedStyle.AddBorder(art.transform, new Color(1f, 0.94f, 0.74f, 0.55f), 10, 2);
            }

            // Bottom Description Box
            GameObject descBox = MakeRoundedPanel(go.transform, "FooterBox", new Color(0f, 0f, 0f, 0.40f),
                new Vector2(0.05f, 0.04f), new Vector2(0.95f, 0.27f), Vector2.zero, Vector2.zero, 11);
            descBox.GetComponent<Image>().raycastTarget = false;
            Text dt = MakeStretchText(descBox.transform, "Desc", footerDesc, 11,
                new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f), new Color(1f, 0.96f, 0.86f), TextAnchor.MiddleCenter);
            dt.fontStyle = FontStyle.Normal;
            dt.resizeTextForBestFit = true; dt.resizeTextMinSize = 9; dt.resizeTextMaxSize = 12;

            return btn;
        }

        private static Button MakeButton(Transform parent, string name, string caption, Vector2 pos, Vector2 dim, Color bg, Action onClick)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.sizeDelta = dim;
            rt.anchoredPosition = pos;
            Image img = go.AddComponent<Image>();
            UiRoundedStyle.ApplyRounded(img, bg, 16);
            UiRoundedStyle.AddBorder(go.transform, new Color(1f, 1f, 1f, 0.16f), 16, 2);
            Button btn = go.AddComponent<Button>();
            btn.onClick.AddListener(() => onClick?.Invoke());

            Text t = MakeStretchText(go.transform, "Text", caption, 16,
                new Vector2(0.05f, 0.08f), new Vector2(0.95f, 0.92f), Color.white, TextAnchor.MiddleCenter);
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 11;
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
            Image img = go.AddComponent<Image>();
            UiRoundedStyle.ApplyRounded(img, new Color(0.14f, 0.17f, 0.26f, 0.96f), 14);
            UiRoundedStyle.AddBorder(go.transform, new Color(0.65f, 0.80f, 1f, 0.28f), 14, 2);
            InputField field = go.AddComponent<InputField>();
            if (!string.IsNullOrEmpty(placeholder))
            {
                Text ph = MakeStretchText(go.transform, "Placeholder", placeholder, 15,
                    new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.92f), new Color(0.60f, 0.68f, 0.78f), TextAnchor.MiddleCenter);
                field.placeholder = ph;
            }
            Text text = MakeStretchText(go.transform, "Text", defaultText, 17,
                new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.92f), Color.white, TextAnchor.MiddleCenter);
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
                _session.StateBundleReceived -= OnStateBundle;
                _session.StatusChanged -= OnSessionStatus;
                _session.ChatReceived -= OnChatReceived;
                _session.VoiceChanged -= OnVoiceChanged;
                _session.VoiceSpeakingChanged -= OnVoiceSpeakingChanged;
            }
            if (_updater != null)
            {
                _updater.CheckCompleted -= OnUpdateCheckCompleted;
                _updater.CheckFailed -= OnUpdateCheckFailed;
                _updater.DownloadProgress -= OnUpdateDownloadProgress;
                _updater.StatusMessage -= OnUpdateStatusMessage;
                _updater.BusyChanged -= OnUpdateBusyChanged;
            }
            ClearChairs();
            if (_charBuilder != null) { _charBuilder.Dispose(); _charBuilder = null; }
            foreach (Material m in _stageMaterials) SafeDestroy(m);
            _stageMaterials.Clear();
        }
    }
}
