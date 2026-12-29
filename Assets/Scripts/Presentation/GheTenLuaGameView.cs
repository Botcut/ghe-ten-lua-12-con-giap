using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TikTokBattleChaos.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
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
        private bool _isPlayingDrawnReveal;
        private Coroutine _drawnRevealCoroutine;
        private float _busyTimer;
        private float _localReactionCountdown;
        private float _pendingCmdGuardTimer;
        private int _lastDisplayedPing = -99;

        // UI Panels
        private Canvas _canvas;
        private RectTransform _safeRoot;
        private GameObject _launchSplashPanel;
        private CanvasGroup _launchSplashGroup;
        private RectTransform _launchSplashArtRect;
        private RectTransform _launchSplashBarFill;
        private Text _launchSplashStatusText;
        private Text _launchSplashHintText;
        private bool _launchSplashSkipRequested;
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
        private const string PrefCameraViewMode = "GheTenLua_CameraView";

        private enum CameraViewMode
        {
            ChestPov = 0,
            BehindChair = 1,
            TableOverview = 2,
            TopDown = 3
        }

        private CameraViewMode _cameraViewMode = CameraViewMode.ChestPov;
        private Text _cameraViewBtnText;
        private Coroutine _cameraTransitionRoutine;

        // Interactive camera rotation (mobile touch swipe / pinch + PC mouse drag / wheel / arrow keys)
        private float _camOrbitYaw;
        private float _camOrbitPitch;
        private float _camZoomOffset;
        private float _camYawVel;
        private float _camPitchVel;
        private bool _camMouseDragging;
        private int _camMouseDragButton = -1;
        private Vector2 _camDragStartPos;
        private bool _camDragMoved;
        private int _camTouchId = -1;
        private bool _camPinching;
        private float _camLastPinchDist;
        private float _camLastEmptyTapTime = -10f;
        private Vector2 _camLastEmptyTapPos;
        private readonly List<RaycastResult> _uiHitCache = new List<RaycastResult>(16);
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
        private GameObject _lobbyMaxPlayersControl;
        private Text _lobbyMaxPlayersText;
        private Button _lobbyMaxMinusBtn;
        private Button _lobbyMaxPlusBtn;
        private Text _lobbyChatLog;
        private InputField _lobbyChatInput;

        // Dedicated Online / LAN Room Setup Modal (choose 2..10 players right when creating a room!)
        private GameObject _createRoomModalPanel;
        private Text _createRoomModalTitle;
        private Text _createRoomModalCountText;
        private Text _createRoomModalConfirmText;
        private bool _createRoomModalIsLan;
        private int _createRoomModalCount = 4;
        private readonly List<(int count, Button btn, Image border)> _createRoomCountBtns = new List<(int, Button, Image)>();
        private readonly List<string> _chatLines = new List<string>();
        private RectTransform _chatBubbleLayer;
        private readonly Dictionary<int, PlayerChatBubble> _chatBubbles = new Dictionary<int, PlayerChatBubble>();

        private sealed class PlayerChatBubble
        {
            public int Key;
            public int PlayerId;
            public string SenderName;
            public int ZodiacId;
            public GameObject Root;
            public RectTransform Rect;
            public CanvasGroup Group;
            public Image Border;
            public Text HeaderText;
            public Text BodyText;
            public float Elapsed;
            public float Duration;
        }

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

        private GameObject _attackStackBanner;
        private Text _attackStackBannerText;
        private Button _stackGiftBtn;
        private Text _stackGiftBtnText;
        private Button _stackSniperBtn;
        private Text _stackSniperBtnText;

        private GameObject _colorComboBanner;
        private Text _colorComboBannerText;
        private Button _colorComboPlayBtn;
        private Text _colorComboPlayBtnText;
        private readonly List<int> _selectedComboCardIds = new List<int>();
        private int[] _pendingComboTargetCardIds;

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

        // Golden Wager ("Ván cược hoàng kim") interactive Nặn Bát (Draggable Dice Bowl) UI!
        private GameObject _goldenBowlPanel;
        private Text _goldenBowlTitle;
        private Text _goldenBowlSubtitle;
        private GameObject _goldenGuessRow;
        private GameObject _goldenPeekArea;
        private RectTransform _goldenDiceRoot;
        private DraggableDiceBowl _goldenBowlDraggable;
        private Text _goldenBowlLabel;
        private Button _goldenOpenNowBtn;
        private Text _goldenPeekHintText;
        private readonly List<int> _selectedWagerCardIds = new List<int>();
        private int _lastWagerSelectSig = -1;
        private int _lastOpenBowlSig = -1;
        private bool _goldenBowlRevealSent;

        // Sleep-blur ("Ngủ 8 tiếng trong 1 tiếng") full-screen hazy overlay + scrambled hand order + Showcase POV preview
        private GameObject _sleepBlurOverlay;
        private Image _sleepBlurVeilImg;
        private RectTransform _sleepTopLidRt;
        private RectTransform _sleepBotLidRt;
        private GameObject _sleepBlurBannerObj;
        private Text _sleepBlurBannerText;
        private int _sleepBlurOriginalSiblingIndex = -1;
        private GameObject _sleepPovDemoRow;
        private Coroutine _sleepPovShowcaseRoutine;
        private readonly List<int> _blurDisplayOrderIds = new List<int>();
        private bool _wasBlurredLastFrame;

        private GameObject _winnerPlayAgainBtnObj;
        private Text _winnerTitleText;
        private RectTransform _winnerAwardsRoot;

        // Features 1, 5, 6, 7, 8, 9, 10 UI state
        private float _localTurnCountdown;
        private string _turnBadgeBaseText = string.Empty;
        private Color _turnBadgeBaseColor = Color.white;
        private Color _turnBadgeBaseBgColor = new Color(0.08f, 0.16f, 0.14f, 0.92f);
        private RocketRoomRules _selectedRoomRules = RocketRoomRules.Default();

        // Rules & 31-Card Encyclopedia Modal (? LUẬT)
        private GameObject _rulesModalPanel;
        private readonly List<(Button btn, Image border, GameObject page)> _rulesTabs = new List<(Button, Image, GameObject)>();
        private int _rulesActiveTab;

        // Mic Permission Request / Re-enable Modal (when revoked, denied, or blocked by OS settings!)
        private GameObject _micPermModalPanel;
        private Text _micPermBodyText;
        private Button _micPermRetryBtn;
        private Button _micPermSettingsBtn;

        // Room Rules buttons (Home Offline / CreateRoomModal / Lobby)
        private readonly List<(string key, Button btn, Image bg, Text txt)> _homeRuleBtns = new List<(string, Button, Image, Text)>();
        private readonly List<(string key, Button btn, Image bg, Text txt)> _createRuleBtns = new List<(string, Button, Image, Text)>();
        private Text _lobbyRulesSummaryText;
        private GameObject _lobbyRulesRow;
        private readonly List<(string key, Button btn, Image bg, Text txt)> _lobbyRuleBtns = new List<(string, Button, Image, Text)>();

        // Collapsible Action Log Drawer (📜 NHẬT KÝ) & Quick Emotes Bar (😄)
        private GameObject _actionLogPanel;
        private Text _actionLogText;
        private GameObject _emoteBarPanel;
        private readonly Dictionary<int, float> _emotePoseClearTimes = new Dictionary<int, float>();

        // Drawn-card reveal overlay (always shows hazard DotLua/DoDau before launch, plus private safe-draw toast)
        private GameObject _drawnRevealPanel;
        private Image _drawnRevealBackdrop;
        private RectTransform _drawnRevealCardRect;
        private Image _drawnRevealCardBg;
        private Image _drawnRevealCardBorder;
        private Image _drawnRevealHeaderBg;

        // Voice Amplifier (Mic Boost 50%..450% + AGC) & Per-Player Volume Mixer (0%..200% + Mute)
        private sealed class VoicePlayerRowUi
        {
            public int PlayerId;
            public Image SpeakDot;
            public Button MuteBtn;
            public Image MuteBtnBg;
            public Text MuteBtnText;
            public Slider VolumeSlider;
            public Text VolumeText;
        }
        private GameObject _voiceMixerPanel;
        private Button _vmMicToggleBtn;
        private Image _vmMicToggleBg;
        private Text _vmMicToggleText;
        private Button _vmAutoBoostBtn;
        private Image _vmAutoBoostBg;
        private Text _vmAutoBoostText;
        private Button _vmAecBtn;
        private Image _vmAecBg;
        private Text _vmAecText;
        private Button _vmLoopbackBtn;
        private Image _vmLoopbackBg;
        private Text _vmLoopbackText;
        private Slider _vmMicGainSlider;
        private Text _vmMicGainValueText;
        private Slider _vmNoiseGateSlider;
        private Text _vmNoiseGateValueText;
        private Slider _vmBgmSlider;
        private Text _vmBgmValueText;
        private Slider _vmSfxSlider;
        private Text _vmSfxValueText;
        private Button _vmHapticsBtn;
        private Image _vmHapticsBg;
        private Text _vmHapticsText;
        private RectTransform _vmMicMeterFill;
        private Image _vmMicMeterFillImg;
        private RectTransform _vmPlayerListContent;
        private Text _vmEmptyHintText;
        private readonly List<(float gain, Button btn, Image border)> _vmGainPresetBtns = new List<(float, Button, Image)>();
        private readonly List<VoicePlayerRowUi> _vmPlayerRows = new List<VoicePlayerRowUi>();
        private bool _vmSuppressCallbacks;
        private string _vmLastPlayerListSig = string.Empty;
        private Text _drawnRevealHeaderText;
        private Text _drawnRevealTitleText;
        private Image _drawnRevealArtImage;
        private Text _drawnRevealDescText;

        // Local working order for Ông Bụt (Tiết lộ cơ duyên) & Drag-and-Drop Hand Reorder
        private int[] _butOrderIds = Array.Empty<int>();
        private int _lastButSignature = -1;
        private readonly List<int> _handOrderIds = new List<int>();
        private RectTransform _dragLayer;
        private bool _isDraggingCard;
        private bool _deferredRefreshAfterDrag;
        private CardDragReorderItem _activeDragItem;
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

            // Play our custom animated Rocket Cat launch screen on startup (skip in headless/batch tests!)
            if (UnityEngine.Application.isPlaying && !UnityEngine.Application.isBatchMode)
            {
                StartCoroutine(PlayLaunchSplashRoutine());
            }
        }

        private void OnLaunchSplashComplete()
        {
            // Prompt first-time players to choose a fun name right after the launch screen fades!
            if (string.IsNullOrWhiteSpace(PlayerPrefs.GetString(PrefPlayerName, string.Empty)))
                OpenNameModal(allowCancel: false);
            // Silently check GitHub Releases for a newer version on startup!
            if (_updater != null)
                _updater.CheckForUpdates(isManual: false);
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
            _session.EmoteReceived += OnEmoteReceived;
            _session.VoiceChanged += OnVoiceChanged;
            _session.VoiceSpeakingChanged += OnVoiceSpeakingChanged;
            _session.VoiceSettingsChanged += OnVoiceSettingsChanged;
            _session.MicPermissionRequired += OnMicPermissionRequired;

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

            // Interactive camera rotation & zoom (Mobile swipe/pinch + PC mouse drag/wheel/V/R/Arrows)
            UpdateCameraInteractiveControls();

            // Live world-projected chat speech bubbles beside speaking players!
            UpdateChatBubbles(Time.unscaledDeltaTime);

            // Live mic amplifier input level & speaker indicators when Voice Mixer is open!
            if (_voiceMixerPanel != null && _voiceMixerPanel.activeSelf)
                UpdateVoiceMixerLiveMeters();

            // 3D Glowing Voice Ring on every speaking character's nameplate!
            if (_session != null && _chairsByPlayerId.Count > 0)
            {
                int myId = LocalPlayerId;
                foreach (var kv in _chairsByPlayerId)
                {
                    if (kv.Value == null) continue;
                    bool talking = kv.Key == myId
                        ? _session.IsLocalSpeaking
                        : _session.IsPlayerVoiceSpeaking(kv.Key);
                    kv.Value.SetVoiceSpeaking(talking);
                }
            }

            // Clear temporary 3D emote poses once expired
            if (_emotePoseClearTimes.Count > 0)
            {
                float nowT = Time.unscaledTime;
                List<int> expired = null;
                foreach (var kv in _emotePoseClearTimes)
                {
                    if (nowT >= kv.Value)
                    {
                        if (expired == null) expired = new List<int>();
                        expired.Add(kv.Key);
                    }
                }
                if (expired != null)
                {
                    for (int i = 0; i < expired.Count; i++)
                    {
                        _emotePoseClearTimes.Remove(expired[i]);
                        RocketChair3D ch = GetChair(expired[i]);
                        if (ch != null && !_isBusyAnimating) ch.ClearPoseOverride();
                    }
                }
            }

            // Smooth Turn Timer countdown in HUD badge!
            if (_pub != null && (RocketGamePhase)_pub.Phase == RocketGamePhase.Playing &&
                _pub.TurnTimerLimit > 0.5f && !_isBusyAnimating && _animQueue.Count == 0 &&
                (RocketInteractionKind)_pub.InteractionKind != RocketInteractionKind.ReactionWindow)
            {
                _localTurnCountdown = Mathf.Max(0f, _localTurnCountdown - Time.deltaTime);
                UpdateTurnBadgeWithTimer();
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
                bool active = (_cardVfx != null && _cardVfx.IsPlaying) || (_cinematic != null && _cinematic.IsPlaying) || _isPlayingDrawnReveal;
                if (!active || _busyTimer > 16.0f)
                {
                    if (_busyTimer > 16.0f)
                    {
                        Debug.LogWarning("[GheTenLua] Animation watchdog recovered stuck VFX/cinematic.");
                        if (_cardVfx != null) _cardVfx.ClearVfx();
                        if (_cinematic != null) _cinematic.Stop();
                        HideDrawnRevealOverlay(forceStop: true);
                    }
                    _isBusyAnimating = false;
                    _isPlayingDrawnReveal = false;
                    _busyTimer = 0f;
                    SyncAfterAnimStep();
                }
            }

            if (_session != null)
                _session.PauseHostBots = _isBusyAnimating || _animQueue.Count > 0;

            // Gentle drowsy eyelid droop & lavender haze breathing while sleep-blurred!
            if (_sleepBlurOverlay != null && _sleepBlurOverlay.activeSelf)
            {
                float breath = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.4f);
                if (_sleepBlurVeilImg != null)
                    _sleepBlurVeilImg.color = new Color(0.24f, 0.14f, 0.42f, Mathf.Lerp(0.28f, 0.44f, breath));
                if (_sleepTopLidRt != null)
                    _sleepTopLidRt.anchorMin = new Vector2(0f, Mathf.Lerp(0.70f, 0.62f, breath));
                if (_sleepBotLidRt != null)
                    _sleepBotLidRt.anchorMax = new Vector2(1f, Mathf.Lerp(0.32f, 0.39f, breath));
            }

            if (_inShowcaseMode) return;

            if (!_isBusyAnimating && _animQueue.Count > 0 && _pub != null && (RocketGamePhase)_pub.Phase != RocketGamePhase.Lobby)
            {
                // Fast catch-up: skip old safe CardDraw arcs if falling behind, but NEVER skip hazard CardDraw reveals (CountValue == 1)!
                while (_animQueue.Count > 2 && (RocketAnimEventKind)_animQueue.Peek().Kind == RocketAnimEventKind.CardDraw && _animQueue.Peek().CountValue == 0)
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
            CancelActiveCardDrag();
            StopAllCoroutines();
            _showcaseAutoPlayRoutine = null;
            _drawnRevealCoroutine = null;
            _cameraTransitionRoutine = null;
            ResetCameraManualOrbit(clearVelocitiesOnly: false);
            _inShowcaseMode = false;
            _animQueue.Clear();
            _handOrderIds.Clear();
            _blurDisplayOrderIds.Clear();
            _wasBlurredLastFrame = false;
            _selectedComboCardIds.Clear();
            ClearChatBubbles();
            _lastQueuedEventSeq = 0;
            _isBusyAnimating = false;
            _isPlayingDrawnReveal = false;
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
            CloseVoiceMixerModal();
            if (_rulesModalPanel != null) _rulesModalPanel.SetActive(false);
            HideAllPopups();
            if (_audio != null) _audio.SetBgmMode(false, 0f);
            BuildHomePreviewChairs();
        }

        public void ShowAnimationShowcase()
        {
            CancelActiveCardDrag();
            StopAllCoroutines();
            _showcaseAutoPlayRoutine = null;
            _drawnRevealCoroutine = null;
            _cameraTransitionRoutine = null;
            ResetCameraManualOrbit(clearVelocitiesOnly: false);
            _animQueue.Clear();
            _isBusyAnimating = false;
            _isPlayingDrawnReveal = false;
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
            if (_voiceMixerPanel != null) _voiceMixerPanel.SetActive(false);
            HideAllPopups();
            if (_showcasePanel != null) _showcasePanel.SetActive(true);
            SetupShowcaseStage();
            ApplyShowcaseCamera();
            if (_showcaseStatusText != null)
                _showcaseStatusText.text = "Bấm bất kỳ lá bài nào bên dưới để xem trực tiếp hoạt ảnh 3D + âm thanh YouTube ghép chi tiết!";
        }

        public void StartOfflineMatch(string playerName, int zodiacId, int botCount = 3, int? seed = null)
        {
            CancelActiveCardDrag();
            StopAllCoroutines();
            _drawnRevealCoroutine = null;
            _cameraTransitionRoutine = null;
            ResetCameraManualOrbit(clearVelocitiesOnly: false);
            if (_nameModalPanel != null) _nameModalPanel.SetActive(false);
            if (_createRoomModalPanel != null) _createRoomModalPanel.SetActive(false);
            if (_updateModalPanel != null) _updateModalPanel.SetActive(false);
            if (_micPermModalPanel != null) _micPermModalPanel.SetActive(false);
            if (_voiceMixerPanel != null) _voiceMixerPanel.SetActive(false);
            if (_drawnRevealPanel != null) _drawnRevealPanel.SetActive(false);
            _animQueue.Clear();
            _handOrderIds.Clear();
            _blurDisplayOrderIds.Clear();
            _wasBlurredLastFrame = false;
            _selectedComboCardIds.Clear();
            ClearChatBubbles();
            _lastQueuedEventSeq = 0;
            _isBusyAnimating = false;
            _isPlayingDrawnReveal = false;
            _busyTimer = 0f;
            _pendingCmdGuardTimer = 0f;
            _lastDisplayedPing = -99;
            if (_cinematic != null) _cinematic.Stop();
            if (_cardVfx != null) _cardVfx.ClearVfx();

            _selectedZodiacId = ZodiacCharacterCatalog.Normalize(zodiacId);
            _lastOfflineBotCount = Mathf.Clamp(botCount, 1, RocketChairGameEngine.MaxSupportedPlayers - 1);
            _selectedPlayerCount = _lastOfflineBotCount + 1;
            RocketRoomRules offlineRules = _selectedRoomRules.Clone();
            // Offline defaults to relaxed no-timer unless explicitly enabled by player on Home
            if (!_offlineTimerExplicitlySet) offlineRules.TurnTimerSeconds = 0f;
            _session.StartOfflineWithAI(playerName, _selectedZodiacId, _lastOfflineBotCount, seed, offlineRules);
            ResetGameplayCamera();
        }

        private bool _offlineTimerExplicitlySet;

        public void RefreshFromHostPublic()
        {
            if (_session != null) _session.BroadcastAll();
        }

        public void ShowWinnerForPreview(string winnerName, int winnerZodiacId)
        {
            if (_cardVfx != null) _cardVfx.ClearVfx();
            if (_audio != null) _audio.SetBgmMode(false, 0f);
            if (_audio != null && UnityEngine.Application.isPlaying) _audio.PlayWin();
            RocketHaptics.ParachuteBounce();
            _homePanel.SetActive(false);
            _lobbyPanel.SetActive(false);
            _gamePanel.SetActive(false);
            CloseVoiceMixerModal();
            HideAllPopups();
            _winnerPanel.SetActive(true);
            _winnerTitleText.text = $"🏆 {winnerName.ToUpperInvariant()} CHIẾN THẮNG!  ({ZodiacCharacterCatalog.AnimalLabel(winnerZodiacId)})";
            PopulateWinnerAwards(_pub?.MatchAwards);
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
            if (playerChanged)
            {
                _handOrderIds.Clear();
                _blurDisplayOrderIds.Clear();
                _wasBlurredLastFrame = false;
            }
            _pub = pub;
            if (priv != null) _priv = priv;
            _localReactionCountdown = pub.ReactionSecondsLeft;
            _localTurnCountdown = pub.TurnSecondsLeft;
            SyncDynamicBgm();

            // Detect fresh match or reset sequence IDs
            if (pub.RecentEvents == null || pub.RecentEvents.Length == 0)
            {
                _lastQueuedEventSeq = 0;
                _handOrderIds.Clear();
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
                        RocketCardType artType = ((RocketCardType)ev.CardType == RocketCardType.Ngu8TiengTrong1Tieng && ev.CountValue == 2)
                            ? (RocketCardType)ev.RandomVariant
                            : (RocketCardType)ev.CardType;
                        UpdateDiscardPileArt(artType, ev.CardVariant);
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
                    if (_voiceMixerPanel != null && _voiceMixerPanel.activeSelf)
                        RefreshVoiceMixerUI(forceRebuildPlayers: false);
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

            bool hasPendingAnims = _isBusyAnimating || _animQueue.Count > 0;
            if (enteringGame || !hasPendingAnims)
            {
                _gamePanel.SetActive(true);
                _winnerPanel.SetActive(false);
                RebuildChairsFromSnapshot();
                RefreshGameplayUI();
                if (_voiceMixerPanel != null && _voiceMixerPanel.activeSelf)
                    RefreshVoiceMixerUI(forceRebuildPlayers: false);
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
            string safeText = (msg.Text ?? string.Empty).Replace("<", "").Replace(">", "");
            _chatLines.Add($"<b>[{ZodiacCharacterCatalog.AnimalLabel(msg.ZodiacId)}] {msg.SenderName}:</b> {safeText}");
            if (_chatLines.Count > 14) _chatLines.RemoveAt(0);
            string combined = string.Join("\n", _chatLines);
            if (_lobbyChatLog != null) _lobbyChatLog.text = combined;
            if (_ingameChatLog != null) _ingameChatLog.text = combined;

            ShowPlayerChatBubble(msg.SenderPlayerId, msg.SenderName, msg.ZodiacId, safeText);
            if (_audio != null && UnityEngine.Application.isPlaying)
                _audio.Play("ui_click", 0.42f, 1.32f);
        }

        private void OnEmoteReceived(RocketEmoteMessage msg)
        {
            if (msg == null) return;
            RocketEmoteDef def = RocketEmoteCatalog.Get(msg.EmoteId);
            ShowPlayerChatBubble(msg.SenderPlayerId, msg.SenderName, msg.ZodiacId, def.BubbleText);
            if (_audio != null && UnityEngine.Application.isPlaying)
                _audio.PlayEmoteSfx(def.Id);
            RocketHaptics.EmotePop();

            int speakerId = ResolveChatSpeakerId(msg.SenderPlayerId, msg.SenderName);
            RocketChair3D chair = GetChair(speakerId);
            if (chair != null && !_isBusyAnimating)
            {
                chair.SetPoseOverride(def.Pose, 1.0f, resetTime: true);
                chair.TriggerSquash(0.18f);
                _emotePoseClearTimes[speakerId] = Time.unscaledTime + 1.85f;
            }
        }

        private void SyncDynamicBgm()
        {
            if (_audio == null) return;
            if (_pub == null || (RocketGamePhase)_pub.Phase != RocketGamePhase.Playing)
            {
                _audio.SetBgmMode(false, 0f);
                return;
            }
            var players = _pub.Players ?? Array.Empty<RocketPlayerPublicSnapshot>();
            int alive = 0;
            bool critical = false;
            bool warm = false;
            for (int i = 0; i < players.Length; i++)
            {
                var p = players[i];
                if (p == null || p.IsEliminated) continue;
                alive++;
                if (p.FuseTurns == 1 || (p.IsOiled && p.FuseTurns > 0)) critical = true;
                else if (p.FuseTurns >= 2 || p.IsOiled || p.IsShocked) warm = true;
            }
            float tension = (alive <= 2 || critical) ? 1.0f
                : ((alive <= 3 || warm) ? 0.58f : 0.0f);
            _audio.SetBgmMode(true, tension);
        }

        private void OnVoiceChanged(bool micOn, string status)
        {
            if (micOn && _micPermModalPanel != null && _micPermModalPanel.activeSelf)
                _micPermModalPanel.SetActive(false);
            if (_audio != null) _audio.SetVoiceMicDucking(micOn, micOn && _session != null && _session.IsLocalSpeaking);
            if (_lobbyVoiceText != null) _lobbyVoiceText.text = status;
            if (_micToggleText != null) _micToggleText.text = micOn ? "MIC: BẬT" : "MIC: TẮT";
            if (_lobbyMicBtnText != null) _lobbyMicBtnText.text = micOn ? "MIC: BẬT" : "MIC";
            Color micCol = micOn ? new Color(0.16f, 0.62f, 0.42f) : new Color(0.34f, 0.24f, 0.56f);
            if (_micBtnBg != null) _micBtnBg.color = micCol;
            if (_lobbyMicBtnBg != null) _lobbyMicBtnBg.color = micCol;
            if (_voiceMixerPanel != null && _voiceMixerPanel.activeSelf)
                RefreshVoiceMixerHeaderControls();
        }

        private void OnVoiceSettingsChanged()
        {
            if (_voiceMixerPanel != null && _voiceMixerPanel.activeSelf && !_vmSuppressCallbacks)
                RefreshVoiceMixerHeaderControls();
        }

        private void OnMicPermissionRequired(bool needsSettings, string message)
        {
            OpenMicPermissionModal(needsSettings, message);
        }

        private void OnVoiceSpeakingChanged(bool localSpeaking, string speakerLabel)
        {
            bool micOn = _session != null && _session.IsMicEnabled;
            if (_audio != null) _audio.SetVoiceMicDucking(micOn, localSpeaking);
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
            CancelActiveCardDrag();
            if (_cameraTransitionRoutine != null) { StopCoroutine(_cameraTransitionRoutine); _cameraTransitionRoutine = null; }
            ResetCameraManualOrbit(clearVelocitiesOnly: true);
            RocketAnimEventKind kind = (RocketAnimEventKind)ev.Kind;
            if (kind == RocketAnimEventKind.CardDraw && ev.CountValue == 1)
            {
                RocketHaptics.FireIgnite();
                if (_drawnRevealCoroutine != null) StopCoroutine(_drawnRevealCoroutine);
                _drawnRevealCoroutine = StartCoroutine(PlayDrawnHazardRevealRoutine(ev));
                return;
            }
            if (kind == RocketAnimEventKind.NormalLaunch || kind == RocketAnimEventKind.OilFireLaunch)
            {
                RocketHaptics.LaunchExplosion();
                HideDrawnRevealOverlay(forceStop: true);
                StartCoroutine(PlayLaunchCinematicRoutine(ev, isParachute: false));
                return;
            }
            if (kind == RocketAnimEventKind.ParachuteRescue)
            {
                RocketHaptics.ParachuteBounce();
                HideDrawnRevealOverlay(forceStop: true);
                StartCoroutine(PlayLaunchCinematicRoutine(ev, isParachute: true));
                return;
            }

            if (kind == RocketAnimEventKind.ElectricShockStart) RocketHaptics.ShockBuzz();
            else if (kind == RocketAnimEventKind.RainLightningStrike) RocketHaptics.LightningRumble();
            else if (kind == RocketAnimEventKind.DotLuaIgnite) RocketHaptics.FireIgnite();
            else if (kind == RocketAnimEventKind.CardEffect) RocketHaptics.CardPlay();
            else if (kind == RocketAnimEventKind.CardDraw && ev.ActorId == LocalPlayerId) RocketHaptics.DrawSafe();

            _isBusyAnimating = true;
            _busyTimer = 0f;
            HideAllPopups();
            if (_statusBanner != null && !string.IsNullOrEmpty(ev.Summary))
                _statusBanner.text = ev.Summary;

            // Private non-blocking mini-reveal when the local player draws a safe card (never leak card identity while sleep-blurred!)
            bool localBlurredForDraw = _pub?.Players?.FirstOrDefault(p => p.Id == LocalPlayerId)?.IsVisionBlurred ?? false;
            if (kind == RocketAnimEventKind.CardDraw && ev.CountValue == 0 && ev.ActorId == LocalPlayerId && !localBlurredForDraw)
            {
                if (_drawnRevealCoroutine != null) StopCoroutine(_drawnRevealCoroutine);
                _drawnRevealCoroutine = StartCoroutine(PlaySafeDrawnToastRoutine(ev));
            }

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

        private IEnumerator PlayDrawnHazardRevealRoutine(RocketAnimEvent ev)
        {
            _isBusyAnimating = true;
            _isPlayingDrawnReveal = true;
            _busyTimer = 0f;
            HideAllPopups();
            if (_statusBanner != null && !string.IsNullOrEmpty(ev.Summary))
                _statusBanner.text = ev.Summary;

            RocketCardType cardType = (RocketCardType)ev.CardType;
            bool isLocal = ev.ActorId == LocalPlayerId;
            string actorName = GetPlayerNameById(ev.ActorId);
            string header = isLocal ? "▲ BẠN VỪA BỐC TRÚNG!" : $"▲ {actorName.ToUpperInvariant()} BỐC TRÚNG!";

            string followUpNote = string.Empty;
            if (_animQueue.Count > 0)
            {
                RocketAnimEventKind nextKind = (RocketAnimEventKind)_animQueue.Peek().Kind;
                if (nextKind == RocketAnimEventKind.OilFireLaunch || nextKind == RocketAnimEventKind.NormalLaunch)
                    followUpNote = "\n<color=#FFE047><b>PHÓNG TÊN LỬA NGAY LẬP TỨC!</b></color>";
                else if (nextKind == RocketAnimEventKind.ParachuteRescue)
                    followUpNote = "\n<color=#6BF5C8><b>PHÓNG NGAY — TỰ ĐỘNG BUNG DÙ CỨU SINH!</b></color>";
                else if (cardType == RocketCardType.ChayLan)
                    followUpNote = "\n<color=#FFE047><b>LỬA SẮP CHÁY LAN SANG NGƯỜI KẾ TIẾP!</b></color>";
                else if (nextKind == RocketAnimEventKind.DotLuaIgnite)
                    followUpNote = "\n<color=#FFBC58><b>DÂY NGÒI SẮP BÙNG CHÁY!</b></color>";
                else if (nextKind == RocketAnimEventKind.DoDauPour)
                    followUpNote = "\n<color=#D8B4FF><b>GHẾ SẮP BỊ PHỦ DẦU ĐEN!</b></color>";
            }

            PopulateDrawnRevealCard(cardType, ev.CardVariant, header,
                RocketCardCatalog.ShortDesc(cardType, ev.CardVariant) + followUpNote,
                isHazard: true);

            if (_audio != null && UnityEngine.Application.isPlaying)
                _audio.PlayDraw();

            // 1. Snappy pop-in with overshoot bounce (0.24s)
            float popDur = 0.24f;
            float t = 0f;
            while (t < popDur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / popDur);
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                float overshoot = Mathf.Sin(u * Mathf.PI) * 0.12f;
                if (_drawnRevealCardRect != null)
                {
                    _drawnRevealCardRect.localScale = Vector3.one * (0.25f + 0.75f * ease + overshoot);
                    _drawnRevealCardRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(-90f, 18f, ease));
                }
                yield return null;
            }

            if (_audio != null && UnityEngine.Application.isPlaying)
                _audio.PlayMicro(cardType == RocketCardType.DoDau ? "oil_pour" : "fuse_ignite", 0.58f);

            // 2. Dramatic hold with subtle tension micro-shake so every player clearly sees the drawn card (1.05s)
            float holdDur = 1.05f;
            t = 0f;
            while (t < holdDur)
            {
                t += Time.deltaTime;
                if (_drawnRevealCardRect != null)
                {
                    float shakeAmt = cardType == RocketCardType.DotLua ? 4.2f : 2.6f;
                    float sx = Mathf.Sin(t * 42f) * shakeAmt * (1f - t / holdDur * 0.45f);
                    float sy = Mathf.Cos(t * 36f) * shakeAmt * 0.5f * (1f - t / holdDur * 0.45f);
                    _drawnRevealCardRect.anchoredPosition = new Vector2(sx, 18f + sy);
                    _drawnRevealCardRect.localScale = Vector3.one * (1f + Mathf.Sin(t * 9f) * 0.025f);
                }
                yield return null;
            }

            // 3. Crisp zoom-out transition directly into the rocket launch / fuse ignite / oil pour! (0.16s)
            float outDur = 0.16f;
            t = 0f;
            while (t < outDur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / outDur);
                if (_drawnRevealCardRect != null)
                {
                    _drawnRevealCardRect.localScale = Vector3.one * Mathf.Lerp(1f, 0.72f, u);
                    _drawnRevealCardRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(18f, 68f, u));
                }
                yield return null;
            }

            if (_drawnRevealPanel != null) _drawnRevealPanel.SetActive(false);
            _drawnRevealCoroutine = null;
            _isPlayingDrawnReveal = false;
            _isBusyAnimating = false;
            _busyTimer = 0f;
            SyncAfterAnimStep();
        }

        private IEnumerator PlaySafeDrawnToastRoutine(RocketAnimEvent ev)
        {
            RocketCardType cardType = (RocketCardType)ev.CardType;
            PopulateDrawnRevealCard(cardType, ev.CardVariant, "★ BẠN VỪA BỐC ĐƯỢC",
                RocketCardCatalog.ShortDesc(cardType, ev.CardVariant), isHazard: false);

            float popDur = 0.18f;
            float t = 0f;
            while (t < popDur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / popDur);
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                if (_drawnRevealCardRect != null)
                {
                    _drawnRevealCardRect.localScale = Vector3.one * Mathf.Lerp(0.45f, 0.84f, ease);
                    _drawnRevealCardRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(-70f, 38f, ease));
                }
                yield return null;
            }

            yield return new WaitForSeconds(0.85f);

            float outDur = 0.16f;
            t = 0f;
            while (t < outDur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / outDur);
                if (_drawnRevealCardRect != null)
                {
                    _drawnRevealCardRect.localScale = Vector3.one * Mathf.Lerp(0.84f, 0.45f, u);
                    _drawnRevealCardRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(38f, -110f, u));
                }
                yield return null;
            }

            if (!_isPlayingDrawnReveal && _drawnRevealPanel != null)
                _drawnRevealPanel.SetActive(false);
            _drawnRevealCoroutine = null;
        }

        private void PopulateDrawnRevealCard(RocketCardType type, int variant, string header, string desc, bool isHazard)
        {
            if (_drawnRevealPanel == null) return;
            Color cardCol = (type == RocketCardType.DotLua || type == RocketCardType.ChayLan)
                ? (type == RocketCardType.ChayLan ? new Color(0.94f, 0.30f, 0.10f, 0.99f) : new Color(0.88f, 0.20f, 0.12f, 0.99f))
                : (type == RocketCardType.DoDau
                    ? new Color(0.24f, 0.17f, 0.28f, 0.99f)
                    : RocketCardCatalog.GroupColor(type, variant));
            Color borderCol = isHazard
                ? ((type == RocketCardType.DotLua || type == RocketCardType.ChayLan) ? new Color(1f, 0.88f, 0.25f, 1f) : new Color(0.84f, 0.56f, 1f, 1f))
                : new Color(0.50f, 0.96f, 0.78f, 0.95f);

            if (_drawnRevealBackdrop != null)
                _drawnRevealBackdrop.color = isHazard ? new Color(0.02f, 0.02f, 0.05f, 0.58f) : new Color(0f, 0f, 0f, 0f);
            if (_drawnRevealCardBg != null) _drawnRevealCardBg.color = cardCol;
            if (_drawnRevealCardBorder != null) _drawnRevealCardBorder.color = borderCol;
            if (_drawnRevealHeaderBg != null)
                _drawnRevealHeaderBg.color = isHazard ? new Color(0.10f, 0.03f, 0.03f, 0.88f) : new Color(0.05f, 0.16f, 0.14f, 0.88f);
            if (_drawnRevealHeaderText != null)
            {
                _drawnRevealHeaderText.text = header;
                _drawnRevealHeaderText.color = isHazard ? new Color(1f, 0.88f, 0.34f) : new Color(0.52f, 0.98f, 0.78f);
            }
            if (_drawnRevealTitleText != null)
                _drawnRevealTitleText.text = RocketCardCatalog.DisplayName(type, variant).ToUpperInvariant();
            if (_drawnRevealArtImage != null)
                _drawnRevealArtImage.sprite = CardArtCatalog.GetSprite(type, variant);
            if (_drawnRevealDescText != null)
                _drawnRevealDescText.text = desc;

            _drawnRevealPanel.SetActive(true);
            _drawnRevealPanel.transform.SetAsLastSibling();
        }

        private void HideDrawnRevealOverlay(bool forceStop)
        {
            if (forceStop && _drawnRevealCoroutine != null)
            {
                StopCoroutine(_drawnRevealCoroutine);
                _drawnRevealCoroutine = null;
            }
            if (forceStop) _isPlayingDrawnReveal = false;
            if (_drawnRevealPanel != null && (forceStop || !_isPlayingDrawnReveal))
                _drawnRevealPanel.SetActive(false);
        }

        private string GetPlayerNameById(int playerId)
        {
            if (_pub != null && _pub.Players != null)
            {
                for (int i = 0; i < _pub.Players.Length; i++)
                    if (_pub.Players[i].Id == playerId) return _pub.Players[i].Name;
            }
            return $"Người chơi #{playerId + 1}";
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
                yield return _cinematic.PlayParachuteRescue(victim, victim.transform.position, watcher, survivors,
                    isOilCombo: ev.CountValue > 0, isOilAndPersonFire: ev.IsOilAndPersonFire);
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
            // Wait until all chained events (e.g., CardDraw hazard reveal -> RocketLaunch/DotLuaIgnite) finish before removing chairs or opening prompts!
            if (_animQueue.Count > 0) return;

            ResetGameplayCamera();
            RebuildChairsFromSnapshot();
            if ((RocketGamePhase)_pub.Phase == RocketGamePhase.Finished)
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
            ApplyCameraViewPose(0, _cameraViewMode, smooth: false);
        }

        public void CycleCameraViewMode()
        {
            PlayClick();
            _cameraViewMode = (CameraViewMode)(((int)_cameraViewMode + 1) % 4);
            ResetCameraManualOrbit(clearVelocitiesOnly: false);
            if (UnityEngine.Application.isPlaying)
            {
                PlayerPrefs.SetInt(PrefCameraViewMode, (int)_cameraViewMode);
                PlayerPrefs.Save();
            }
            UpdateCameraViewButtonLabel();

            if (!_isBusyAnimating)
            {
                int seatIdx = _inShowcaseMode ? _showcaseCamSeatIndex : 0;
                ApplyCameraViewPose(seatIdx, _cameraViewMode, smooth: UnityEngine.Application.isPlaying);
            }
            if (_statusBanner != null && _gamePanel != null && _gamePanel.activeSelf && !_isBusyAnimating)
                _statusBanner.text = GetCameraViewDescription(_cameraViewMode);
        }

        public void RecenterCameraOrbitSmooth()
        {
            ResetCameraManualOrbit(clearVelocitiesOnly: false);
            if (!_isBusyAnimating)
            {
                int seatIdx = _inShowcaseMode ? _showcaseCamSeatIndex : 0;
                ApplyCameraViewPose(seatIdx, _cameraViewMode, smooth: UnityEngine.Application.isPlaying);
            }
        }

        private void ResetCameraManualOrbit(bool clearVelocitiesOnly)
        {
            _camYawVel = 0f;
            _camPitchVel = 0f;
            _camMouseDragging = false;
            _camMouseDragButton = -1;
            _camDragMoved = false;
            _camTouchId = -1;
            _camPinching = false;
            if (!clearVelocitiesOnly)
            {
                _camOrbitYaw = 0f;
                _camOrbitPitch = 0f;
                _camZoomOffset = 0f;
            }
        }

        private bool CanInteractiveCameraRotate()
        {
            if (_camera == null || _isBusyAnimating || _isDraggingCard) return false;
            bool activeView = (_gamePanel != null && _gamePanel.activeSelf) ||
                              (_showcasePanel != null && _showcasePanel.activeSelf);
            if (!activeView) return false;
            if ((_firePromptPanel != null && _firePromptPanel.activeSelf) ||
                (_targetPickerPanel != null && _targetPickerPanel.activeSelf) ||
                (_choicePopupPanel != null && _choicePopupPanel.activeSelf) ||
                (_goldenBowlPanel != null && _goldenBowlPanel.activeSelf) ||
                (_nameModalPanel != null && _nameModalPanel.activeSelf) ||
                (_createRoomModalPanel != null && _createRoomModalPanel.activeSelf) ||
                (_updateModalPanel != null && _updateModalPanel.activeSelf) ||
                (_voiceMixerPanel != null && _voiceMixerPanel.activeSelf))
                return false;
            return true;
        }

        private bool IsScreenPositionOverBlockingUi(Vector2 screenPos)
        {
            if (EventSystem.current == null) return false;
            _uiHitCache.Clear();
            PointerEventData ped = new PointerEventData(EventSystem.current) { position = screenPos };
            EventSystem.current.RaycastAll(ped, _uiHitCache);
            return _uiHitCache.Count > 0;
        }

        private void UpdateCameraInteractiveControls()
        {
            bool canRotate = CanInteractiveCameraRotate();
            if (!canRotate)
            {
                if (_camMouseDragging || _camTouchId >= 0 || _camPinching)
                    ResetCameraManualOrbit(clearVelocitiesOnly: true);
                return;
            }

            float dt = Time.unscaledDeltaTime;
            bool orbitChanged = false;
            bool isFirstPerson = _cameraViewMode == CameraViewMode.ChestPov;
            float resNorm = 900f / Mathf.Max(320f, Screen.height);
            float dragSens = (isFirstPerson ? 0.19f : 0.28f) * resNorm;

            // 1. PC Keyboard Shortcuts: [V] switch mode, [R] recenter, Arrow keys rotate smoothly!
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                GameObject selObj = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                bool typingInField = selObj != null && selObj.GetComponent<InputField>() != null;
                if (!typingInField)
                {
                    if (kb.vKey.wasPressedThisFrame)
                    {
                        CycleCameraViewMode();
                        return;
                    }
                    if (kb.rKey.wasPressedThisFrame)
                    {
                        PlayClick();
                        RecenterCameraOrbitSmooth();
                        return;
                    }

                    float kYaw = 0f;
                    if (kb.leftArrowKey.isPressed) kYaw -= 1f;
                    if (kb.rightArrowKey.isPressed) kYaw += 1f;
                    float kPitch = 0f;
                    if (kb.upArrowKey.isPressed) kPitch += 1f;
                    if (kb.downArrowKey.isPressed) kPitch -= 1f;
                    if (Mathf.Abs(kYaw) > 0.01f || Mathf.Abs(kPitch) > 0.01f)
                    {
                        CancelCameraTransition();
                        _camOrbitYaw += (isFirstPerson ? kYaw : -kYaw) * 85f * dt;
                        _camOrbitPitch += (isFirstPerson ? -kPitch : kPitch) * 55f * dt;
                        _camYawVel = 0f;
                        _camPitchVel = 0f;
                        orbitChanged = true;
                    }
                }
            }

            // 2. Mobile Touchscreen: Single-finger swipe rotates view, two-finger pinch zooms, double-tap recenters!
            Touchscreen ts = Touchscreen.current;
            bool touchHandled = false;
            if (ts != null)
            {
                int pressedCount = 0;
                Vector2 t0Pos = Vector2.zero, t1Pos = Vector2.zero;
                UnityEngine.InputSystem.Controls.TouchControl singleTouch = null;

                for (int i = 0; i < ts.touches.Count; i++)
                {
                    var tc = ts.touches[i];
                    if (tc.press.isPressed)
                    {
                        if (pressedCount == 0) { t0Pos = tc.position.ReadValue(); singleTouch = tc; }
                        else if (pressedCount == 1) t1Pos = tc.position.ReadValue();
                        pressedCount++;
                    }
                }

                if (pressedCount >= 2)
                {
                    touchHandled = true;
                    _camTouchId = -1;
                    float dist = Vector2.Distance(t0Pos, t1Pos);
                    if (!_camPinching)
                    {
                        if (!IsScreenPositionOverBlockingUi(t0Pos) && !IsScreenPositionOverBlockingUi(t1Pos))
                        {
                            _camPinching = true;
                            _camLastPinchDist = dist;
                            CancelCameraTransition();
                        }
                    }
                    else
                    {
                        float pinchDelta = (dist - _camLastPinchDist) * resNorm;
                        _camLastPinchDist = dist;
                        if (Mathf.Abs(pinchDelta) > 0.2f)
                        {
                            _camZoomOffset -= pinchDelta * 0.065f;
                            orbitChanged = true;
                        }
                    }
                }
                else
                {
                    _camPinching = false;
                    if (pressedCount == 1 && singleTouch != null)
                    {
                        touchHandled = true;
                        int tid = singleTouch.touchId.ReadValue();
                        Vector2 pos = singleTouch.position.ReadValue();
                        UnityEngine.InputSystem.TouchPhase phase = singleTouch.phase.ReadValue();

                        if (phase == UnityEngine.InputSystem.TouchPhase.Began)
                        {
                            if (!IsScreenPositionOverBlockingUi(pos))
                            {
                                _camTouchId = tid;
                                _camDragStartPos = pos;
                                _camDragMoved = false;
                                _camYawVel = 0f;
                                _camPitchVel = 0f;
                            }
                            else
                            {
                                _camTouchId = -1;
                            }
                        }
                        else if (_camTouchId == tid)
                        {
                            Vector2 delta = singleTouch.delta.ReadValue();
                            if (!_camDragMoved && Vector2.Distance(pos, _camDragStartPos) > 8f)
                            {
                                _camDragMoved = true;
                                CancelCameraTransition();
                            }
                            if (_camDragMoved && delta.sqrMagnitude > 0.01f)
                            {
                                float dyaw = (isFirstPerson ? delta.x : -delta.x) * dragSens;
                                float dpitch = (isFirstPerson ? -delta.y : -delta.y) * dragSens;
                                _camOrbitYaw += dyaw;
                                _camOrbitPitch += dpitch;
                                if (dt > 0.0001f)
                                {
                                    _camYawVel = Mathf.Clamp(dyaw / dt, -260f, 260f);
                                    _camPitchVel = Mathf.Clamp(dpitch / dt, -180f, 180f);
                                }
                                orbitChanged = true;
                            }
                        }
                    }
                    else if (_camTouchId >= 0)
                    {
                        // Touch released -> detect quick double-tap on open arena to recenter smoothly!
                        if (!_camDragMoved)
                        {
                            float now = Time.unscaledTime;
                            if (now - _camLastEmptyTapTime < 0.32f && Vector2.Distance(_camDragStartPos, _camLastEmptyTapPos) < 42f)
                            {
                                _camLastEmptyTapTime = -10f;
                                RecenterCameraOrbitSmooth();
                            }
                            else
                            {
                                _camLastEmptyTapTime = now;
                                _camLastEmptyTapPos = _camDragStartPos;
                            }
                        }
                        _camTouchId = -1;
                        _camDragMoved = false;
                    }
                }
            }

            // 3. PC Mouse: Left-drag on open 3D space OR Right-drag anywhere -> rotate; Scroll -> zoom; Middle/Double-click -> recenter!
            Mouse mouse = Mouse.current;
            if (!touchHandled && mouse != null)
            {
                Vector2 mPos = mouse.position.ReadValue();
                if (mouse.middleButton.wasPressedThisFrame && !IsScreenPositionOverBlockingUi(mPos))
                {
                    PlayClick();
                    RecenterCameraOrbitSmooth();
                    return;
                }

                // Start mouse drag on Right-click (works cleanly anywhere outside blocking buttons/popups) or Left-click on 3D arena
                if (!_camMouseDragging)
                {
                    if (mouse.rightButton.wasPressedThisFrame && !IsScreenPositionOverBlockingUi(mPos))
                    {
                        _camMouseDragging = true;
                        _camMouseDragButton = 1;
                        _camDragStartPos = mPos;
                        _camDragMoved = false;
                        _camYawVel = 0f;
                        _camPitchVel = 0f;
                    }
                    else if (mouse.leftButton.wasPressedThisFrame && !IsScreenPositionOverBlockingUi(mPos))
                    {
                        _camMouseDragging = true;
                        _camMouseDragButton = 0;
                        _camDragStartPos = mPos;
                        _camDragMoved = false;
                        _camYawVel = 0f;
                        _camPitchVel = 0f;
                    }
                }
                else
                {
                    bool stillHeld = _camMouseDragButton == 1 ? mouse.rightButton.isPressed : mouse.leftButton.isPressed;
                    if (!stillHeld)
                    {
                        if (_camMouseDragButton == 0 && !_camDragMoved)
                        {
                            float now = Time.unscaledTime;
                            if (now - _camLastEmptyTapTime < 0.32f && Vector2.Distance(_camDragStartPos, _camLastEmptyTapPos) < 28f)
                            {
                                _camLastEmptyTapTime = -10f;
                                RecenterCameraOrbitSmooth();
                            }
                            else
                            {
                                _camLastEmptyTapTime = now;
                                _camLastEmptyTapPos = _camDragStartPos;
                            }
                        }
                        _camMouseDragging = false;
                        _camMouseDragButton = -1;
                        _camDragMoved = false;
                    }
                    else
                    {
                        Vector2 delta = mouse.delta.ReadValue();
                        if (!_camDragMoved && Vector2.Distance(mPos, _camDragStartPos) > 5f)
                        {
                            _camDragMoved = true;
                            CancelCameraTransition();
                        }
                        if (_camDragMoved && delta.sqrMagnitude > 0.01f)
                        {
                            float dyaw = (isFirstPerson ? delta.x : -delta.x) * dragSens;
                            float dpitch = -delta.y * dragSens;
                            _camOrbitYaw += dyaw;
                            _camOrbitPitch += dpitch;
                            if (dt > 0.0001f)
                            {
                                _camYawVel = Mathf.Clamp(dyaw / dt, -280f, 280f);
                                _camPitchVel = Mathf.Clamp(dpitch / dt, -180f, 180f);
                            }
                            orbitChanged = true;
                        }
                    }
                }

                // Scroll wheel zoom when cursor is over the open 3D arena (never hijacks Hand or Chat ScrollRects!)
                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f && !IsScreenPositionOverBlockingUi(mPos))
                {
                    CancelCameraTransition();
                    float step = Mathf.Sign(scrollY) * Mathf.Min(2.4f, Mathf.Abs(scrollY) * 0.02f + 1.2f);
                    _camZoomOffset -= step;
                    orbitChanged = true;
                }
            }

            // 4. Gentle inertial glide right after releasing a swipe/drag!
            if (!_camMouseDragging && _camTouchId < 0 && !_camPinching && _cameraTransitionRoutine == null &&
                (Mathf.Abs(_camYawVel) > 0.35f || Mathf.Abs(_camPitchVel) > 0.35f))
            {
                _camOrbitYaw += _camYawVel * dt;
                _camOrbitPitch += _camPitchVel * dt;
                float decay = Mathf.Exp(-10.5f * dt);
                _camYawVel *= decay;
                _camPitchVel *= decay;
                if (Mathf.Abs(_camYawVel) < 0.35f) _camYawVel = 0f;
                if (Mathf.Abs(_camPitchVel) < 0.35f) _camPitchVel = 0f;
                orbitChanged = true;
            }

            if (orbitChanged)
            {
                int seatIdx = _inShowcaseMode ? _showcaseCamSeatIndex : 0;
                ApplyCameraViewPose(seatIdx, _cameraViewMode, smooth: false);
            }
        }

        private void CancelCameraTransition()
        {
            if (_cameraTransitionRoutine != null)
            {
                StopCoroutine(_cameraTransitionRoutine);
                _cameraTransitionRoutine = null;
            }
        }

        private void UpdateCameraViewButtonLabel()
        {
            if (_cameraViewBtnText != null)
                _cameraViewBtnText.text = GetCameraViewButtonLabel(_cameraViewMode);
        }

        private static string GetCameraViewButtonLabel(CameraViewMode mode)
        {
            switch (mode)
            {
                case CameraViewMode.BehindChair: return "GÓC: SAU GHẾ";
                case CameraViewMode.TableOverview: return "GÓC: TOÀN BÀN";
                case CameraViewMode.TopDown: return "GÓC: TRÊN CAO";
                default: return "GÓC: NGỰC";
            }
        }

        private static string GetCameraViewDescription(CameraViewMode mode)
        {
            switch (mode)
            {
                case CameraViewMode.BehindChair: return "Góc nhìn: Sau ghế · Vuốt/kéo màn hình xoay 360°, chạm đúp để căn giữa (PC: kéo chuột / cuộn / V / R)";
                case CameraViewMode.TableOverview: return "Góc nhìn: Toàn bàn · Vuốt/kéo màn hình xoay 360°, chụm/cuộn để thu phóng";
                case CameraViewMode.TopDown: return "Góc nhìn: Từ trên cao · Vuốt/kéo màn hình xoay quanh bàn, chạm đúp căn giữa";
                default: return "Góc nhìn: Trước ngực · Vuốt/kéo màn hình liếc trái phải quanh bàn, chạm đúp căn giữa";
            }
        }

        /// <summary>
        /// Chest-mounted first-person POV camera (used directly by Showcase Studio or ChestPov mode).
        /// </summary>
        private void ApplyChestPovCamera(int seatIdx)
        {
            ApplyCameraViewPose(seatIdx, _cameraViewMode, smooth: false);
        }

        private void ApplyCameraViewPose(int seatIdx, CameraViewMode mode, bool smooth)
        {
            if (_camera == null) return;
            ComputeCameraPose(seatIdx, mode, out Vector3 targetPos, out Quaternion targetRot, out float targetFov);
            _camera.backgroundColor = new Color(0.055f, 0.075f, 0.135f);

            if (_cameraTransitionRoutine != null)
            {
                StopCoroutine(_cameraTransitionRoutine);
                _cameraTransitionRoutine = null;
            }

            if (smooth && UnityEngine.Application.isPlaying)
            {
                _cameraTransitionRoutine = StartCoroutine(SmoothCameraTransitionRoutine(targetPos, targetRot, targetFov, 0.36f));
                return;
            }

            _camera.fieldOfView = targetFov;
            _camera.transform.position = targetPos;
            _camera.transform.rotation = targetRot;
            RefreshWorldBillboardsToCamera();
        }

        private void ComputeCameraPose(int seatIdx, CameraViewMode mode, out Vector3 camPos, out Quaternion camRot, out float fov)
        {
            int totalSeats = ActiveSeatCount();
            GetSeatPose(seatIdx, totalSeats, out Vector3 seatPos, out float seatYaw);
            Vector3 seatFwd = Quaternion.Euler(0f, seatYaw, 0f) * Vector3.forward;
            float wideT = totalSeats <= 4 ? 0f : Mathf.Clamp01((totalSeats - 4) / 6f);
            Vector3 basePos;
            Vector3 lookTarget;
            float baseFov;

            switch (mode)
            {
                case CameraViewMode.BehindChair:
                    basePos = seatPos - seatFwd * Mathf.Lerp(3.25f, 3.85f, wideT) + Vector3.up * Mathf.Lerp(3.55f, 4.45f, wideT);
                    lookTarget = new Vector3(0f, Mathf.Lerp(1.12f, 1.24f, wideT), -0.10f);
                    baseFov = Mathf.Lerp(56f, 62f, wideT);
                    break;

                case CameraViewMode.TableOverview:
                    basePos = seatPos - seatFwd * Mathf.Lerp(4.45f, 6.25f, wideT) + Vector3.up * Mathf.Lerp(6.75f, 9.65f, wideT);
                    lookTarget = new Vector3(0f, 0.65f, -0.10f);
                    baseFov = Mathf.Lerp(52f, 58f, wideT);
                    break;

                case CameraViewMode.TopDown:
                    basePos = new Vector3(0f, Mathf.Lerp(11.4f, 16.6f, wideT), -0.10f) - seatFwd * Mathf.Lerp(2.35f, 3.45f, wideT);
                    lookTarget = new Vector3(0f, 0.45f, -0.10f);
                    baseFov = Mathf.Lerp(50f, 56f, wideT);
                    break;

                default: // ChestPov
                    basePos = seatPos + seatFwd * Mathf.Lerp(0.56f, 0.42f, wideT) + Vector3.up * Mathf.Lerp(1.92f, 2.45f, wideT);
                    lookTarget = new Vector3(0f, Mathf.Lerp(1.04f, 1.15f, wideT), -0.10f) + seatFwd * 0.55f;
                    baseFov = Mathf.Lerp(64f, 70f, wideT);
                    break;
            }

            RocketCameraOrbitMath.ApplyManualOrbit(
                basePos, lookTarget, baseFov,
                isFirstPerson: mode == CameraViewMode.ChestPov,
                ref _camOrbitYaw, ref _camOrbitPitch, ref _camZoomOffset,
                out camPos, out camRot, out fov);
        }

        private IEnumerator SmoothCameraTransitionRoutine(Vector3 targetPos, Quaternion targetRot, float targetFov, float duration)
        {
            Vector3 startPos = _camera.transform.position;
            Quaternion startRot = _camera.transform.rotation;
            float startFov = _camera.fieldOfView;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                if (_isBusyAnimating)
                {
                    _cameraTransitionRoutine = null;
                    yield break;
                }
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / duration);
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                _camera.transform.position = Vector3.Lerp(startPos, targetPos, ease);
                _camera.transform.rotation = Quaternion.Slerp(startRot, targetRot, ease);
                _camera.fieldOfView = Mathf.Lerp(startFov, targetFov, ease);
                RefreshWorldBillboardsToCamera();
                yield return null;
            }

            _camera.transform.position = targetPos;
            _camera.transform.rotation = targetRot;
            _camera.fieldOfView = targetFov;
            RefreshWorldBillboardsToCamera();
            _cameraTransitionRoutine = null;
        }

        private void RefreshWorldBillboardsToCamera()
        {
            if (_camera == null) return;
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
            BuildChatBubbleLayerUI();
            BuildPopupsUI();
            BuildWinnerUI();
            BuildNameModalUI();
            BuildUpdateModalUI();
            BuildVoiceMixerModalUI();
            BuildMicPermissionModalUI();
            BuildRulesGuideModalUI();
            BuildDrawnRevealUI();
            BuildDragLayerUI();
            BuildLaunchSplashUI();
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
            Text titleTxt = MakeStretchText(header.transform, "Title", "BÀI NHÂN PHẨM", 46,
                new Vector2(0.16f, 0.36f), new Vector2(0.84f, 1f), new Color(1f, 0.82f, 0.30f), TextAnchor.MiddleCenter);
            titleTxt.resizeTextForBestFit = true; titleTxt.resizeTextMinSize = 24; titleTxt.resizeTextMaxSize = 48;
            Text subTxt = MakeStretchText(header.transform, "Sub", "31 Loại Lá Bài · 2–10 Người Chơi · Chơi PC & Điện Thoại · Offline AI · Online & LAN", 18,
                new Vector2(0.10f, 0f), new Vector2(0.90f, 0.38f), new Color(0.76f, 0.94f, 0.90f), TextAnchor.MiddleCenter);
            subTxt.resizeTextForBestFit = true; subTxt.resizeTextMinSize = 11; subTxt.resizeTextMaxSize = 18;

            _homeUpdateBtn = MakeAnchoredButton(header.transform, "UpdateBtn",
                $"v{RocketUpdateLogic.CurrentAppVersion} · CẬP NHẬT",
                new Vector2(0.845f, 0.42f), new Vector2(1f, 0.90f),
                new Color(0.14f, 0.22f, 0.36f, 0.95f), OnHomeUpdateButtonClicked, radius: 14, fontSize: 13);
            _homeUpdateBtnText = _homeUpdateBtn.GetComponentInChildren<Text>();
            _homeUpdateBtnBorder = UiRoundedStyle.AddBorder(_homeUpdateBtn.transform, new Color(0.45f, 0.78f, 1f, 0.48f), 14, 2);

            Button homeRulesBtn = MakeAnchoredButton(header.transform, "HomeRulesBtn",
                "? LUẬT & 31 LÁ",
                new Vector2(0f, 0.42f), new Vector2(0.155f, 0.90f),
                new Color(0.16f, 0.36f, 0.48f, 0.95f), () => { PlayClick(); OpenRulesGuideModal(0); }, radius: 14, fontSize: 13);
            UiRoundedStyle.AddBorder(homeRulesBtn.transform, new Color(0.45f, 0.96f, 0.80f, 0.52f), 14, 2);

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

            // Compact Room Rules Quick-Toggle Strip (Tốc Chiến · Địa Ngục · Ngòi 1v · Hẹn Giờ)
            BuildRuleToggleRow(rightCard.transform, "HomeRulesRow",
                new Vector2(0.05f, 0.605f), new Vector2(0.95f, 0.665f), _homeRuleBtns, isLobbyHostControl: false);

            // GIANT Primary CTA button (reflects chosen player count!)
            Button playMainBtn = MakeAnchoredButton(rightCard.transform, "StartOffline",
                $"▶  CHƠI NGAY (1 vs {_selectedPlayerCount - 1} AI)",
                new Vector2(0.05f, 0.485f), new Vector2(0.95f, 0.595f),
                new Color(0.90f, 0.32f, 0.18f),
                () => { PlayClick(); StartOfflineMatch(GetCurrentPlayerName(), _selectedZodiacId, _selectedPlayerCount - 1); }, radius: 18, fontSize: 22);
            UiRoundedStyle.AddBorder(playMainBtn.transform, new Color(1f, 0.86f, 0.42f, 0.85f), 18, 3);
            _playMainBtnText = playMainBtn.GetComponentInChildren<Text>();

            // Secondary row: Quick 10-player Party Mode + 36 Animation Studio
            MakeAnchoredButton(rightCard.transform, "Start10Party",
                "ĐẠI CHIẾN 10 NGƯỜI",
                new Vector2(0.05f, 0.382f), new Vector2(0.485f, 0.472f),
                new Color(0.18f, 0.58f, 0.44f),
                () => { PlayClick(); SelectPlayerCount(10); StartOfflineMatch(GetCurrentPlayerName(), _selectedZodiacId, 9); }, radius: 14, fontSize: 16);

            MakeAnchoredButton(rightCard.transform, "OpenShowcaseBtn",
                "XEM 36 ANIMATION",
                new Vector2(0.515f, 0.382f), new Vector2(0.95f, 0.472f),
                new Color(0.84f, 0.56f, 0.14f),
                () => { PlayClick(); ShowAnimationShowcase(); }, radius: 14, fontSize: 16);

            // Clean Online / LAN Group Card
            GameObject netBox = MakeRoundedPanel(rightCard.transform, "OnlineBox", new Color(0.05f, 0.07f, 0.13f, 0.88f),
                new Vector2(0.05f, 0.03f), new Vector2(0.95f, 0.368f), Vector2.zero, Vector2.zero, 18,
                new Color(0.36f, 0.74f, 1f, 0.24f));
            MakeStretchText(netBox.transform, "NetHdr", "CHƠI ONLINE / LAN CÙNG BẠN BÈ (CHỌN 2–10 NGƯỜI)", 14,
                new Vector2(0.04f, 0.80f), new Vector2(0.96f, 0.96f), new Color(0.55f, 0.88f, 1f), TextAnchor.MiddleLeft);

            Button createOnlineBtn = MakeAnchoredButton(netBox.transform, "CreateOnline",
                $"TẠO PHÒNG ONLINE\n<size=11>({_selectedPlayerCount} người · Chọn chỗ 2–10)</size>",
                new Vector2(0.04f, 0.43f), new Vector2(0.485f, 0.77f),
                new Color(0.16f, 0.46f, 0.82f),
                () => { PlayClick(); OpenCreateRoomModal(isLan: false); }, radius: 14, fontSize: 15);
            _createOnlineBtnText = createOnlineBtn.GetComponentInChildren<Text>();

            Button createLanBtn = MakeAnchoredButton(netBox.transform, "CreateLan",
                $"TẠO PHÒNG LAN\n<size=11>({_selectedPlayerCount} người · Chọn chỗ 2–10)</size>",
                new Vector2(0.515f, 0.43f), new Vector2(0.96f, 0.77f),
                new Color(0.40f, 0.30f, 0.74f),
                () => { PlayClick(); OpenCreateRoomModal(isLan: true); }, radius: 14, fontSize: 15);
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
                "Mẹo: Chạm 1 lần xem bài, chạm lần 2 ĐÁNH · Kéo thả bài để đổi chỗ · Dầu + Lửa = PHÓNG LUÔN · Dù Cứu Sinh tự bung ngoài Trái Đất!", 15,
                new Vector2(0.02f, 0.05f), new Vector2(0.98f, 0.95f), new Color(0.84f, 0.90f, 0.96f), TextAnchor.MiddleCenter);
            _homeStatusText.resizeTextForBestFit = true; _homeStatusText.resizeTextMinSize = 11; _homeStatusText.resizeTextMaxSize = 16;
        }

        private void BuildShowcaseUI()
        {
            _showcasePanel = MakePanel(_safeRoot, "ShowcasePanel", new Color(0f, 0f, 0f, 0f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _showcasePanel.GetComponent<Image>().raycastTarget = false;

            // Sleek Edge-Anchored Top Studio Bar (adapts cleanly to any phone or desktop width!)
            GameObject top = MakePanel(_showcasePanel.transform, "ShowTop", new Color(0.04f, 0.05f, 0.10f, 0.86f),
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -66f), Vector2.zero);

            Text showTitle = MakeStretchText(top.transform, "Title", "PHÒNG XEM 36 ANIMATION 3D", 20,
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
                new ShowcaseEntry { label = "28. Hết Bài Thụt Lỗ", func = "Mở lỗ bàn đẩy bộ 114 lá mới lên", color = new Color(0.84f, 0.62f, 0.16f), ev = MakeDemoEv(RocketAnimEventKind.DeckRefillTrapdoor, RocketCardType.XaoTronTuongLai, 0, -1, "Hết chồng bài — Mặt bàn thụt lỗ tròn đẩy lên bộ bài mới tinh!") },
                new ShowcaseEntry { label = "29. Cháy Lan", func = "Bốc trúng & người kế cùng cháy!", color = new Color(0.94f, 0.32f, 0.10f), ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.ChayLan, 0, 1, "Cháy Lan — Ngọn lửa bùng ở ghế người bốc rồi phóng cầu lửa cháy lan sang người kế tiếp!") },
                new ShowcaseEntry { label = "30. Cuồng Phong", func = "Gió bão thổi bay 1 lá đối thủ!", color = new Color(0.14f, 0.56f, 0.68f), ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.CuongPhong, 0, 2, "Cuồng Phong — Cơn gió bão cuốn tung lá cây & thổi bay 1 lá ngẫu nhiên của đối thủ!") },
                new ShowcaseEntry { label = "31. Tung Xu (NGỬA)", func = "Không thể chặn · Nhận 1 Dù Cứu Sinh!", color = new Color(0.18f, 0.74f, 0.48f), ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.MayManHayXuiXeo, 0, 0, "May Mắn Hay Xui Xẻo — Tung xu ra MẶT NGỬA nhận ngay 1 lá Dù Cứu Sinh!", rnd: 0, count: 1) },
                new ShowcaseEntry { label = "32. Tung Xu (ÚP)", func = "Không thể chặn · Bị châm lửa ghế!", color = new Color(0.84f, 0.22f, 0.20f), ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.MayManHayXuiXeo, 0, 0, "May Mắn Hay Xui Xẻo — Tung xu ra MẶT ÚP bị châm lửa cháy ngòi!", rnd: 1, count: 0) },
                new ShowcaseEntry { label = "33. Ván Cược Hoàng Kim", func = "Lắc 3 xúc xắc · Đoán Chẵn/Lẻ x2!", color = new Color(0.84f, 0.58f, 0.08f), ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.VanCuocHoangKim, 0, 0, "Ván Cược Hoàng Kim — Đặt 3 xúc xắc lên đĩa, úp bát lắc đều rồi mở bát nhận thưởng x2!", rnd: 1, count: 3, extra: new[]{ 4, 5, 3 }) },
                new ShowcaseEntry { label = "34. Thần Bịp", func = "Nhanh tay tráo 1 lá với đối thủ!", color = new Color(0.62f, 0.20f, 0.58f), ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.ThanBip, 0, 2, "Thần Bịp — Nhanh tay tung ảo thuật hoán đổi 2 lá bài trong chớp mắt!", count: 2) },
                new ShowcaseEntry { label = "35. Gương Nhân Bản", func = "Sao chép lá đối thủ vừa đánh!", color = new Color(0.28f, 0.52f, 0.86f), ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.GuongNhanBan, 0, 2, "Gương Nhân Bản — Gương thần hiện ra nhân bản y hệt lá bài đối thủ vừa đánh!", count: (int)RocketCardType.PhatSungBatNgo) },
                new ShowcaseEntry { label = "36. Ngủ 8 Tiếng / 1 Tiếng", func = "Tấn công làm mờ mắt · Đánh mù 1 lá!", color = new Color(0.42f, 0.24f, 0.68f), ev = MakeDemoEv(RocketAnimEventKind.CardEffect, RocketCardType.Ngu8TiengTrong1Tieng, 0, 2, "Ngủ 8 tiếng trong 1 tiếng — Đồng hồ xoay điên đảo & sương mù gây mờ mắt đối thủ!", count: 1) }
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
            if ((RocketCardType)entry.ev.CardType == RocketCardType.Ngu8TiengTrong1Tieng)
            {
                if (_sleepPovShowcaseRoutine != null) StopCoroutine(_sleepPovShowcaseRoutine);
                _sleepPovShowcaseRoutine = StartCoroutine(PlaySleepBlurPovShowcaseRoutine(entry.ev));
                return;
            }
            PlayQueuedEvent(entry.ev);
        }

        private IEnumerator PlaySleepBlurPovShowcaseRoutine(RocketAnimEvent ev)
        {
            PlayQueuedEvent(ev);
            yield return null;
            while (_isBusyAnimating && _inShowcaseMode) yield return null;
            if (!_inShowcaseMode || _sleepBlurOverlay == null) { _sleepPovShowcaseRoutine = null; yield break; }

            // Switch to live 1st-person VICTIM POV so player sees exact sleep-blurred screen & unreadable blurred hand!
            _isBusyAnimating = true;
            _busyTimer = 0f;
            if (_showcaseStatusText != null)
                _showcaseStatusText.text = "👁 GÓC NHÌN NẠN NHÂN BỊ MỜ MẮT — Không đọc được bài, phải đánh mù 1 lá mới hết mờ!";

            _sleepBlurOverlay.SetActive(true);
            if (_sleepBlurBannerObj != null) _sleepBlurBannerObj.SetActive(true);
            if (_sleepBlurBannerText != null)
                _sleepBlurBannerText.text = "😴 NGỦ 8 TIẾNG TRONG 1 TIẾNG! MẮT ĐANG MỜ TỊT — CHẠM ĐÁNH MÙ 1 LÁ BÀI ĐỂ TỈNH TÁO!";
            CanvasGroup sbCg = _sleepBlurOverlay.GetComponent<CanvasGroup>();
            if (sbCg != null) { sbCg.blocksRaycasts = true; sbCg.interactable = true; }
            _sleepBlurOverlay.transform.SetAsLastSibling();
            if (_sleepPovDemoRow != null)
            {
                _sleepPovDemoRow.SetActive(true);
                for (int i = _sleepPovDemoRow.transform.childCount - 1; i >= 0; i--)
                    SafeDestroy(_sleepPovDemoRow.transform.GetChild(i).gameObject);

                bool wokeEarly = false;
                for (int i = 0; i < 5; i++)
                {
                    MakeCardButton(_sleepPovDemoRow.transform, "BlurDemo_" + i, "░░░ ??? ░░░",
                        "Mắt đang mờ tịt...\nChạm đánh mù để tỉnh!",
                        CardArtCatalog.GetBlurredMysterySprite(),
                        Vector2.zero, new Vector2(148f, 196f), new Color(0.28f, 0.24f, 0.40f),
                        isStopCard: false,
                        onClick: () => { PlayClick(); wokeEarly = true; },
                        canPlay: true, isSelected: false, highlightBadge: "😴 ĐÁNH MÙ");
                }

                float el = 0f;
                while (el < 3.2f && !wokeEarly && _inShowcaseMode)
                {
                    el += Time.unscaledDeltaTime;
                    yield return null;
                }
                _sleepPovDemoRow.SetActive(false);
            }
            _sleepBlurOverlay.SetActive(false);
            if (_sleepBlurOriginalSiblingIndex >= 0)
                _sleepBlurOverlay.transform.SetSiblingIndex(Mathf.Clamp(_sleepBlurOriginalSiblingIndex, 0, _canvas.transform.childCount - 1));
            CanvasGroup sbCgEnd = _sleepBlurOverlay.GetComponent<CanvasGroup>();
            if (sbCgEnd != null) { sbCgEnd.blocksRaycasts = false; sbCgEnd.interactable = false; }
            _isBusyAnimating = false;
            _sleepPovShowcaseRoutine = null;
            if (_showcaseStatusText != null)
                _showcaseStatusText.text = "Đã tỉnh táo lại sau khi đánh mù 1 lá bài!";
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
            if (_showcaseStatusText != null) _showcaseStatusText.text = "Đã chạy xong toàn bộ 36 hoạt ảnh 3D + âm thanh!";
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

            _lobbyTitleText = MakeStretchText(safe.transform, "LobbyTitle", "PHÒNG CHỜ ONLINE — BÀI NHÂN PHẨM", 32,
                new Vector2(0.05f, 0.89f), new Vector2(0.95f, 0.97f), new Color(1f, 0.82f, 0.30f), TextAnchor.MiddleCenter);

            // Room Code Banner + Copy Code + Live Rename Button!
            GameObject codeBar = MakeRoundedPanel(safe.transform, "RoomCodeBar", new Color(0.08f, 0.11f, 0.20f, 0.94f),
                new Vector2(0.14f, 0.79f), new Vector2(0.86f, 0.88f), Vector2.zero, Vector2.zero, 18,
                new Color(0.38f, 0.92f, 0.82f, 0.45f));
            _lobbyCodeText = MakeStretchText(codeBar.transform, "RoomCodeLbl", "MÃ PHÒNG: ---", 26,
                new Vector2(0.03f, 0.08f), new Vector2(0.48f, 0.92f), new Color(0.45f, 0.96f, 0.86f), TextAnchor.MiddleCenter);
            _lobbyCodeText.resizeTextForBestFit = true; _lobbyCodeText.resizeTextMinSize = 15; _lobbyCodeText.resizeTextMaxSize = 27;
            MakeAnchoredButton(codeBar.transform, "CopyCodeBtn", "SAO CHÉP MÃ",
                new Vector2(0.495f, 0.14f), new Vector2(0.675f, 0.86f), new Color(0.20f, 0.50f, 0.74f), () =>
                {
                    PlayClick();
                    if (_session != null && !string.IsNullOrEmpty(_session.RoomCode))
                    {
                        GUIUtility.systemCopyBuffer = _session.RoomCode;
                        OnSessionStatus($"Đã sao chép mã phòng: {_session.RoomCode}");
                    }
                }, radius: 14, fontSize: 14);
            MakeAnchoredButton(codeBar.transform, "LobbyRenameBtn", "ĐỔI TÊN",
                new Vector2(0.69f, 0.14f), new Vector2(0.825f, 0.86f), new Color(0.78f, 0.52f, 0.14f),
                () => { PlayClick(); OpenNameModal(allowCancel: true); }, radius: 14, fontSize: 14);
            MakeAnchoredButton(codeBar.transform, "LobbyRulesBtn", "? LUẬT",
                new Vector2(0.84f, 0.14f), new Vector2(0.975f, 0.86f), new Color(0.16f, 0.44f, 0.54f),
                () => { PlayClick(); OpenRulesGuideModal(0); }, radius: 14, fontSize: 14);

            // Live Lobby Room Rules Bar (Host edits live; Guests see active rules!)
            _lobbyRulesRow = BuildRuleToggleRow(safe.transform, "LobbyRulesRow",
                new Vector2(0.14f, 0.725f), new Vector2(0.86f, 0.782f), _lobbyRuleBtns, isLobbyHostControl: true);
            _lobbyRulesSummaryText = MakeStretchText(safe.transform, "LobbyRulesSummary", "", 15,
                new Vector2(0.14f, 0.725f), new Vector2(0.86f, 0.782f), new Color(0.74f, 0.94f, 1f), TextAnchor.MiddleCenter);
            _lobbyRulesSummaryText.resizeTextForBestFit = true; _lobbyRulesSummaryText.resizeTextMinSize = 11; _lobbyRulesSummaryText.resizeTextMaxSize = 16;

            // Dynamic 2..10 Player Slots Container (clean 1-row or 2-row GridLayout!)
            GameObject slotsGo = new GameObject("LobbySlots");
            slotsGo.transform.SetParent(safe.transform, false);
            _lobbySlotsRoot = slotsGo.AddComponent<RectTransform>();
            _lobbySlotsRoot.anchorMin = new Vector2(0.04f, 0.535f);
            _lobbySlotsRoot.anchorMax = new Vector2(0.96f, 0.72f);
            _lobbySlotsRoot.offsetMin = Vector2.zero; _lobbySlotsRoot.offsetMax = Vector2.zero;
            GridLayoutGroup slotGrid = slotsGo.AddComponent<GridLayoutGroup>();
            slotGrid.cellSize = new Vector2(268f, 92f);
            slotGrid.spacing = new Vector2(10f, 10f);
            slotGrid.childAlignment = TextAnchor.MiddleCenter;

            // Host / Player Actions Row (includes live Host Player-Count Adjuster 2..10!)
            GameObject actRow = new GameObject("LobbyActions");
            actRow.transform.SetParent(safe.transform, false);
            RectTransform art = actRow.AddComponent<RectTransform>();
            art.anchorMin = new Vector2(0.08f, 0.445f); art.anchorMax = new Vector2(0.92f, 0.535f);
            art.offsetMin = Vector2.zero; art.offsetMax = Vector2.zero;
            HorizontalLayoutGroup ahlg = actRow.AddComponent<HorizontalLayoutGroup>();
            ahlg.spacing = 12f; ahlg.childControlWidth = true; ahlg.childControlHeight = true;
            ahlg.childForceExpandWidth = true; ahlg.childForceExpandHeight = true;

            // Live Host Max-Players Stepper (2..10) right inside Lobby!
            _lobbyMaxPlayersControl = new GameObject("LobbyMaxPlayersBox");
            _lobbyMaxPlayersControl.transform.SetParent(actRow.transform, false);
            _lobbyMaxPlayersControl.AddComponent<RectTransform>();
            Image lmpBg = _lobbyMaxPlayersControl.AddComponent<Image>();
            UiRoundedStyle.ApplyRounded(lmpBg, new Color(0.11f, 0.16f, 0.28f, 0.96f), 16);
            UiRoundedStyle.AddBorder(_lobbyMaxPlayersControl.transform, new Color(1f, 0.84f, 0.34f, 0.52f), 16, 2);
            _lobbyMaxMinusBtn = MakeAnchoredButton(_lobbyMaxPlayersControl.transform, "LobbyMaxMinus", "−",
                new Vector2(0.04f, 0.14f), new Vector2(0.24f, 0.86f), new Color(0.24f, 0.30f, 0.44f),
                () =>
                {
                    PlayClick();
                    int curMax = _pub != null && _pub.MaxRoomPlayers > 0 ? _pub.MaxRoomPlayers : _selectedPlayerCount;
                    _session.SetOnlineLobbyMaxPlayers(curMax - 1);
                }, radius: 12, fontSize: 22);
            _lobbyMaxPlayersText = MakeStretchText(_lobbyMaxPlayersControl.transform, "LobbyMaxVal", "TỐI ĐA: 4", 16,
                new Vector2(0.25f, 0.06f), new Vector2(0.75f, 0.94f), new Color(1f, 0.90f, 0.42f), TextAnchor.MiddleCenter);
            _lobbyMaxPlayersText.resizeTextForBestFit = true; _lobbyMaxPlayersText.resizeTextMinSize = 11; _lobbyMaxPlayersText.resizeTextMaxSize = 17;
            _lobbyMaxPlusBtn = MakeAnchoredButton(_lobbyMaxPlayersControl.transform, "LobbyMaxPlus", "+",
                new Vector2(0.76f, 0.14f), new Vector2(0.96f, 0.86f), new Color(0.24f, 0.30f, 0.44f),
                () =>
                {
                    PlayClick();
                    int curMax = _pub != null && _pub.MaxRoomPlayers > 0 ? _pub.MaxRoomPlayers : _selectedPlayerCount;
                    _session.SetOnlineLobbyMaxPlayers(curMax + 1);
                }, radius: 12, fontSize: 22);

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
                new Vector2(0.03f, 0.06f), new Vector2(0.61f, 0.26f), "Nhắn tin cho cả phòng...");
            _lobbyChatInput.onSubmit.AddListener(txt =>
            {
                _session.SendChat(txt);
                _lobbyChatInput.text = string.Empty;
            });
            MakeAnchoredButton(chatBg.transform, "SendChatBtn", "GỬI",
                new Vector2(0.625f, 0.06f), new Vector2(0.735f, 0.26f), new Color(0.20f, 0.60f, 0.44f), () =>
                {
                    _session.SendChat(_lobbyChatInput.text);
                    _lobbyChatInput.text = string.Empty;
                }, radius: 12, fontSize: 15);
            Button lobbyMicBtn = MakeAnchoredButton(chatBg.transform, "LobbyMicBtn", "MIC",
                new Vector2(0.75f, 0.06f), new Vector2(0.855f, 0.26f), new Color(0.38f, 0.28f, 0.62f), () => { PlayClick(); _session.ToggleMic(); }, radius: 12, fontSize: 15);
            _lobbyMicBtnBg = lobbyMicBtn.GetComponent<Image>();
            _lobbyMicBtnText = lobbyMicBtn.GetComponentInChildren<Text>();
            MakeAnchoredButton(chatBg.transform, "LobbyVoiceMixerBtn", "LOA+",
                new Vector2(0.87f, 0.06f), new Vector2(0.975f, 0.26f), new Color(0.16f, 0.48f, 0.68f), () => { PlayClick(); OpenVoiceMixerModal(); }, radius: 12, fontSize: 14);

            _lobbyVoiceText = MakeStretchText(safe.transform, "VoiceStatus", "Voice: TẮT", 15,
                new Vector2(0.05f, 0.055f), new Vector2(0.95f, 0.10f), new Color(0.74f, 0.86f, 0.96f), TextAnchor.MiddleCenter);
            _lobbyStatusText = MakeStretchText(safe.transform, "LobbyStatus", "", 16,
                new Vector2(0.05f, 0.01f), new Vector2(0.95f, 0.055f), new Color(1f, 0.86f, 0.42f), TextAnchor.MiddleCenter);

            _lobbyPanel.SetActive(false);

            BuildCreateRoomModalUI();
        }

        private void BuildCreateRoomModalUI()
        {
            _createRoomModalPanel = MakePanel(_canvas.transform, "CreateRoomModal", new Color(0.02f, 0.03f, 0.08f, 0.80f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            GameObject card = MakeRoundedPanel(_createRoomModalPanel.transform, "CreateRoomCard", new Color(0.07f, 0.09f, 0.17f, 0.98f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-365f, -252f), new Vector2(365f, 252f), 26,
                new Color(0.42f, 0.82f, 1f, 0.78f));

            _createRoomModalTitle = MakeStretchText(card.transform, "Title", "TẠO PHÒNG ONLINE — CHỌN SỐ NGƯỜI & LUẬT", 22,
                new Vector2(0.05f, 0.85f), new Vector2(0.95f, 0.96f), new Color(1f, 0.88f, 0.34f), TextAnchor.MiddleCenter);
            _createRoomModalTitle.resizeTextForBestFit = true; _createRoomModalTitle.resizeTextMinSize = 14; _createRoomModalTitle.resizeTextMaxSize = 23;

            MakeStretchText(card.transform, "Sub", "Chọn số chỗ tối đa (2–10 người) và tùy chỉnh luật phòng bên dưới!", 14,
                new Vector2(0.05f, 0.77f), new Vector2(0.95f, 0.85f), new Color(0.80f, 0.90f, 0.98f), TextAnchor.MiddleCenter);

            // Big [-]  N NGƯỜI  [+] Stepper
            MakeAnchoredButton(card.transform, "RoomCntMinus", "−",
                new Vector2(0.18f, 0.61f), new Vector2(0.31f, 0.74f), new Color(0.24f, 0.30f, 0.44f),
                () => UpdateCreateRoomModalCount(_createRoomModalCount - 1), radius: 14, fontSize: 28);
            _createRoomModalCountText = MakeStretchText(card.transform, "RoomCntVal", "4 NGƯỜI", 28,
                new Vector2(0.33f, 0.60f), new Vector2(0.67f, 0.75f), Color.white, TextAnchor.MiddleCenter);
            MakeAnchoredButton(card.transform, "RoomCntPlus", "+",
                new Vector2(0.69f, 0.61f), new Vector2(0.82f, 0.74f), new Color(0.24f, 0.30f, 0.44f),
                () => UpdateCreateRoomModalCount(_createRoomModalCount + 1), radius: 14, fontSize: 28);

            // Direct 1-tap number chips for EVERY count from 2 to 10!
            _createRoomCountBtns.Clear();
            for (int n = 2; n <= 10; n++)
            {
                int val = n;
                int idx = n - 2;
                float x0 = 0.05f + idx * 0.100f;
                float x1 = x0 + 0.090f;
                Button b = MakeAnchoredButton(card.transform, "RoomChip_" + val, val.ToString(),
                    new Vector2(x0, 0.44f), new Vector2(x1, 0.56f), new Color(0.16f, 0.20f, 0.30f),
                    () => UpdateCreateRoomModalCount(val), radius: 12, fontSize: 18);
                Image bdr = UiRoundedStyle.AddBorder(b.transform, new Color(1f, 1f, 1f, 0.18f), 12, 2);
                _createRoomCountBtns.Add((val, b, bdr));
            }

            // Room Rules selector row (Ngòi 2v/1v · Địa Ngục · Tốc Chiến · Hẹn Giờ lượt)
            MakeStretchText(card.transform, "RulesLbl", "TÙY CHỈNH LUẬT PHÒNG (CHẠM ĐỂ BẬT/TẮT):", 13,
                new Vector2(0.05f, 0.35f), new Vector2(0.95f, 0.42f), new Color(0.62f, 0.92f, 1f), TextAnchor.MiddleLeft);
            BuildRuleToggleRow(card.transform, "CreateRoomRulesRow",
                new Vector2(0.05f, 0.22f), new Vector2(0.95f, 0.345f), _createRuleBtns, isLobbyHostControl: false);

            MakeAnchoredButton(card.transform, "CancelCreateBtn", "HỦY",
                new Vector2(0.05f, 0.05f), new Vector2(0.34f, 0.18f), new Color(0.34f, 0.20f, 0.24f),
                () => { PlayClick(); _createRoomModalPanel.SetActive(false); }, radius: 16, fontSize: 18);

            Button confirmBtn = MakeAnchoredButton(card.transform, "ConfirmCreateBtn", "✓ TẠO PHÒNG (4 NGƯỜI)",
                new Vector2(0.37f, 0.05f), new Vector2(0.95f, 0.18f), new Color(0.16f, 0.58f, 0.86f),
                () =>
                {
                    PlayClick();
                    _createRoomModalPanel.SetActive(false);
                    SelectPlayerCount(_createRoomModalCount);
                    RocketRoomRules chosen = _selectedRoomRules.Clone();
                    if (_createRoomModalIsLan)
                        _session.CreateLanRoom(GetCurrentPlayerName(), _selectedZodiacId, _createRoomModalCount, chosen);
                    else
                        _session.CreateOnlineRoom(GetCurrentPlayerName(), _selectedZodiacId, _createRoomModalCount, chosen);
                }, radius: 16, fontSize: 19);
            _createRoomModalConfirmText = confirmBtn.GetComponentInChildren<Text>();

            _createRoomModalPanel.SetActive(false);
        }

        private void OpenCreateRoomModal(bool isLan)
        {
            if (_createRoomModalPanel == null) return;
            _createRoomModalIsLan = isLan;
            _createRoomModalTitle.text = isLan
                ? "TẠO PHÒNG LAN — CHỌN SỐ NGƯỜI & LUẬT"
                : "TẠO PHÒNG ONLINE — CHỌN SỐ NGƯỜI & LUẬT";
            UpdateCreateRoomModalCount(_selectedPlayerCount);
            RefreshAllRuleToggleGroups();
            _createRoomModalPanel.SetActive(true);
            _createRoomModalPanel.transform.SetAsLastSibling();
        }

        private void UpdateCreateRoomModalCount(int count)
        {
            _createRoomModalCount = Mathf.Clamp(count, RocketChairGameEngine.MinSupportedPlayers, RocketChairGameEngine.MaxSupportedPlayers);
            if (_createRoomModalCountText != null)
                _createRoomModalCountText.text = $"{_createRoomModalCount} NGƯỜI";
            if (_createRoomModalConfirmText != null)
                _createRoomModalConfirmText.text = _createRoomModalIsLan
                    ? $"✓ MỞ PHÒNG LAN ({_createRoomModalCount} NGƯỜI)"
                    : $"✓ TẠO PHÒNG ONLINE ({_createRoomModalCount} NGƯỜI)";
            for (int i = 0; i < _createRoomCountBtns.Count; i++)
            {
                var item = _createRoomCountBtns[i];
                bool active = item.count == _createRoomModalCount;
                item.btn.GetComponent<Image>().color = active ? new Color(0.88f, 0.56f, 0.14f) : new Color(0.16f, 0.20f, 0.30f);
                item.border.color = active ? new Color(1f, 0.90f, 0.38f, 1f) : new Color(1f, 1f, 1f, 0.16f);
                item.border.sprite = UiRoundedStyle.GetOutlineSprite(12, active ? 3 : 2);
            }
        }

        private void BuildGameUI()
        {
            _gamePanel = MakePanel(_safeRoot, "GamePanel", new Color(0f, 0f, 0f, 0f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _gamePanel.GetComponent<Image>().raycastTarget = false;

            // 1. Sleek Gradient Top HUD Bar (edge-anchored: Left Info Pill | Center Turn Pill | Right Action Buttons!)
            GameObject topGrad = MakePanel(_gamePanel.transform, "TopGrad", new Color(0.03f, 0.04f, 0.08f, 0.84f),
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -72f), Vector2.zero);
            Image tgImg = topGrad.GetComponent<Image>();
            tgImg.sprite = UiRoundedStyle.GetVerticalGradientSprite(solidAtBottom: false);
            tgImg.raycastTarget = false;

            // Left compact match stats pill
            GameObject infoPill = MakeRoundedPanel(_gamePanel.transform, "TopInfoPill", new Color(0.06f, 0.08f, 0.15f, 0.88f),
                new Vector2(0.012f, 1f), new Vector2(0.30f, 1f), new Vector2(0f, -60f), new Vector2(0f, -10f), 20,
                new Color(1f, 0.84f, 0.40f, 0.25f));
            _topInfoText = MakeStretchText(infoPill.transform, "TopInfo", "↻ · 4/4 · RÚT: 96", 17,
                new Vector2(0.04f, 0.05f), new Vector2(0.96f, 0.95f), new Color(1f, 0.84f, 0.36f), TextAnchor.MiddleCenter);
            _topInfoText.resizeTextForBestFit = true; _topInfoText.resizeTextMinSize = 12; _topInfoText.resizeTextMaxSize = 18;

            // Center prominent Turn Badge pill
            GameObject turnPill = MakeRoundedPanel(_gamePanel.transform, "TurnPill", new Color(0.08f, 0.16f, 0.14f, 0.92f),
                new Vector2(0.310f, 1f), new Vector2(0.594f, 1f), new Vector2(0f, -62f), new Vector2(0f, -8f), 22,
                new Color(0.42f, 0.95f, 0.72f, 0.60f));
            _turnBadgeBg = turnPill.GetComponent<Image>();
            _turnBadgeText = MakeStretchText(turnPill.transform, "TurnBadge", "LƯỢT CỦA BẠN", 20,
                new Vector2(0.04f, 0.05f), new Vector2(0.96f, 0.95f), new Color(0.48f, 0.98f, 0.76f), TextAnchor.MiddleCenter);
            _turnBadgeText.resizeTextForBestFit = true; _turnBadgeText.resizeTextMinSize = 13; _turnBadgeText.resizeTextMaxSize = 21;

            // Right utility buttons (HorizontalLayoutGroup -> NEVER clips on phones!)
            GameObject utilRow = new GameObject("TopUtilityBtns");
            utilRow.transform.SetParent(_gamePanel.transform, false);
            RectTransform urt = utilRow.AddComponent<RectTransform>();
            urt.anchorMin = new Vector2(0.602f, 1f); urt.anchorMax = new Vector2(0.988f, 1f);
            urt.offsetMin = new Vector2(0f, -60f); urt.offsetMax = new Vector2(0f, -10f);
            HorizontalLayoutGroup uhlg = utilRow.AddComponent<HorizontalLayoutGroup>();
            uhlg.spacing = 5f; uhlg.childControlWidth = true; uhlg.childControlHeight = true;
            uhlg.childForceExpandWidth = true; uhlg.childForceExpandHeight = true;

            Button camViewBtn = MakeLayoutButton(utilRow.transform, "CamViewBtn", GetCameraViewButtonLabel(_cameraViewMode),
                new Color(0.22f, 0.44f, 0.72f), CycleCameraViewMode, radius: 14);
            _cameraViewBtnText = camViewBtn.GetComponentInChildren<Text>();
            MakeLayoutButton(utilRow.transform, "ChatToggleBtn", "CHAT", new Color(0.20f, 0.36f, 0.58f),
                () => { PlayClick(); if (_ingameChatPanel != null) _ingameChatPanel.SetActive(!_ingameChatPanel.activeSelf); }, radius: 14);
            Button micBtn = MakeLayoutButton(utilRow.transform, "MicBtn", "MIC: TẮT", new Color(0.34f, 0.24f, 0.56f),
                () => { PlayClick(); _session.ToggleMic(); }, radius: 14);
            _micBtnBg = micBtn.GetComponent<Image>();
            _micToggleText = micBtn.GetComponentInChildren<Text>();
            MakeLayoutButton(utilRow.transform, "VoiceMixerBtn", "LOA+", new Color(0.16f, 0.48f, 0.68f),
                () => { PlayClick(); OpenVoiceMixerModal(); }, radius: 14);
            Button soundBtn = MakeLayoutButton(utilRow.transform, "SoundBtn", "ÂM: BẬT", new Color(0.16f, 0.42f, 0.46f),
                ToggleSound, radius: 14);
            _soundToggleText = soundBtn.GetComponentInChildren<Text>();
            MakeLayoutButton(utilRow.transform, "RulesBtn", "LUẬT", new Color(0.16f, 0.38f, 0.56f),
                () => { PlayClick(); OpenRulesGuideModal(0); }, radius: 14);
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
            _ingameChatInput.onSubmit.AddListener(txt =>
            {
                _session.SendChat(txt);
                _ingameChatInput.text = string.Empty;
            });
            MakeAnchoredButton(_ingameChatPanel.transform, "Send", "GỬI",
                new Vector2(0.76f, 0.05f), new Vector2(0.96f, 0.19f), new Color(0.20f, 0.60f, 0.44f), () =>
                {
                    _session.SendChat(_ingameChatInput.text);
                    _ingameChatInput.text = string.Empty;
                }, radius: 10, fontSize: 15);
            _ingameChatPanel.SetActive(false);

            // 4b. Compact Left-Side Floating Controls: [NHẬT KÝ] & [CẢM XÚC] + Drawers!
            MakeAnchoredButton(_gamePanel.transform, "ActionLogToggleBtn", "NHẬT KÝ",
                new Vector2(0.012f, 1f), new Vector2(0.095f, 1f),
                new Color(0.12f, 0.22f, 0.36f, 0.90f), () =>
                {
                    PlayClick();
                    if (_actionLogPanel != null)
                    {
                        bool next = !_actionLogPanel.activeSelf;
                        _actionLogPanel.SetActive(next);
                        if (next) RefreshActionLogText();
                    }
                }, radius: 12, fontSize: 12);
            RectTransform logBtnRt = _gamePanel.transform.Find("ActionLogToggleBtn").GetComponent<RectTransform>();
            logBtnRt.offsetMin = new Vector2(0f, -106f);
            logBtnRt.offsetMax = new Vector2(0f, -70f);

            MakeAnchoredButton(_gamePanel.transform, "EmoteToggleBtn", "CẢM XÚC",
                new Vector2(0.102f, 1f), new Vector2(0.186f, 1f),
                new Color(0.58f, 0.34f, 0.14f, 0.92f), () =>
                {
                    PlayClick();
                    if (_emoteBarPanel != null) _emoteBarPanel.SetActive(!_emoteBarPanel.activeSelf);
                }, radius: 12, fontSize: 12);
            RectTransform emoBtnRt = _gamePanel.transform.Find("EmoteToggleBtn").GetComponent<RectTransform>();
            emoBtnRt.offsetMin = new Vector2(0f, -106f);
            emoBtnRt.offsetMax = new Vector2(0f, -70f);

            // Collapsible Match Action Log Drawer (last 20 turns/actions)
            _actionLogPanel = MakeRoundedPanel(_gamePanel.transform, "ActionLogPanel", new Color(0.045f, 0.068f, 0.13f, 0.94f),
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -430f), new Vector2(390f, -114f), 18,
                new Color(0.45f, 0.86f, 1f, 0.42f));
            MakeStretchText(_actionLogPanel.transform, "LogHdr", "NHẬT KÝ VÁN ĐẤU (MỚI NHẤT Ở TRÊN)", 13,
                new Vector2(0.04f, 0.88f), new Vector2(0.80f, 0.98f), new Color(1f, 0.86f, 0.36f), TextAnchor.MiddleLeft);
            MakeAnchoredButton(_actionLogPanel.transform, "LogClose", "✕",
                new Vector2(0.84f, 0.89f), new Vector2(0.96f, 0.97f), new Color(0.42f, 0.18f, 0.22f),
                () => { PlayClick(); _actionLogPanel.SetActive(false); }, radius: 8, fontSize: 13);
            CreateScrollView(_actionLogPanel.transform, "LogScroll",
                new Vector2(0.03f, 0.04f), new Vector2(0.97f, 0.86f), Vector2.zero, Vector2.zero,
                horizontal: false, vertical: true, out RectTransform logContent);
            VerticalLayoutGroup lvlg = logContent.gameObject.AddComponent<VerticalLayoutGroup>();
            lvlg.padding = new RectOffset(6, 6, 4, 4);
            lvlg.childControlWidth = true; lvlg.childControlHeight = true;
            lvlg.childForceExpandWidth = true; lvlg.childForceExpandHeight = false;
            ContentSizeFitter lcsf = logContent.gameObject.AddComponent<ContentSizeFitter>();
            lcsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            GameObject logTxtGo = new GameObject("LogText");
            logTxtGo.transform.SetParent(logContent, false);
            _actionLogText = logTxtGo.AddComponent<Text>();
            _actionLogText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _actionLogText.fontSize = 14;
            _actionLogText.color = new Color(0.90f, 0.94f, 0.98f);
            _actionLogText.alignment = TextAnchor.UpperLeft;
            _actionLogText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _actionLogText.verticalOverflow = VerticalWrapMode.Overflow;
            _actionLogText.text = "Chưa có lượt đánh nào...";
            _actionLogPanel.SetActive(false);

            // 1-Tap Quick Emotes Bar (6 hilarious party emotes synced Online/LAN!)
            _emoteBarPanel = MakeRoundedPanel(_gamePanel.transform, "EmoteBarPanel", new Color(0.05f, 0.07f, 0.14f, 0.95f),
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -172f), new Vector2(560f, -114f), 16,
                new Color(1f, 0.80f, 0.32f, 0.56f));
            HorizontalLayoutGroup ehlg = _emoteBarPanel.AddComponent<HorizontalLayoutGroup>();
            ehlg.spacing = 6f; ehlg.padding = new RectOffset(8, 8, 6, 6);
            ehlg.childControlWidth = true; ehlg.childControlHeight = true;
            ehlg.childForceExpandWidth = true; ehlg.childForceExpandHeight = true;
            for (int ei = 0; ei < RocketEmoteCatalog.All.Length; ei++)
            {
                RocketEmoteDef def = RocketEmoteCatalog.All[ei];
                int capturedEmoteId = def.Id;
                MakeLayoutButton(_emoteBarPanel.transform, "EmoteBtn_" + ei, def.ButtonLabel,
                    Color.Lerp(def.AccentColor, Color.black, 0.32f), () =>
                    {
                        PlayClick();
                        _session?.SendEmote(capturedEmoteId);
                        if (_emoteBarPanel != null) _emoteBarPanel.SetActive(false);
                    }, radius: 10);
            }
            _emoteBarPanel.SetActive(false);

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

            // 1b. ATTACK STACKING HINT BANNER (one-tap stack when hit by Niềm Vui Nhân Đôi!)
            _attackStackBanner = MakeRoundedPanel(_safeRoot, "AttackStackBanner", new Color(0.20f, 0.07f, 0.10f, 0.94f),
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-430f, -242f), new Vector2(430f, -118f), 20,
                new Color(1f, 0.62f, 0.18f, 0.92f));
            _attackStackBannerText = MakeStretchText(_attackStackBanner.transform, "StackTxt",
                "⚡ ĐANG DÍNH TẤN CÔNG — ĐÁNH LÁ TẤN CÔNG ĐỂ CỘNG DỒN!", 18,
                new Vector2(0.03f, 0.56f), new Vector2(0.97f, 0.94f), new Color(1f, 0.88f, 0.34f), TextAnchor.MiddleCenter);
            _attackStackBannerText.resizeTextForBestFit = true; _attackStackBannerText.resizeTextMinSize = 12; _attackStackBannerText.resizeTextMaxSize = 19;

            GameObject stackRow = new GameObject("StackBtnRow");
            stackRow.transform.SetParent(_attackStackBanner.transform, false);
            RectTransform srt2 = stackRow.AddComponent<RectTransform>();
            srt2.anchorMin = new Vector2(0.04f, 0.10f); srt2.anchorMax = new Vector2(0.96f, 0.52f);
            srt2.offsetMin = Vector2.zero; srt2.offsetMax = Vector2.zero;
            HorizontalLayoutGroup shlg = stackRow.AddComponent<HorizontalLayoutGroup>();
            shlg.spacing = 12f; shlg.childControlWidth = true; shlg.childControlHeight = true;
            shlg.childForceExpandWidth = true; shlg.childForceExpandHeight = true;

            _stackGiftBtn = MakeLayoutButton(stackRow.transform, "StackGiftBtn", "CỘNG DỒN QUÀ NỔ (+2)",
                new Color(0.88f, 0.36f, 0.14f), OnQuickStackGiftClicked, radius: 14);
            _stackGiftBtnText = _stackGiftBtn.GetComponentInChildren<Text>();
            _stackSniperBtn = MakeLayoutButton(stackRow.transform, "StackSniperBtn", "CỘNG DỒN BẮN TỈA (+2)",
                new Color(0.78f, 0.18f, 0.42f), OnQuickStackSniperClicked, radius: 14);
            _stackSniperBtnText = _stackSniperBtn.GetComponentInChildren<Text>();
            _attackStackBanner.SetActive(false);

            // 1c. COLOR CARD COMBO MULTI-SELECT BAR (floats cleanly right above hand tray!)
            _colorComboBanner = MakeRoundedPanel(_safeRoot, "ColorComboBanner", new Color(0.07f, 0.11f, 0.21f, 0.96f),
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-440f, 248f), new Vector2(440f, 344f), 20,
                new Color(0.42f, 0.94f, 0.82f, 0.88f));
            _colorComboBannerText = MakeStretchText(_colorComboBanner.transform, "ComboTxt",
                "Chọn 2–4 lá màu thường để ghép Combo!", 16,
                new Vector2(0.03f, 0.50f), new Vector2(0.97f, 0.94f), new Color(1f, 0.92f, 0.42f), TextAnchor.MiddleCenter);
            _colorComboBannerText.resizeTextForBestFit = true; _colorComboBannerText.resizeTextMinSize = 11; _colorComboBannerText.resizeTextMaxSize = 17;

            GameObject comboBtnRow = new GameObject("ComboBtnRow");
            comboBtnRow.transform.SetParent(_colorComboBanner.transform, false);
            RectTransform cbrt = comboBtnRow.AddComponent<RectTransform>();
            cbrt.anchorMin = new Vector2(0.14f, 0.08f); cbrt.anchorMax = new Vector2(0.86f, 0.48f);
            cbrt.offsetMin = Vector2.zero; cbrt.offsetMax = Vector2.zero;
            HorizontalLayoutGroup chlg2 = comboBtnRow.AddComponent<HorizontalLayoutGroup>();
            chlg2.spacing = 12f; chlg2.childControlWidth = true; chlg2.childControlHeight = true;
            chlg2.childForceExpandWidth = true; chlg2.childForceExpandHeight = true;

            _colorComboPlayBtn = MakeLayoutButton(comboBtnRow.transform, "PlayComboBtn", "▶ GHÉP COMBO!",
                new Color(0.16f, 0.66f, 0.46f), OnPlayColorComboClicked, radius: 14);
            _colorComboPlayBtnText = _colorComboPlayBtn.GetComponentInChildren<Text>();
            MakeLayoutButton(comboBtnRow.transform, "ClearComboBtn", "BỎ CHỌN",
                new Color(0.32f, 0.24f, 0.34f), () => { PlayClick(); _selectedComboCardIds.Clear(); RefreshGameplayUI(); }, radius: 14);
            _colorComboBanner.SetActive(false);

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

            // 5. GOLDEN WAGER ("VÁN CƯỢC HOÀNG KIM") INTERACTIVE DICE BOWL ("NẶN BÁT") OVERLAY!
            BuildGoldenBowlUI();

            // 6. SLEEP-BLUR ("NGỦ 8 TIẾNG TRONG 1 TIẾNG") HEAVY VISION HAZE OVERLAY (raycastTarget = false so hand taps work!)
            BuildSleepBlurOverlayUI();

            HideAllPopups();
        }

        private void BuildWinnerUI()
        {
            _winnerPanel = MakePanel(_canvas.transform, "WinnerPanel", new Color(0.04f, 0.05f, 0.11f, 0.88f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            GameObject winCard = MakeRoundedPanel(_winnerPanel.transform, "WinCard", new Color(0.08f, 0.10f, 0.18f, 0.96f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-470f, -295f), new Vector2(470f, 295f), 28,
                new Color(1f, 0.84f, 0.30f, 0.85f));
            _winnerTitleText = MakeStretchText(winCard.transform, "WinnerTitle", "CHIẾN THẮNG!", 34,
                new Vector2(0.04f, 0.80f), new Vector2(0.96f, 0.96f), new Color(1f, 0.84f, 0.28f), TextAnchor.MiddleCenter);
            _winnerTitleText.resizeTextForBestFit = true; _winnerTitleText.resizeTextMinSize = 18; _winnerTitleText.resizeTextMaxSize = 36;

            // End-of-Match Funny Awards Board ("BẢNG VINH DANH NHÂN PHẨM")
            GameObject awardBox = MakeRoundedPanel(winCard.transform, "AwardsBox", new Color(0.05f, 0.07f, 0.13f, 0.92f),
                new Vector2(0.04f, 0.22f), new Vector2(0.96f, 0.78f), Vector2.zero, Vector2.zero, 18,
                new Color(0.45f, 0.88f, 1f, 0.35f));
            MakeStretchText(awardBox.transform, "AwardsHdr", "DANH HIỆU VÁN ĐẤU — BẢNG VINH DANH NHÂN PHẨM", 14,
                new Vector2(0.03f, 0.86f), new Vector2(0.97f, 0.98f), new Color(0.62f, 0.92f, 1f), TextAnchor.MiddleCenter);
            GameObject gridGo = new GameObject("AwardsGrid");
            gridGo.transform.SetParent(awardBox.transform, false);
            _winnerAwardsRoot = gridGo.AddComponent<RectTransform>();
            _winnerAwardsRoot.anchorMin = new Vector2(0.025f, 0.04f);
            _winnerAwardsRoot.anchorMax = new Vector2(0.975f, 0.85f);
            _winnerAwardsRoot.offsetMin = Vector2.zero; _winnerAwardsRoot.offsetMax = Vector2.zero;
            GridLayoutGroup glg = gridGo.AddComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(400f, 80f);
            glg.spacing = new Vector2(12f, 10f);
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 2;
            glg.childAlignment = TextAnchor.MiddleCenter;

            Button again = MakeAnchoredButton(winCard.transform, "PlayAgain", "▶  CHƠI VÁN MỚI",
                new Vector2(0.06f, 0.05f), new Vector2(0.52f, 0.18f), new Color(0.20f, 0.66f, 0.44f), () =>
                {
                    PlayClick();
                    if (_session.IsOffline) StartOfflineMatch(GetCurrentPlayerName(), _selectedZodiacId, _lastOfflineBotCount);
                    else if (_session.IsHost) _session.RequestStartMatch();
                }, radius: 16, fontSize: 20);
            _winnerPlayAgainBtnObj = again.gameObject;
            MakeAnchoredButton(winCard.transform, "BackHome", "VỀ MÀN HÌNH CHÍNH",
                new Vector2(0.55f, 0.05f), new Vector2(0.94f, 0.18f), new Color(0.28f, 0.24f, 0.38f),
                () => { PlayClick(); ShowHome(); }, radius: 16, fontSize: 17);
            _winnerPanel.SetActive(false);
        }

        private void PopulateWinnerAwards(RocketMatchAward[] awards)
        {
            if (_winnerAwardsRoot == null) return;
            for (int i = _winnerAwardsRoot.childCount - 1; i >= 0; i--)
                SafeDestroy(_winnerAwardsRoot.GetChild(i).gameObject);

            if (awards == null || awards.Length == 0)
            {
                GameObject empty = new GameObject("EmptyAward");
                empty.transform.SetParent(_winnerAwardsRoot, false);
                empty.AddComponent<RectTransform>();
                Text t = MakeStretchText(empty.transform, "Txt", "Ván đấu đã kết thúc! Sẵn sàng làm ván mới!", 15,
                    Vector2.zero, Vector2.one, new Color(0.82f, 0.90f, 0.98f), TextAnchor.MiddleCenter);
                return;
            }

            Color[] cardAccents =
            {
                new Color(1f, 0.84f, 0.26f),
                new Color(0.36f, 0.94f, 0.72f),
                new Color(0.42f, 0.84f, 1f),
                new Color(1f, 0.48f, 0.34f),
                new Color(0.84f, 0.56f, 1f),
                new Color(1f, 0.68f, 0.24f)
            };

            for (int i = 0; i < awards.Length && i < 6; i++)
            {
                RocketMatchAward aw = awards[i];
                if (aw == null) continue;
                Color accent = cardAccents[i % cardAccents.Length];
                GameObject tile = new GameObject("Award_" + i);
                tile.transform.SetParent(_winnerAwardsRoot, false);
                tile.AddComponent<RectTransform>();
                Image bg = tile.AddComponent<Image>();
                UiRoundedStyle.ApplyRounded(bg, new Color(0.10f, 0.13f, 0.23f, 0.96f), 14);
                UiRoundedStyle.AddBorder(tile.transform, new Color(accent.r, accent.g, accent.b, 0.65f), 14, 2);

                Text title = MakeStretchText(tile.transform, "Title", aw.BadgeTitle, 15,
                    new Vector2(0.05f, 0.54f), new Vector2(0.95f, 0.94f), accent, TextAnchor.MiddleLeft);
                title.resizeTextForBestFit = true; title.resizeTextMinSize = 11; title.resizeTextMaxSize = 15;

                string who = $"<b>{aw.PlayerName}</b> ({ZodiacCharacterCatalog.AnimalLabel(aw.ZodiacId)}) — <color=#D6E4F5>{aw.Detail}</color>";
                Text body = MakeStretchText(tile.transform, "Body", who, 13,
                    new Vector2(0.05f, 0.06f), new Vector2(0.95f, 0.54f), Color.white, TextAnchor.MiddleLeft);
                body.fontStyle = FontStyle.Normal;
                body.resizeTextForBestFit = true; body.resizeTextMinSize = 10; body.resizeTextMaxSize = 13;
            }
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
            if (PlayerPrefs.HasKey(PrefCameraViewMode))
                _cameraViewMode = (CameraViewMode)Mathf.Clamp(PlayerPrefs.GetInt(PrefCameraViewMode, 0), 0, 3);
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

        // ============================================================
        // VOICE AMPLIFIER (MIC BOOST + NOISE GATE + LOOPBACK) & AUDIO MIXER MODAL
        // ============================================================
        private void BuildVoiceMixerModalUI()
        {
            _voiceMixerPanel = MakePanel(_canvas.transform, "VoiceMixerModal", new Color(0.02f, 0.03f, 0.07f, 0.80f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            GameObject card = MakeRoundedPanel(_voiceMixerPanel.transform, "VoiceMixerCard", new Color(0.065f, 0.09f, 0.17f, 0.98f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-485f, -335f), new Vector2(485f, 335f), 26,
                new Color(0.38f, 0.88f, 1f, 0.78f));

            Text title = MakeStretchText(card.transform, "VmTitle", "BỘ KHUẾCH ĐẠI MIC · LỌC ỒN · ÂM THANH & TỪNG NGƯỜI", 20,
                new Vector2(0.04f, 0.91f), new Vector2(0.84f, 0.985f), new Color(1f, 0.88f, 0.36f), TextAnchor.MiddleLeft);
            title.resizeTextForBestFit = true; title.resizeTextMinSize = 13; title.resizeTextMaxSize = 21;

            MakeAnchoredButton(card.transform, "VmCloseBtn", "✕ ĐÓNG",
                new Vector2(0.855f, 0.92f), new Vector2(0.965f, 0.98f), new Color(0.46f, 0.18f, 0.22f),
                () => { PlayClick(); CloseVoiceMixerModal(); }, radius: 12, fontSize: 14);

            // SECTION 1: Local Microphone Amplifier + Loopback Test + Noise Gate!
            GameObject micBox = MakeRoundedPanel(card.transform, "MicAmpBox", new Color(0.045f, 0.068f, 0.13f, 0.95f),
                new Vector2(0.03f, 0.575f), new Vector2(0.97f, 0.90f), Vector2.zero, Vector2.zero, 18,
                new Color(0.45f, 0.96f, 0.76f, 0.38f));

            Text micHdr = MakeStretchText(micBox.transform, "MicHdr", "MICRO & LỌC GIỌNG", 12,
                new Vector2(0.025f, 0.79f), new Vector2(0.22f, 0.96f), new Color(0.50f, 0.98f, 0.78f), TextAnchor.MiddleLeft);
            micHdr.resizeTextForBestFit = true; micHdr.resizeTextMinSize = 10; micHdr.resizeTextMaxSize = 13;

            _vmMicToggleBtn = MakeAnchoredButton(micBox.transform, "VmMicBtn", "MIC: TẮT",
                new Vector2(0.228f, 0.78f), new Vector2(0.388f, 0.96f), new Color(0.34f, 0.24f, 0.56f),
                () => { PlayClick(); _session?.ToggleMic(); RefreshVoiceMixerHeaderControls(); }, radius: 10, fontSize: 12);
            _vmMicToggleBg = _vmMicToggleBtn.GetComponent<Image>();
            _vmMicToggleText = _vmMicToggleBtn.GetComponentInChildren<Text>();

            _vmAecBtn = MakeAnchoredButton(micBox.transform, "VmAecBtn", "CHỐNG VANG: BẬT",
                new Vector2(0.398f, 0.78f), new Vector2(0.608f, 0.96f), new Color(0.14f, 0.54f, 0.68f),
                () =>
                {
                    PlayClick();
                    if (_session != null) _session.SetEchoCancellation(!_session.EchoCancellationEnabled);
                    RefreshVoiceMixerHeaderControls();
                }, radius: 10, fontSize: 11);
            _vmAecBg = _vmAecBtn.GetComponent<Image>();
            _vmAecText = _vmAecBtn.GetComponentInChildren<Text>();

            _vmLoopbackBtn = MakeAnchoredButton(micBox.transform, "VmLoopbackBtn", "NGHE THỬ: TẮT",
                new Vector2(0.618f, 0.78f), new Vector2(0.792f, 0.96f), new Color(0.24f, 0.28f, 0.40f),
                () =>
                {
                    PlayClick();
                    if (_session != null) _session.SetMicTestLoopback(!_session.MicTestLoopbackEnabled);
                    RefreshVoiceMixerHeaderControls();
                }, radius: 10, fontSize: 11);
            _vmLoopbackBg = _vmLoopbackBtn.GetComponent<Image>();
            _vmLoopbackText = _vmLoopbackBtn.GetComponentInChildren<Text>();

            _vmAutoBoostBtn = MakeAnchoredButton(micBox.transform, "VmAgcBtn", "TỰ TĂNG: BẬT",
                new Vector2(0.802f, 0.78f), new Vector2(0.978f, 0.96f), new Color(0.16f, 0.56f, 0.44f),
                () =>
                {
                    PlayClick();
                    if (_session != null) _session.SetAutoBoost(!_session.AutoBoostEnabled);
                    RefreshVoiceMixerHeaderControls();
                }, radius: 10, fontSize: 11);
            _vmAutoBoostBg = _vmAutoBoostBtn.GetComponent<Image>();
            _vmAutoBoostText = _vmAutoBoostBtn.GetComponentInChildren<Text>();

            // Mic Gain Slider Row: [-] [=========O===] [+] 220% (+6.8 dB)
            MakeAnchoredButton(micBox.transform, "MicGainMinus", "−",
                new Vector2(0.025f, 0.53f), new Vector2(0.08f, 0.73f), new Color(0.20f, 0.26f, 0.38f),
                () => { PlayClick(); StepMicGain(-0.25f); }, radius: 9, fontSize: 18);

            _vmMicGainSlider = MakeRoundedSlider(micBox.transform, "MicGainSlider",
                new Vector2(0.095f, 0.55f), new Vector2(0.68f, 0.71f),
                RocketVoiceCodec.MinMicGain, RocketVoiceCodec.MaxMicGain, RocketVoiceCodec.DefaultMicGain,
                new Color(0.24f, 0.88f, 0.62f, 1f), val =>
                {
                    if (_vmSuppressCallbacks) return;
                    _session?.SetMicGain(val);
                    RefreshVoiceMixerHeaderControls();
                });

            MakeAnchoredButton(micBox.transform, "MicGainPlus", "+",
                new Vector2(0.695f, 0.53f), new Vector2(0.75f, 0.73f), new Color(0.20f, 0.26f, 0.38f),
                () => { PlayClick(); StepMicGain(+0.25f); }, radius: 9, fontSize: 18);

            _vmMicGainValueText = MakeStretchText(micBox.transform, "MicGainVal", "220% (+6.8 dB)", 15,
                new Vector2(0.762f, 0.52f), new Vector2(0.978f, 0.74f), new Color(1f, 0.90f, 0.40f), TextAnchor.MiddleCenter);
            _vmMicGainValueText.resizeTextForBestFit = true; _vmMicGainValueText.resizeTextMinSize = 11; _vmMicGainValueText.resizeTextMaxSize = 16;

            // Noise Gate Slider Row (suppresses fan / keyboard background hum!)
            MakeStretchText(micBox.transform, "GateLbl", "LỌC ỒN NỀN:", 12,
                new Vector2(0.025f, 0.28f), new Vector2(0.165f, 0.47f), new Color(0.74f, 0.88f, 1f), TextAnchor.MiddleLeft);
            _vmNoiseGateSlider = MakeRoundedSlider(micBox.transform, "NoiseGateSlider",
                new Vector2(0.175f, 0.30f), new Vector2(0.56f, 0.46f),
                RocketVoiceCodec.MinNoiseGate, RocketVoiceCodec.MaxNoiseGate, RocketVoiceCodec.DefaultNoiseGate,
                new Color(0.42f, 0.76f, 1f, 1f), val =>
                {
                    if (_vmSuppressCallbacks) return;
                    _session?.SetNoiseGate(val);
                    RefreshVoiceMixerHeaderControls();
                });
            _vmNoiseGateValueText = MakeStretchText(micBox.transform, "NoiseGateVal", "18%", 13,
                new Vector2(0.57f, 0.28f), new Vector2(0.65f, 0.47f), new Color(0.66f, 0.92f, 1f), TextAnchor.MiddleCenter);

            // Live Mic Input Level Meter
            MakeStretchText(micBox.transform, "MeterLbl", "MỨC MIC:", 12,
                new Vector2(0.66f, 0.28f), new Vector2(0.76f, 0.47f), new Color(0.76f, 0.86f, 0.96f), TextAnchor.MiddleRight);
            GameObject meterBg = MakeRoundedPanel(micBox.transform, "MicMeterBg", new Color(0.08f, 0.10f, 0.18f, 1f),
                new Vector2(0.77f, 0.30f), new Vector2(0.978f, 0.45f), Vector2.zero, Vector2.zero, 8,
                new Color(1f, 1f, 1f, 0.18f));
            meterBg.GetComponent<Image>().raycastTarget = false;
            GameObject meterFill = MakeRoundedPanel(meterBg.transform, "MicMeterFill", new Color(0.28f, 0.94f, 0.56f, 1f),
                new Vector2(0f, 0f), new Vector2(0.02f, 1f), Vector2.zero, Vector2.zero, 8);
            _vmMicMeterFillImg = meterFill.GetComponent<Image>();
            _vmMicMeterFillImg.raycastTarget = false;
            _vmMicMeterFill = meterFill.GetComponent<RectTransform>();

            // Quick 1-tap Mic Boost Presets (100%, 200%, 300%, 450%)
            _vmGainPresetBtns.Clear();
            float[] presetGains = { 1.0f, 2.0f, 3.0f, 4.5f };
            string[] presetLabels = { "100% Chuẩn", "200% To", "300% Rất to", "450% Tối đa" };
            for (int pi = 0; pi < presetGains.Length; pi++)
            {
                float gVal = presetGains[pi];
                float x0 = 0.025f + pi * 0.242f;
                float x1 = x0 + 0.228f;
                Button pb = MakeAnchoredButton(micBox.transform, "MicPreset_" + pi, presetLabels[pi],
                    new Vector2(x0, 0.05f), new Vector2(x1, 0.23f), new Color(0.16f, 0.20f, 0.32f),
                    () => { PlayClick(); _session?.SetMicGain(gVal); RefreshVoiceMixerHeaderControls(); }, radius: 9, fontSize: 12);
                Image pbdr = UiRoundedStyle.AddBorder(pb.transform, new Color(1f, 1f, 1f, 0.18f), 9, 2);
                _vmGainPresetBtns.Add((gVal, pb, pbdr));
            }

            // SECTION 2: Game Audio (Independent BGM & SFX Volume Sliders) + Android Haptics Toggle!
            GameObject gameAudioBox = MakeRoundedPanel(card.transform, "GameAudioBox", new Color(0.045f, 0.068f, 0.13f, 0.95f),
                new Vector2(0.03f, 0.425f), new Vector2(0.97f, 0.56f), Vector2.zero, Vector2.zero, 16,
                new Color(1f, 0.82f, 0.34f, 0.32f));

            MakeStretchText(gameAudioBox.transform, "BgmLbl", "NHẠC NỀN:", 12,
                new Vector2(0.02f, 0.52f), new Vector2(0.15f, 0.92f), new Color(1f, 0.88f, 0.46f), TextAnchor.MiddleLeft);
            _vmBgmSlider = MakeRoundedSlider(gameAudioBox.transform, "BgmVolSlider",
                new Vector2(0.155f, 0.56f), new Vector2(0.64f, 0.88f),
                0f, 1f, RocketAudioManager.DefaultBgmVolume,
                new Color(1f, 0.72f, 0.24f, 1f), val =>
                {
                    if (_vmSuppressCallbacks) return;
                    _audio?.SetBgmVolume(val);
                    RefreshVoiceMixerHeaderControls();
                });
            _vmBgmValueText = MakeStretchText(gameAudioBox.transform, "BgmVal", "34%", 13,
                new Vector2(0.65f, 0.52f), new Vector2(0.73f, 0.92f), Color.white, TextAnchor.MiddleCenter);

            MakeStretchText(gameAudioBox.transform, "SfxLbl", "HIỆU ỨNG:", 12,
                new Vector2(0.02f, 0.08f), new Vector2(0.15f, 0.48f), new Color(0.55f, 0.94f, 1f), TextAnchor.MiddleLeft);
            _vmSfxSlider = MakeRoundedSlider(gameAudioBox.transform, "SfxVolSlider",
                new Vector2(0.155f, 0.12f), new Vector2(0.64f, 0.44f),
                0f, 1f, RocketAudioManager.DefaultSfxVolume,
                new Color(0.32f, 0.82f, 1f, 1f), val =>
                {
                    if (_vmSuppressCallbacks) return;
                    _audio?.SetSfxVolume(val);
                    RefreshVoiceMixerHeaderControls();
                });
            _vmSfxValueText = MakeStretchText(gameAudioBox.transform, "SfxVal", "90%", 13,
                new Vector2(0.65f, 0.08f), new Vector2(0.73f, 0.48f), Color.white, TextAnchor.MiddleCenter);

            _vmHapticsBtn = MakeAnchoredButton(gameAudioBox.transform, "VmHapticsBtn", "RUNG: BẬT",
                new Vector2(0.75f, 0.16f), new Vector2(0.975f, 0.84f), new Color(0.18f, 0.54f, 0.42f),
                () =>
                {
                    RocketHaptics.SetEnabled(!RocketHaptics.IsEnabled);
                    PlayClick();
                    RefreshVoiceMixerHeaderControls();
                }, radius: 12, fontSize: 13);
            _vmHapticsBg = _vmHapticsBtn.GetComponent<Image>();
            _vmHapticsText = _vmHapticsBtn.GetComponentInChildren<Text>();

            // SECTION 3: Per-Player Individual Volume Mixer (0%..200% + 1-tap Mute per player!)
            Text listHdr = MakeStretchText(card.transform, "PlayersVolHdr",
                "ÂM LƯỢNG RIÊNG TỪNG NGƯỜI CHƠI (0% TẮT · 100% CHUẨN · 200% KHUẾCH ĐẠI)", 13,
                new Vector2(0.035f, 0.37f), new Vector2(0.965f, 0.42f), new Color(0.58f, 0.90f, 1f), TextAnchor.MiddleLeft);
            listHdr.resizeTextForBestFit = true; listHdr.resizeTextMinSize = 10; listHdr.resizeTextMaxSize = 14;

            GameObject listFrame = MakeRoundedPanel(card.transform, "PlayersVolFrame", new Color(0.04f, 0.06f, 0.12f, 0.94f),
                new Vector2(0.03f, 0.10f), new Vector2(0.97f, 0.368f), Vector2.zero, Vector2.zero, 16,
                new Color(1f, 1f, 1f, 0.12f));

            CreateScrollView(listFrame.transform, "PlayersVolScroll",
                new Vector2(0.015f, 0.03f), new Vector2(0.985f, 0.97f), Vector2.zero, Vector2.zero,
                horizontal: false, vertical: true, out _vmPlayerListContent);
            VerticalLayoutGroup pvlg = _vmPlayerListContent.gameObject.AddComponent<VerticalLayoutGroup>();
            pvlg.spacing = 8f; pvlg.padding = new RectOffset(6, 6, 4, 4);
            pvlg.childControlWidth = true; pvlg.childControlHeight = false;
            pvlg.childForceExpandWidth = true; pvlg.childForceExpandHeight = false;
            ContentSizeFitter pcsf = _vmPlayerListContent.gameObject.AddComponent<ContentSizeFitter>();
            pcsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _vmEmptyHintText = MakeStretchText(listFrame.transform, "EmptyHint",
                "Chưa có người chơi Online/LAN khác trong phòng — khi bạn bè vào phòng, thanh chỉnh âm lượng riêng của từng người sẽ hiện ở đây!", 14,
                new Vector2(0.05f, 0.10f), new Vector2(0.95f, 0.90f), new Color(0.72f, 0.80f, 0.90f), TextAnchor.MiddleCenter);
            _vmEmptyHintText.fontStyle = FontStyle.Normal;
            _vmEmptyHintText.resizeTextForBestFit = true; _vmEmptyHintText.resizeTextMinSize = 11; _vmEmptyHintText.resizeTextMaxSize = 15;

            // Footer: Reset All + Done
            MakeAnchoredButton(card.transform, "VmResetBtn", "↺ ĐẶT LẠI MẶC ĐỊNH",
                new Vector2(0.035f, 0.02f), new Vector2(0.42f, 0.088f), new Color(0.28f, 0.24f, 0.38f),
                () =>
                {
                    PlayClick();
                    _session?.ResetVoiceMixerSettings();
                    _audio?.SetBgmVolume(RocketAudioManager.DefaultBgmVolume);
                    _audio?.SetSfxVolume(RocketAudioManager.DefaultSfxVolume);
                    RocketHaptics.SetEnabled(true);
                    RefreshVoiceMixerUI(forceRebuildPlayers: true);
                }, radius: 12, fontSize: 15);

            MakeAnchoredButton(card.transform, "VmDoneBtn", "✓ XONG",
                new Vector2(0.58f, 0.02f), new Vector2(0.965f, 0.088f), new Color(0.18f, 0.62f, 0.44f),
                () => { PlayClick(); CloseVoiceMixerModal(); }, radius: 12, fontSize: 16);

            _voiceMixerPanel.SetActive(false);
        }

        public void CloseVoiceMixerModal()
        {
            if (_session != null && _session.MicTestLoopbackEnabled)
                _session.SetMicTestLoopback(false);
            if (_voiceMixerPanel != null) _voiceMixerPanel.SetActive(false);
        }

        // ============================================================
        // MICROPHONE PERMISSION REQUEST / RE-ENABLE MODAL (Android & PC)
        // ============================================================
        private void BuildMicPermissionModalUI()
        {
            _micPermModalPanel = MakePanel(_canvas.transform, "MicPermModal", new Color(0.02f, 0.03f, 0.08f, 0.84f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            GameObject card = MakeRoundedPanel(_micPermModalPanel.transform, "MicPermCard", new Color(0.07f, 0.10f, 0.19f, 0.98f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-385f, -195f), new Vector2(385f, 195f), 24,
                new Color(1f, 0.72f, 0.28f, 0.85f));

            Text title = MakeStretchText(card.transform, "MicPermTitle", "CẦN CẤP QUYỀN MICRO", 25,
                new Vector2(0.05f, 0.76f), new Vector2(0.95f, 0.94f), new Color(1f, 0.86f, 0.34f), TextAnchor.MiddleCenter);
            title.resizeTextForBestFit = true; title.resizeTextMinSize = 16; title.resizeTextMaxSize = 26;

            GameObject bodyBox = MakeRoundedPanel(card.transform, "MicPermBodyBox", new Color(0.045f, 0.068f, 0.13f, 0.92f),
                new Vector2(0.05f, 0.34f), new Vector2(0.95f, 0.73f), Vector2.zero, Vector2.zero, 14,
                new Color(1f, 1f, 1f, 0.14f));
            _micPermBodyText = MakeStretchText(bodyBox.transform, "MicPermBody",
                "Quyền Micro hiện đang bị tắt (hoặc đã bị thu hồi trước đó). Hãy cấp lại quyền Micro để nói chuyện cùng cả phòng!", 15,
                new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.92f), new Color(0.92f, 0.96f, 1f), TextAnchor.MiddleCenter);
            _micPermBodyText.fontStyle = FontStyle.Normal;
            _micPermBodyText.resizeTextForBestFit = true; _micPermBodyText.resizeTextMinSize = 11; _micPermBodyText.resizeTextMaxSize = 16;

            _micPermRetryBtn = MakeAnchoredButton(card.transform, "MicPermRetryBtn", "XIN LẠI QUYỀN MIC",
                new Vector2(0.05f, 0.15f), new Vector2(0.485f, 0.30f), new Color(0.16f, 0.62f, 0.44f), () =>
                {
                    PlayClick();
                    _micPermModalPanel.SetActive(false);
                    _session?.RequestMicPermissionAgain();
                }, radius: 14, fontSize: 15);
            UiRoundedStyle.AddBorder(_micPermRetryBtn.transform, new Color(0.58f, 1f, 0.80f, 0.75f), 14, 2);

            _micPermSettingsBtn = MakeAnchoredButton(card.transform, "MicPermSettingsBtn", "MỞ CÀI ĐẶT MICRO",
                new Vector2(0.515f, 0.15f), new Vector2(0.95f, 0.30f), new Color(0.84f, 0.50f, 0.14f), () =>
                {
                    PlayClick();
                    _micPermModalPanel.SetActive(false);
                    _session?.OpenMicPermissionSettings();
                }, radius: 14, fontSize: 15);
            UiRoundedStyle.AddBorder(_micPermSettingsBtn.transform, new Color(1f, 0.90f, 0.48f, 0.75f), 14, 2);

            MakeAnchoredButton(card.transform, "MicPermCloseBtn", "ĐỂ SAU",
                new Vector2(0.32f, 0.03f), new Vector2(0.68f, 0.125f), new Color(0.28f, 0.24f, 0.36f),
                () => { PlayClick(); _micPermModalPanel.SetActive(false); }, radius: 11, fontSize: 13);

            _micPermModalPanel.SetActive(false);
        }

        public void OpenMicPermissionModal(bool needsSettings, string message)
        {
            if (_micPermModalPanel == null) return;
            if (_micPermBodyText != null && !string.IsNullOrWhiteSpace(message))
                _micPermBodyText.text = message;
            if (_micPermSettingsBtn != null)
                _micPermSettingsBtn.GetComponent<Image>().color = needsSettings
                    ? new Color(0.88f, 0.48f, 0.14f)
                    : new Color(0.22f, 0.40f, 0.62f);
            _micPermModalPanel.SetActive(true);
            _micPermModalPanel.transform.SetAsLastSibling();
        }

        public void OpenVoiceMixerModal()
        {
            if (_voiceMixerPanel == null) return;
            _voiceMixerPanel.SetActive(true);
            _voiceMixerPanel.transform.SetAsLastSibling();
            RefreshVoiceMixerUI(forceRebuildPlayers: true);
        }

        private void StepMicGain(float delta)
        {
            if (_session == null) return;
            float next = Mathf.Round((_session.MicGain + delta) * 20f) / 20f;
            _session.SetMicGain(next);
            RefreshVoiceMixerHeaderControls();
        }

        private void RefreshVoiceMixerUI(bool forceRebuildPlayers)
        {
            RefreshVoiceMixerHeaderControls();
            RebuildVoiceMixerPlayerRows(forceRebuildPlayers);
            UpdateVoiceMixerLiveMeters();
        }

        private void RefreshVoiceMixerHeaderControls()
        {
            if (_session == null || _voiceMixerPanel == null) return;
            _vmSuppressCallbacks = true;
            try
            {
                bool micOn = _session.IsMicEnabled;
                if (_vmMicToggleText != null) _vmMicToggleText.text = micOn ? "🎙 MIC: BẬT" : "MIC: TẮT";
                if (_vmMicToggleBg != null) _vmMicToggleBg.color = micOn ? new Color(0.16f, 0.64f, 0.42f) : new Color(0.34f, 0.24f, 0.56f);

                bool agcOn = _session.AutoBoostEnabled;
                if (_vmAutoBoostText != null) _vmAutoBoostText.text = agcOn ? "TỰ TĂNG: BẬT" : "TỰ TĂNG: TẮT";
                if (_vmAutoBoostBg != null) _vmAutoBoostBg.color = agcOn ? new Color(0.16f, 0.56f, 0.44f) : new Color(0.26f, 0.28f, 0.36f);

                bool aecOn = _session.EchoCancellationEnabled;
                if (_vmAecText != null)
                {
                    _vmAecText.text = aecOn
                        ? (_session.IsHardwareAecActive ? "CHỐNG VANG: HW" : "CHỐNG VANG: BẬT")
                        : "CHỐNG VANG: TẮT";
                }
                if (_vmAecBg != null) _vmAecBg.color = aecOn ? new Color(0.14f, 0.54f, 0.68f) : new Color(0.26f, 0.28f, 0.36f);

                bool loopOn = _session.MicTestLoopbackEnabled;
                if (_vmLoopbackText != null) _vmLoopbackText.text = loopOn ? "NGHE THỬ: ĐANG BẬT" : "NGHE THỬ: TẮT";
                if (_vmLoopbackBg != null) _vmLoopbackBg.color = loopOn ? new Color(0.84f, 0.48f, 0.14f) : new Color(0.24f, 0.28f, 0.40f);

                float gate = _session.NoiseGate;
                if (_vmNoiseGateSlider != null) _vmNoiseGateSlider.value = gate;
                if (_vmNoiseGateValueText != null) _vmNoiseGateValueText.text = $"{Mathf.RoundToInt(gate * 100f)}%";

                if (_audio != null)
                {
                    if (_vmBgmSlider != null) _vmBgmSlider.value = _audio.BgmVolume;
                    if (_vmBgmValueText != null) _vmBgmValueText.text = $"{Mathf.RoundToInt(_audio.BgmVolume * 100f)}%";
                    if (_vmSfxSlider != null) _vmSfxSlider.value = _audio.SfxVolume;
                    if (_vmSfxValueText != null) _vmSfxValueText.text = $"{Mathf.RoundToInt(_audio.SfxVolume * 100f)}%";
                }

                bool hapOn = RocketHaptics.IsEnabled;
                if (_vmHapticsText != null) _vmHapticsText.text = hapOn ? "RUNG: BẬT" : "RUNG: TẮT";
                if (_vmHapticsBg != null) _vmHapticsBg.color = hapOn ? new Color(0.18f, 0.54f, 0.42f) : new Color(0.28f, 0.26f, 0.36f);

                float gain = _session.MicGain;
                if (_vmMicGainSlider != null) _vmMicGainSlider.value = gain;
                int pct = Mathf.RoundToInt(gain * 100f);
                float db = 20f * Mathf.Log10(Mathf.Max(0.01f, gain));
                string dbSign = db >= 0f ? "+" : "";
                if (_vmMicGainValueText != null)
                {
                    _vmMicGainValueText.text = $"{pct}% ({dbSign}{db:F1} dB)";
                    _vmMicGainValueText.color = gain >= 3.0f ? new Color(1f, 0.72f, 0.28f)
                        : (gain >= 1.8f ? new Color(0.48f, 0.98f, 0.74f) : Color.white);
                }

                for (int i = 0; i < _vmGainPresetBtns.Count; i++)
                {
                    var item = _vmGainPresetBtns[i];
                    bool active = Mathf.Abs(gain - item.gain) < 0.14f;
                    item.btn.GetComponent<Image>().color = active ? new Color(0.84f, 0.54f, 0.14f) : new Color(0.16f, 0.20f, 0.32f);
                    item.border.color = active ? new Color(1f, 0.90f, 0.38f, 1f) : new Color(1f, 1f, 1f, 0.16f);
                }
            }
            finally
            {
                _vmSuppressCallbacks = false;
            }
        }

        private void RebuildVoiceMixerPlayerRows(bool forceRebuild)
        {
            if (_vmPlayerListContent == null || _session == null) return;
            int myId = LocalPlayerId;
            var remoteHumans = (_pub?.Players ?? Array.Empty<RocketPlayerPublicSnapshot>())
                .Where(p => p != null && p.Id != myId && !p.IsBot)
                .OrderBy(p => p.SeatSlot)
                .ToList();

            string sig = string.Join("|", remoteHumans.Select(p => $"{p.Id}:{p.Name}:{p.ZodiacId}"));
            if (!forceRebuild && sig == _vmLastPlayerListSig)
            {
                SyncVoiceMixerRowValues();
                return;
            }
            _vmLastPlayerListSig = sig;
            _vmPlayerRows.Clear();

            for (int i = _vmPlayerListContent.childCount - 1; i >= 0; i--)
            {
                GameObject child = _vmPlayerListContent.GetChild(i).gameObject;
                child.SetActive(false);
                child.transform.SetParent(null, false);
                SafeDestroy(child);
            }

            if (_vmEmptyHintText != null)
                _vmEmptyHintText.gameObject.SetActive(remoteHumans.Count == 0);

            foreach (RocketPlayerPublicSnapshot p in remoteHumans)
            {
                int pid = p.Id;
                GameObject row = new GameObject("VoiceRow_" + pid);
                row.transform.SetParent(_vmPlayerListContent, false);
                RectTransform rrt = row.AddComponent<RectTransform>();
                rrt.sizeDelta = new Vector2(0f, 58f);
                LayoutElement rle = row.AddComponent<LayoutElement>();
                rle.preferredHeight = 58f;
                rle.minHeight = 56f;

                Image rBg = row.AddComponent<Image>();
                UiRoundedStyle.ApplyRounded(rBg, new Color(0.09f, 0.12f, 0.22f, 0.96f), 14);
                UiRoundedStyle.AddBorder(row.transform, new Color(1f, 1f, 1f, 0.14f), 14, 2);

                // Live speaking dot
                GameObject dotGo = new GameObject("SpeakDot");
                dotGo.transform.SetParent(row.transform, false);
                RectTransform drt = dotGo.AddComponent<RectTransform>();
                drt.anchorMin = new Vector2(0.025f, 0.5f); drt.anchorMax = new Vector2(0.025f, 0.5f);
                drt.sizeDelta = new Vector2(16f, 16f);
                Image dotImg = dotGo.AddComponent<Image>();
                dotImg.sprite = UiRoundedStyle.GetCircleSprite();
                dotImg.color = new Color(0.36f, 0.42f, 0.54f, 0.85f);
                dotImg.raycastTarget = false;

                // Player name + Zodiac label
                Text nameTxt = MakeStretchText(row.transform, "PName",
                    $"<b>{p.Name}</b>\n<size=11><color=#9AB4D6>{ZodiacCharacterCatalog.AnimalLabel(p.ZodiacId)}</color></size>", 15,
                    new Vector2(0.048f, 0.08f), new Vector2(0.31f, 0.92f), Color.white, TextAnchor.MiddleLeft);
                nameTxt.resizeTextForBestFit = true; nameTxt.resizeTextMinSize = 11; nameTxt.resizeTextMaxSize = 15;

                // 1-tap Mute/Unmute button
                VoicePlayerRowUi rowUi = new VoicePlayerRowUi { PlayerId = pid, SpeakDot = dotImg };
                Button muteBtn = MakeAnchoredButton(row.transform, "MuteBtn_" + pid, "🔊",
                    new Vector2(0.32f, 0.14f), new Vector2(0.415f, 0.86f), new Color(0.18f, 0.50f, 0.42f), () =>
                    {
                        PlayClick();
                        bool nextMuted = !_session.IsPlayerVoiceMuted(pid);
                        _session.SetPlayerVoiceMuted(pid, nextMuted);
                        SyncVoiceMixerRowValues();
                    }, radius: 10, fontSize: 15);
                rowUi.MuteBtn = muteBtn;
                rowUi.MuteBtnBg = muteBtn.GetComponent<Image>();
                rowUi.MuteBtnText = muteBtn.GetComponentInChildren<Text>();

                // [-] fine step
                MakeAnchoredButton(row.transform, "VolMinus_" + pid, "−",
                    new Vector2(0.425f, 0.16f), new Vector2(0.48f, 0.84f), new Color(0.20f, 0.25f, 0.36f), () =>
                    {
                        PlayClick();
                        float nextV = Mathf.Round((_session.GetPlayerVoiceVolume(pid) - 0.15f) * 20f) / 20f;
                        _session.SetPlayerVoiceVolume(pid, nextV);
                        SyncVoiceMixerRowValues();
                    }, radius: 9, fontSize: 18);

                // Smooth 0%..200% Slider
                float curVol = _session.GetPlayerVoiceVolume(pid);
                Slider sl = MakeRoundedSlider(row.transform, "VolSlider_" + pid,
                    new Vector2(0.492f, 0.22f), new Vector2(0.80f, 0.78f),
                    RocketVoiceCodec.MinPlayerVolume, RocketVoiceCodec.MaxPlayerVolume, curVol,
                    new Color(0.34f, 0.84f, 1f, 1f), val =>
                    {
                        if (_vmSuppressCallbacks) return;
                        _session.SetPlayerVoiceVolume(pid, val);
                        SyncVoiceMixerRowValues();
                    });
                rowUi.VolumeSlider = sl;

                // [+] fine step
                MakeAnchoredButton(row.transform, "VolPlus_" + pid, "+",
                    new Vector2(0.812f, 0.16f), new Vector2(0.867f, 0.84f), new Color(0.20f, 0.25f, 0.36f), () =>
                    {
                        PlayClick();
                        float nextV = Mathf.Round((_session.GetPlayerVoiceVolume(pid) + 0.15f) * 20f) / 20f;
                        _session.SetPlayerVoiceVolume(pid, nextV);
                        SyncVoiceMixerRowValues();
                    }, radius: 9, fontSize: 18);

                // Live percentage readout
                Text valTxt = MakeStretchText(row.transform, "VolPct_" + pid, "100%", 15,
                    new Vector2(0.875f, 0.10f), new Vector2(0.985f, 0.90f), Color.white, TextAnchor.MiddleCenter);
                valTxt.resizeTextForBestFit = true; valTxt.resizeTextMinSize = 11; valTxt.resizeTextMaxSize = 16;
                rowUi.VolumeText = valTxt;

                _vmPlayerRows.Add(rowUi);
            }

            SyncVoiceMixerRowValues();
        }

        private void SyncVoiceMixerRowValues()
        {
            if (_session == null) return;
            _vmSuppressCallbacks = true;
            try
            {
                for (int i = 0; i < _vmPlayerRows.Count; i++)
                {
                    VoicePlayerRowUi r = _vmPlayerRows[i];
                    bool muted = _session.IsPlayerVoiceMuted(r.PlayerId);
                    float vol = _session.GetPlayerVoiceVolume(r.PlayerId);
                    float eff = muted ? 0f : vol;
                    int pct = Mathf.RoundToInt(eff * 100f);

                    if (r.VolumeSlider != null) r.VolumeSlider.value = eff;
                    if (r.MuteBtnBg != null)
                        r.MuteBtnBg.color = (muted || pct == 0) ? new Color(0.58f, 0.18f, 0.22f) : new Color(0.18f, 0.50f, 0.42f);
                    if (r.MuteBtnText != null)
                        r.MuteBtnText.text = (muted || pct == 0) ? "🔇 TẮT" : "🔊 BẬT";
                    if (r.VolumeText != null)
                    {
                        r.VolumeText.text = (muted || pct == 0) ? "TẮT" : $"{pct}%";
                        r.VolumeText.color = (muted || pct == 0) ? new Color(1f, 0.45f, 0.42f)
                            : (pct > 105 ? new Color(0.45f, 0.95f, 1f) : Color.white);
                    }
                }
            }
            finally
            {
                _vmSuppressCallbacks = false;
            }
        }

        private void UpdateVoiceMixerLiveMeters()
        {
            if (_session == null) return;
            if (_vmMicMeterFill != null)
            {
                float lvl = _session.IsMicEnabled ? Mathf.Clamp01(_session.LocalMicLevel) : 0f;
                _vmMicMeterFill.anchorMax = new Vector2(Mathf.Max(0.02f, lvl), 1f);
                if (_vmMicMeterFillImg != null)
                {
                    _vmMicMeterFillImg.color = lvl > 0.78f ? new Color(1f, 0.58f, 0.18f, 1f)
                        : (lvl > 0.42f ? new Color(1f, 0.88f, 0.28f, 1f) : new Color(0.28f, 0.94f, 0.56f, 1f));
                }
            }

            for (int i = 0; i < _vmPlayerRows.Count; i++)
            {
                VoicePlayerRowUi r = _vmPlayerRows[i];
                if (r.SpeakDot == null) continue;
                bool speaking = _session.IsPlayerVoiceSpeaking(r.PlayerId);
                r.SpeakDot.color = speaking ? new Color(0.32f, 0.98f, 0.56f, 1f) : new Color(0.34f, 0.40f, 0.52f, 0.75f);
            }
        }

        private static Slider MakeRoundedSlider(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            float minVal, float maxVal, float defaultVal, Color fillColor, Action<float> onChanged)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin; rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;

            // Invisible touch catcher so mobile thumbs easily grab the slider track!
            Image hitImg = go.AddComponent<Image>();
            hitImg.color = new Color(1f, 1f, 1f, 0.005f);

            // Track background
            GameObject track = new GameObject("Background");
            track.transform.SetParent(go.transform, false);
            RectTransform trt = track.AddComponent<RectTransform>();
            trt.anchorMin = new Vector2(0f, 0.34f); trt.anchorMax = new Vector2(1f, 0.66f);
            trt.offsetMin = Vector2.zero; trt.offsetMax = Vector2.zero;
            Image tImg = track.AddComponent<Image>();
            UiRoundedStyle.ApplyRounded(tImg, new Color(0.14f, 0.18f, 0.28f, 1f), 8);
            tImg.raycastTarget = false;

            // Fill area
            GameObject fillArea = new GameObject("FillArea");
            fillArea.transform.SetParent(go.transform, false);
            RectTransform fart = fillArea.AddComponent<RectTransform>();
            fart.anchorMin = new Vector2(0f, 0.34f); fart.anchorMax = new Vector2(1f, 0.66f);
            fart.offsetMin = Vector2.zero; fart.offsetMax = Vector2.zero;

            GameObject fill = new GameObject("Fill");
            fill.transform.SetParent(fillArea.transform, false);
            RectTransform flrt = fill.AddComponent<RectTransform>();
            flrt.anchorMin = Vector2.zero; flrt.anchorMax = Vector2.one;
            flrt.offsetMin = Vector2.zero; flrt.offsetMax = Vector2.zero;
            Image fImg = fill.AddComponent<Image>();
            UiRoundedStyle.ApplyRounded(fImg, fillColor, 8);
            fImg.raycastTarget = false;

            // Handle slide area + crisp circular thumb
            GameObject handleArea = new GameObject("HandleSlideArea");
            handleArea.transform.SetParent(go.transform, false);
            RectTransform hart = handleArea.AddComponent<RectTransform>();
            hart.anchorMin = Vector2.zero; hart.anchorMax = Vector2.one;
            hart.offsetMin = new Vector2(12f, 0f); hart.offsetMax = new Vector2(-12f, 0f);

            GameObject handle = new GameObject("Handle");
            handle.transform.SetParent(handleArea.transform, false);
            RectTransform hrt = handle.AddComponent<RectTransform>();
            hrt.sizeDelta = new Vector2(26f, 26f);
            Image hImg = handle.AddComponent<Image>();
            hImg.sprite = UiRoundedStyle.GetCircleSprite();
            hImg.color = Color.white;
            UiRoundedStyle.AddBorder(handle.transform, fillColor, 13, 2);

            Slider slider = go.AddComponent<Slider>();
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = minVal;
            slider.maxValue = maxVal;
            slider.wholeNumbers = false;
            slider.fillRect = flrt;
            slider.handleRect = hrt;
            slider.targetGraphic = hImg;
            slider.value = Mathf.Clamp(defaultVal, minVal, maxVal);
            slider.onValueChanged.AddListener(v => onChanged?.Invoke(v));
            return slider;
        }

        // ============================================================
        // 31-CARD ENCYCLOPEDIA & QUICK RULES GUIDE MODAL (? LUẬT)
        // ============================================================
        private void BuildRulesGuideModalUI()
        {
            _rulesModalPanel = MakePanel(_canvas.transform, "RulesGuideModal", new Color(0.02f, 0.03f, 0.08f, 0.86f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            GameObject card = MakeRoundedPanel(_rulesModalPanel.transform, "RulesCard", new Color(0.065f, 0.09f, 0.17f, 0.98f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-530f, -345f), new Vector2(530f, 345f), 26,
                new Color(0.45f, 0.94f, 0.80f, 0.78f));

            Text title = MakeStretchText(card.transform, "RulesTitle", "SỔ TAY LUẬT CHƠI & TỪ ĐIỂN 31 LÁ — BÀI NHÂN PHẨM", 21,
                new Vector2(0.035f, 0.905f), new Vector2(0.84f, 0.985f), new Color(1f, 0.88f, 0.36f), TextAnchor.MiddleLeft);
            title.resizeTextForBestFit = true; title.resizeTextMinSize = 13; title.resizeTextMaxSize = 22;

            MakeAnchoredButton(card.transform, "RulesCloseBtn", "✕ ĐÓNG",
                new Vector2(0.86f, 0.915f), new Vector2(0.97f, 0.978f), new Color(0.46f, 0.18f, 0.22f),
                () => { PlayClick(); _rulesModalPanel.SetActive(false); }, radius: 12, fontSize: 14);

            // 3 Tabs Row
            string[] tabLabels = { "1. LUẬT NHANH & BẪY", "2. 6 COMBO LÁ MÀU", "3. TỪ ĐIỂN 31 LÁ BÀI" };
            _rulesTabs.Clear();
            GameObject[] pages = new GameObject[3];
            for (int ti = 0; ti < 3; ti++)
            {
                int captured = ti;
                float x0 = 0.03f + ti * 0.318f;
                float x1 = x0 + 0.304f;
                Button tb = MakeAnchoredButton(card.transform, "RulesTab_" + ti, tabLabels[ti],
                    new Vector2(x0, 0.825f), new Vector2(x1, 0.895f), new Color(0.14f, 0.18f, 0.28f),
                    () => { PlayClick(); SelectRulesTab(captured); }, radius: 12, fontSize: 14);
                Image tbdr = UiRoundedStyle.AddBorder(tb.transform, new Color(1f, 1f, 1f, 0.20f), 12, 2);

                GameObject pg = MakeRoundedPanel(card.transform, "RulesPage_" + ti, new Color(0.045f, 0.065f, 0.12f, 0.94f),
                    new Vector2(0.03f, 0.04f), new Vector2(0.97f, 0.81f), Vector2.zero, Vector2.zero, 16,
                    new Color(1f, 1f, 1f, 0.12f));
                pages[ti] = pg;
                _rulesTabs.Add((tb, tbdr, pg));
            }

            // TAB 0: Quick Rules & Special Traps
            Text p0 = MakeStretchText(pages[0].transform, "RulesOverviewText",
                "<b><color=#FFD954>MỤC TIÊU:</color></b> Sống sót cuối cùng trên bàn 2–10 người — đừng để ghế tên lửa của bạn phóng lên trời!\n\n" +
                "<b><color=#5AF5C8>LƯỢT CHƠI:</color></b> Đánh bao nhiêu lá chức năng tùy thích, rồi bấm <b>RÚT BÀI</b> (hoặc dùng lá Bỏ Lượt / Tấn Công) để kết thúc lượt.\n\n" +
                "<b><color=#FF7852>NGÒI LỬA & DẦU CHÁY:</color></b>\n" +
                "• Bốc <b>Đốt Lửa</b>: cháy ngòi (2 vòng hoặc 1 vòng theo luật phòng). Dùng <b>Dập Lửa</b> để tắt hoặc để ngòi tự cháy hết -> <b>PHÓNG TÊN LỬA!</b>\n" +
                "• <b>Đổ Dầu + Đốt Lửa</b> = Phóng thẳng lên trời NGAY LẬP TỨC! Tắm Xà Phòng giúp rửa dầu.\n" +
                "• <b>Cháy Lan</b>: người bốc VÀ người kế tiếp cùng bị châm lửa!\n\n" +
                "<b><color=#78C8FF>LÁ BỊ ĐỘNG & PHẢN ỨNG 5 GIÂY:</color></b>\n" +
                "• <b>Dù Cứu Sinh</b>: tự động bung dù khi ghế phóng ngoài Trái Đất -> rơi về bàn an toàn!\n" +
                "• <b>Dừng Thời Gian</b>: bốc Đốt Lửa sẽ đóng băng bí mật cầm trên tay (tối đa 1 lá). Ai bốc/tráo phải lá băng sẽ BÙNG CHÁY ngay!\n" +
                "• <b>Chặn Đòn / Phản Đòn (5s)</b>: chỉ chặn đòn nhắm vào BẠN; Phản Đòn bật ngược đòn về kẻ tấn công (và cũng có thể bị Chặn!).\n" +
                "• <b>Ngủ 8 Tiếng Trong 1 Tiếng</b>: làm mờ toàn bộ bài — phải chạm <b>ĐÁNH MÙ 1 LÁ</b> bất kỳ để tỉnh táo.\n\n" +
                "<b><color=#A6FFB8>ONLINE THÔNG MINH:</color></b> Hẹn giờ lượt tự bốc tránh AFK · Rớt mạng AI đánh hộ sau 15s, nhập lại cùng tên + mã phòng để lấy lại bài!",
                15, new Vector2(0.035f, 0.04f), new Vector2(0.965f, 0.96f), new Color(0.92f, 0.96f, 1f), TextAnchor.UpperLeft);
            p0.fontStyle = FontStyle.Normal;
            p0.resizeTextForBestFit = true; p0.resizeTextMinSize = 11; p0.resizeTextMaxSize = 15;

            // TAB 1: All 6 Color Combos (100% faithful to TryEvaluateColorCombo!)
            Text p1 = MakeStretchText(pages[1].transform, "ColorCombosText",
                "<b><color=#FFD954>LÁ THƯỜNG 4 MÀU (Đỏ · Xanh Dương · Xanh Lá · Vàng):</color></b>\n" +
                "Chạm chọn từ 2 đến 4 lá thường trên tay để bật nút <b>KÍCH HOẠT COMBO</b>!\n\n" +
                "<b><color=#6BF5C8>1. 2 LÁ CÙNG MÀU — SOI CƠ DUYÊN:</color></b>\n" +
                "   Xem và sắp xếp lại thứ tự 3 lá trên cùng của chồng rút bài (như Ông Bụt)!\n\n" +
                "<b><color=#78C8FF>2. 2 LÁ KHÁC MÀU — RÚT TRỘM 1 LÁ:</color></b>\n" +
                "   Chọn 1 đối thủ và rút mù 1 lá ngẫu nhiên từ tay họ.\n\n" +
                "<b><color=#FFB84A>3. 3 LÁ CÙNG MÀU — CÀO 2 LÁ:</color></b>\n" +
                "   Chọn 1 đối thủ và cướp thẳng 2 lá ngẫu nhiên trên tay họ!\n\n" +
                "<b><color=#5AF5A8>4. 3 LÁ KHÁC MÀU — BẢO HỘ TOÀN DIỆN:</color></b>\n" +
                "   Rửa sạch dầu + dập tắt ngòi cháy ngay lập tức & nhận thêm 1 lá <b>Chặn Đòn</b>!\n\n" +
                "<b><color=#FF7852>5. 4 LÁ CÙNG MÀU — THIÊN MỆNH TỨ QUÝ:</color></b>\n" +
                "   Soi toàn bộ bài 1 đối thủ, chọn lấy 1 lá tùy ý + nhận ngay 1 <b>Dù Cứu Sinh</b>!\n\n" +
                "<b><color=#D6A8FF>6. 4 LÁ ĐỦ 4 MÀU — BÃO TỐ TỨ SẮC:</color></b>\n" +
                "   Thổi bay 1 lá ngẫu nhiên khỏi tay MỌI đối thủ còn sống trên bàn!",
                15, new Vector2(0.035f, 0.04f), new Vector2(0.965f, 0.96f), new Color(0.92f, 0.96f, 1f), TextAnchor.UpperLeft);
            p1.fontStyle = FontStyle.Normal;
            p1.resizeTextForBestFit = true; p1.resizeTextMinSize = 11; p1.resizeTextMaxSize = 15;

            // TAB 2: Visual 31-Card Encyclopedia Grid (with real CardArtCatalog artwork!)
            CreateScrollView(pages[2].transform, "EncyclopediaScroll",
                new Vector2(0.015f, 0.02f), new Vector2(0.985f, 0.98f), Vector2.zero, Vector2.zero,
                horizontal: false, vertical: true, out RectTransform encContent);
            GridLayoutGroup encGrid = encContent.gameObject.AddComponent<GridLayoutGroup>();
            encGrid.cellSize = new Vector2(305f, 94f);
            encGrid.spacing = new Vector2(10f, 10f);
            encGrid.padding = new RectOffset(8, 8, 8, 8);
            encGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            encGrid.constraintCount = 3;
            encGrid.childAlignment = TextAnchor.UpperCenter;
            ContentSizeFitter encCsf = encContent.gameObject.AddComponent<ContentSizeFitter>();
            encCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            for (int ci = 0; ci <= 30; ci++)
            {
                RocketCardType ct = (RocketCardType)ci;
                Color accent = RocketCardCatalog.GroupColor(ct, 0);
                GameObject item = new GameObject("EncCard_" + ci);
                item.transform.SetParent(encContent, false);
                item.AddComponent<RectTransform>();
                Image ibg = item.AddComponent<Image>();
                UiRoundedStyle.ApplyRounded(ibg, Color.Lerp(accent, new Color(0.07f, 0.09f, 0.16f), 0.72f), 14);
                UiRoundedStyle.AddBorder(item.transform, new Color(accent.r, accent.g, accent.b, 0.70f), 14, 2);

                GameObject artGo = new GameObject("Art");
                artGo.transform.SetParent(item.transform, false);
                RectTransform artRt = artGo.AddComponent<RectTransform>();
                artRt.anchorMin = new Vector2(0.03f, 0.10f);
                artRt.anchorMax = new Vector2(0.28f, 0.90f);
                artRt.offsetMin = Vector2.zero; artRt.offsetMax = Vector2.zero;
                Image artImg = artGo.AddComponent<Image>();
                artImg.sprite = CardArtCatalog.GetSprite(ct, 0);
                artImg.preserveAspect = true;
                artImg.raycastTarget = false;

                Text cname = MakeStretchText(item.transform, "Name", $"{ci + 1}. {RocketCardCatalog.DisplayName(ct, 0)}", 14,
                    new Vector2(0.30f, 0.56f), new Vector2(0.97f, 0.94f), new Color(1f, 0.92f, 0.52f), TextAnchor.MiddleLeft);
                cname.resizeTextForBestFit = true; cname.resizeTextMinSize = 10; cname.resizeTextMaxSize = 14;

                Text cdesc = MakeStretchText(item.transform, "Desc", RocketCardCatalog.ShortDesc(ct, 0), 12,
                    new Vector2(0.30f, 0.06f), new Vector2(0.97f, 0.56f), new Color(0.90f, 0.95f, 1f), TextAnchor.UpperLeft);
                cdesc.fontStyle = FontStyle.Normal;
                cdesc.resizeTextForBestFit = true; cdesc.resizeTextMinSize = 9; cdesc.resizeTextMaxSize = 12;
            }

            SelectRulesTab(0);
            _rulesModalPanel.SetActive(false);
        }

        public void OpenRulesGuideModal(int tabIndex = 0)
        {
            if (_rulesModalPanel == null) return;
            SelectRulesTab(tabIndex);
            _rulesModalPanel.SetActive(true);
            _rulesModalPanel.transform.SetAsLastSibling();
        }

        public void SelectRulesTab(int tabIndex)
        {
            _rulesActiveTab = Mathf.Clamp(tabIndex, 0, Mathf.Max(0, _rulesTabs.Count - 1));
            for (int i = 0; i < _rulesTabs.Count; i++)
            {
                bool active = i == _rulesActiveTab;
                var item = _rulesTabs[i];
                if (item.page != null) item.page.SetActive(active);
                if (item.btn != null)
                    item.btn.GetComponent<Image>().color = active ? new Color(0.18f, 0.54f, 0.46f) : new Color(0.14f, 0.18f, 0.28f);
                if (item.border != null)
                    item.border.color = active ? new Color(0.55f, 1f, 0.84f, 1f) : new Color(1f, 1f, 1f, 0.16f);
            }
        }

        // ============================================================
        // ROOM RULES TOGGLE BAR (Home / CreateRoomModal / Lobby Host)
        // ============================================================
        private GameObject BuildRuleToggleRow(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            List<(string key, Button btn, Image bg, Text txt)> targetList, bool isLobbyHostControl)
        {
            targetList.Clear();
            GameObject row = new GameObject(name);
            row.transform.SetParent(parent, false);
            RectTransform rt = row.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin; rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            HorizontalLayoutGroup hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f; hlg.childControlWidth = true; hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = true;

            string[] keys = { "fuse", "hell", "quick", "timer" };
            for (int i = 0; i < keys.Length; i++)
            {
                string key = keys[i];
                Button b = MakeLayoutButton(row.transform, "Rule_" + key, key, new Color(0.16f, 0.20f, 0.30f),
                    () => { PlayClick(); ToggleRoomRule(key, fromLobby: isLobbyHostControl); }, radius: 10);
                Text t = b.GetComponentInChildren<Text>();
                if (t != null) { t.resizeTextForBestFit = true; t.resizeTextMinSize = 10; t.resizeTextMaxSize = 13; }
                targetList.Add((key, b, b.GetComponent<Image>(), t));
            }
            RefreshRuleToggleGroup(targetList, _selectedRoomRules);
            return row;
        }

        private void ToggleRoomRule(string key, bool fromLobby)
        {
            RocketRoomRules cur = (fromLobby && _session != null) ? _session.ActiveRoomRules.Clone() : _selectedRoomRules.Clone();
            switch (key)
            {
                case "fuse":
                    cur.StartingFuseTurns = cur.StartingFuseTurns == 1 ? 2 : 1;
                    break;
                case "hell":
                    cur.HellHazardMode = !cur.HellHazardMode;
                    break;
                case "quick":
                    cur.QuickMode = !cur.QuickMode;
                    break;
                case "timer":
                    _offlineTimerExplicitlySet = true;
                    if (cur.TurnTimerSeconds <= 0f) cur.TurnTimerSeconds = 20f;
                    else if (cur.TurnTimerSeconds < 24f) cur.TurnTimerSeconds = 25f;
                    else if (cur.TurnTimerSeconds < 29f) cur.TurnTimerSeconds = 30f;
                    else cur.TurnTimerSeconds = 0f;
                    break;
            }
            _selectedRoomRules = cur.Clone();
            if (fromLobby && _session != null && _session.IsHost)
                _session.SetRoomRules(_selectedRoomRules);
            RefreshAllRuleToggleGroups();
        }

        private void RefreshAllRuleToggleGroups()
        {
            RocketRoomRules r = _selectedRoomRules;
            RefreshRuleToggleGroup(_homeRuleBtns, r);
            RefreshRuleToggleGroup(_createRuleBtns, r);
            if (_session != null && _session.IsHost)
                RefreshRuleToggleGroup(_lobbyRuleBtns, _session.ActiveRoomRules);
        }

        private static void RefreshRuleToggleGroup(List<(string key, Button btn, Image bg, Text txt)> list, RocketRoomRules r)
        {
            if (list == null || r == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                var item = list[i];
                bool on = false;
                string label = "";
                switch (item.key)
                {
                    case "fuse":
                        on = r.EffectiveStartingFuse == 1;
                        label = on ? "NGÒI: 1 VÒNG" : "NGÒI: 2 VÒNG";
                        break;
                    case "hell":
                        on = r.HellHazardMode;
                        label = on ? "ĐỊA NGỤC: x2" : "ĐỊA NGỤC: TẮT";
                        break;
                    case "quick":
                        on = r.QuickMode;
                        label = on ? "TỐC CHIẾN: BẬT" : "TỐC CHIẾN: TẮT";
                        break;
                    case "timer":
                        on = r.TurnTimerSeconds > 0.5f;
                        label = on ? $"HẸN GIỜ: {Mathf.RoundToInt(r.TurnTimerSeconds)}s" : "HẸN GIỜ: TẮT";
                        break;
                }
                if (item.txt != null) item.txt.text = label;
                if (item.bg != null)
                {
                    item.bg.color = item.key == "hell" && on ? new Color(0.76f, 0.22f, 0.16f)
                        : (on ? new Color(0.84f, 0.52f, 0.14f) : new Color(0.15f, 0.19f, 0.29f));
                }
            }
        }

        private void RefreshActionLogText()
        {
            if (_actionLogText == null) return;
            var hist = _pub?.ActionHistory;
            if (hist == null || hist.Length == 0)
            {
                _actionLogText.text = "Chưa có lượt đánh nào...";
                return;
            }
            var lines = new List<string>(hist.Length);
            for (int i = hist.Length - 1; i >= 0; i--)
                lines.Add($"• {hist[i]}");
            _actionLogText.text = string.Join("\n", lines);
        }

        private void UpdateTurnBadgeWithTimer()
        {
            if (_turnBadgeText == null || _pub == null) return;
            if (_pub.TurnTimerLimit > 0.5f && (RocketGamePhase)_pub.Phase == RocketGamePhase.Playing)
            {
                int sec = Mathf.Max(0, Mathf.CeilToInt(_localTurnCountdown));
                bool urgent = sec <= 6;
                string colHex = urgent ? "#FF6B5A" : "#FFE066";
                _turnBadgeText.text = $"{_turnBadgeBaseText}  <color={colHex}>⏱ {sec}s</color>";
                if (_turnBadgeBg != null && urgent)
                    _turnBadgeBg.color = Color.Lerp(_turnBadgeBaseBgColor, new Color(0.46f, 0.10f, 0.12f, 0.96f), 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 10f));
                else if (_turnBadgeBg != null)
                    _turnBadgeBg.color = _turnBadgeBaseBgColor;
            }
            else
            {
                _turnBadgeText.text = _turnBadgeBaseText;
                _turnBadgeText.color = _turnBadgeBaseColor;
                if (_turnBadgeBg != null) _turnBadgeBg.color = _turnBadgeBaseBgColor;
            }
        }

        private void BuildDrawnRevealUI()
        {
            _drawnRevealPanel = MakePanel(_canvas.transform, "DrawnCardRevealOverlay", new Color(0.02f, 0.02f, 0.05f, 0.58f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _drawnRevealBackdrop = _drawnRevealPanel.GetComponent<Image>();
            _drawnRevealBackdrop.raycastTarget = false;

            GameObject card = MakeRoundedPanel(_drawnRevealPanel.transform, "DrawnRevealCard", new Color(0.88f, 0.20f, 0.12f, 0.99f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-160f, -218f), new Vector2(160f, 218f), 24);
            _drawnRevealCardRect = card.GetComponent<RectTransform>();
            _drawnRevealCardBg = card.GetComponent<Image>();
            _drawnRevealCardBg.raycastTarget = false;
            _drawnRevealCardBorder = UiRoundedStyle.AddBorder(card.transform, new Color(1f, 0.88f, 0.25f, 1f), 24, 5);
            _drawnRevealCardBorder.raycastTarget = false;

            // Top warning / reveal pill
            GameObject hdr = MakeRoundedPanel(card.transform, "HeaderPill", new Color(0.10f, 0.03f, 0.03f, 0.88f),
                new Vector2(0.07f, 0.86f), new Vector2(0.93f, 0.955f), Vector2.zero, Vector2.zero, 12);
            _drawnRevealHeaderBg = hdr.GetComponent<Image>();
            _drawnRevealHeaderBg.raycastTarget = false;
            _drawnRevealHeaderText = MakeStretchText(hdr.transform, "HdrTxt", "▲ BẠN VỪA BỐC TRÚNG!", 15,
                new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.96f), new Color(1f, 0.88f, 0.34f), TextAnchor.MiddleCenter);
            _drawnRevealHeaderText.resizeTextForBestFit = true;
            _drawnRevealHeaderText.resizeTextMinSize = 11;
            _drawnRevealHeaderText.resizeTextMaxSize = 16;

            // Bold Card Name
            _drawnRevealTitleText = MakeStretchText(card.transform, "CardTitle", "ĐỐT LỬA", 24,
                new Vector2(0.05f, 0.755f), new Vector2(0.95f, 0.855f), Color.white, TextAnchor.MiddleCenter);
            _drawnRevealTitleText.resizeTextForBestFit = true;
            _drawnRevealTitleText.resizeTextMinSize = 15;
            _drawnRevealTitleText.resizeTextMaxSize = 26;

            // Big Illustrated Square Card Art Frame
            GameObject artFrame = new GameObject("ArtFrame");
            artFrame.transform.SetParent(card.transform, false);
            RectTransform afrt = artFrame.AddComponent<RectTransform>();
            afrt.anchorMin = new Vector2(0.5f, 0.51f);
            afrt.anchorMax = new Vector2(0.5f, 0.51f);
            afrt.sizeDelta = new Vector2(198f, 198f);
            Image afImg = artFrame.AddComponent<Image>();
            UiRoundedStyle.ApplyRounded(afImg, new Color(0f, 0f, 0f, 0.38f), 16);
            afImg.raycastTarget = false;

            GameObject artGo = new GameObject("CardArt");
            artGo.transform.SetParent(artFrame.transform, false);
            RectTransform artRt = artGo.AddComponent<RectTransform>();
            artRt.anchorMin = new Vector2(0.5f, 0.5f);
            artRt.anchorMax = new Vector2(0.5f, 0.5f);
            artRt.sizeDelta = new Vector2(188f, 188f);
            _drawnRevealArtImage = artGo.AddComponent<Image>();
            _drawnRevealArtImage.preserveAspect = true;
            _drawnRevealArtImage.raycastTarget = false;
            UiRoundedStyle.AddBorder(artGo.transform, new Color(1f, 0.94f, 0.72f, 0.72f), 14, 3).raycastTarget = false;

            // Dark Rounded Description & Follow-Up Warning Box
            GameObject descBox = MakeRoundedPanel(card.transform, "DescBox", new Color(0f, 0f, 0f, 0.46f),
                new Vector2(0.06f, 0.045f), new Vector2(0.94f, 0.255f), Vector2.zero, Vector2.zero, 14);
            descBox.GetComponent<Image>().raycastTarget = false;
            _drawnRevealDescText = MakeStretchText(descBox.transform, "DescTxt", "", 14,
                new Vector2(0.05f, 0.06f), new Vector2(0.95f, 0.94f), new Color(1f, 0.96f, 0.88f), TextAnchor.MiddleCenter);
            _drawnRevealDescText.fontStyle = FontStyle.Normal;
            _drawnRevealDescText.resizeTextForBestFit = true;
            _drawnRevealDescText.resizeTextMinSize = 10;
            _drawnRevealDescText.resizeTextMaxSize = 14;

            _drawnRevealPanel.SetActive(false);
        }

        private void BuildDragLayerUI()
        {
            GameObject layerGo = new GameObject("CardDragLayer");
            layerGo.transform.SetParent(_canvas.transform, false);
            _dragLayer = layerGo.AddComponent<RectTransform>();
            _dragLayer.anchorMin = Vector2.zero;
            _dragLayer.anchorMax = Vector2.one;
            _dragLayer.offsetMin = Vector2.zero;
            _dragLayer.offsetMax = Vector2.zero;
        }

        // ============================================================
        // CUSTOM ANIMATED LAUNCH / OPENING SCREEN (Cat Launching Beyond Earth!)
        // ============================================================
        private void BuildLaunchSplashUI()
        {
            _launchSplashPanel = MakePanel(_canvas.transform, "LaunchSplashOverlay", new Color(0.025f, 0.038f, 0.095f, 1f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _launchSplashGroup = _launchSplashPanel.AddComponent<CanvasGroup>();

            // Full-bleed Rocket Cat artwork with EnvelopeParent AspectRatioFitter (zero black bars on PC or 20:9 phones!)
            GameObject artGo = new GameObject("SplashKeyArt");
            artGo.transform.SetParent(_launchSplashPanel.transform, false);
            _launchSplashArtRect = artGo.AddComponent<RectTransform>();
            _launchSplashArtRect.anchorMin = Vector2.zero;
            _launchSplashArtRect.anchorMax = Vector2.one;
            _launchSplashArtRect.offsetMin = Vector2.zero;
            _launchSplashArtRect.offsetMax = Vector2.zero;
            Image artImg = artGo.AddComponent<Image>();
            Sprite splashSp = LoadLaunchSplashSprite();
            if (splashSp != null)
            {
                artImg.sprite = splashSp;
                artImg.color = Color.white;
                AspectRatioFitter arf = artGo.AddComponent<AspectRatioFitter>();
                arf.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                arf.aspectRatio = splashSp.rect.height > 0f ? (splashSp.rect.width / splashSp.rect.height) : (16f / 9f);
            }
            else
            {
                artImg.color = new Color(0.05f, 0.08f, 0.18f, 1f);
            }
            artImg.raycastTarget = false;

            // Subtle dark bottom gradient vignette so loading bar & prompt read crisply over Earth/clouds!
            GameObject botGrad = MakePanel(_launchSplashPanel.transform, "SplashBotGrad", new Color(0.02f, 0.03f, 0.08f, 0.88f),
                new Vector2(0f, 0f), new Vector2(1f, 0.34f), Vector2.zero, Vector2.zero);
            Image bgImg = botGrad.GetComponent<Image>();
            bgImg.sprite = UiRoundedStyle.GetVerticalGradientSprite(solidAtBottom: true);
            bgImg.raycastTarget = false;

            // Safe-area UI overlay (Upper-Left bold game logo + Bottom rocket loading bar)
            GameObject safe = new GameObject("SplashSafe");
            safe.transform.SetParent(_launchSplashPanel.transform, false);
            RectTransform srt = safe.AddComponent<RectTransform>();
            srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one;
            srt.offsetMin = Vector2.zero; srt.offsetMax = Vector2.zero;
            safe.AddComponent<SafeAreaFitter>().Apply();

            // Upper-left cosmic title plaque (positioned cleanly in the starry negative space!)
            GameObject titleBox = MakeRoundedPanel(safe.transform, "SplashTitleCard", new Color(0.03f, 0.05f, 0.13f, 0.68f),
                new Vector2(0.035f, 0.66f), new Vector2(0.45f, 0.93f), Vector2.zero, Vector2.zero, 24,
                new Color(1f, 0.84f, 0.34f, 0.55f));
            titleBox.GetComponent<Image>().raycastTarget = false;

            Text mainTitle = MakeStretchText(titleBox.transform, "MainTitle", "BÀI NHÂN PHẨM", 54,
                new Vector2(0.05f, 0.44f), new Vector2(0.95f, 0.94f), new Color(1f, 0.84f, 0.26f), TextAnchor.MiddleLeft);
            mainTitle.resizeTextForBestFit = true; mainTitle.resizeTextMinSize = 26; mainTitle.resizeTextMaxSize = 58;
            Shadow titleShadow = mainTitle.gameObject.AddComponent<Shadow>();
            titleShadow.effectColor = new Color(0.08f, 0.02f, 0.02f, 0.88f);
            titleShadow.effectDistance = new Vector2(3f, -4f);

            Text subTitle = MakeStretchText(titleBox.transform, "SubTitle", "★ 12 CON GIÁP — ĐẠI CHIẾN NHÂN PHẨM NGOÀI TRÁI ĐẤT", 20,
                new Vector2(0.05f, 0.22f), new Vector2(0.95f, 0.46f), new Color(0.54f, 0.96f, 1f), TextAnchor.MiddleLeft);
            subTitle.resizeTextForBestFit = true; subTitle.resizeTextMinSize = 12; subTitle.resizeTextMaxSize = 22;

            Text verBadge = MakeStretchText(titleBox.transform, "VerBadge",
                $"Phiên bản v{RocketUpdateLogic.CurrentAppVersion}  ·  2–10 Người Chơi  ·  Offline AI · Online & LAN", 14,
                new Vector2(0.05f, 0.04f), new Vector2(0.95f, 0.22f), new Color(0.88f, 0.92f, 0.98f), TextAnchor.MiddleLeft);
            verBadge.fontStyle = FontStyle.Normal;
            verBadge.resizeTextForBestFit = true; verBadge.resizeTextMinSize = 10; verBadge.resizeTextMaxSize = 15;

            // Sleek Rocket Fuel Loading Bar along the bottom!
            GameObject barTrack = MakeRoundedPanel(safe.transform, "SplashBarTrack", new Color(0.04f, 0.06f, 0.14f, 0.90f),
                new Vector2(0.14f, 0.085f), new Vector2(0.86f, 0.125f), Vector2.zero, Vector2.zero, 12,
                new Color(1f, 0.84f, 0.36f, 0.55f));
            barTrack.GetComponent<Image>().raycastTarget = false;

            GameObject barFill = MakeRoundedPanel(barTrack.transform, "SplashBarFill", new Color(1f, 0.54f, 0.16f, 1f),
                new Vector2(0f, 0f), new Vector2(0.04f, 1f), Vector2.zero, Vector2.zero, 12);
            barFill.GetComponent<Image>().raycastTarget = false;
            _launchSplashBarFill = barFill.GetComponent<RectTransform>();

            _launchSplashStatusText = MakeStretchText(safe.transform, "SplashStatus", "Đang chuẩn bị 12 Con Giáp bông xù...", 17,
                new Vector2(0.14f, 0.132f), new Vector2(0.86f, 0.185f), new Color(1f, 0.94f, 0.76f), TextAnchor.MiddleCenter);
            _launchSplashStatusText.resizeTextForBestFit = true; _launchSplashStatusText.resizeTextMinSize = 12; _launchSplashStatusText.resizeTextMaxSize = 18;

            _launchSplashHintText = MakeStretchText(safe.transform, "SplashHint", "Chạm màn hình bất kỳ để vào game ngay →", 14,
                new Vector2(0.20f, 0.025f), new Vector2(0.80f, 0.075f), new Color(0.76f, 0.88f, 1f, 0.88f), TextAnchor.MiddleCenter);
            _launchSplashHintText.fontStyle = FontStyle.Normal;
            _launchSplashHintText.resizeTextForBestFit = true; _launchSplashHintText.resizeTextMinSize = 11; _launchSplashHintText.resizeTextMaxSize = 15;

            // Tap anywhere to skip straight into the Home menu!
            Button skipBtn = _launchSplashPanel.AddComponent<Button>();
            skipBtn.transition = Selectable.Transition.None;
            skipBtn.onClick.AddListener(() => { _launchSplashSkipRequested = true; });

            _launchSplashPanel.SetActive(false);
        }

        private static Sprite LoadLaunchSplashSprite()
        {
            Sprite sp = Resources.Load<Sprite>("Splash/RocketCatLaunchSplash");
            if (sp != null) return sp;
            Texture2D tex = Resources.Load<Texture2D>("Splash/RocketCatLaunchSplash");
            if (tex == null) return null;
            return Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        private IEnumerator PlayLaunchSplashRoutine()
        {
            if (_launchSplashPanel == null)
            {
                OnLaunchSplashComplete();
                yield break;
            }

            _launchSplashSkipRequested = false;
            _launchSplashGroup.alpha = 1f;
            _launchSplashPanel.SetActive(true);
            _launchSplashPanel.transform.SetAsLastSibling();

            if (_audio != null) _audio.Play("twinkle_ping", 0.62f, 1.04f);

            const float totalDur = 2.55f;
            float el = 0f;
            while (el < totalDur)
            {
                if (_launchSplashSkipRequested && el >= 0.35f) break;
                el += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(el / totalDur);
                float ease = 1f - Mathf.Pow(1f - u, 2.2f);

                // Silky cosmic rocket-thrust Ken Burns drift + micro rocket engine rumble!
                if (_launchSplashArtRect != null)
                {
                    float sc = Mathf.Lerp(1.03f, 1.11f, ease);
                    float rumbleX = Mathf.Sin(el * 28f) * 2.2f * (1f - u * 0.4f);
                    float rumbleY = Mathf.Cos(el * 24f) * 1.8f * (1f - u * 0.4f);
                    _launchSplashArtRect.localScale = Vector3.one * sc;
                    _launchSplashArtRect.anchoredPosition = new Vector2(-ease * 16f + rumbleX, -ease * 10f + rumbleY);
                }

                if (_launchSplashBarFill != null)
                {
                    _launchSplashBarFill.anchorMax = new Vector2(Mathf.Clamp(0.06f + ease * 0.94f, 0.06f, 1f), 1f);
                    Color barCol = Color.Lerp(new Color(1f, 0.42f, 0.14f), new Color(1f, 0.84f, 0.24f), ease);
                    _launchSplashBarFill.GetComponent<Image>().color = barCol;
                }

                if (_launchSplashStatusText != null)
                {
                    if (u < 0.36f) _launchSplashStatusText.text = "Đang chuẩn bị 12 Con Giáp bông xù...";
                    else if (u < 0.72f) _launchSplashStatusText.text = "Đang nạp nhiên liệu tên lửa & xào 96 lá bài...";
                    else _launchSplashStatusText.text = "Sẵn sàng cất cánh! Chúc bạn sống sót vui vẻ!";
                }

                if (_launchSplashHintText != null)
                {
                    Color hc = _launchSplashHintText.color;
                    hc.a = 0.55f + Mathf.Abs(Mathf.Sin(el * 3.8f)) * 0.45f;
                    _launchSplashHintText.color = hc;
                }

                yield return null;
            }

            // Silky cross-fade straight into the live 3D Home screen!
            const float fadeDur = 0.42f;
            float fl = 0f;
            while (fl < fadeDur)
            {
                fl += Time.unscaledDeltaTime;
                float fu = Mathf.Clamp01(fl / fadeDur);
                _launchSplashGroup.alpha = 1f - fu;
                if (_launchSplashArtRect != null)
                    _launchSplashArtRect.localScale = Vector3.one * Mathf.Lerp(1.11f, 1.18f, fu);
                yield return null;
            }

            _launchSplashPanel.SetActive(false);
            _launchSplashGroup.alpha = 1f;
            OnLaunchSplashComplete();
        }

        public void ShowLaunchSplashForPreview()
        {
            if (_launchSplashPanel == null) return;
            _launchSplashPanel.SetActive(true);
            _launchSplashPanel.transform.SetAsLastSibling();
            if (_launchSplashGroup != null) _launchSplashGroup.alpha = 1f;
            if (_launchSplashBarFill != null) _launchSplashBarFill.anchorMax = new Vector2(0.74f, 1f);
            if (_launchSplashStatusText != null) _launchSplashStatusText.text = "Đang nạp nhiên liệu tên lửa & xào 96 lá bài...";
        }

        private void BuildChatBubbleLayerUI()
        {
            GameObject layerGo = new GameObject("PlayerChatBubbleLayer");
            layerGo.transform.SetParent(_safeRoot, false);
            _chatBubbleLayer = layerGo.AddComponent<RectTransform>();
            _chatBubbleLayer.anchorMin = Vector2.zero;
            _chatBubbleLayer.anchorMax = Vector2.one;
            _chatBubbleLayer.offsetMin = Vector2.zero;
            _chatBubbleLayer.offsetMax = Vector2.zero;
        }

        private void ClearChatBubbles()
        {
            foreach (var b in _chatBubbles.Values)
                if (b != null && b.Root != null) SafeDestroy(b.Root);
            _chatBubbles.Clear();
        }

        private int ResolveChatSpeakerId(int senderPlayerId, string senderName)
        {
            if (senderPlayerId >= 0) return senderPlayerId;
            if (_pub != null && _pub.Players != null && !string.IsNullOrEmpty(senderName))
            {
                for (int i = 0; i < _pub.Players.Length; i++)
                    if (string.Equals(_pub.Players[i].Name, senderName, StringComparison.OrdinalIgnoreCase))
                        return _pub.Players[i].Id;
            }
            return -1;
        }

        private void ShowPlayerChatBubble(int senderPlayerId, string senderName, int zodiacId, string messageText)
        {
            if (_chatBubbleLayer == null || string.IsNullOrWhiteSpace(messageText)) return;
            int resolvedId = ResolveChatSpeakerId(senderPlayerId, senderName);
            int key = resolvedId >= 0 ? resolvedId : (senderName ?? "chat").GetHashCode();

            if (!_chatBubbles.TryGetValue(key, out PlayerChatBubble bubble) || bubble == null || bubble.Root == null)
            {
                GameObject root = MakeRoundedPanel(_chatBubbleLayer, "ChatBubble_" + key,
                    new Color(0.07f, 0.09f, 0.17f, 0.94f),
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(-148f, -44f), new Vector2(148f, 44f), 18);
                root.GetComponent<Image>().raycastTarget = false;

                CanvasGroup cg = root.AddComponent<CanvasGroup>();
                cg.blocksRaycasts = false;
                cg.interactable = false;

                Image border = UiRoundedStyle.AddBorder(root.transform, ZodiacCharacterCatalog.PedestalAccent(zodiacId), 18, 3);
                border.raycastTarget = false;

                // Small decorative speech-bubble tail diamond at bottom center!
                GameObject tail = new GameObject("Tail");
                tail.transform.SetParent(root.transform, false);
                RectTransform trt = tail.AddComponent<RectTransform>();
                trt.anchorMin = new Vector2(0.5f, 0f);
                trt.anchorMax = new Vector2(0.5f, 0f);
                trt.sizeDelta = new Vector2(16f, 16f);
                trt.anchoredPosition = new Vector2(0f, -2f);
                trt.localRotation = Quaternion.Euler(0f, 0f, 45f);
                Image tImg = tail.AddComponent<Image>();
                tImg.color = new Color(0.07f, 0.09f, 0.17f, 0.94f);
                tImg.raycastTarget = false;

                Text hdr = MakeStretchText(root.transform, "Speaker", "", 13,
                    new Vector2(0.06f, 0.64f), new Vector2(0.94f, 0.95f),
                    ZodiacCharacterCatalog.PedestalAccent(zodiacId), TextAnchor.MiddleLeft);
                hdr.resizeTextForBestFit = true; hdr.resizeTextMinSize = 10; hdr.resizeTextMaxSize = 14;

                Text body = MakeStretchText(root.transform, "Msg", "", 15,
                    new Vector2(0.06f, 0.07f), new Vector2(0.94f, 0.65f),
                    Color.white, TextAnchor.MiddleLeft);
                body.fontStyle = FontStyle.Normal;
                body.resizeTextForBestFit = true; body.resizeTextMinSize = 11; body.resizeTextMaxSize = 16;

                bubble = new PlayerChatBubble
                {
                    Key = key,
                    Root = root,
                    Rect = root.GetComponent<RectTransform>(),
                    Group = cg,
                    Border = border,
                    HeaderText = hdr,
                    BodyText = body
                };
                _chatBubbles[key] = bubble;
            }

            Color accent = Color.Lerp(ZodiacCharacterCatalog.PedestalAccent(zodiacId), Color.white, 0.25f);
            bubble.PlayerId = resolvedId;
            bubble.SenderName = string.IsNullOrWhiteSpace(senderName) ? "Người chơi" : senderName;
            bubble.ZodiacId = zodiacId;
            bubble.Elapsed = 0f;
            bubble.Duration = Mathf.Clamp(3.6f + messageText.Length * 0.045f, 4.2f, 6.8f);
            if (bubble.Border != null) bubble.Border.color = accent;
            if (bubble.HeaderText != null)
            {
                string whoTag = resolvedId == LocalPlayerId ? $"{bubble.SenderName} (Bạn)" : bubble.SenderName;
                bubble.HeaderText.text = $"★ {whoTag}";
                bubble.HeaderText.color = accent;
            }
            if (bubble.BodyText != null)
                bubble.BodyText.text = $"\"{messageText}\"";

            // Auto-size bubble height neatly for short vs longer messages
            float height = messageText.Length > 42 ? 106f : (messageText.Length > 22 ? 90f : 78f);
            float width = Mathf.Clamp(165f + messageText.Length * 4.2f, 220f, 330f);
            bubble.Rect.sizeDelta = new Vector2(width, height);
            bubble.Root.SetActive(true);
            bubble.Root.transform.SetAsLastSibling();
            UpdateChatBubbles(0f);
        }

        private void UpdateChatBubbles(float dt)
        {
            if (_chatBubbles.Count == 0 || _chatBubbleLayer == null) return;

            bool inGame = _gamePanel != null && _gamePanel.activeSelf;
            bool inLobby = _lobbyPanel != null && _lobbyPanel.activeSelf;
            Rect layerRect = _chatBubbleLayer.rect;
            float halfW = layerRect.width * 0.5f;
            float halfH = layerRect.height * 0.5f;

            var expired = new List<int>();
            int fallbackStack = 0;

            foreach (var kv in _chatBubbles)
            {
                PlayerChatBubble b = kv.Value;
                if (b == null || b.Root == null) { expired.Add(kv.Key); continue; }

                b.Elapsed += dt;
                if (b.Elapsed >= b.Duration)
                {
                    SafeDestroy(b.Root);
                    expired.Add(kv.Key);
                    continue;
                }

                if (!inGame && !inLobby)
                {
                    b.Root.SetActive(false);
                    continue;
                }
                b.Root.SetActive(true);

                // Pop-in scale (0.20s) + smooth fade-out alpha (last 0.45s)
                float popU = Mathf.Clamp01(b.Elapsed / 0.20f);
                float popScale = popU < 1f ? (0.35f + 0.65f * (1f - Mathf.Pow(1f - popU, 3f)) + Mathf.Sin(popU * Mathf.PI) * 0.08f) : 1f;
                b.Rect.localScale = Vector3.one * popScale;
                float rem = b.Duration - b.Elapsed;
                b.Group.alpha = rem < 0.45f ? Mathf.Clamp01(rem / 0.45f) : 1f;

                float bw = b.Rect.sizeDelta.x * 0.5f;
                float bh = b.Rect.sizeDelta.y * 0.5f;
                Vector2 targetPos;

                if (inGame && _camera != null && _chairsByPlayerId.TryGetValue(b.PlayerId, out RocketChair3D chair) && chair != null)
                {
                    Vector3 headWorld = chair.transform.position + Vector3.up * 2.18f;
                    Vector3 spCenter = _camera.WorldToScreenPoint(headWorld);

                    if (b.PlayerId == LocalPlayerId && (spCenter.z <= 0.35f || spCenter.y < Screen.height * 0.14f))
                    {
                        // In ChestPov your own chair is right behind the camera -> show cleanly above your hand on the left!
                        targetPos = new Vector2(-halfW + bw + 22f, -halfH + 260f + bh);
                    }
                    else if (spCenter.z > 0.25f)
                    {
                        // Position right beside the player's head (nudged inward toward center so it never gets clipped by edges!)
                        float sideSign = spCenter.x < Screen.width * 0.5f ? 1f : -1f;
                        Vector3 besideWorld = headWorld + _camera.transform.right * (sideSign * 0.85f) + Vector3.up * 0.12f;
                        Vector3 sp = _camera.WorldToScreenPoint(besideWorld);
                        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_chatBubbleLayer, sp, null, out Vector2 lp))
                            targetPos = lp;
                        else
                            targetPos = new Vector2(0f, 120f);
                    }
                    else
                    {
                        // Speaker is currently behind camera -> neat stack in upper-left margin
                        targetPos = new Vector2(-halfW + bw + 20f, halfH - 135f - bh - fallbackStack * 96f);
                        fallbackStack++;
                    }
                }
                else if (inLobby && _lobbySlotsRoot != null && _pub != null && _pub.Players != null)
                {
                    int slotIdx = -1;
                    for (int i = 0; i < _pub.Players.Length; i++)
                        if (_pub.Players[i].Id == b.PlayerId) { slotIdx = i; break; }

                    if (slotIdx >= 0 && slotIdx < _lobbySlotsRoot.childCount)
                    {
                        Transform slotTr = _lobbySlotsRoot.GetChild(slotIdx);
                        Vector2 sp = RectTransformUtility.WorldToScreenPoint(null, slotTr.position);
                        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_chatBubbleLayer, sp, null, out Vector2 lp))
                            targetPos = lp + new Vector2(0f, 68f + bh * 0.5f);
                        else
                            targetPos = new Vector2(0f, 120f);
                    }
                    else
                    {
                        targetPos = new Vector2(-halfW + bw + 20f, halfH - 140f - bh - fallbackStack * 96f);
                        fallbackStack++;
                    }
                }
                else
                {
                    // Eliminated spectator or unmapped sender -> clean stack in upper-left
                    targetPos = new Vector2(-halfW + bw + 20f, halfH - 135f - bh - fallbackStack * 96f);
                    fallbackStack++;
                }

                // Clamp cleanly inside visible SafeArea frame above the bottom hand tray & below top bar!
                float minX = -halfW + bw + 14f;
                float maxX = halfW - bw - 14f;
                float minY = inGame ? (-halfH + 252f + bh) : (-halfH + bh + 20f);
                float maxY = halfH - 86f - bh;
                targetPos.x = Mathf.Clamp(targetPos.x, minX, Mathf.Max(minX, maxX));
                targetPos.y = Mathf.Clamp(targetPos.y, minY, Mathf.Max(minY, maxY));
                b.Rect.anchoredPosition = targetPos;
            }

            for (int i = 0; i < expired.Count; i++)
                _chatBubbles.Remove(expired[i]);
        }

        private void CancelActiveCardDrag()
        {
            if (_activeDragItem != null)
            {
                CardDragReorderItem item = _activeDragItem;
                _activeDragItem = null;
                _isDraggingCard = false;
                _deferredRefreshAfterDrag = false;
                item.ForceCancelDrag();
            }
            else
            {
                _isDraggingCard = false;
                _deferredRefreshAfterDrag = false;
            }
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
            string sizePart;
            if (info.HasSmartPatch)
                sizePart = $"  · ⚡ Vá nhẹ {RocketUpdateLogic.FormatBytes(info.PatchSizeBytes)} (tiết kiệm {info.SavedPercent}%!)";
            else
                sizePart = info.AssetSizeBytes > 0 ? $"  ({RocketUpdateLogic.FormatBytes(info.AssetSizeBytes)})" : "";

            _updateVersionText.text = $"Hiện tại: v{RocketUpdateLogic.CurrentAppVersion}  →  Mới nhất: v{info.NormalizedVersion}{sizePart}";
            _updateNotesText.text = info.ReleaseNotes;
            if (_updateStatusText != null)
            {
                if (info.HasSmartPatch)
                {
                    _updateStatusText.text = UnityEngine.Application.platform == RuntimePlatform.Android
                        ? $"Cập nhật thông minh: chỉ tải {RocketUpdateLogic.FormatBytes(info.PatchSizeBytes)} rồi ghép vào APK hiện có (không cần tải lại cả {RocketUpdateLogic.FormatBytes(info.AssetSizeBytes)})!"
                        : $"Cập nhật thông minh: chỉ tải {RocketUpdateLogic.FormatBytes(info.PatchSizeBytes)} file thay đổi rồi tự khởi động lại (không tải lại cả {RocketUpdateLogic.FormatBytes(info.AssetSizeBytes)})!";
                }
                else
                {
                    _updateStatusText.text = UnityEngine.Application.platform == RuntimePlatform.Android
                        ? "Bấm tải để cài bản APK mới trực tiếp trên điện thoại!"
                        : "Bấm tải để game tự cập nhật & khởi động lại tự động!";
                }
            }
            if (_updateProgressRoot != null) _updateProgressRoot.SetActive(false);
            if (_updateDownloadBtn != null) _updateDownloadBtn.interactable = true;
            if (_updateDownloadBtnText != null)
                _updateDownloadBtnText.text = info.HasSmartPatch
                    ? $"⚡ VÁ NHANH ({RocketUpdateLogic.FormatBytes(info.PatchSizeBytes)})"
                    : "TẢI & CẬP NHẬT NGAY";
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
                Title = "Bài Nhân Phẩm — 12 Con Giáp v2.2.0",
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

            if (_lobbyMaxPlayersControl != null)
            {
                bool isHost = _session != null && _session.IsHost;
                _lobbyMaxPlayersControl.SetActive(isHost);
                if (isHost)
                {
                    if (_lobbyMaxPlayersText != null) _lobbyMaxPlayersText.text = $"TỐI ĐA: {maxSlots}";
                    if (_lobbyMaxMinusBtn != null) _lobbyMaxMinusBtn.interactable = maxSlots > Mathf.Max(RocketChairGameEngine.MinSupportedPlayers, players.Length);
                    if (_lobbyMaxPlusBtn != null) _lobbyMaxPlusBtn.interactable = maxSlots < RocketChairGameEngine.MaxSupportedPlayers;
                }
            }
            if (_lobbyAddBotBtn != null) _lobbyAddBotBtn.gameObject.SetActive(_session != null && _session.CanAddBot);
            if (_lobbyStartBtn != null)
            {
                _lobbyStartBtn.gameObject.SetActive(_session != null && _session.IsHost);
                _lobbyStartBtn.interactable = players.Length >= 2;
            }

            // Sync Lobby Room Rules strip (Host toggles live; Guests see active rule summary!)
            bool hostLobby = _session != null && _session.IsHost;
            if (_lobbyRulesRow != null) _lobbyRulesRow.SetActive(hostLobby);
            if (_lobbyRulesSummaryText != null)
            {
                _lobbyRulesSummaryText.gameObject.SetActive(!hostLobby);
                if (!hostLobby)
                {
                    string fuseS = _pub.RuleFuseTurns == 1 ? "Ngòi 1 vòng" : "Ngòi 2 vòng";
                    string hellS = _pub.RuleHellMode ? " · Địa Ngục x2" : "";
                    string quickS = _pub.RuleQuickMode ? " · Tốc Chiến" : "";
                    string timS = _pub.TurnTimerLimit > 0.5f ? $" · Hẹn giờ {Mathf.RoundToInt(_pub.TurnTimerLimit)}s" : " · Không hẹn giờ";
                    _lobbyRulesSummaryText.text = $"LUẬT PHÒNG: {fuseS}{hellS}{quickS}{timS}";
                }
            }
            if (hostLobby && _session != null)
                RefreshRuleToggleGroup(_lobbyRuleBtns, _session.ActiveRoomRules);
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

        private void RefreshGameplayUI(bool preserveStatusBanner = false)
        {
            if (_pub == null || _pub.Players == null) return;

            int myId = LocalPlayerId;
            RocketPlayerPublicSnapshot me = _pub.Players.FirstOrDefault(p => p.Id == myId);
            RocketPlayerPublicSnapshot cur = _pub.Players.FirstOrDefault(p => p.Id == _pub.CurrentPlayerId);
            UpdateTopInfoText();

            bool myTurn = (RocketGamePhase)_pub.Phase == RocketGamePhase.Playing && _pub.CurrentPlayerId == myId && me != null && !me.IsEliminated;
            bool meShocked = me != null && me.IsShocked;
            bool meBlurred = me != null && me.IsVisionBlurred;
            bool inAttackStack = myTurn && !meShocked && !meBlurred && me.InNormalAttackChain && me.TurnsRemaining > 0;
            bool hasStackCard = inAttackStack && _priv?.Hand != null &&
                _priv.Hand.Any(c => c.Type == RocketCardType.NiemVuiNhanDoi || c.Type == RocketCardType.PhatSungBatNgo);

            if (meBlurred && (!_wasBlurredLastFrame || _blurDisplayOrderIds.Count == 0) && _priv?.Hand != null && _priv.Hand.Length > 0)
            {
                // Scramble display order for this blur episode so slot memory cannot bypass the sleep-blur!
                _blurDisplayOrderIds.Clear();
                foreach (var hc in _priv.Hand) _blurDisplayOrderIds.Add(hc.Id);
                for (int si = _blurDisplayOrderIds.Count - 1; si > 0; si--)
                {
                    int sj = UnityEngine.Random.Range(0, si + 1);
                    int tmp = _blurDisplayOrderIds[si];
                    _blurDisplayOrderIds[si] = _blurDisplayOrderIds[sj];
                    _blurDisplayOrderIds[sj] = tmp;
                }
                _wasBlurredLastFrame = true;
            }
            else if (!meBlurred)
            {
                _blurDisplayOrderIds.Clear();
                _wasBlurredLastFrame = false;
            }

            int myHandCountNow = _priv?.Hand != null ? _priv.Hand.Length : 0;
            if (meShocked && meBlurred)
            {
                _turnBadgeText.text = "⚡ CHÍCH ĐIỆN + 😴 MỜ MẮT! BỐC HOẶC CHẶN!";
                _turnBadgeText.color = new Color(0.70f, 0.90f, 1f);
                if (_turnBadgeBg != null) _turnBadgeBg.color = new Color(0.16f, 0.14f, 0.34f, 0.96f);
            }
            else if (meBlurred)
            {
                _turnBadgeText.text = myTurn
                    ? (myHandCountNow > 0 ? "😴 MỜ MẮT! CHẠM ĐÁNH MÙ 1 LÁ ĐỂ TỈNH!" : "😴 MỜ MẮT (HẾT BÀI) — BẤM RÚT BÀI ĐỂ TỈNH!")
                    : "😴 MẮT ĐANG MỜ (CHỜ TỚI LƯỢT ĐÁNH MÙ 1 LÁ)";
                _turnBadgeText.color = new Color(0.86f, 0.72f, 1f);
                if (_turnBadgeBg != null) _turnBadgeBg.color = new Color(0.24f, 0.12f, 0.36f, 0.96f);
            }
            else if (meShocked)
            {
                _turnBadgeText.text = "⚡ CHÍCH ĐIỆN! BỐC HOẶC CHẶN!";
                _turnBadgeText.color = new Color(0.45f, 0.96f, 1f);
                if (_turnBadgeBg != null) _turnBadgeBg.color = new Color(0.06f, 0.18f, 0.28f, 0.94f);
            }
            else if (inAttackStack)
            {
                string stackHint = hasStackCard ? $" · CỘNG DỒN → {me.TurnsRemaining + 2}!" : "";
                _turnBadgeText.text = $"⚡ BỊ TẤN CÔNG (x{me.TurnsRemaining}){stackHint}";
                _turnBadgeText.color = new Color(1f, 0.88f, 0.32f);
                if (_turnBadgeBg != null) _turnBadgeBg.color = new Color(0.30f, 0.10f, 0.14f, 0.95f);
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

            _turnBadgeBaseText = _turnBadgeText.text;
            _turnBadgeBaseColor = _turnBadgeText.color;
            if (_turnBadgeBg != null) _turnBadgeBaseBgColor = _turnBadgeBg.color;
            UpdateTurnBadgeWithTimer();

            if (_actionLogPanel != null && _actionLogPanel.activeSelf)
                RefreshActionLogText();

            if (!_isBusyAnimating && !preserveStatusBanner) _statusBanner.text = _pub.LastMessage;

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
                        if (p.IsVisionBlurred) st += " <color=#D6A8FF>MỜ</color>";
                        if (p.AiTakeoverActive) st += " <color=#FFE066>[AI HỘ]</color>";
                        else if (p.IsDisconnected) st += " <color=#FF9070>[RỚT]</color>";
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
                        if (p.IsVisionBlurred) st += " <color=#D6A8FF>MỜ MẮT!</color>";
                        if (p.AiTakeoverActive) st += " <color=#FFE066>[AI HỘ]</color>";
                        else if (p.IsDisconnected) st += " <color=#FF9070>[RỚT MẠNG]</color>";
                        string turnStar = p.IsCurrentTurn ? "▶ " : "";
                        pillTxt.text = $"{turnStar}<b>{p.Name}</b> ({ZodiacCharacterCatalog.AnimalLabel(p.ZodiacId)})\n{p.HandCount} lá{st}";
                    }
                }
            }

            // Draw button state
            RocketInteractionKind inter = (RocketInteractionKind)_pub.InteractionKind;
            int myHandCnt = _priv?.Hand != null ? _priv.Hand.Length : 0;
            bool blurBlocksDraw = meBlurred && !meShocked && myHandCnt > 0;
            if (_drawButton != null)
            {
                bool canDraw = myTurn && !blurBlocksDraw && !_isBusyAnimating && _pendingCmdGuardTimer <= 0f && inter == RocketInteractionKind.None;
                _drawButton.interactable = canDraw;
                _drawButton.GetComponent<Image>().color = !canDraw
                    ? new Color(0.24f, 0.25f, 0.30f, 0.78f)
                    : (meShocked ? new Color(0.14f, 0.56f, 0.86f) : new Color(0.90f, 0.34f, 0.16f));
                if (_drawButtonBorder != null)
                    _drawButtonBorder.color = canDraw ? new Color(1f, 0.88f, 0.42f, 0.95f) : new Color(1f, 1f, 1f, 0.12f);
                _drawButtonText.text = blurBlocksDraw
                    ? "<b>😴 MỜ MẮT</b>\n<size=12>(Đánh mù 1 lá trước!)</size>"
                    : (meShocked
                        ? "<b>⚡ BỐC BÀI</b>\n<size=13>(Chích điện 50%)</size>"
                        : (inAttackStack
                            ? $"<b>RÚT BÀI</b>\n<size=13>(Còn {me.TurnsRemaining} lượt bị phạt)</size>"
                            : "<b>RÚT BÀI</b>\n<size=13>(Kết thúc lượt)</size>"));
            }

            // Rebuild local player's hand tray
            RebuildHandCards(myTurn, meShocked, meBlurred, inAttackStack, me != null ? me.TurnsRemaining : 1, inter);

            // Sync all v2.0 interactive popups!
            SyncInteractivePopups(me, inter);
        }

        private void RebuildHandCards(bool myTurn, bool meShocked, bool meBlurred, bool inAttackStack, int turnsRemaining, RocketInteractionKind inter)
        {
            if (_isDraggingCard)
            {
                _deferredRefreshAfterDrag = true;
                return;
            }

            for (int i = _handContent.childCount - 1; i >= 0; i--)
            {
                GameObject oldSlot = _handContent.GetChild(i).gameObject;
                oldSlot.SetActive(false);
                oldSlot.transform.SetParent(null, false);
                SafeDestroy(oldSlot);
            }

            if (_priv == null || _priv.Hand == null || _priv.Hand.Length == 0)
            {
                _handOrderIds.Clear();
                _selectedHandCardId = -1;
                return;
            }

            // Preserve the player's custom drag-and-drop card arrangement across turns & snapshots!
            // While sleep-blurred ("Ngủ 8 tiếng trong 1 tiếng"), use the scrambled display order so players cannot rely on slot memory!
            List<RocketCard> orderedHand = meBlurred
                ? RocketCardOrderHelper.SyncHandOrder(_blurDisplayOrderIds, _priv.Hand)
                : RocketCardOrderHelper.SyncHandOrder(_handOrderIds, _priv.Hand);

            // Clear selection if that card is no longer in hand
            if (_selectedHandCardId >= 0 && !orderedHand.Any(x => x.Id == _selectedHandCardId))
                _selectedHandCardId = -1;

            bool canComboNow = myTurn && !meShocked && !meBlurred && inter == RocketInteractionKind.None &&
                               !_isBusyAnimating && _animQueue.Count == 0 && _pendingCmdGuardTimer <= 0f;
            if (!canComboNow)
                _selectedComboCardIds.Clear();
            else
                _selectedComboCardIds.RemoveAll(id => !orderedHand.Any(x => x.Id == id && x.Type == RocketCardType.LaThuong));

            int colorCardsInHand = orderedHand.Count(x => x.Type == RocketCardType.LaThuong);
            bool hasFrozenFireInHand = orderedHand.Any(x => x.Type == RocketCardType.DotLua);
            bool hasTimeStopInHand = orderedHand.Any(x => x.Type == RocketCardType.DungThoiGian);
            int count = orderedHand.Count;
            const float cardW = 160f;
            const float cardH = 212f;

            for (int i = 0; i < count; i++)
            {
                RocketCard c = orderedHand[i];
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
                        else if (meBlurred)
                            canPlay = true; // While sleep-blurred, ANY card can be blindly played (rescue/passive cards waste with no effect!)
                        else if (cardType == RocketCardType.LaThuong)
                            canPlay = colorCardsInHand >= 2;
                        else if (cardType == RocketCardType.VanCuocHoangKim || cardType == RocketCardType.ThanBip)
                            canPlay = count >= 2; // Must hold >=1 other card to wager or swap!
                        else if (cardType == RocketCardType.GuongNhanBan)
                        {
                            bool hasMirror = _priv != null && _priv.MirrorCopyCardType >= 0;
                            RocketCardType mType = hasMirror ? (RocketCardType)_priv.MirrorCopyCardType : RocketCardType.GuongNhanBan;
                            bool needsExtra = mType == RocketCardType.VanCuocHoangKim || mType == RocketCardType.ThanBip;
                            canPlay = hasMirror && (!needsExtra || count >= 2);
                        }
                        else
                            canPlay = !RocketCardCatalog.IsHazard(cardType) &&
                                      cardType != RocketCardType.DuCuuSinh && cardType != RocketCardType.DungThoiGian &&
                                      cardType != RocketCardType.ChanDon && cardType != RocketCardType.PhanDon;
                    }
                }

                int comboSelIdx = (!meBlurred && cardType == RocketCardType.LaThuong) ? _selectedComboCardIds.IndexOf(cardId) : -1;
                bool isSelected = canPlay && (comboSelIdx >= 0 || _selectedHandCardId == cardId);

                string title;
                string desc;
                Sprite artSprite;
                string stackBadge = null;
                bool stopStyle = false;
                bool isFrozenIceCard = !meBlurred && ((cardType == RocketCardType.DotLua && hasTimeStopInHand) ||
                                                      (cardType == RocketCardType.DungThoiGian && hasFrozenFireInHand));
                if (meBlurred)
                {
                    // TRUE UNREADABLE SLEEP-BLUR MASK: uniform hazy lavender card, blurred foggy art, zero readable title/color/type clues!
                    bg = new Color(0.28f, 0.24f, 0.40f);
                    title = "░░░ ??? ░░░";
                    desc = myTurn && !meShocked && inter == RocketInteractionKind.None
                        ? "Mắt đang mờ tịt...\nChạm đánh mù 1 lá để tỉnh!"
                        : "Mắt đang mờ tịt...\nKhông thể đọc lá bài này!";
                    artSprite = CardArtCatalog.GetBlurredMysterySprite();
                    if (!canPlay)
                        stackBadge = null;
                    else if (inter == RocketInteractionKind.ReactionWindow)
                        stackBadge = "⚡ PHẢN ỨNG NGAY";
                    else if (meShocked)
                        stackBadge = "⚡ THOÁT ĐIỆN";
                    else
                        stackBadge = "😴 ĐÁNH MÙ ĐỂ TỈNH";
                }
                else
                {
                    stopStyle = cardType == RocketCardType.ChanDon && variant == 3;
                    title = stopStyle ? "[ STOP ]" : RocketCardCatalog.DisplayName(cardType, variant);
                    desc = RocketCardCatalog.ShortDesc(cardType, variant);
                    if (cardType == RocketCardType.DotLua && hasTimeStopInHand)
                    {
                        desc = "Đang đóng băng (Bí mật!)\nTráo cho đối thủ sẽ nổ ngay!";
                    }
                    else if (cardType == RocketCardType.DungThoiGian && hasFrozenFireInHand)
                    {
                        desc = "Đang giữ băng lá Đốt Lửa!\nMất lá này sẽ bị đốt lửa ngay!";
                    }
                    else if (cardType == RocketCardType.GuongNhanBan)
                    {
                        desc = (_priv != null && _priv.MirrorCopyCardType >= 0)
                            ? $"Sao chép ngay:\n[{RocketCardCatalog.DisplayName((RocketCardType)_priv.MirrorCopyCardType, _priv.MirrorCopyCardVariant)}]"
                            : "Chờ đối thủ đánh 1 lá\nđể sao chép hiệu quả!";
                    }
                    artSprite = CardArtCatalog.GetSprite(cardType, variant);
                    if (canPlay && cardType == RocketCardType.GuongNhanBan && _priv != null && _priv.MirrorCopyCardType >= 0 && inter == RocketInteractionKind.None)
                    {
                        stackBadge = $"★ CHÉP: {RocketCardCatalog.DisplayName((RocketCardType)_priv.MirrorCopyCardType, _priv.MirrorCopyCardVariant)}";
                    }
                    else if (cardType == RocketCardType.DuCuuSinh && !canPlay)
                    {
                        stackBadge = "🛡 TỰ BUNG KHI PHÓNG";
                    }
                    else if (canPlay && cardType == RocketCardType.LaThuong && inter == RocketInteractionKind.None)
                    {
                        if (comboSelIdx >= 0)
                            stackBadge = $"✓ GHÉP #{comboSelIdx + 1}";
                        else if (_selectedComboCardIds.Count > 0)
                            stackBadge = "+ CHỌN GHÉP";
                        else if (colorCardsInHand >= 2)
                            stackBadge = "★ GHÉP COMBO";
                    }
                    else if (canPlay && inAttackStack && inter == RocketInteractionKind.None)
                    {
                        int stackedCount = turnsRemaining + 2;
                        if (cardType == RocketCardType.NiemVuiNhanDoi)
                            stackBadge = $"⚡ CỘNG DỒN → {stackedCount} LƯỢT!";
                        else if (cardType == RocketCardType.PhatSungBatNgo)
                            stackBadge = $"⚡ CỘNG DỒN → {stackedCount} LÁ!";
                    }
                }

                CardDragReorderItem dragItem = null;
                Button btn = MakeCardButton(_handContent, $"Card_{cardId}", title, desc, artSprite,
                    Vector2.zero, new Vector2(cardW, cardH), bg,
                    isStopCard: stopStyle,
                    onClick: () =>
                    {
                        if (dragItem != null && dragItem.ShouldSuppressClick()) return;
                        OnHandCardClicked(cardId, cardType);
                    },
                    canPlay: canPlay,
                    isSelected: isSelected,
                    highlightBadge: stackBadge,
                    isFrozenIce: isFrozenIceCard,
                    frozenIceLabel: cardType == RocketCardType.DotLua ? "❄ ĐÓNG BĂNG (BÍ MẬT)" : "❄ ĐANG GIỮ BĂNG");
                btn.interactable = canPlay;

                // Enable drag-and-drop reordering on normal cards; skip reorder-drag while sleep-blurred so 1-tap blind play NEVER drops clicks!
                RectTransform slotRt = btn.transform.parent as RectTransform;
                if (!meBlurred && slotRt != null && _dragLayer != null)
                {
                    dragItem = btn.gameObject.AddComponent<CardDragReorderItem>();
                    dragItem.Configure(
                        layoutItem: slotRt,
                        layoutContainer: _handContent,
                        dragLayer: _dragLayer,
                        parentScrollRect: _handScrollRect,
                        requireHoldOrLiftWhenScrollable: true,
                        onDragStarted: () =>
                        {
                            _isDraggingCard = true;
                            _activeDragItem = dragItem;
                            _selectedHandCardId = -1;
                            if (_audio != null && UnityEngine.Application.isPlaying)
                                _audio.Play("ui_click", 0.52f, 1.16f);
                        },
                        onSlotShifted: () =>
                        {
                            RocketHaptics.DragTick();
                            if (_audio != null && UnityEngine.Application.isPlaying)
                                _audio.Play("ui_click", 0.34f, 1.30f);
                        },
                        onDragFinished: (fromIdx, toIdx) =>
                        {
                            _isDraggingCard = false;
                            _activeDragItem = null;
                            bool moved = RocketCardOrderHelper.MoveIndex(meBlurred ? _blurDisplayOrderIds : _handOrderIds, fromIdx, toIdx);
                            if (moved && _audio != null && UnityEngine.Application.isPlaying)
                                _audio.Play("card_draw", 0.50f, 1.18f);
                            bool needRefresh = moved || _deferredRefreshAfterDrag;
                            _deferredRefreshAfterDrag = false;
                            if (needRefresh) RefreshGameplayUI();
                        },
                        onDragCancelled: () =>
                        {
                            _isDraggingCard = false;
                            _activeDragItem = null;
                            if (_deferredRefreshAfterDrag)
                            {
                                _deferredRefreshAfterDrag = false;
                                RefreshGameplayUI();
                            }
                        });
                }
            }
        }

        private void SyncInteractivePopups(RocketPlayerPublicSnapshot me, RocketInteractionKind inter)
        {
            if (_isDraggingCard)
            {
                _deferredRefreshAfterDrag = true;
                return;
            }
            _reactionBanner.SetActive(false);
            if (_attackStackBanner != null) _attackStackBanner.SetActive(false);
            if (_colorComboBanner != null) _colorComboBanner.SetActive(false);
            _firePromptPanel.SetActive(false);
            _choicePopupPanel.SetActive(false);
            if (_goldenBowlPanel != null) _goldenBowlPanel.SetActive(false);
            if (_sleepPovShowcaseRoutine != null) { StopCoroutine(_sleepPovShowcaseRoutine); _sleepPovShowcaseRoutine = null; }
            if (_sleepPovDemoRow != null) _sleepPovDemoRow.SetActive(false);

            bool showSleepOverlay = !_inShowcaseMode && !_isBusyAnimating && _animQueue.Count == 0 &&
                _pub != null && (RocketGamePhase)_pub.Phase == RocketGamePhase.Playing &&
                me != null && !me.IsEliminated && me.IsVisionBlurred;
            if (_sleepBlurOverlay != null)
            {
                if (_sleepBlurOriginalSiblingIndex >= 0 && _canvas != null)
                    _sleepBlurOverlay.transform.SetSiblingIndex(Mathf.Clamp(_sleepBlurOriginalSiblingIndex, 0, _canvas.transform.childCount - 1));
                _sleepBlurOverlay.SetActive(showSleepOverlay);
                CanvasGroup sbCg = _sleepBlurOverlay.GetComponent<CanvasGroup>();
                if (sbCg != null) { sbCg.blocksRaycasts = false; sbCg.interactable = false; }
                if (showSleepOverlay && _sleepBlurBannerObj != null)
                {
                    bool myTurnNow = _pub.CurrentPlayerId == LocalPlayerId;
                    int myHandLen = _priv?.Hand != null ? _priv.Hand.Length : 0;
                    bool hasCenterModal = inter != RocketInteractionKind.None ||
                        (_targetPickerPanel != null && _targetPickerPanel.activeSelf) ||
                        (_voiceMixerPanel != null && _voiceMixerPanel.activeSelf) ||
                        (_rulesModalPanel != null && _rulesModalPanel.activeSelf);
                    _sleepBlurBannerObj.SetActive(!hasCenterModal);
                    if (_sleepBlurBannerText != null)
                    {
                        if (me.IsShocked)
                            _sleepBlurBannerText.text = "⚡ CHÍCH ĐIỆN + 😴 MỜ MẮT — BỐC BÀI HOẶC DÙNG CHẶN / PHẢN ĐÒN!";
                        else if (myTurnNow && myHandLen > 0)
                            _sleepBlurBannerText.text = "😴 NGỦ 8 TIẾNG TRONG 1 TIẾNG! MẮT ĐANG MỜ TỊT — CHẠM ĐÁNH MÙ 1 LÁ BÀI ĐỂ TỈNH TÁO!";
                        else if (myTurnNow)
                            _sleepBlurBannerText.text = "😴 MẮT ĐANG MỜ (HẾT BÀI) — BẤM RÚT BÀI ĐỂ TỈNH TÁO!";
                        else
                            _sleepBlurBannerText.text = "😴 BẠN ĐANG BỊ MỜ MẮT — CHỜ TỚI LƯỢT ĐỂ ĐÁNH MÙ 1 LÁ TỈNH TÁO!";
                    }
                }
            }

            if (_isBusyAnimating || _animQueue.Count > 0 || _pub == null) return;
            int myId = LocalPlayerId;

            if (inter == RocketInteractionKind.None && (RocketGamePhase)_pub.Phase == RocketGamePhase.Playing &&
                _pub.CurrentPlayerId == myId && me != null && !me.IsEliminated && !me.IsShocked && !me.IsVisionBlurred && _priv?.Hand != null)
            {
                if (_colorComboBanner != null && _selectedComboCardIds.Count > 0)
                {
                    var picked = _selectedComboCardIds
                        .Select(id => _priv.Hand.FirstOrDefault(c => c.Id == id))
                        .Where(c => c != null && c.Type == RocketCardType.LaThuong)
                        .ToList();
                    if (picked.Count > 0)
                    {
                        _colorComboBanner.SetActive(true);
                        if (RocketCardCatalog.TryEvaluateColorCombo(picked, out _, out string cTitle, out string cDesc, out _))
                        {
                            _colorComboBannerText.text = $"⚡ COMBO: <b>{cTitle}</b> — {cDesc}";
                            _colorComboBannerText.color = new Color(0.50f, 1f, 0.78f);
                            _colorComboPlayBtn.interactable = true;
                            _colorComboPlayBtn.GetComponent<Image>().color = new Color(0.16f, 0.68f, 0.44f);
                            _colorComboPlayBtnText.text = $"▶ GHÉP {picked.Count} LÁ!";
                        }
                        else if (picked.Count == 1)
                        {
                            _colorComboBannerText.text = $"Đã chọn 1 lá màu ({RocketCardCatalog.DisplayName(picked[0])}) — chọn thêm 1–3 lá màu để ghép Combo!";
                            _colorComboBannerText.color = new Color(1f, 0.90f, 0.42f);
                            _colorComboPlayBtn.interactable = false;
                            _colorComboPlayBtn.GetComponent<Image>().color = new Color(0.24f, 0.26f, 0.34f);
                            _colorComboPlayBtnText.text = "CHỌN THÊM LÁ...";
                        }
                        else
                        {
                            _colorComboBannerText.text = $"Bộ {picked.Count} lá chưa hợp lệ! Hãy ghép 2–4 lá CÙNG MÀU hoặc KHÁC MÀU HOÀN TOÀN.";
                            _colorComboBannerText.color = new Color(1f, 0.56f, 0.42f);
                            _colorComboPlayBtn.interactable = false;
                            _colorComboPlayBtn.GetComponent<Image>().color = new Color(0.24f, 0.26f, 0.34f);
                            _colorComboPlayBtnText.text = "BỘ CHƯA HỢP LỆ";
                        }
                    }
                }

                if (me.InNormalAttackChain && me.TurnsRemaining > 0 && _attackStackBanner != null)
                {
                    RocketCard giftCard = _priv.Hand.FirstOrDefault(c => c.Type == RocketCardType.NiemVuiNhanDoi);
                    RocketCard sniperCard = _priv.Hand.FirstOrDefault(c => c.Type == RocketCardType.PhatSungBatNgo);
                    if (giftCard != null || sniperCard != null)
                    {
                        int nextStack = me.TurnsRemaining + 2;
                        _attackStackBanner.SetActive(true);
                        _attackStackBannerText.text =
                            $"⚡ ĐANG DÍNH TẤN CÔNG ({me.TurnsRemaining} lượt) — CỘNG DỒN LÊN {nextStack} & THOÁT LƯỢT PHẠT!";
                        _stackGiftBtn.gameObject.SetActive(giftCard != null);
                        if (giftCard != null)
                            _stackGiftBtnText.text = $"CỘNG DỒN QUÀ NỔ (→ {nextStack} LƯỢT)";
                        _stackSniperBtn.gameObject.SetActive(sniperCard != null);
                        if (sniperCard != null)
                            _stackSniperBtnText.text = $"CỘNG DỒN BẮN TỈA (→ {nextStack} LÁ)";
                    }
                }
                return;
            }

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
                    int haveChute = _priv?.Hand?.Count(c => c.Type == RocketCardType.DuCuuSinh) ?? 0;
                    int fuseLen = me != null ? me.MaxFuseMemory : 2;
                    bool isSpread = _pub.LastMessage != null && _pub.LastMessage.Contains("CHÁY LAN");
                    string fireTitle = isSpread ? "BẠN RÚT TRÚNG CHÁY LAN! (Người kế cũng bốc cháy!)" : "BẠN RÚT TRÚNG ĐỐT LỬA!";
                    string chuteNote = haveChute > 0
                        ? $"\n<color=#6BF5C8>🛡 Bạn có {haveChute} Dù Cứu Sinh — sẽ TỰ ĐỘNG BUNG DÙ nếu tên lửa phóng!</color>"
                        : "";
                    _firePromptText.text = (fuseLen == 1
                        ? $"{fireTitle}\nNgòi của bạn đã ngắn còn 1 vòng (không reset) — Dập Lửa (có {haveDap}) hay chịu cháy?"
                        : $"{fireTitle}\nDùng Dập Lửa (có {haveDap}) để cứu mình & giấu lại, hoặc chịu Cháy Ngòi {fuseLen} vòng!") + chuteNote;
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

                case RocketInteractionKind.GoldenWagerSelect:
                    ShowGoldenWagerSelectPopup();
                    break;

                case RocketInteractionKind.GoldenWagerGuess:
                    ShowGoldenWagerGuessOverlay();
                    break;

                case RocketInteractionKind.GoldenWagerOpenBowl:
                    ShowGoldenWagerOpenBowlOverlay();
                    break;

                case RocketInteractionKind.TricksterPickOwn:
                    ShowTricksterPickOwnPopup();
                    break;

                case RocketInteractionKind.TricksterPickTarget:
                    ShowTricksterPickTargetPopup(_pub.PendingTargetHandCount);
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
            var rawHand = _priv?.Hand ?? Array.Empty<RocketCard>();
            bool meBlurred = _pub?.Players?.FirstOrDefault(p => p.Id == LocalPlayerId)?.IsVisionBlurred ?? false;
            var hand = meBlurred
                ? RocketCardOrderHelper.SyncHandOrder(_blurDisplayOrderIds, rawHand)
                : rawHand.ToList();
            OpenChoicePopup(
                meBlurred ? "ĂN MÀY (😴 MẮT ĐANG MỜ)!" : "ĂN MÀY — ĐỐI THỦ CHÌA ĐĨA XIN BÀI!",
                meBlurred ? "Mắt bạn đang mờ tịt — chọn mù 1 lá trên tay đặt lên đĩa!" : "Chọn 1 lá từ tay bạn đặt lên đĩa (và tặng họ ngón giữa!)",
                showFooter: false);
            LayoutChoiceCards(hand.Count, (idx, pos, dim) =>
            {
                RocketCard c = hand[idx];
                int cid = c.Id;
                string cTitle = meBlurred ? "░░░ ??? ░░░" : RocketCardCatalog.DisplayName(c);
                string cDesc = meBlurred ? "Mắt đang mờ tịt — chọn mù!" : RocketCardCatalog.ShortDesc(c.Type, c.Variant);
                Sprite cArt = meBlurred ? CardArtCatalog.GetBlurredMysterySprite() : CardArtCatalog.GetSprite(c);
                Color cBg = meBlurred ? new Color(0.28f, 0.24f, 0.40f) : RocketCardCatalog.GroupColor(c.Type, c.Variant);
                MakePopupArtCard(_choicePopupGrid, "Beg_" + cid, null, cTitle, cDesc, cArt, cBg, Color.white, dim,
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

            OpenChoicePopup("TIẾT LỘ CƠ DUYÊN — ÔNG BỤT!", "Kéo thả lá bài qua lại (hoặc chạm để đổi chỗ) — Trái = Rút trước nhất, rồi bấm Xác Nhận!", showFooter: true);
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
                CardDragReorderItem dragItem = null;
                Button btn = MakePopupArtCard(_choicePopupGrid, "ButSlot_" + i,
                    $"VỊ TRÍ #{i + 1}{(i == 0 ? " (ĐỈNH)" : "")}",
                    RocketCardCatalog.DisplayName(c),
                    "<color=#FFE580>⇄ Kéo thả hoặc chạm đổi chỗ</color>",
                    CardArtCatalog.GetSprite(c),
                    RocketCardCatalog.GroupColor(c.Type, c.Variant), Color.white,
                    new Vector2(216f, 224f), () =>
                    {
                        if (dragItem != null && dragItem.ShouldSuppressClick()) return;
                        PlayClick();
                        int next = (slot + 1) % n;
                        int tmp = _butOrderIds[slot];
                        _butOrderIds[slot] = _butOrderIds[next];
                        _butOrderIds[next] = tmp;
                        RenderButOrderCards(cards);
                    });

                RectTransform cardRt = btn.transform as RectTransform;
                if (cardRt != null && _dragLayer != null)
                {
                    dragItem = btn.gameObject.AddComponent<CardDragReorderItem>();
                    dragItem.Configure(
                        layoutItem: cardRt,
                        layoutContainer: _choicePopupGrid,
                        dragLayer: _dragLayer,
                        parentScrollRect: null,
                        requireHoldOrLiftWhenScrollable: false,
                        onDragStarted: () =>
                        {
                            _isDraggingCard = true;
                            _activeDragItem = dragItem;
                            if (_audio != null && UnityEngine.Application.isPlaying)
                                _audio.Play("ui_click", 0.55f, 1.15f);
                        },
                        onSlotShifted: () =>
                        {
                            RocketHaptics.DragTick();
                            if (_audio != null && UnityEngine.Application.isPlaying)
                                _audio.Play("ui_click", 0.40f, 1.26f);
                        },
                        onDragFinished: (fromIdx, toIdx) =>
                        {
                            _isDraggingCard = false;
                            _activeDragItem = null;
                            if (fromIdx != toIdx)
                            {
                                _butOrderIds = RocketCardOrderHelper.MoveIndexArray(_butOrderIds, fromIdx, toIdx);
                                if (_audio != null && UnityEngine.Application.isPlaying)
                                    _audio.Play("card_draw", 0.58f, 1.14f);
                                RenderButOrderCards(cards);
                            }
                            if (_deferredRefreshAfterDrag)
                            {
                                _deferredRefreshAfterDrag = false;
                                RefreshGameplayUI();
                            }
                        },
                        onDragCancelled: () =>
                        {
                            _isDraggingCard = false;
                            _activeDragItem = null;
                            if (_deferredRefreshAfterDrag)
                            {
                                _deferredRefreshAfterDrag = false;
                                RefreshGameplayUI();
                            }
                        });
                }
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

        // ============================================================
        // VÁN CƯỢC HOÀNG KIM — WAGER SELECT, CHẴN/LẺ GUESS & INTERACTIVE "NẶN BÁT"!
        // ============================================================
        private void BuildGoldenBowlUI()
        {
            _goldenBowlPanel = MakeRoundedPanel(_safeRoot, "GoldenBowlPanel", new Color(0.06f, 0.08f, 0.14f, 0.96f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-390f, -268f), new Vector2(390f, 268f), 28,
                new Color(1f, 0.82f, 0.24f, 0.92f));

            _goldenBowlTitle = MakeStretchText(_goldenBowlPanel.transform, "Title", "VÁN CƯỢC HOÀNG KIM", 26,
                new Vector2(0.04f, 0.86f), new Vector2(0.96f, 0.97f), new Color(1f, 0.88f, 0.32f), TextAnchor.MiddleCenter);
            _goldenBowlTitle.resizeTextForBestFit = true; _goldenBowlTitle.resizeTextMinSize = 18; _goldenBowlTitle.resizeTextMaxSize = 28;

            _goldenBowlSubtitle = MakeStretchText(_goldenBowlPanel.transform, "Sub", "", 16,
                new Vector2(0.05f, 0.77f), new Vector2(0.95f, 0.86f), new Color(0.90f, 0.94f, 0.98f), TextAnchor.MiddleCenter);
            _goldenBowlSubtitle.resizeTextForBestFit = true; _goldenBowlSubtitle.resizeTextMinSize = 12; _goldenBowlSubtitle.resizeTextMaxSize = 17;

            // Step 2: CHẴN / LẺ choice buttons (shown while bowl is closed after shaking!)
            _goldenGuessRow = new GameObject("GoldenGuessRow");
            _goldenGuessRow.transform.SetParent(_goldenBowlPanel.transform, false);
            RectTransform grt = _goldenGuessRow.AddComponent<RectTransform>();
            grt.anchorMin = new Vector2(0.06f, 0.10f); grt.anchorMax = new Vector2(0.94f, 0.72f);
            grt.offsetMin = Vector2.zero; grt.offsetMax = Vector2.zero;

            // Decorative closed bowl icon in upper middle of guess view
            GameObject miniBowl = new GameObject("ClosedBowlPreview");
            miniBowl.transform.SetParent(_goldenGuessRow.transform, false);
            RectTransform mbrt = miniBowl.AddComponent<RectTransform>();
            mbrt.anchorMin = new Vector2(0.5f, 0.74f); mbrt.anchorMax = new Vector2(0.5f, 0.74f);
            mbrt.sizeDelta = new Vector2(126f, 126f);
            Image mbImg = miniBowl.AddComponent<Image>();
            mbImg.sprite = UiRoundedStyle.GetCircleSprite();
            mbImg.color = new Color(0.76f, 0.12f, 0.16f, 1f);
            GameObject mbRim = new GameObject("Rim");
            mbRim.transform.SetParent(miniBowl.transform, false);
            RectTransform mrrt = mbRim.AddComponent<RectTransform>();
            mrrt.anchorMin = Vector2.zero; mrrt.anchorMax = Vector2.one;
            mrrt.offsetMin = new Vector2(-6f, -6f); mrrt.offsetMax = new Vector2(6f, 6f);
            mrrt.SetAsFirstSibling();
            Image mrImg = mbRim.AddComponent<Image>();
            mrImg.sprite = UiRoundedStyle.GetCircleSprite();
            mrImg.color = new Color(1f, 0.84f, 0.24f, 1f);
            MakeStretchText(miniBowl.transform, "DiceQ", "? ? ?", 26, Vector2.zero, Vector2.one, new Color(1f, 0.94f, 0.65f), TextAnchor.MiddleCenter);

            MakeAnchoredButton(_goldenGuessRow.transform, "GuessEvenBtn",
                "CHẴN\n<size=14>(Tổng: 4, 6, 8, 10, 12, 14, 16, 18)</size>",
                new Vector2(0.02f, 0.04f), new Vector2(0.48f, 0.46f),
                new Color(0.14f, 0.62f, 0.42f), () => { PlayClick(); _session.RequestGoldenWagerGuess(true); },
                radius: 20, fontSize: 24);

            MakeAnchoredButton(_goldenGuessRow.transform, "GuessOddBtn",
                "LẺ\n<size=14>(Tổng: 3, 5, 7, 9, 11, 13, 15, 17)</size>",
                new Vector2(0.52f, 0.04f), new Vector2(0.98f, 0.46f),
                new Color(0.80f, 0.22f, 0.18f), () => { PlayClick(); _session.RequestGoldenWagerGuess(false); },
                radius: 20, fontSize: 24);

            // Step 3: Interactive "NẶN BÁT" Peek Arena (circular porcelain plate + 3 dice + freely draggable bowl!)
            _goldenPeekArea = new GameObject("GoldenPeekArea");
            _goldenPeekArea.transform.SetParent(_goldenBowlPanel.transform, false);
            RectTransform part = _goldenPeekArea.AddComponent<RectTransform>();
            part.anchorMin = new Vector2(0.04f, 0.04f); part.anchorMax = new Vector2(0.96f, 0.76f);
            part.offsetMin = Vector2.zero; part.offsetMax = Vector2.zero;

            // Plate outer gold rim circle (314x314)
            GameObject plateGold = new GameObject("PlateGoldRim");
            plateGold.transform.SetParent(_goldenPeekArea.transform, false);
            RectTransform pgrt = plateGold.AddComponent<RectTransform>();
            pgrt.anchorMin = new Vector2(0.5f, 0.56f); pgrt.anchorMax = new Vector2(0.5f, 0.56f);
            pgrt.sizeDelta = new Vector2(314f, 314f);
            Image pgImg = plateGold.AddComponent<Image>();
            pgImg.sprite = UiRoundedStyle.GetCircleSprite();
            pgImg.color = new Color(0.96f, 0.78f, 0.20f, 1f);
            pgImg.raycastTarget = false;

            // Plate white porcelain bed (286x286)
            GameObject plateBed = new GameObject("PlatePorcelain");
            plateBed.transform.SetParent(plateGold.transform, false);
            RectTransform pbrt = plateBed.AddComponent<RectTransform>();
            pbrt.anchorMin = new Vector2(0.5f, 0.5f); pbrt.anchorMax = new Vector2(0.5f, 0.5f);
            pbrt.sizeDelta = new Vector2(284f, 284f);
            Image pbImg = plateBed.AddComponent<Image>();
            pbImg.sprite = UiRoundedStyle.GetCircleSprite();
            pbImg.color = new Color(0.97f, 0.95f, 0.89f, 1f);
            pbImg.raycastTarget = false;

            // Container for the 3 live dice inside the plate
            GameObject diceRootGo = new GameObject("DiceRoot");
            diceRootGo.transform.SetParent(plateBed.transform, false);
            _goldenDiceRoot = diceRootGo.AddComponent<RectTransform>();
            _goldenDiceRoot.anchorMin = Vector2.zero; _goldenDiceRoot.anchorMax = Vector2.one;
            _goldenDiceRoot.offsetMin = Vector2.zero; _goldenDiceRoot.offsetMax = Vector2.zero;

            // Drag bounds parent centered on plate!
            GameObject bowlHost = new GameObject("BowlDragHost");
            bowlHost.transform.SetParent(_goldenPeekArea.transform, false);
            RectTransform bhrt = bowlHost.AddComponent<RectTransform>();
            bhrt.anchorMin = new Vector2(0.5f, 0.56f); bhrt.anchorMax = new Vector2(0.5f, 0.56f);
            bhrt.sizeDelta = new Vector2(680f, 360f);

            // Draggable Ornate Crimson-and-Gold Lacquer Bowl (268x268 covering all 3 dice completely!)
            GameObject bowlGo = new GameObject("DraggableBowl");
            bowlGo.transform.SetParent(bowlHost.transform, false);
            RectTransform brt = bowlGo.AddComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.5f, 0.5f); brt.anchorMax = new Vector2(0.5f, 0.5f);
            brt.sizeDelta = new Vector2(268f, 268f);
            Image bowlRimImg = bowlGo.AddComponent<Image>();
            bowlRimImg.sprite = UiRoundedStyle.GetCircleSprite();
            bowlRimImg.color = new Color(1f, 0.82f, 0.22f, 1f);
            bowlRimImg.raycastTarget = true;

            GameObject bowlDome = new GameObject("BowlRedLacquer");
            bowlDome.transform.SetParent(bowlGo.transform, false);
            RectTransform bdrt = bowlDome.AddComponent<RectTransform>();
            bdrt.anchorMin = new Vector2(0.5f, 0.5f); bdrt.anchorMax = new Vector2(0.5f, 0.5f);
            bdrt.sizeDelta = new Vector2(246f, 246f);
            Image bdImg = bowlDome.AddComponent<Image>();
            bdImg.sprite = UiRoundedStyle.GetCircleSprite();
            bdImg.color = new Color(0.74f, 0.11f, 0.15f, 1f);
            bdImg.raycastTarget = false;

            GameObject bowlRing = new GameObject("BowlGoldInnerRing");
            bowlRing.transform.SetParent(bowlDome.transform, false);
            RectTransform birrt = bowlRing.AddComponent<RectTransform>();
            birrt.anchorMin = new Vector2(0.5f, 0.5f); birrt.anchorMax = new Vector2(0.5f, 0.5f);
            birrt.sizeDelta = new Vector2(150f, 150f);
            Image birImg = bowlRing.AddComponent<Image>();
            birImg.sprite = UiRoundedStyle.GetCircleSprite();
            birImg.color = new Color(0.96f, 0.78f, 0.22f, 0.35f);
            birImg.raycastTarget = false;

            GameObject bowlKnob = new GameObject("BowlGoldKnob");
            bowlKnob.transform.SetParent(bowlDome.transform, false);
            RectTransform bkrt = bowlKnob.AddComponent<RectTransform>();
            bkrt.anchorMin = new Vector2(0.5f, 0.5f); bkrt.anchorMax = new Vector2(0.5f, 0.5f);
            bkrt.sizeDelta = new Vector2(82f, 82f);
            Image bkImg = bowlKnob.AddComponent<Image>();
            bkImg.sprite = UiRoundedStyle.GetCircleSprite();
            bkImg.color = new Color(1f, 0.86f, 0.28f, 1f);
            bkImg.raycastTarget = false;

            _goldenBowlLabel = MakeStretchText(bowlDome.transform, "BowlDragLabel", "↕ KÉO MỞ BÁT ⇄\n(Nặn tùy ý!)", 18,
                new Vector2(0.08f, 0.12f), new Vector2(0.92f, 0.42f), new Color(1f, 0.96f, 0.76f), TextAnchor.MiddleCenter);
            _goldenBowlLabel.resizeTextForBestFit = true; _goldenBowlLabel.resizeTextMinSize = 12; _goldenBowlLabel.resizeTextMaxSize = 19;

            _goldenBowlDraggable = bowlGo.AddComponent<DraggableDiceBowl>();

            _goldenPeekHintText = MakeStretchText(_goldenPeekArea.transform, "PeekHint",
                "Giữ & kéo chiếc bát đỏ sang bất kỳ hướng nào để nặn 3 con xúc xắc!", 15,
                new Vector2(0.02f, 0.08f), new Vector2(0.64f, 0.19f), new Color(1f, 0.92f, 0.55f), TextAnchor.MiddleLeft);
            _goldenPeekHintText.resizeTextForBestFit = true; _goldenPeekHintText.resizeTextMinSize = 11; _goldenPeekHintText.resizeTextMaxSize = 16;

            _goldenOpenNowBtn = MakeAnchoredButton(_goldenPeekArea.transform, "OpenNowBtn", "MỞ HẲN BÁT ✓",
                new Vector2(0.66f, 0.05f), new Vector2(0.98f, 0.20f),
                new Color(0.88f, 0.56f, 0.12f), () =>
                {
                    PlayClick();
                    if (_goldenBowlDraggable != null) _goldenBowlDraggable.ForceOpenNow();
                }, radius: 14, fontSize: 16);

            _goldenBowlPanel.SetActive(false);
        }

        private void BuildSleepBlurOverlayUI()
        {
            _sleepBlurOverlay = new GameObject("SleepBlurVisionOverlay");
            _sleepBlurOverlay.transform.SetParent(_canvas.transform, false);
            RectTransform rt = _sleepBlurOverlay.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;

            // Dreamy misty lavender veil across screen (CanvasGroup blocksRaycasts = false so player can ALWAYS tap blind cards!)
            CanvasGroup sbCg = _sleepBlurOverlay.AddComponent<CanvasGroup>();
            sbCg.blocksRaycasts = false;
            sbCg.interactable = false;
            _sleepBlurVeilImg = _sleepBlurOverlay.AddComponent<Image>();
            _sleepBlurVeilImg.color = new Color(0.24f, 0.14f, 0.42f, 0.34f);
            _sleepBlurVeilImg.raycastTarget = false;

            // Heavy drowsy top & bottom eyelid blur gradients (animated smoothly in Update!)
            GameObject topLid = new GameObject("TopEyelidFog");
            topLid.transform.SetParent(_sleepBlurOverlay.transform, false);
            _sleepTopLidRt = topLid.AddComponent<RectTransform>();
            _sleepTopLidRt.anchorMin = new Vector2(0f, 0.68f); _sleepTopLidRt.anchorMax = Vector2.one;
            _sleepTopLidRt.offsetMin = Vector2.zero; _sleepTopLidRt.offsetMax = Vector2.zero;
            Image tlImg = topLid.AddComponent<Image>();
            tlImg.sprite = UiRoundedStyle.GetVerticalGradientSprite(solidAtBottom: false);
            tlImg.color = new Color(0.14f, 0.06f, 0.28f, 0.80f);
            tlImg.raycastTarget = false;

            GameObject botLid = new GameObject("BotEyelidFog");
            botLid.transform.SetParent(_sleepBlurOverlay.transform, false);
            _sleepBotLidRt = botLid.AddComponent<RectTransform>();
            _sleepBotLidRt.anchorMin = Vector2.zero; _sleepBotLidRt.anchorMax = new Vector2(1f, 0.35f);
            _sleepBotLidRt.offsetMin = Vector2.zero; _sleepBotLidRt.offsetMax = Vector2.zero;
            Image blImg = botLid.AddComponent<Image>();
            blImg.sprite = UiRoundedStyle.GetVerticalGradientSprite(solidAtBottom: true);
            blImg.color = new Color(0.18f, 0.10f, 0.36f, 0.56f);
            blImg.raycastTarget = false;

            // Clear drowsy instruction badge floating above the hand tray
            _sleepBlurBannerObj = MakeRoundedPanel(_sleepBlurOverlay.transform, "SleepBlurBanner", new Color(0.18f, 0.08f, 0.34f, 0.94f),
                new Vector2(0.16f, 0.31f), new Vector2(0.84f, 0.39f), Vector2.zero, Vector2.zero, 18,
                new Color(0.78f, 0.56f, 1f, 0.90f));
            _sleepBlurBannerObj.GetComponent<Image>().raycastTarget = false;
            _sleepBlurBannerText = MakeStretchText(_sleepBlurBannerObj.transform, "Txt",
                "😴 NGỦ 8 TIẾNG TRONG 1 TIẾNG! MẮT ĐANG MỜ TỊT — CHẠM ĐÁNH MÙ 1 LÁ BÀI ĐỂ TỈNH TÁO!", 16,
                new Vector2(0.03f, 0.06f), new Vector2(0.97f, 0.94f), new Color(0.94f, 0.86f, 1f), TextAnchor.MiddleCenter);
            _sleepBlurBannerText.resizeTextForBestFit = true; _sleepBlurBannerText.resizeTextMinSize = 11; _sleepBlurBannerText.resizeTextMaxSize = 17;

            // Showcase POV Demo Hand Row (shown ONLY during Showcase #36 victim POV preview!)
            _sleepPovDemoRow = new GameObject("SleepPovDemoRow");
            _sleepPovDemoRow.transform.SetParent(_sleepBlurOverlay.transform, false);
            RectTransform drt = _sleepPovDemoRow.AddComponent<RectTransform>();
            drt.anchorMin = new Vector2(0.12f, 0.03f); drt.anchorMax = new Vector2(0.88f, 0.29f);
            drt.offsetMin = Vector2.zero; drt.offsetMax = Vector2.zero;
            HorizontalLayoutGroup dhlg = _sleepPovDemoRow.AddComponent<HorizontalLayoutGroup>();
            dhlg.spacing = 12f; dhlg.childAlignment = TextAnchor.MiddleCenter;
            dhlg.childControlWidth = false; dhlg.childControlHeight = false;
            dhlg.childForceExpandWidth = false; dhlg.childForceExpandHeight = false;
            _sleepPovDemoRow.SetActive(false);

            _sleepBlurOriginalSiblingIndex = _sleepBlurOverlay.transform.GetSiblingIndex();
            _sleepBlurOverlay.SetActive(false);
        }

        private void ShowTricksterPickOwnPopup()
        {
            var hand = _priv?.Hand ?? Array.Empty<RocketCard>();
            OpenChoicePopup("THẦN BỊP — BƯỚC 1: CHỌN LÁ TRÊN TAY BẠN!",
                "Chọn 1 lá bài từ tay bạn để đem ra tráo đổi lấy 1 lá bôi đen của đối thủ!", showFooter: false);
            LayoutChoiceCards(hand.Length, (idx, pos, dim) =>
            {
                RocketCard c = hand[idx];
                int cid = c.Id;
                MakePopupArtCard(_choicePopupGrid, "TrickOwn_" + cid, "CHỌN ĐỂ TRÁO",
                    RocketCardCatalog.DisplayName(c),
                    RocketCardCatalog.ShortDesc(c.Type, c.Variant),
                    CardArtCatalog.GetSprite(c),
                    RocketCardCatalog.GroupColor(c.Type, c.Variant), Color.white, dim,
                    () => { PlayClick(); _session.RequestTricksterPickOwn(cid); });
            });
        }

        private void ShowTricksterPickTargetPopup(int targetHandCount)
        {
            int count = Mathf.Clamp(targetHandCount, 1, 12);
            OpenChoicePopup("THẦN BỊP — BƯỚC 2: CHỌN 1 LÁ BÔI ĐEN CỦA ĐỐI THỦ!",
                "Nhanh tay chọn bừa 1 lá đang bôi đen của đối thủ để hoán đổi ngay lập tức!", showFooter: false);
            LayoutChoiceCards(count, (idx, pos, dim) =>
            {
                int capturedIdx = idx;
                MakePopupArtCard(_choicePopupGrid, "TrickTgt_" + idx, $"LÁ BÔI ĐEN #{idx + 1}", "? ? ?",
                    "Chạm để TRÁO BÀI!", CardArtCatalog.GetCardBackSprite(),
                    new Color(0.11f, 0.08f, 0.16f), new Color(0.46f, 0.30f, 0.54f, 0.94f), dim,
                    () => { PlayClick(); _session.RequestTricksterPickTarget(capturedIdx); });
            });
        }

        private void ShowGoldenWagerSelectPopup()
        {
            var hand = _priv?.Hand ?? Array.Empty<RocketCard>();
            int sig = hand.Aggregate(23, (h, c) => h * 31 + c.Id);
            if (_lastWagerSelectSig != sig)
            {
                _lastWagerSelectSig = sig;
                _selectedWagerCardIds.Clear();
            }
            else
            {
                _selectedWagerCardIds.RemoveAll(id => !hand.Any(c => c.Id == id));
            }

            OpenChoicePopup("VÁN CƯỢC HOÀNG KIM — CHỌN BÀI ĐẶT CƯỢC!",
                "Chọn ít nhất 1 lá bài trên tay (Đoán trúng nhận x2 lá cược · Đoán sai mất lá cược!)",
                showFooter: true);
            RenderGoldenWagerSelectCards(hand);
        }

        private void RenderGoldenWagerSelectCards(RocketCard[] hand)
        {
            for (int i = _choicePopupGrid.childCount - 1; i >= 0; i--)
                SafeDestroy(_choicePopupGrid.GetChild(i).gameObject);

            LayoutChoiceCards(hand.Length, (idx, pos, dim) =>
            {
                RocketCard c = hand[idx];
                int cid = c.Id;
                bool picked = _selectedWagerCardIds.Contains(cid);
                Color baseCol = RocketCardCatalog.GroupColor(c.Type, c.Variant);
                Color cardCol = picked ? Color.Lerp(baseCol, new Color(1f, 0.82f, 0.18f), 0.35f) : baseCol;
                string topBadge = picked ? "✓ ĐÃ CHỌN CƯỢC" : "CHẠM ĐỂ CƯỢC";
                MakePopupArtCard(_choicePopupGrid, "Wager_" + cid, topBadge,
                    RocketCardCatalog.DisplayName(c),
                    RocketCardCatalog.ShortDesc(c.Type, c.Variant),
                    CardArtCatalog.GetSprite(c),
                    cardCol, Color.white, dim, () =>
                    {
                        PlayClick();
                        if (_selectedWagerCardIds.Contains(cid)) _selectedWagerCardIds.Remove(cid);
                        else _selectedWagerCardIds.Add(cid);
                        RenderGoldenWagerSelectCards(hand);
                    });
            });

            int cnt = _selectedWagerCardIds.Count;
            _choiceConfirmBtn.interactable = cnt >= 1;
            _choiceConfirmBtn.GetComponent<Image>().color = cnt >= 1
                ? new Color(0.88f, 0.56f, 0.10f)
                : new Color(0.24f, 0.26f, 0.34f);
            _choiceConfirmBtnText.text = cnt >= 1
                ? $"ĐẶT CƯỢC {cnt} LÁ & LẮC BÁT!"
                : "CHỌN ÍT NHẤT 1 LÁ CƯỢC...";
            _choiceConfirmBtn.onClick.RemoveAllListeners();
            _choiceConfirmBtn.onClick.AddListener(() =>
            {
                if (_selectedWagerCardIds.Count == 0) return;
                PlayClick();
                int[] wagerCopy = _selectedWagerCardIds.ToArray();
                _selectedWagerCardIds.Clear();
                _lastWagerSelectSig = -1;
                _session.RequestGoldenWagerCards(wagerCopy);
            });
        }

        private void ShowGoldenWagerGuessOverlay()
        {
            if (_goldenBowlPanel == null) return;
            int wagerCnt = _priv != null ? Mathf.Max(1, _priv.WagerCardCount) : 1;
            _goldenBowlPanel.SetActive(true);
            _goldenBowlTitle.text = "VÁN CƯỢC HOÀNG KIM — CHỌN CỬA!";
            _goldenBowlSubtitle.text = $"3 xúc xắc đã lắc xong trong bát (đang cược {wagerCnt} lá) — Tổng là CHẴN hay LẺ?";
            _goldenGuessRow.SetActive(true);
            _goldenPeekArea.SetActive(false);
        }

        private void ShowGoldenWagerOpenBowlOverlay()
        {
            if (_goldenBowlPanel == null || _priv == null || _priv.WagerDice == null || _priv.WagerDice.Length < 3) return;
            int d1 = _priv.WagerDice[0], d2 = _priv.WagerDice[1], d3 = _priv.WagerDice[2];
            bool guessEven = _priv.WagerGuessEven;
            int wagerCnt = Mathf.Max(1, _priv.WagerCardCount);
            int sum = d1 + d2 + d3;
            bool actualEven = (sum % 2) == 0;
            bool won = actualEven == guessEven;

            _goldenBowlPanel.SetActive(true);
            _goldenGuessRow.SetActive(false);
            _goldenPeekArea.SetActive(true);
            _goldenBowlTitle.text = $"TỰ KÉO MỞ BÁT! (Bạn chọn: {(guessEven ? "CHẴN" : "LẺ")})";
            _goldenBowlSubtitle.text = $"Đang cược {wagerCnt} lá — Kéo chiếc bát sang bất kỳ hướng nào để soi từng con xúc xắc!";

            int openSig = d1 * 100 + d2 * 10 + d3 + (guessEven ? 1000 : 2000) + wagerCnt * 10000;
            if (_lastOpenBowlSig != openSig)
            {
                _lastOpenBowlSig = openSig;
                _goldenBowlRevealSent = false;
                Build2DDiceInPlate(d1, d2, d3);
                _goldenOpenNowBtn.interactable = true;
                _goldenPeekHintText.text = "Giữ & kéo chiếc bát đỏ sang bất kỳ hướng nào để nặn 3 con xúc xắc!";
                _goldenBowlDraggable.Configure(
                    boundsParent: _goldenBowlDraggable.transform.parent as RectTransform,
                    maxDragRadius: 245f,
                    openThreshold: 175f,
                    onRevealProgressChanged: prog =>
                    {
                        if (_goldenBowlRevealSent) return;
                        if (prog < 0.15f)
                            _goldenPeekHintText.text = "Giữ & kéo chiếc bát đỏ sang bất kỳ hướng nào để nặn 3 con xúc xắc!";
                        else if (prog < 0.85f)
                            _goldenPeekHintText.text = $"Đang hé bát ({Mathf.RoundToInt(prog * 100)}%)... kéo thêm để mở hẳn hoặc kéo lại!";
                    },
                    onFullyOpened: () =>
                    {
                        if (_goldenBowlRevealSent) return;
                        _goldenBowlRevealSent = true;
                        _goldenOpenNowBtn.interactable = false;
                        string parityStr = actualEven ? "CHẴN" : "LẺ";
                        _goldenPeekHintText.text = won
                            ? $"🎉 {d1} + {d2} + {d3} = {sum} ({parityStr}) — TRÚNG RỒI! NHẬN THÊM +{wagerCnt} LÁ!"
                            : $"💥 {d1} + {d2} + {d3} = {sum} ({parityStr}) — TRẬT RỒI! MẤT {wagerCnt} LÁ CƯỢC!";
                        if (_audio != null && UnityEngine.Application.isPlaying)
                            _audio.Play(won ? "twinkle_ping" : "butt_thud_bich", 0.90f);
                        StartCoroutine(SubmitGoldenRevealAfterPeekRoutine());
                    });
            }
        }

        private IEnumerator SubmitGoldenRevealAfterPeekRoutine()
        {
            yield return new WaitForSeconds(0.85f);
            _lastOpenBowlSig = -1;
            _session.RequestGoldenWagerReveal();
        }

        private void Build2DDiceInPlate(int d1, int d2, int d3)
        {
            for (int i = _goldenDiceRoot.childCount - 1; i >= 0; i--)
                SafeDestroy(_goldenDiceRoot.GetChild(i).gameObject);

            int[] vals = { d1, d2, d3 };
            Vector2[] positions =
            {
                new Vector2(-56f, 44f),
                new Vector2(56f, 38f),
                new Vector2(2f, -54f)
            };
            float[] rots = { -12f, 16f, -6f };

            for (int i = 0; i < 3; i++)
            {
                GameObject dieGo = new GameObject("Die2D_" + i);
                dieGo.transform.SetParent(_goldenDiceRoot, false);
                RectTransform drt = dieGo.AddComponent<RectTransform>();
                drt.anchorMin = new Vector2(0.5f, 0.5f); drt.anchorMax = new Vector2(0.5f, 0.5f);
                drt.sizeDelta = new Vector2(76f, 76f);
                drt.anchoredPosition = positions[i];
                drt.localRotation = Quaternion.Euler(0f, 0f, rots[i]);

                Image bg = dieGo.AddComponent<Image>();
                UiRoundedStyle.ApplyRounded(bg, new Color(0.99f, 0.97f, 0.92f, 1f), 14);
                bg.raycastTarget = false;
                UiRoundedStyle.AddBorder(dieGo.transform, new Color(0.76f, 0.68f, 0.52f, 0.95f), 14, 3);

                int val = Mathf.Clamp(vals[i], 1, 6);
                Color pipCol = (val == 1 || val == 4) ? new Color(0.86f, 0.14f, 0.14f, 1f) : new Color(0.10f, 0.12f, 0.16f, 1f);
                float pipSize = val == 1 ? 22f : 14f;
                Vector2[] pips = Get2DDiePips(val);
                for (int p = 0; p < pips.Length; p++)
                {
                    GameObject pip = new GameObject("Pip_" + p);
                    pip.transform.SetParent(dieGo.transform, false);
                    RectTransform prt = pip.AddComponent<RectTransform>();
                    prt.anchorMin = new Vector2(0.5f, 0.5f); prt.anchorMax = new Vector2(0.5f, 0.5f);
                    prt.sizeDelta = new Vector2(pipSize, pipSize);
                    prt.anchoredPosition = pips[p] * 20f;
                    Image pImg = pip.AddComponent<Image>();
                    pImg.sprite = UiRoundedStyle.GetCircleSprite();
                    pImg.color = pipCol;
                    pImg.raycastTarget = false;
                }
            }
        }

        private static Vector2[] Get2DDiePips(int value)
        {
            switch (value)
            {
                case 1: return new[] { Vector2.zero };
                case 2: return new[] { new Vector2(-1f, 1f), new Vector2(1f, -1f) };
                case 3: return new[] { new Vector2(-1f, 1f), Vector2.zero, new Vector2(1f, -1f) };
                case 4: return new[] { new Vector2(-1f, 1f), new Vector2(1f, 1f), new Vector2(-1f, -1f), new Vector2(1f, -1f) };
                case 5: return new[] { new Vector2(-1f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(-1f, -1f), new Vector2(1f, -1f) };
                default: return new[] { new Vector2(-1f, 1f), new Vector2(1f, 1f), new Vector2(-1f, 0f), new Vector2(1f, 0f), new Vector2(-1f, -1f), new Vector2(1f, -1f) };
            }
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
            if (_createOnlineBtnText != null) _createOnlineBtnText.text = $"TẠO PHÒNG ONLINE\n<size=11>({_selectedPlayerCount} người · Chọn chỗ 2–10)</size>";
            if (_createLanBtnText != null) _createLanBtnText.text = $"TẠO PHÒNG LAN\n<size=11>({_selectedPlayerCount} người · Chọn chỗ 2–10)</size>";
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

            // While sleep-blurred ("Ngủ 8 tiếng trong 1 tiếng"): NEVER reveal card name/type or open TargetPicker!
            // Because every card in hand is completely unreadable ("░░░ ??? ░░░"), 1-tap immediately plays the card
            // (both for normal blind-play to wake up AND for ChanDon/PhanDon escape while also shocked!).
            RocketPlayerPublicSnapshot meCheck = _pub.Players?.FirstOrDefault(p => p.Id == LocalPlayerId);
            bool meBlurredNow = meCheck != null && meCheck.IsVisionBlurred && inter == RocketInteractionKind.None;
            if (meBlurredNow)
            {
                _selectedComboCardIds.Clear();
                _selectedHandCardId = -1;
                SendOptimisticCommand(meCheck.IsShocked
                    ? "⚡ Đang tung lá thoát điện trong lúc mờ mắt..."
                    : "😴 Đang đánh mù 1 lá bài để tỉnh táo...");
                _session.RequestPlayCard(cardId, -1);
                return;
            }

            // Normal color cards (LaThuong) toggle cleanly into multi-select Color Combo tray!
            if (type == RocketCardType.LaThuong)
            {
                _selectedHandCardId = -1;
                if (_selectedComboCardIds.Contains(cardId))
                    _selectedComboCardIds.Remove(cardId);
                else if (_selectedComboCardIds.Count < 4)
                    _selectedComboCardIds.Add(cardId);
                RefreshGameplayUI(preserveStatusBanner: true);
                return;
            }

            _selectedComboCardIds.Clear();

            // Mobile-safe Two-Tap play: 1st tap selects & lifts the card showing full description,
            // 2nd tap on the same card plays it (prevents accidental mis-taps while swiping hand on phone!).
            if (_selectedHandCardId != cardId)
            {
                _selectedHandCardId = cardId;
                RocketCard selCard = _priv?.Hand?.FirstOrDefault(x => x.Id == cardId);
                if (selCard != null && _statusBanner != null)
                {
                    RocketPlayerPublicSnapshot meSnap = _pub.Players?.FirstOrDefault(p => p.Id == LocalPlayerId);
                    bool stackable = meSnap != null && meSnap.InNormalAttackChain && meSnap.TurnsRemaining > 0 &&
                        (selCard.Type == RocketCardType.NiemVuiNhanDoi || selCard.Type == RocketCardType.PhatSungBatNgo);
                    if (selCard.Type == RocketCardType.GuongNhanBan && _priv != null && _priv.MirrorCopyCardType >= 0)
                    {
                        RocketCardType mt = (RocketCardType)_priv.MirrorCopyCardType;
                        string mName = RocketCardCatalog.DisplayName(mt, _priv.MirrorCopyCardVariant);
                        _statusBanner.text = $"<b>GƯƠNG NHÂN BẢN → [{mName}]</b>: {RocketCardCatalog.ShortDesc(mt, _priv.MirrorCopyCardVariant)} — <i>Chạm lần nữa để ĐÁNH!</i>";
                    }
                    else if (stackable)
                    {
                        int total = meSnap.TurnsRemaining + 2;
                        string unit = selCard.Type == RocketCardType.NiemVuiNhanDoi ? $"{total} lượt sang người kế" : $"bắn tỉa {total} lá vào mục tiêu";
                        _statusBanner.text = $"<b>⚡ CỘNG DỒN! {RocketCardCatalog.DisplayName(selCard)}</b>: Dồn thành <b>{unit}</b> & thoát hết lượt phạt — <i>Chạm lần nữa để ĐÁNH!</i>";
                    }
                    else
                    {
                        _statusBanner.text = $"<b>{RocketCardCatalog.DisplayName(selCard)}</b>: {RocketCardCatalog.ShortDesc(selCard.Type, selCard.Variant)} — <i>Chạm lần nữa để ĐÁNH · Kéo thả để đổi chỗ!</i>";
                    }
                }
                RefreshGameplayUI(preserveStatusBanner: true);
                return;
            }

            _selectedHandCardId = -1;

            RocketCardType effectiveTargetCheckType = type;
            if (type == RocketCardType.GuongNhanBan && _priv != null && _priv.MirrorCopyCardType >= 0)
                effectiveTargetCheckType = (RocketCardType)_priv.MirrorCopyCardType;

            if (RocketCardCatalog.NeedsTarget(effectiveTargetCheckType))
            {
                OpenTargetPickerForCard(cardId, effectiveTargetCheckType);
                return;
            }

            SendOptimisticCommand($"⚡ Đang tung [{RocketCardCatalog.DisplayName(type)}]...");
            _session.RequestPlayCard(cardId, -1);
        }

        private void OpenTargetPickerForCard(int cardId, RocketCardType type)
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

            RocketPlayerPublicSnapshot meSnap = _pub.Players?.FirstOrDefault(p => p.Id == myId);
            bool sniperStack = type == RocketCardType.PhatSungBatNgo && meSnap != null && meSnap.InNormalAttackChain && meSnap.TurnsRemaining > 0;
            _pendingTargetCardId = cardId;
            _targetPickerTitle.text = sniperStack
                ? $"⚡ CHỌN MỤC TIÊU BẮN TỈA CỘNG DỒN ({meSnap.TurnsRemaining + 2} LÁ)!"
                : $"CHỌN MỤC TIÊU CHO [{RocketCardCatalog.DisplayName(type).ToUpperInvariant()}]";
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
        }

        private void OnQuickStackGiftClicked()
        {
            PlayClick();
            RocketCard c = _priv?.Hand?.FirstOrDefault(x => x.Type == RocketCardType.NiemVuiNhanDoi);
            if (c == null) return;
            _selectedHandCardId = -1;
            SendOptimisticCommand("⚡ Đang CỘNG DỒN [Niềm vui nhân đôi]...");
            _session.RequestPlayCard(c.Id, -1);
        }

        private void OnPlayColorComboClicked()
        {
            PlayClick();
            if (_pub == null || _priv?.Hand == null || _selectedComboCardIds.Count < 2) return;
            var picked = _selectedComboCardIds
                .Select(id => _priv.Hand.FirstOrDefault(c => c.Id == id))
                .Where(c => c != null && c.Type == RocketCardType.LaThuong)
                .ToList();
            if (!RocketCardCatalog.TryEvaluateColorCombo(picked, out _, out string cTitle, out _, out bool needsTarget))
                return;

            int[] ids = picked.Select(c => c.Id).ToArray();
            if (!needsTarget)
            {
                _selectedComboCardIds.Clear();
                SendOptimisticCommand($"⚡ Đang kích hoạt COMBO [{cTitle}]...");
                _session.RequestPlayColorCombo(ids, -1);
                return;
            }

            int myId = LocalPlayerId;
            var targets = _pub.Players.Where(p => !p.IsEliminated && p.Id != myId).ToList();
            if (targets.Count == 0) return;
            if (targets.Count == 1)
            {
                _selectedComboCardIds.Clear();
                SendOptimisticCommand($"⚡ Đang kích hoạt COMBO [{cTitle}] → {targets[0].Name}...");
                _session.RequestPlayColorCombo(ids, targets[0].Id);
                return;
            }

            _pendingComboTargetCardIds = ids;
            _targetPickerTitle.text = $"CHỌN MỤC TIÊU CHO COMBO [{cTitle}]";
            for (int i = _targetButtonList.childCount - 1; i >= 0; i--)
                SafeDestroy(_targetButtonList.GetChild(i).gameObject);

            for (int i = 0; i < targets.Count; i++)
            {
                RocketPlayerPublicSnapshot t = targets[i];
                int tid = t.Id;
                string tags = $" · {t.HandCount} lá";
                if (t.FuseTurns > 0) tags += $" · NGÒI {t.FuseTurns}";
                if (t.IsOiled) tags += " · DÍNH DẦU";
                Button tb = MakeLayoutButton(_targetButtonList, "CT_" + tid, $"<b>{t.Name}</b> ({ZodiacCharacterCatalog.AnimalLabel(t.ZodiacId)}){tags}",
                    new Color(0.20f, 0.50f, 0.68f),
                    () =>
                    {
                        PlayClick();
                        _targetPickerPanel.SetActive(false);
                        _selectedComboCardIds.Clear();
                        SendOptimisticCommand($"⚡ Đang kích hoạt COMBO [{cTitle}] → {t.Name}...");
                        _session.RequestPlayColorCombo(_pendingComboTargetCardIds, tid);
                    }, radius: 14);
                LayoutElement tle = tb.gameObject.AddComponent<LayoutElement>();
                tle.preferredHeight = 54f;
                tle.minHeight = 52f;
            }
            _targetPickerPanel.SetActive(true);
        }

        private void OnQuickStackSniperClicked()
        {
            PlayClick();
            RocketCard c = _priv?.Hand?.FirstOrDefault(x => x.Type == RocketCardType.PhatSungBatNgo);
            if (c == null || _pub == null) return;
            _selectedHandCardId = -1;
            OpenTargetPickerForCard(c.Id, RocketCardType.PhatSungBatNgo);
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
            _selectedComboCardIds.Clear();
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
            RocketHaptics.LightTap();
            if (_audio != null && UnityEngine.Application.isPlaying) _audio.PlayClick();
        }

        private void HideAllPopups()
        {
            CancelActiveCardDrag();
            if (_reactionBanner != null) _reactionBanner.SetActive(false);
            if (_attackStackBanner != null) _attackStackBanner.SetActive(false);
            if (_colorComboBanner != null) _colorComboBanner.SetActive(false);
            if (_firePromptPanel != null) _firePromptPanel.SetActive(false);
            if (_targetPickerPanel != null) _targetPickerPanel.SetActive(false);
            if (_choicePopupPanel != null) _choicePopupPanel.SetActive(false);
            if (_goldenBowlPanel != null) _goldenBowlPanel.SetActive(false);
            if (_sleepPovShowcaseRoutine != null) { StopCoroutine(_sleepPovShowcaseRoutine); _sleepPovShowcaseRoutine = null; }
            if (_sleepPovDemoRow != null) _sleepPovDemoRow.SetActive(false);
            if (_sleepBlurOverlay != null)
            {
                _sleepBlurOverlay.SetActive(false);
                if (_sleepBlurOriginalSiblingIndex >= 0 && _canvas != null)
                    _sleepBlurOverlay.transform.SetSiblingIndex(Mathf.Clamp(_sleepBlurOriginalSiblingIndex, 0, _canvas.transform.childCount - 1));
            }
            if (_ingameChatPanel != null) _ingameChatPanel.SetActive(false);
            if (_actionLogPanel != null) _actionLogPanel.SetActive(false);
            if (_emoteBarPanel != null) _emoteBarPanel.SetActive(false);
            if (_nameModalPanel != null) _nameModalPanel.SetActive(false);
            if (_createRoomModalPanel != null) _createRoomModalPanel.SetActive(false);
            if (_updateModalPanel != null) _updateModalPanel.SetActive(false);
            if (_micPermModalPanel != null) _micPermModalPanel.SetActive(false);
            HideDrawnRevealOverlay(forceStop: false);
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
            Vector2 pos, Vector2 dim, Color bg, bool isStopCard, Action onClick, bool canPlay = true, bool isSelected = false,
            string highlightBadge = null, bool isFrozenIce = false, string frozenIceLabel = null)
        {
            GameObject slot = new GameObject(name + "_Slot");
            slot.transform.SetParent(parent, false);
            RectTransform srt = slot.AddComponent<RectTransform>();
            srt.sizeDelta = dim;
            LayoutElement le = slot.AddComponent<LayoutElement>();
            le.preferredWidth = dim.x;
            le.preferredHeight = dim.y;

            bool hasHighlight = canPlay && !string.IsNullOrEmpty(highlightBadge);
            GameObject go = new GameObject(name);
            go.transform.SetParent(slot.transform, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            // Selected card lifts (+16px); stackable attack card lifts (+11px); playable cards (+4px); unplayable settle dimmed!
            rt.anchoredPosition = new Vector2(0f, isSelected ? 16f : (hasHighlight ? 11f : (canPlay ? 4f : -4f)));
            if (isSelected) rt.localScale = Vector3.one * 1.05f;

            Color cardCol = canPlay ? bg : Color.Lerp(bg, new Color(0.10f, 0.11f, 0.15f), 0.56f);
            cardCol.a = canPlay ? 0.99f : 0.78f;
            Image cardImg = go.AddComponent<Image>();
            UiRoundedStyle.ApplyRounded(cardImg, cardCol, 18);

            // Crisp luminous border: bright gold when selected, blazing orange-gold when stackable attack, soft gold when playable
            Color borderCol = isSelected
                ? new Color(1f, 0.92f, 0.30f, 1f)
                : (hasHighlight ? new Color(1f, 0.68f, 0.18f, 1f)
                : (canPlay ? new Color(1f, 0.90f, 0.55f, 0.78f) : new Color(1f, 1f, 1f, 0.16f)));
            UiRoundedStyle.AddBorder(go.transform, borderCol, 18, (isSelected || hasHighlight) ? 5 : (canPlay ? 3 : 2));

            Button btn = go.AddComponent<Button>();
            btn.onClick.AddListener(() => onClick?.Invoke());

            // Top confirmation / attack-stack / combo / passive shield badge!
            if (isSelected)
            {
                bool isComboBadge = !string.IsNullOrEmpty(highlightBadge) && highlightBadge.StartsWith("✓");
                string selLabel = isComboBadge ? highlightBadge : "▲ CHẠM LẦN NỮA ĐỂ ĐÁNH!";
                Color tagCol = isComboBadge
                    ? new Color(0.24f, 0.90f, 0.72f, 1f)
                    : new Color(1f, 0.84f, 0.22f, 1f);
                GameObject tag = MakeRoundedPanel(go.transform, "TapAgainTag", tagCol,
                    new Vector2(0.06f, 0.89f), new Vector2(0.94f, 1.04f), Vector2.zero, Vector2.zero, 10);
                tag.GetComponent<Image>().raycastTarget = false;
                Text tagTxt = MakeStretchText(tag.transform, "TagTxt", selLabel, 11,
                    Vector2.zero, Vector2.one, new Color(0.08f, 0.08f, 0.08f), TextAnchor.MiddleCenter);
                tagTxt.resizeTextForBestFit = true; tagTxt.resizeTextMinSize = 9; tagTxt.resizeTextMaxSize = 12;
            }
            else if (hasHighlight)
            {
                GameObject tag = MakeRoundedPanel(go.transform, "StackHintTag", new Color(1f, 0.44f, 0.12f, 1f),
                    new Vector2(0.04f, 0.89f), new Vector2(0.96f, 1.045f), Vector2.zero, Vector2.zero, 10);
                tag.GetComponent<Image>().raycastTarget = false;
                Text tagTxt = MakeStretchText(tag.transform, "TagTxt", highlightBadge, 11,
                    new Vector2(0.03f, 0f), new Vector2(0.97f, 1f), new Color(1f, 0.97f, 0.84f), TextAnchor.MiddleCenter);
                tagTxt.resizeTextForBestFit = true; tagTxt.resizeTextMinSize = 8; tagTxt.resizeTextMaxSize = 11;
            }
            else if (!canPlay && !string.IsNullOrEmpty(highlightBadge))
            {
                GameObject tag = MakeRoundedPanel(go.transform, "PassiveHintTag", new Color(0.14f, 0.54f, 0.48f, 0.96f),
                    new Vector2(0.04f, 0.89f), new Vector2(0.96f, 1.045f), Vector2.zero, Vector2.zero, 10);
                tag.GetComponent<Image>().raycastTarget = false;
                Text tagTxt = MakeStretchText(tag.transform, "TagTxt", highlightBadge, 10,
                    new Vector2(0.03f, 0f), new Vector2(0.97f, 1f), new Color(0.92f, 1f, 0.96f), TextAnchor.MiddleCenter);
                tagTxt.resizeTextForBestFit = true; tagTxt.resizeTextMinSize = 8; tagTxt.resizeTextMaxSize = 10;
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

            // 4. PRIVATE FROST / ICE SHELL OVERLAY (strictly visible ONLY inside local player's hand — rivals never see it!)
            if (isFrozenIce)
            {
                GameObject iceGlaze = MakeRoundedPanel(go.transform, "FrozenIceGlaze", new Color(0.62f, 0.93f, 1f, 0.28f),
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 18);
                iceGlaze.GetComponent<Image>().raycastTarget = false;
                UiRoundedStyle.AddBorder(go.transform, new Color(0.56f, 0.95f, 1f, 0.98f), 18, 5);

                // Frosted crystalline icicle/glint streaks across corners (diagonal crystalline sheen!)
                Vector2[] shardAnchors =
                {
                    new Vector2(0.14f, 0.86f),
                    new Vector2(0.86f, 0.84f),
                    new Vector2(0.16f, 0.16f),
                    new Vector2(0.84f, 0.18f)
                };
                for (int si = 0; si < shardAnchors.Length; si++)
                {
                    GameObject shard = new GameObject("IceShard_" + si);
                    shard.transform.SetParent(go.transform, false);
                    RectTransform sRt = shard.AddComponent<RectTransform>();
                    sRt.anchorMin = shardAnchors[si]; sRt.anchorMax = shardAnchors[si];
                    sRt.sizeDelta = new Vector2(28f, 10f);
                    sRt.localRotation = Quaternion.Euler(0f, 0f, si % 2 == 0 ? 38f : -38f);
                    Image sImg = shard.AddComponent<Image>();
                    UiRoundedStyle.ApplyRounded(sImg, new Color(0.86f, 0.98f, 1f, 0.72f), 6);
                    sImg.raycastTarget = false;
                }

                // Private icy frost badge on top edge
                GameObject frostTag = MakeRoundedPanel(go.transform, "FrozenIceTag", new Color(0.18f, 0.72f, 0.92f, 0.96f),
                    new Vector2(0.04f, 0.895f), new Vector2(0.96f, 1.045f), Vector2.zero, Vector2.zero, 10);
                frostTag.GetComponent<Image>().raycastTarget = false;
                Text fTxt = MakeStretchText(frostTag.transform, "FrostTxt", string.IsNullOrEmpty(frozenIceLabel) ? "❄ ĐÓNG BĂNG" : frozenIceLabel, 11,
                    new Vector2(0.03f, 0f), new Vector2(0.97f, 1f), new Color(0.96f, 0.99f, 1f), TextAnchor.MiddleCenter);
                fTxt.resizeTextForBestFit = true; fTxt.resizeTextMinSize = 8; fTxt.resizeTextMaxSize = 11;
            }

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
                _session.EmoteReceived -= OnEmoteReceived;
                _session.VoiceChanged -= OnVoiceChanged;
                _session.VoiceSpeakingChanged -= OnVoiceSpeakingChanged;
                _session.VoiceSettingsChanged -= OnVoiceSettingsChanged;
                _session.MicPermissionRequired -= OnMicPermissionRequired;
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
