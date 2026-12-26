using System;
using System.Collections.Generic;
using TikTokBattleChaos.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>Runtime-built interface for the Exploding Kittens room game.</summary>
    public sealed class ExplodingKittensGame : MonoBehaviour
    {
        private static readonly Dictionary<string, Sprite> ArtCache = new Dictionary<string, Sprite>();
        private static readonly Dictionary<string, AudioClip> SoundCache = new Dictionary<string, AudioClip>();
        private static readonly Color Background = new Color(0.055f, 0.045f, 0.075f);
        private static readonly Color PanelColor = new Color(0.12f, 0.10f, 0.16f, 0.97f);
        private static readonly Color Accent = new Color(1f, 0.76f, 0.30f);
        private static readonly Color Mint = new Color(0.45f, 0.91f, 0.72f);

        private CatOnlineSession _session;
        private ExplodingKittens3DView _threeDView;
        private Canvas _canvas;
        private GameObject _homePanel;
        private GameObject _lobbyPanel;
        private GameObject _gamePanel;
        private GameObject _guidePanel;
        private GameObject _chatPanel;
        private GameObject _defusePanel;
        private GameObject _peekPanel;
        private GameObject _drawChoicePanel;
        private InputField _nameInput;
        private InputField _joinCodeInput;
        private InputField _chatInput;
        private Text _homeStatus;
        private Text _lobbyCode;
        private Text _lobbyStatus;
        private Text _gameCode;
        private Text _connectionStatus;
        private Text _turnStatus;
        private Text _lastAction;
        private Text _defuseCountText;
        private Text _drawPileText;
        private Text _winnerText;
        private Text _discardCardText;
        private Text _peekText;
        private Text _drawChoiceHintText;
        private Text _chatTranscript;
        private Text _micButtonText;
        private Text _soundButtonText;
        private Text _voiceStatus;
        private ScrollRect _chatScroll;
        private Button _startGameButton;
        private Button _addAiButton;
        private Button _drawButton;
        private Button _comboButton;
        private Button _defuseButton;
        private Button _micButton;
        private Button _soundButton;
        private RectTransform _handContent;
        private RectTransform _lobbyPlayerGrid;
        private Image _discardCardBackground;
        private Image _discardCardArt;
        private Image _micIcon;
        private AudioSource _audioSource;
        private bool _soundEnabled = true;
        private bool _lastMicEnabled;
        private bool _drawChoiceSubmitting;

        private CatGameSnapshot _snapshot;
        private ExplodingKittensCard[] _hand = Array.Empty<ExplodingKittensCard>();
        private ExplodingKittensCard[] _peekedCards = Array.Empty<ExplodingKittensCard>();
        private ExplodingKittensCard[] _drawChoices = Array.Empty<ExplodingKittensCard>();
        private int _defuseCount;
        private int _selectedCharacterId;
        private readonly List<Button> _handButtons = new List<Button>();
        private readonly List<Button> _drawChoiceButtons = new List<Button>();
        private readonly List<int> _selectedColorCardIds = new List<int>();
        private readonly List<Button> _characterButtons = new List<Button>();
        private readonly List<string> _chatLines = new List<string>();

        private void Start()
        {
            _session = GetComponent<CatOnlineSession>();
            if (_session == null) _session = gameObject.AddComponent<CatOnlineSession>();
            _session.SnapshotReceived += HandleSnapshot;
            _session.HandReceived += HandleHand;
            _session.StatusChanged += HandleStatus;
            _session.ChatReceived += HandleChat;
            _session.VoiceStateChanged += HandleVoiceState;

            PrepareAudio();
            PrepareInputModule();
            BuildInterface();
            _threeDView = gameObject.AddComponent<ExplodingKittens3DView>();
            _threeDView.Initialize();
            ShowHome();
        }

        private void OnDestroy()
        {
            if (_session == null) return;
            _session.SnapshotReceived -= HandleSnapshot;
            _session.HandReceived -= HandleHand;
            _session.StatusChanged -= HandleStatus;
            _session.ChatReceived -= HandleChat;
            _session.VoiceStateChanged -= HandleVoiceState;
        }

        private void PrepareInputModule()
        {
            EventSystem eventSystem = EventSystem.current;
            if (eventSystem == null)
            {
                GameObject eventSystemObject = new GameObject("EventSystem");
                eventSystem = eventSystemObject.AddComponent<EventSystem>();
            }
            InputSystemUIInputModule inputModule = eventSystem.GetComponent<InputSystemUIInputModule>();
            if (inputModule == null) inputModule = eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
            BaseInputModule[] modules = eventSystem.GetComponents<BaseInputModule>();
            for (int i = 0; i < modules.Length; i++) if (modules[i] != inputModule) modules[i].enabled = false;
        }

        private void BuildInterface()
        {
            GameObject canvasObject = new GameObject("CatGameCanvas");
            _canvas = canvasObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600f, 900f);
            scaler.matchWidthOrHeight = 0.55f;
            canvasObject.AddComponent<GraphicRaycaster>();

            _homePanel = CreatePanel("Home", Background);
            BuildHome();
            _lobbyPanel = CreatePanel("Lobby", Background);
            BuildLobby();
            _gamePanel = CreatePanel("Game", Background);
            BuildGame();
            BuildGuide();
        }

        private void BuildHome()
        {
            CreateText(_homePanel.transform, "Title", "MÈO NỔ", 76, new Vector2(0f, 321f), new Vector2(800f, 92f), Accent, TextAnchor.MiddleCenter);
            CreateText(_homePanel.transform, "Subtitle", "BỐC BÀI · NÉ BOM · SỐNG SÓT", 23, new Vector2(0f, 261f), new Vector2(800f, 42f), Color.white, TextAnchor.MiddleCenter);
            CreateText(_homePanel.transform, "Tagline", "Trên tay có thể là vận may... hoặc một quả bom.", 20, new Vector2(0f, 217f), new Vector2(900f, 42f), Mint, TextAnchor.MiddleCenter);

            CreateText(_homePanel.transform, "NameLabel", "TÊN CỦA BẠN", 16, new Vector2(0f, 163f), new Vector2(320f, 28f), Accent, TextAnchor.MiddleCenter);
            _nameInput = CreateInputField(_homePanel.transform, "NameInput", "Tên người chơi", new Vector2(0f, 124f), new Vector2(400f, 50f));
            CreateText(_homePanel.transform, "CharacterLabel", "CHỌN NHÂN VẬT MÈO", 16, new Vector2(0f, 74f), new Vector2(500f, 28f), Accent, TextAnchor.MiddleCenter);

            _characterButtons.Clear();
            for (int i = 0; i < CatCharacterCatalog.Count; i++)
            {
                int characterId = i;
                Button button = CreateButton(_homePanel.transform, "Character_" + i, CatCharacterCatalog.Name(i),
                    new Vector2(-437.5f + i * 175f, 1f), new Vector2(155f, 116f),
                    i == _selectedCharacterId ? new Color(0.43f, 0.27f, 0.16f) : PanelColor,
                    () => SelectCharacter(characterId));
                Text caption = button.GetComponentInChildren<Text>();
                caption.fontSize = 14;
                caption.resizeTextForBestFit = true;
                caption.resizeTextMinSize = 11;
                caption.resizeTextMaxSize = 15;
                caption.rectTransform.anchorMin = new Vector2(0f, 0f);
                caption.rectTransform.anchorMax = new Vector2(1f, 0f);
                caption.rectTransform.pivot = new Vector2(0.5f, 0f);
                caption.rectTransform.anchoredPosition = new Vector2(0f, 6f);
                caption.rectTransform.sizeDelta = new Vector2(-8f, 24f);
                CreateArtImage(button.transform, "Portrait", CharacterArt(characterId),
                    new Vector2(0f, 25f), new Vector2(78f, 78f));
                _characterButtons.Add(button);
            }
            CreateText(_homePanel.transform, "CharacterDescription", CatCharacterCatalog.Description(_selectedCharacterId), 15,
                new Vector2(0f, -67f), new Vector2(700f, 28f), new Color(0.81f, 0.79f, 0.87f), TextAnchor.MiddleCenter);

            CreateButton(_homePanel.transform, "CreateRoom", "TẠO PHÒNG", new Vector2(-251f, -124f), new Vector2(220f, 58f), new Color(0.28f, 0.57f, 0.38f), () =>
            {
                _session.CreateRoom(GetPlayerName(), _selectedCharacterId);
                ShowLobby();
            });
            _joinCodeInput = CreateInputField(_homePanel.transform, "JoinCode", "MÃ PHÒNG", new Vector2(0f, -124f), new Vector2(250f, 50f));
            _joinCodeInput.characterLimit = 10;
            CreateButton(_homePanel.transform, "JoinRoom", "VÀO PHÒNG", new Vector2(251f, -124f), new Vector2(220f, 58f), new Color(0.29f, 0.38f, 0.68f), () =>
            {
                if (string.IsNullOrWhiteSpace(_joinCodeInput.text))
                {
                    HandleStatus("Nhập mã phòng trước khi tham gia.");
                    return;
                }
                _session.JoinRoom(GetPlayerName(), _joinCodeInput.text, _selectedCharacterId);
                ShowLobby();
            });

            _homeStatus = CreateText(_homePanel.transform, "Status", "Tạo phòng với bạn bè hoặc luyện tập ngoại tuyến với AI.", 16,
                new Vector2(0f, -177f), new Vector2(960f, 38f), new Color(0.88f, 0.83f, 0.70f), TextAnchor.MiddleCenter);
            CreateButton(_homePanel.transform, "PlayWithAI", "CHƠI VỚI 3 AI", new Vector2(-132f, -223f), new Vector2(235f, 52f), new Color(0.77f, 0.33f, 0.22f), () =>
            {
                if (!_session.StartPracticeWithAI(GetPlayerName(), 3, _selectedCharacterId)) HandleStatus("Không thể bắt đầu. Hãy rời phòng hiện tại trước.");
            });
            CreateButton(_homePanel.transform, "OpenGuide", "CÁCH CHƠI", new Vector2(132f, -223f), new Vector2(205f, 52f), new Color(0.25f, 0.21f, 0.33f), ShowGuide);

            GameObject rules = CreatePanelChild(_homePanel.transform, "RuleCard", PanelColor,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(1100f, 136f), new Vector2(0f, -326f));
            CreateText(rules.transform, "RulesTitle", "MỤC TIÊU: ĐỪNG RÚT TRÚNG MÈO NỔ", 18, new Vector2(0f, 42f), new Vector2(1040f, 30f), Accent, TextAnchor.MiddleCenter);
            CreateText(rules.transform, "RulesBody", "Mỗi người bắt đầu với 5 lá hành động và 1 Gỡ Bom. Trong lượt, dùng tùy ý bài hành động rồi bốc 1 lá để kết thúc lượt.\nRút Mèo Nổ: dùng Gỡ Bom để giấu mèo lại trong chồng bài; hết Gỡ Bom thì bị loại. Mèo cuối cùng còn sống sẽ thắng.",
                14, new Vector2(0f, -18f), new Vector2(1030f, 76f), Color.white, TextAnchor.MiddleCenter);
        }

        private void BuildLobby()
        {
            CreateText(_lobbyPanel.transform, "LobbyTitle", "BÀN MÈO NỔ", 48, new Vector2(0f, 322f), new Vector2(700f, 72f), Accent, TextAnchor.MiddleCenter);
            CreateText(_lobbyPanel.transform, "RoomCodeLabel", "MÃ PHÒNG · GỬI CHO BẠN BÈ", 16, new Vector2(0f, 240f), new Vector2(700f, 35f), Mint, TextAnchor.MiddleCenter);
            _lobbyCode = CreateText(_lobbyPanel.transform, "RoomCode", "ĐANG KẾT NỐI...", 38, new Vector2(0f, 192f), new Vector2(700f, 70f), Color.white, TextAnchor.MiddleCenter);
            GameObject playerTray = CreatePanelChild(_lobbyPanel.transform, "PlayerTray", new Color(0f, 0f, 0f, 0f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(1080f, 290f), new Vector2(0f, -15f));
            _lobbyPlayerGrid = playerTray.GetComponent<RectTransform>();
            _lobbyStatus = CreateText(_lobbyPanel.transform, "LobbyStatus", "Đang chờ người chơi...", 17, new Vector2(0f, -170f), new Vector2(900f, 46f), new Color(0.8f, 0.86f, 0.82f), TextAnchor.MiddleCenter);
            CreateButton(_lobbyPanel.transform, "CopyRoomCode", "SAO CHÉP MÃ", new Vector2(-177f, 130f), new Vector2(170f, 42f), new Color(0.25f, 0.21f, 0.33f), () =>
            {
                if (!string.IsNullOrEmpty(_session.JoinCode))
                {
                    GUIUtility.systemCopyBuffer = _session.JoinCode;
                    HandleStatus("Đã sao chép mã phòng.");
                }
            });
            CreateButton(_lobbyPanel.transform, "OpenGuide", "CÁCH CHƠI", new Vector2(177f, 130f), new Vector2(170f, 42f), new Color(0.25f, 0.21f, 0.33f), ShowGuide);
            _startGameButton = CreateButton(_lobbyPanel.transform, "StartGame", "BẮT ĐẦU VÁN", new Vector2(-115f, -260f), new Vector2(275f, 68f), new Color(0.28f, 0.57f, 0.38f), () => _session.StartGame());
            _startGameButton.gameObject.SetActive(false);
            _addAiButton = CreateButton(_lobbyPanel.transform, "AddAI", "THÊM AI", new Vector2(192f, -260f), new Vector2(185f, 58f), new Color(0.29f, 0.38f, 0.68f), () =>
            {
                if (!_session.AddAIBotToRoom()) HandleStatus("Không thể thêm AI. Bàn tối đa 4 người.");
            });
            _addAiButton.gameObject.SetActive(false);
            CreateButton(_lobbyPanel.transform, "LeaveLobby", "RỜI PHÒNG", new Vector2(0f, -345f), new Vector2(220f, 54f), new Color(0.38f, 0.22f, 0.27f), () =>
            {
                _session.LeaveRoom();
                ShowHome();
            });
        }

        private void BuildGame()
        {
            GameObject topBar = CreatePanelChild(_gamePanel.transform, "TopBar", new Color(0.035f, 0.028f, 0.050f, 0.97f),
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 74f), Vector2.zero);
            _gameCode = CreateText(topBar.transform, "Room", "MÈO NỔ", 18, new Vector2(-595f, -37f), new Vector2(350f, 48f), Accent, TextAnchor.MiddleLeft);
            _connectionStatus = CreateText(topBar.transform, "Connection", "ĐANG KẾT NỐI", 15, new Vector2(-110f, -37f), new Vector2(560f, 44f), Mint, TextAnchor.MiddleCenter);
            _soundButton = CreateButton(topBar.transform, "SoundToggle", "ÂM: BẬT",
                new Vector2(238f, -37f), new Vector2(112f, 42f), new Color(0.24f, 0.20f, 0.31f), ToggleSound);
            _soundButtonText = _soundButton.GetComponentInChildren<Text>();
            _micButton = CreateButton(topBar.transform, "Microphone", "MIC TẮT", new Vector2(390f, -37f), new Vector2(142f, 42f), new Color(0.24f, 0.20f, 0.31f), () => _session.ToggleMicrophone());
            _micButtonText = _micButton.GetComponentInChildren<Text>();
            _micIcon = CreateArtImage(_micButton.transform, "MicIcon", "ui_mic_off",
                new Vector2(-48f, 0f), new Vector2(27f, 27f));
            _micButtonText.rectTransform.offsetMin = new Vector2(42f, 4f);
            _micButtonText.rectTransform.offsetMax = new Vector2(-4f, -4f);
            CreateButton(topBar.transform, "OpenGuide", "LUẬT CHƠI", new Vector2(545f, -37f), new Vector2(130f, 42f), new Color(0.24f, 0.20f, 0.31f), ShowGuide);
            CreateButton(topBar.transform, "LeaveGame", "RỜI VÁN", new Vector2(690f, -37f), new Vector2(125f, 42f), new Color(0.38f, 0.22f, 0.27f), () =>
            {
                _session.LeaveRoom();
                ShowHome();
            });

            _turnStatus = CreateText(_gamePanel.transform, "Turn", "ĐANG CHỜ MÈO VÀO BÀN", 23, new Vector2(-105f, 220f), new Vector2(1050f, 42f), Accent, TextAnchor.MiddleCenter);
            _lastAction = CreateText(_gamePanel.transform, "LastAction", "", 15, new Vector2(-105f, 180f), new Vector2(1050f, 38f), new Color(0.80f, 0.80f, 0.86f), TextAnchor.MiddleCenter);

            GameObject drawCard = CreatePanelChild(_gamePanel.transform, "DrawPileCard", new Color(0.56f, 0.17f, 0.24f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(168f, 220f), new Vector2(-290f, 15f));
            Image drawCardImage = drawCard.GetComponent<Image>();
            drawCardImage.sprite = LoadArt("card_back");
            drawCardImage.preserveAspect = true;
            drawCardImage.color = Color.white;
            drawCard.AddComponent<Outline>().effectColor = new Color(1f, 0.71f, 0.35f);
            drawCard.SetActive(false);
            _drawPileText = CreateText(_gamePanel.transform, "DeckCount", "CHỒNG RÚT\n0 lá", 14, new Vector2(-290f, -115f), new Vector2(180f, 38f), Color.white, TextAnchor.MiddleCenter);
            _drawButton = CreateButton(_gamePanel.transform, "DrawCard", "BỐC 1 LÁ", new Vector2(-290f, -158f), new Vector2(170f, 47f), new Color(0.28f, 0.57f, 0.38f), () => _session.DrawCard());

            GameObject discardCard = CreatePanelChild(_gamePanel.transform, "DiscardCard", new Color(0.20f, 0.15f, 0.25f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(168f, 220f), new Vector2(-45f, 15f));
            _discardCardBackground = discardCard.GetComponent<Image>();
            discardCard.AddComponent<Outline>().effectColor = Accent;
            _discardCardArt = CreateArtImage(discardCard.transform, "DiscardArt", "card_exploding_cat",
                new Vector2(0f, 25f), new Vector2(146f, 142f));
            _discardCardText = CreateText(discardCard.transform, "DiscardLabel", "CHỒNG BỎ", 16,
                new Vector2(0f, -82f), new Vector2(150f, 42f), Color.white, TextAnchor.MiddleCenter);
            discardCard.SetActive(false);

            _defusePanel = CreatePanelChild(_gamePanel.transform, "DefuseBadge", PanelColor,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(124f, 48f), new Vector2(-82f, -112f));
            CreateArtImage(_defusePanel.transform, "DefuseIllustration", "card_defuse",
                new Vector2(-42f, 0f), new Vector2(29f, 29f));
            _defuseCountText = CreateText(_defusePanel.transform, "DefuseCount", "GỠ BOM × 0", 12,
                new Vector2(20f, 0f), new Vector2(82f, 30f), Accent, TextAnchor.MiddleCenter);
            _defuseButton = CreateButton(_defusePanel.transform, "DefuseBomb", "GỠ BOM", new Vector2(0f, -46f), new Vector2(124f, 36f), new Color(0.77f, 0.31f, 0.23f), () => _session.DefuseBomb());
            _defuseButton.gameObject.SetActive(false);

            _peekPanel = CreatePanelChild(_gamePanel.transform, "PeekPanel", PanelColor,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(154f, 116f), new Vector2(320f, 66f));
            CreateArtImage(_peekPanel.transform, "FutureIllustration", "card_see_future",
                new Vector2(-49f, 36f), new Vector2(27f, 27f));
            CreateText(_peekPanel.transform, "PeekTitle", "SOI BÀI", 12,
                new Vector2(25f, 36f), new Vector2(94f, 24f), Accent, TextAnchor.MiddleCenter);
            _peekText = CreateText(_peekPanel.transform, "PeekCards", string.Empty, 11, new Vector2(0f, -15f), new Vector2(140f, 70f), Color.white, TextAnchor.MiddleCenter);
            _peekPanel.SetActive(false);

            GameObject actionBar = CreatePanelChild(_gamePanel.transform, "HandBar", new Color(0.035f, 0.028f, 0.050f, 0.96f),
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 212f), Vector2.zero);
            _handContent = CreateHandScrollView(actionBar.transform);
            _comboButton = CreateButton(_gamePanel.transform, "CombineColorCards", "GHÉP MÀU",
                new Vector2(155f, -158f), new Vector2(190f, 47f), new Color(0.42f, 0.29f, 0.62f), PlaySelectedColorCombo);
            _winnerText = CreateText(_gamePanel.transform, "Winner", "", 30, new Vector2(-95f, 116f), new Vector2(900f, 64f), Accent, TextAnchor.MiddleCenter);
            _winnerText.gameObject.SetActive(false);

            BuildChatPanel();
            BuildDrawChoicePanel();
        }

        private void BuildDrawChoicePanel()
        {
            _drawChoicePanel = CreatePanelChild(_gamePanel.transform, "DrawChoiceOverlay",
                new Color(0.035f, 0.025f, 0.055f, 0.98f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(680f, 390f), new Vector2(-80f, 22f));
            _drawChoicePanel.AddComponent<Outline>().effectColor = Accent;
            CreateText(_drawChoicePanel.transform, "DrawChoiceTitle", "BỐC TỰ CHỌN", 25,
                new Vector2(0f, 158f), new Vector2(600f, 42f), Accent, TextAnchor.MiddleCenter);
            _drawChoiceHintText = CreateText(_drawChoicePanel.transform, "DrawChoiceHint", string.Empty,
                14, new Vector2(0f, 121f), new Vector2(620f, 30f), Color.white, TextAnchor.MiddleCenter);
            CreateText(_drawChoicePanel.transform, "DrawChoiceFooter", "Lá đã chọn vào tay bạn và kết thúc lượt bốc.",
                13, new Vector2(0f, -164f), new Vector2(620f, 26f), Mint, TextAnchor.MiddleCenter);
            _drawChoicePanel.SetActive(false);
        }

        private void BuildChatPanel()
        {
            _chatPanel = CreatePanelChild(_gamePanel.transform, "RoomChat", PanelColor,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(330f, 470f), new Vector2(590f, -82f));
            _chatPanel.AddComponent<Outline>().effectColor = new Color(0.43f, 0.32f, 0.53f);
            CreateArtImage(_chatPanel.transform, "ChatBadge", "ui_chat_badge",
                new Vector2(-115f, 208f), new Vector2(34f, 34f));
            CreateText(_chatPanel.transform, "ChatTitle", "TÁN GẪU", 18, new Vector2(12f, 208f), new Vector2(224f, 34f), Accent, TextAnchor.MiddleCenter);
            _voiceStatus = CreateText(_chatPanel.transform, "VoiceStatus", "Voice chỉ dùng khi chơi online", 12, new Vector2(0f, 178f), new Vector2(300f, 24f), Mint, TextAnchor.MiddleCenter);
            GameObject scrollObject = new GameObject("ChatScroll");
            scrollObject.transform.SetParent(_chatPanel.transform, false);
            RectTransform scrollRect = scrollObject.AddComponent<RectTransform>();
            scrollRect.anchorMin = new Vector2(0f, 0f);
            scrollRect.anchorMax = new Vector2(1f, 1f);
            scrollRect.offsetMin = new Vector2(14f, 80f);
            scrollRect.offsetMax = new Vector2(-14f, -68f);
            _chatScroll = scrollObject.AddComponent<ScrollRect>();
            _chatScroll.horizontal = false;
            _chatScroll.vertical = true;
            _chatScroll.movementType = ScrollRect.MovementType.Clamped;
            _chatScroll.scrollSensitivity = 24f;

            GameObject viewport = new GameObject("Viewport");
            viewport.transform.SetParent(scrollObject.transform, false);
            RectTransform viewportRect = viewport.AddComponent<RectTransform>();
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = Vector2.zero;
            viewportRect.offsetMax = Vector2.zero;
            Image viewportImage = viewport.AddComponent<Image>();
            viewportImage.color = new Color(1f, 1f, 1f, 0.015f);
            viewport.AddComponent<Mask>().showMaskGraphic = false;

            GameObject content = new GameObject("ChatMessages");
            content.transform.SetParent(viewport.transform, false);
            RectTransform contentRect = content.AddComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0f, 1f);
            contentRect.anchoredPosition = Vector2.zero;
            contentRect.sizeDelta = Vector2.zero;
            _chatTranscript = content.AddComponent<Text>();
            _chatTranscript.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _chatTranscript.fontSize = 14;
            _chatTranscript.color = Color.white;
            _chatTranscript.alignment = TextAnchor.UpperLeft;
            _chatTranscript.horizontalOverflow = HorizontalWrapMode.Wrap;
            _chatTranscript.verticalOverflow = VerticalWrapMode.Overflow;
            _chatTranscript.raycastTarget = false;
            ContentSizeFitter chatFitter = content.AddComponent<ContentSizeFitter>();
            chatFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _chatScroll.viewport = viewportRect;
            _chatScroll.content = contentRect;
            _chatInput = CreateInputField(_chatPanel.transform, "ChatInput", "Viết tin nhắn...", new Vector2(-40f, -196f), new Vector2(224f, 42f));
            _chatInput.characterLimit = 120;
            CreateButton(_chatPanel.transform, "SendChat", "GỬI", new Vector2(118f, -196f), new Vector2(78f, 42f), new Color(0.34f, 0.51f, 0.38f), SendChat);
            CreateText(_chatPanel.transform, "ChatHint", "Mic mặc định tắt · nhấn nút MIC để nói", 11, new Vector2(0f, -225f), new Vector2(304f, 24f), new Color(0.72f, 0.70f, 0.79f), TextAnchor.MiddleCenter);
        }

        private void BuildGuide()
        {
            _guidePanel = CreatePanel("RulesOverlay", new Color(0.015f, 0.010f, 0.025f, 0.95f));
            GameObject guideCard = CreatePanelChild(_guidePanel.transform, "RulesCard", PanelColor,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(1080f, 690f), Vector2.zero);
            guideCard.AddComponent<Outline>().effectColor = Accent;
            CreateText(guideCard.transform, "GuideTitle", "HƯỚNG DẪN MÈO NỔ", 34, new Vector2(0f, 296f), new Vector2(940f, 58f), Accent, TextAnchor.MiddleCenter);
            string guide =
                "1. MỤC TIÊU: Sống sót đến cuối cùng. Nếu rút Mèo Nổ mà không có Gỡ Bom, bạn bị loại.\n\n" +
                "2. LƯỢT CHƠI: Trước khi bốc bài, bạn có thể đánh lá chức năng hoặc ghép bộ màu. Sau đó bấm BỐC 1 LÁ để kết thúc lượt.\n\n" +
                "3. BÀI HÀNH ĐỘNG: TẤN CÔNG bắt người kế tiếp rút 2 lượt liên tiếp; BỐC TỰ CHỌN cho xem riêng 3 lá đầu để chọn 1 lá và kết thúc lượt bốc; BỎ LƯỢT kết thúc lượt hiện tại; XÀO BÀI đảo chồng rút; SOI TƯƠNG LAI xem 3 lá; XIN MỘT LÁ lấy ngẫu nhiên 1 lá của người kế; ĐỔI MÓNG tráo ngẫu nhiên 1 lá với người kế.\n\n" +
                "4. BOM: MÈO NỔ loại bạn nếu không có Gỡ Bom; BOM KHÓI làm mất 1 lá; BOM LÔNG làm mất tối đa 2 lá. Gỡ Bom có thể hóa giải mọi loại bom.\n\n" +
                "5. ĐÁP TRẢ: TẤN CÔNG đầu tiên buộc rút 2 lượt. Khi bị nhắm, chồng thêm TẤN CÔNG để chuyển lượt phạt sang người kế tiếp; mỗi lá chồng thêm 2 lượt. CHẶN ĐÒN hủy toàn bộ lượt phạt. CHÍCH ĐIỆN bốc từng lá; sau mỗi lá có 50% bốc tiếp. Có thể chặn hoặc chuyển thành TẤN CÔNG.\n\n" +
                "6. NHÂN VẬT: Chọn mèo yêu thích trước khi vào phòng. Đây là chân dung và phong cách riêng của bạn.\n\n" +
                "7. BÀI MÀU: Chọn 2–4 lá mèo màu rồi bấm GHÉP MÀU. Cặp cùng màu soi bài; cặp khác màu cướp bài; bộ 3 cùng màu cào 2 lá; bộ 3 màu khác nhau tạo Áo Giáp; 4 lá cùng màu Đổi Tay; đủ 4 màu tung Bão Lông.\n\n" +
                "8. CHAT & MIC: Tin nhắn được gửi trong phòng. Mic luôn tắt khi mới vào; hãy bật bằng nút 🎙 MIC. Voice cần bật Vivox trong Unity Dashboard.";
            CreateText(guideCard.transform, "GuideBody", guide, 18, new Vector2(0f, -2f), new Vector2(950f, 540f), Color.white, TextAnchor.MiddleLeft);
            CreateButton(guideCard.transform, "CloseGuide", "ĐÃ HIỂU", new Vector2(0f, -308f), new Vector2(190f, 50f), new Color(0.28f, 0.57f, 0.38f), () => _guidePanel.SetActive(false));
            _guidePanel.SetActive(false);
        }

        private RectTransform CreateHandScrollView(Transform parent)
        {
            GameObject scrollObject = new GameObject("HandScroll");
            scrollObject.transform.SetParent(parent, false);
            RectTransform scrollRect = scrollObject.AddComponent<RectTransform>();
            scrollRect.anchorMin = new Vector2(0.02f, 0.06f);
            scrollRect.anchorMax = new Vector2(0.68f, 0.94f);
            scrollRect.offsetMin = Vector2.zero;
            scrollRect.offsetMax = Vector2.zero;
            ScrollRect scroll = scrollObject.AddComponent<ScrollRect>();
            scroll.horizontal = true;
            scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 32f;

            GameObject viewport = new GameObject("Viewport");
            viewport.transform.SetParent(scrollObject.transform, false);
            RectTransform viewportRect = viewport.AddComponent<RectTransform>();
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = Vector2.zero;
            viewportRect.offsetMax = Vector2.zero;
            Image viewportImage = viewport.AddComponent<Image>();
            viewportImage.color = new Color(1f, 1f, 1f, 0.012f);
            Mask mask = viewport.AddComponent<Mask>();
            mask.showMaskGraphic = false;

            GameObject content = new GameObject("Content");
            content.transform.SetParent(viewport.transform, false);
            _handContent = content.AddComponent<RectTransform>();
            _handContent.anchorMin = new Vector2(0f, 0f);
            _handContent.anchorMax = new Vector2(0f, 1f);
            _handContent.pivot = new Vector2(0f, 0.5f);
            _handContent.anchoredPosition = Vector2.zero;
            _handContent.sizeDelta = Vector2.zero;
            HorizontalLayoutGroup layout = content.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 10f;
            layout.padding = new RectOffset(10, 10, 6, 6);
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
            scroll.viewport = viewportRect;
            scroll.content = _handContent;
            return _handContent;
        }

        private void SelectCharacter(int characterId)
        {
            _selectedCharacterId = characterId;
            for (int i = 0; i < _characterButtons.Count; i++)
            {
                Image image = _characterButtons[i].GetComponent<Image>();
                image.color = i == characterId ? new Color(0.52f, 0.30f, 0.15f) : PanelColor;
            }
            Transform label = _homePanel.transform.Find("CharacterDescription");
            if (label != null) label.GetComponent<Text>().text = CatCharacterCatalog.Description(characterId);
        }

        private void HandleSnapshot(CatGameSnapshot snapshot)
        {
            if (snapshot == null) return;
            if (_snapshot == null)
            {
                if ((CatGamePhase)snapshot.Phase == CatGamePhase.Playing)
                    PlaySound("game_start", 0.72f);
            }
            else
            {
                CatGamePhase previousPhase = (CatGamePhase)_snapshot.Phase;
                CatGamePhase currentPhase = (CatGamePhase)snapshot.Phase;
                bool actionChanged = snapshot.LastAction != _snapshot.LastAction;
                bool topCardChanged = snapshot.TopCard != null &&
                    (_snapshot.TopCard == null || snapshot.TopCard.Id != _snapshot.TopCard.Id);
                bool bombStateChanged = snapshot.PendingBombPlayerId != _snapshot.PendingBombPlayerId;
                if (previousPhase != CatGamePhase.Playing && currentPhase == CatGamePhase.Playing)
                    PlaySound("game_start", 0.72f);
                else if (actionChanged || topCardChanged || bombStateChanged)
                {
                    if (actionChanged || topCardChanged) PlayActionSound(snapshot);
                    PlaySnapshotAnimation(snapshot);
                    if (snapshot.LastComboCards != null && snapshot.LastComboCards.Length > 0 && actionChanged)
                        _selectedColorCardIds.Clear();
                }

                if (previousPhase == CatGamePhase.Playing && currentPhase == CatGamePhase.Playing &&
                    snapshot.CurrentPlayerId != _snapshot.CurrentPlayerId)
                    PlaySound(snapshot.CurrentPlayerId == _session.LocalClientId ? "turn_your" : "turn_other",
                        snapshot.CurrentPlayerId == _session.LocalClientId ? 0.32f : 0.18f);
            }
            _snapshot = snapshot;
            RenderSnapshot(snapshot);
        }

        private void PrepareAudio()
        {
            _audioSource = GetComponent<AudioSource>();
            if (_audioSource == null) _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.loop = false;
            _audioSource.spatialBlend = 0f;
            _audioSource.volume = 0.8f;
        }

        private void ToggleSound()
        {
            _soundEnabled = !_soundEnabled;
            if (_soundButtonText != null) _soundButtonText.text = _soundEnabled ? "ÂM: BẬT" : "ÂM: TẮT";
            if (_soundButton != null)
                _soundButton.GetComponent<Image>().color = _soundEnabled
                    ? new Color(0.24f, 0.20f, 0.31f)
                    : new Color(0.12f, 0.11f, 0.15f);
            if (!_soundEnabled && _audioSource != null) _audioSource.Stop();
            if (_soundEnabled) PlaySoundVariants("ui_click", 3, 0.45f);
        }

        private void PlaySound(string name, float volume = 0.65f)
        {
            if (!_soundEnabled || _audioSource == null) return;
            if (!SoundCache.TryGetValue(name, out AudioClip clip))
            {
                clip = Resources.Load<AudioClip>("CatAudio/" + name);
                if (clip != null) SoundCache[name] = clip;
            }
            if (clip != null) _audioSource.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        private void PlaySoundVariants(string baseName, int count, float volume = 0.65f)
        {
            int variant = UnityEngine.Random.Range(1, count + 1);
            PlaySound(baseName + "_" + variant, volume);
        }

        private void PlayActionSound(CatGameSnapshot snapshot)
        {
            string action = (snapshot.LastAction ?? string.Empty).ToLowerInvariant();
            string sound = null;
            if (snapshot.LastComboEffect >= 0)
            {
                ExplodingKittensEffect comboEffect = (ExplodingKittensEffect)snapshot.LastComboEffect;
                sound = comboEffect == ExplodingKittensEffect.SeeFuture ? "peek" :
                    comboEffect == ExplodingKittensEffect.Favor || comboEffect == ExplodingKittensEffect.StealTwo ? "favor" :
                    comboEffect == ExplodingKittensEffect.Shield ? "defuse" :
                    comboEffect == ExplodingKittensEffect.FurStorm ? "shuffle" : "swap";
            }
            else if (action.Contains("dùng chích điện")) sound = "attack";
            else if (action.Contains("bốc 1 lá úp") || action.Contains("bốc xong")) sound = "draw_card";
            else if (action.Contains("chọn một lá úp từ bốc tự chọn")) sound = "draw_card";
            else if (action.Contains("dùng bốc tự chọn")) sound = "peek";
            else if (action.Contains("bom khói") || action.Contains("bom lông")) sound = "bomb_warning";
            else if (action.Contains("rút trúng") && action.Contains("mèo nổ")) sound = "bomb_warning";
            else if (action.Contains("gỡ ") && action.Contains("thành công")) sound = "defuse";
            else if (action.Contains("bị loại") || action.Contains("đã rời ván")) sound = "eliminated";
            else if (action.Contains("tấn công")) sound = "attack";
            else if (action.Contains("bỏ lượt")) sound = "skip";
            else if (action.Contains("xào lại")) sound = "shuffle";
            else if (action.Contains("bí mật xem trước")) sound = "peek";
            else if (action.Contains("xin một lá")) sound = "favor";
            else if (action.Contains("tráo một lá")) sound = "swap";
            else if (action.Contains("đảo chiều")) sound = "shuffle";
            else if (action.Contains("áo giáp mèo")) sound = "defuse";
            else if (action.Contains("cào hai lá")) sound = "favor";
            else if (action.Contains("chuyền bài")) sound = "swap";
            else if (action.Contains("đổi tay")) sound = "swap";
            else if (action.Contains("rụng lông")) sound = "attack";
            else if (action.Contains("đào kho")) sound = "peek";
            else if (action.Contains("móc gỡ bom")) sound = "defuse";
            else if (action.Contains("bão lông")) sound = "shuffle";
            else if (action.Contains("cá hộp")) sound = "draw_card";
            else if (action.Contains("rút ") || action.Contains("bốc 1 lá úp")) sound = "draw_card";
            else if ((CatGamePhase)snapshot.Phase == CatGamePhase.Finished) sound = "win";
            else if ((CatGamePhase)snapshot.Phase == CatGamePhase.Playing) sound = "card_play";
            if (sound == "draw_card" || sound == "card_play")
                PlaySoundVariants(sound, 3, sound == "draw_card" ? 0.58f : 0.48f);
            else if (!string.IsNullOrEmpty(sound))
                PlaySound(sound);
        }

        private void PlaySnapshotAnimation(CatGameSnapshot snapshot)
        {
            if (_threeDView == null || _snapshot == null ||
                (CatGamePhase)_snapshot.Phase != CatGamePhase.Playing) return;

            string action = (snapshot.LastAction ?? string.Empty).ToLowerInvariant();
            string actorId = _snapshot.CurrentPlayerId;
            if (snapshot.LastComboEffect >= 0 && snapshot.LastComboCards != null && snapshot.LastComboCards.Length > 0)
            {
                _threeDView.PlayColorCombo((ExplodingKittensEffect)snapshot.LastComboEffect, actorId,
                    snapshot.Players, snapshot.LastComboCards, snapshot.TurnDirection);
                return;
            }
            if (action.Contains("gỡ ") && action.Contains("thành công"))
            {
                _threeDView.PlayCardEffect(ExplodingKittensEffect.Defuse, actorId, snapshot.Players,
                    snapshot.TurnDirection, false, (ExplodingKittensEffect)snapshot.LastBombEffect);
                return;
            }
            if (action.Contains("áo giáp mèo chặn"))
            {
                _threeDView.PlayCardEffect(ExplodingKittensEffect.Shield, actorId, snapshot.Players, snapshot.TurnDirection);
                return;
            }
            if (action.Contains("rút trúng") && action.Contains("mèo nổ"))
            {
                _threeDView.PlayCardEffect(ExplodingKittensEffect.ExplodingCat, actorId, snapshot.Players, snapshot.TurnDirection);
                return;
            }
            if (action.Contains("rút trúng") && action.Contains("bom khói"))
            {
                _threeDView.PlayCardEffect(ExplodingKittensEffect.SmokeBomb, actorId, snapshot.Players, snapshot.TurnDirection);
                return;
            }
            if (action.Contains("rút trúng") && action.Contains("bom lông"))
            {
                _threeDView.PlayCardEffect(ExplodingKittensEffect.FurBomb, actorId, snapshot.Players, snapshot.TurnDirection);
                return;
            }
            if (action.Contains("dùng chích điện"))
            {
                int shockTurns = snapshot.PendingAttackTurns;
                if (shockTurns <= 0)
                {
                    CatPlayerSnapshot targetPlayer = FindPlayer(snapshot.Players, snapshot.CurrentPlayerId);
                    shockTurns = targetPlayer != null ? targetPlayer.TurnsRemaining : 0;
                }
                _threeDView.PlayCardEffect(ExplodingKittensEffect.ElectricShock, actorId, snapshot.Players,
                    snapshot.TurnDirection, false, ExplodingKittensEffect.ExplodingCat, shockTurns);
                return;
            }
            if (action.Contains("rụng lông"))
            {
                _threeDView.PlayCardEffect(ExplodingKittensEffect.ShedFur, actorId, snapshot.Players, snapshot.TurnDirection);
                return;
            }
            if (action.Contains("bão lông"))
            {
                _threeDView.PlayCardEffect(ExplodingKittensEffect.FurStorm, actorId, snapshot.Players, snapshot.TurnDirection);
                return;
            }

            bool topCardChanged = snapshot.TopCard != null &&
                (_snapshot.TopCard == null || snapshot.TopCard.Id != _snapshot.TopCard.Id);
            if (topCardChanged)
            {
                _threeDView.PlayCardEffect(snapshot.TopCard.Effect, actorId, snapshot.Players, snapshot.TurnDirection,
                    action.Contains("áo giáp mèo đã chặn"));
                return;
            }

            if (action.Contains("rút ") || action.Contains("rút được") || action.Contains("bốc 1 lá úp") || action.Contains("bốc xong") ||
                action.Contains("chọn một lá úp từ bốc tự chọn"))
                _threeDView.PlayDrawAnimation(actorId, snapshot.Players);
        }

        private void HandleHand(CatHandSnapshot hand)
        {
            _drawChoiceSubmitting = false;
            _hand = hand != null && hand.Cards != null ? hand.Cards : Array.Empty<ExplodingKittensCard>();
            _peekedCards = hand != null && hand.PeekedCards != null ? hand.PeekedCards : Array.Empty<ExplodingKittensCard>();
            _drawChoices = hand != null && hand.DrawChoices != null ? hand.DrawChoices : Array.Empty<ExplodingKittensCard>();
            if (_threeDView != null) _threeDView.SetPeekedCards(_peekedCards);
            if (_peekPanel != null) _peekPanel.SetActive(_peekedCards.Length > 0);
            RenderDrawChoiceCards();
            _defuseCount = hand != null ? hand.DefuseCount : 0;
            if (_defuseCountText != null) _defuseCountText.text = "GỠ BOM × " + _defuseCount;
            if (_peekText != null && _peekedCards.Length > 0)
                _peekText.text = string.Join("\n", Array.ConvertAll(_peekedCards, card => ExplodingKittensEngine.CardEmoji(card.Effect) + " " + ExplodingKittensEngine.CardName(card.Effect)));
            RenderHand();
            RefreshGameControls();
        }

        private void RenderDrawChoiceCards()
        {
            for (int i = 0; i < _drawChoiceButtons.Count; i++)
                if (_drawChoiceButtons[i] != null) Destroy(_drawChoiceButtons[i].gameObject);
            _drawChoiceButtons.Clear();
            bool hasChoices = _drawChoices != null && _drawChoices.Length > 0;
            if (_drawChoicePanel == null) return;
            _drawChoicePanel.SetActive(hasChoices);
            if (!hasChoices) return;

            int count = Mathf.Min(3, _drawChoices.Length);
            if (_drawChoiceHintText != null)
                _drawChoiceHintText.text = "Chọn 1 trong " + count + " lá · chỉ bạn thấy mặt bài · lá còn lại được xáo lại";
            float spacing = 184f;
            float firstX = -(count - 1) * spacing * 0.5f;
            for (int i = 0; i < count; i++)
            {
                ExplodingKittensCard card = _drawChoices[i];
                int cardId = card.Id;
                Button button = CreateButton(_drawChoicePanel.transform, "DrawChoice_" + cardId, string.Empty,
                    new Vector2(firstX + i * spacing, -15f), new Vector2(158f, 190f),
                    CardFaceColor(card.Effect, card.ColorId), () => OnDrawChoiceSelected(cardId));
                button.GetComponent<Outline>().effectColor = new Color(1f, 0.84f, 0.42f, 0.92f);
                CreateArtImage(button.transform, "ChoiceArt", CardArt(card), new Vector2(0f, 34f), new Vector2(118f, 104f));
                string title = card.Effect == ExplodingKittensEffect.ColorCard
                    ? CatCardCatalog.ColorName(card.ColorId) + " · " + card.Number
                    : ExplodingKittensEngine.CardName(card.Effect);
                Text titleText = CreateText(button.transform, "ChoiceName", title, 13,
                    new Vector2(0f, -58f), new Vector2(142f, 27f), Color.white, TextAnchor.MiddleCenter);
                titleText.fontStyle = FontStyle.Bold;
                titleText.resizeTextForBestFit = true;
                titleText.resizeTextMinSize = 10;
                titleText.resizeTextMaxSize = 14;
                _drawChoiceButtons.Add(button);
            }
        }

        private void OnDrawChoiceSelected(int cardId)
        {
            if (_drawChoiceSubmitting) return;
            _drawChoiceSubmitting = true;
            for (int i = 0; i < _drawChoiceButtons.Count; i++)
                if (_drawChoiceButtons[i] != null) _drawChoiceButtons[i].interactable = false;
            _session.ChooseDrawCard(cardId);
        }

        private void HandleStatus(string message)
        {
            if (_drawChoices != null && _drawChoices.Length > 0)
            {
                _drawChoiceSubmitting = false;
                RefreshGameControls();
            }
            if (_homeStatus != null) _homeStatus.text = message;
            if (_lobbyStatus != null) _lobbyStatus.text = message;
            if (_connectionStatus != null) _connectionStatus.text = message;
            if (message != null && (message.StartsWith("Đã tạo phòng") || message.StartsWith("Đã vào phòng")))
                PlaySound("room_join", 0.5f);
        }

        private void HandleVoiceState(bool enabled, string message)
        {
            if (enabled != _lastMicEnabled)
            {
                PlaySound(enabled ? "mic_on" : "mic_off", 0.45f);
                _lastMicEnabled = enabled;
            }
            if (_micButtonText != null) _micButtonText.text = enabled ? "MIC BẬT" : "MIC TẮT";
            if (_micIcon != null) _micIcon.sprite = LoadArt(enabled ? "ui_mic_on" : "ui_mic_off");
            if (_micButton != null) _micButton.GetComponent<Image>().color = enabled ? new Color(0.67f, 0.27f, 0.24f) : new Color(0.24f, 0.20f, 0.31f);
            if (_voiceStatus != null) _voiceStatus.text = message;
        }

        private void HandleChat(CatChatLine line)
        {
            if (line == null || _chatTranscript == null) return;
            PlaySound("chat_ping", 0.28f);
            string formatted = CatCharacterCatalog.Emoji(line.CharacterId) + " " + line.DisplayName + ": " + line.Message;
            _chatLines.Add(formatted);
            while (_chatLines.Count > 30) _chatLines.RemoveAt(0);
            _chatTranscript.text = string.Join("\n\n", _chatLines);
            Canvas.ForceUpdateCanvases();
            _chatScroll.verticalNormalizedPosition = 0f;
        }

        private void SendChat()
        {
            if (_chatInput == null || string.IsNullOrWhiteSpace(_chatInput.text)) return;
            _session.SendChatMessage(_chatInput.text);
            _chatInput.text = string.Empty;
            _chatInput.ActivateInputField();
        }

        private void RenderSnapshot(CatGameSnapshot snapshot)
        {
            if (snapshot == null) return;
            CatGamePhase phase = (CatGamePhase)snapshot.Phase;
            if (phase == CatGamePhase.Lobby)
            {
                if (_lobbyPanel == null) return;
                _lobbyCode.text = string.IsNullOrEmpty(_session.JoinCode) ? "ĐANG KẾT NỐI..." : _session.JoinCode;
                RenderLobbyPlayers(snapshot.Players);
                _startGameButton.gameObject.SetActive(_session.IsHost);
                _startGameButton.interactable = _session.IsHost && snapshot.Players != null && snapshot.Players.Length >= 2;
                _addAiButton.gameObject.SetActive(_session.IsHost);
                _addAiButton.interactable = _session.CanAddAIBot;
                ShowLobby();
                return;
            }

            if (_gamePanel == null) return;
            if (_threeDView != null)
            {
                _threeDView.RenderPlayers(snapshot.Players);
                _threeDView.SetTopCard(snapshot.TopCard);
            }
            _gameCode.text = _session.IsOfflinePractice ? "MÈO NỔ · LUYỆN TẬP" :
                (string.IsNullOrEmpty(_session.JoinCode) ? "MÈO NỔ" : "PHÒNG " + _session.JoinCode);
            if (_session.IsOfflinePractice) _connectionStatus.text = "ĐẤU VỚI AI · NGOẠI TUYẾN";
            _lastAction.text = snapshot.LastAction ?? string.Empty;
            _drawPileText.text = "CHỒNG RÚT\n" + snapshot.DrawPileCount + " lá";
            _discardCardText.text = snapshot.TopCard == null ? "CHỒNG BỎ" :
                snapshot.TopCard.Effect == ExplodingKittensEffect.ColorCard
                    ? CatCardCatalog.ColorName(snapshot.TopCard.ColorId) + " · " + snapshot.TopCard.Number
                    : ExplodingKittensEngine.CardName(snapshot.TopCard.Effect);
            _discardCardArt.sprite = LoadArt(snapshot.TopCard != null
                ? CardArt(snapshot.TopCard)
                : "card_back");
            _discardCardBackground.color = new Color(0.20f, 0.15f, 0.25f);
            _discardCardText.color = Color.white;

            bool bombPending = !string.IsNullOrEmpty(snapshot.PendingBombPlayerId);
            bool attackPending = !string.IsNullOrEmpty(snapshot.PendingAttackPlayerId);
            bool shockPending = !string.IsNullOrEmpty(snapshot.PendingShockPlayerId);
            bool myTurn = snapshot.CurrentPlayerId == _session.LocalClientId;
            string pendingBombName = snapshot.PendingBombEffect >= 0
                ? ExplodingKittensEngine.CardName((ExplodingKittensEffect)snapshot.PendingBombEffect)
                : "MÈO NỔ";
            if (phase == CatGamePhase.Finished)
            {
                _turnStatus.text = "VÁN ĐÃ KẾT THÚC";
                _winnerText.text = "🏆 " + snapshot.WinnerName + " SỐNG SÓT!";
                _winnerText.gameObject.SetActive(true);
            }
            else
            {
                _winnerText.gameObject.SetActive(false);
                CatPlayerSnapshot currentPlayer = FindPlayer(snapshot.Players, snapshot.CurrentPlayerId);
                string currentName = currentPlayer != null ? currentPlayer.DisplayName : "mèo";
                if (bombPending)
                {
                    _turnStatus.text = myTurn ? pendingBombName + "! DÙNG GỠ BOM NGAY" : currentName.ToUpperInvariant() + " ĐANG GỠ " + pendingBombName;
                    _turnStatus.color = new Color(1f, 0.43f, 0.30f);
                }
                else if (attackPending)
                {
                    bool shockResponse = snapshot.PendingAttackEffect == (int)ExplodingKittensEffect.ElectricShock;
                    _turnStatus.text = myTurn
                        ? shockResponse
                            ? "CHÍCH ĐIỆN! CHẶN ĐÒN · CHUYỂN TẤN CÔNG · HOẶC BỐC 1 LÁ"
                            : "BỊ NHẮM! CHẶN ĐÒN · CỘNG DỒN +2 · HOẶC NHẬN " + snapshot.PendingAttackTurns + " LƯỢT BỐC"
                        : currentName.ToUpperInvariant() + " ĐANG CHỌN CÁCH ĐÁP TRẢ";
                    _turnStatus.color = new Color(1f, 0.55f, 0.28f);
                }
                else if (shockPending)
                {
                    _turnStatus.text = myTurn
                        ? "CHÍCH ĐIỆN · ĐÃ BỐC " + snapshot.PendingShockDrawCount + " LÁ · 50% CƠ HỘI BỐC TIẾP"
                        : currentName.ToUpperInvariant() + " ĐANG BỐC TỪNG LÁ · 50% BỐC TIẾP";
                    _turnStatus.color = new Color(0.40f, 0.76f, 1f);
                }
                else
                {
                    _turnStatus.text = myTurn
                        ? "ĐẾN LƯỢT BẠN · DÙNG BÀI RỒI BỐC"
                        : (currentPlayer != null && currentPlayer.IsBot
                            ? currentName.ToUpperInvariant() + " ĐANG SUY NGHĨ..."
                            : "ĐANG ĐẾN LƯỢT " + currentName.ToUpperInvariant());
                    _turnStatus.color = myTurn ? Mint : Accent;
                }
            }
            ShowGame();
            RefreshGameControls();
        }

        private void RenderLobbyPlayers(CatPlayerSnapshot[] players)
        {
            if (_lobbyPlayerGrid == null) return;
            for (int i = _lobbyPlayerGrid.childCount - 1; i >= 0; i--) Destroy(_lobbyPlayerGrid.GetChild(i).gameObject);
            if (players == null) return;
            const float cardWidth = 190f;
            const float gap = 22f;
            float totalWidth = players.Length * cardWidth + Mathf.Max(0, players.Length - 1) * gap;
            float firstX = -totalWidth * 0.5f + cardWidth * 0.5f;
            for (int i = 0; i < players.Length; i++)
            {
                CatPlayerSnapshot player = players[i];
                GameObject card = CreatePanelChild(_lobbyPlayerGrid, "LobbyPlayer_" + i,
                    player.IsEliminated ? new Color(0.16f, 0.12f, 0.15f, 0.96f) : new Color(0.11f, 0.09f, 0.14f, 0.96f),
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(cardWidth, 230f), new Vector2(firstX + i * (cardWidth + gap), 0f));
                Outline outline = card.AddComponent<Outline>();
                outline.effectColor = new Color(1f, 0.76f, 0.30f, 0.55f);
                CreateArtImage(card.transform, "Portrait", CharacterArt(player.CharacterId),
                    new Vector2(0f, 35f), new Vector2(112f, 112f));
                CreateText(card.transform, "PlayerName", player.DisplayName, 18,
                    new Vector2(0f, -55f), new Vector2(cardWidth - 18f, 30f), Color.white, TextAnchor.MiddleCenter);
                string role = player.IsBot ? "AI" : (i == 0 ? "CHỦ PHÒNG" : "ĐÃ VÀO PHÒNG");
                CreateText(card.transform, "PlayerRole", role, 12,
                    new Vector2(0f, -87f), new Vector2(cardWidth - 18f, 24f), Mint, TextAnchor.MiddleCenter);
            }
        }

        private CatPlayerSnapshot FindPlayer(CatPlayerSnapshot[] players, string clientId)
        {
            if (players == null) return null;
            for (int i = 0; i < players.Length; i++)
                if (players[i].ClientId == clientId) return players[i];
            return null;
        }

        private void RenderHand()
        {
            if (_handContent == null) return;
            for (int i = _handContent.childCount - 1; i >= 0; i--) Destroy(_handContent.GetChild(i).gameObject);
            _handButtons.Clear();
            for (int i = 0; i < _hand.Length; i++)
            {
                ExplodingKittensCard card = _hand[i];
                int cardId = card.Id;
                bool colorCard = card.Effect == ExplodingKittensEffect.ColorCard;
                bool selected = _selectedColorCardIds.Contains(cardId);
                Button button = CreateButton(_handContent, "CatCard_" + card.Id, string.Empty,
                    Vector2.zero, new Vector2(138f, 178f), CardFaceColor(card.Effect, card.ColorId), () => OnCardClicked(cardId));
                button.GetComponent<Outline>().effectColor = selected
                    ? new Color(1f, 0.98f, 0.69f, 1f)
                    : new Color(1f, 0.82f, 0.48f, 0.9f);
                CreateArtImage(button.transform, "CardIllustration", CardArt(card),
                    new Vector2(0f, 29f), new Vector2(112f, 94f));
                if (colorCard)
                {
                    Text number = CreateText(button.transform, "CardNumber", card.Number.ToString(), 36,
                        new Vector2(0f, 37f), new Vector2(70f, 64f), Color.white, TextAnchor.MiddleCenter);
                    number.fontStyle = FontStyle.Bold;
                    number.gameObject.AddComponent<Outline>().effectColor = new Color(0.08f, 0.07f, 0.09f, 0.95f);
                }
                string titleText = colorCard
                    ? CatCardCatalog.ColorName(card.ColorId) + " · " + card.Number
                    : ExplodingKittensEngine.CardName(card.Effect);
                string ruleText = colorCard
                    ? "Chọn 2–4 lá màu để ghép bộ."
                    : ExplodingKittensEngine.CardRule(card.Effect);
                Text title = CreateText(button.transform, "CardName", titleText,
                    13, new Vector2(0f, -38f), new Vector2(126f, 25f), Color.white, TextAnchor.MiddleCenter);
                title.fontStyle = FontStyle.Bold;
                title.resizeTextForBestFit = true;
                title.resizeTextMinSize = 10;
                title.resizeTextMaxSize = 14;
                CreateText(button.transform, "CardRule", ruleText,
                    10, new Vector2(0f, -66f), new Vector2(126f, 32f), new Color(0.96f, 0.94f, 0.91f), TextAnchor.MiddleCenter);
                EventTrigger hoverTrigger = button.gameObject.AddComponent<EventTrigger>();
                EventTrigger.Entry hoverEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                hoverEntry.callback.AddListener(_ => PlaySoundVariants("card_hover", 3, 0.16f));
                hoverTrigger.triggers.Add(hoverEntry);
                _handButtons.Add(button);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(_handContent);
            RefreshGameControls();
        }

        private void OnCardClicked(int cardId)
        {
            if (_snapshot == null || _snapshot.CurrentPlayerId != _session.LocalClientId) return;
            ExplodingKittensCard selectedCard = null;
            for (int i = 0; i < _hand.Length; i++)
                if (_hand[i].Id == cardId) { selectedCard = _hand[i]; break; }
            if (selectedCard != null && selectedCard.Effect == ExplodingKittensEffect.ColorCard)
            {
                if (_selectedColorCardIds.Contains(cardId)) _selectedColorCardIds.Remove(cardId);
                else if (_selectedColorCardIds.Count < 4) _selectedColorCardIds.Add(cardId);
                RenderHand();
                return;
            }
            _selectedColorCardIds.Clear();
            RenderHand();
            _session.PlayCard(cardId);
        }

        private void PlaySelectedColorCombo()
        {
            var selectedCards = new List<ExplodingKittensCard>();
            for (int i = 0; i < _selectedColorCardIds.Count; i++)
            {
                for (int j = 0; j < _hand.Length; j++)
                    if (_hand[j].Id == _selectedColorCardIds[i]) { selectedCards.Add(_hand[j]); break; }
            }
            if (!ExplodingKittensEngine.TryGetColorComboEffect(selectedCards.ToArray(), out _)) return;
            int[] ids = _selectedColorCardIds.ToArray();
            _selectedColorCardIds.Clear();
            RenderHand();
            _session.PlayCombo(ids);
        }

        private void RefreshGameControls()
        {
            if (_snapshot == null || _gamePanel == null) return;
            bool myTurn = _snapshot.CurrentPlayerId == _session.LocalClientId && (CatGamePhase)_snapshot.Phase == CatGamePhase.Playing;
            bool bombPending = !string.IsNullOrEmpty(_snapshot.PendingBombPlayerId);
            bool answeringAttack = _snapshot.PendingAttackPlayerId == _session.LocalClientId;
            bool shockPending = !string.IsNullOrEmpty(_snapshot.PendingShockPlayerId);
            bool choosingDraw = _drawChoices != null && _drawChoices.Length > 0;
            if (_drawButton != null)
            {
                _drawButton.interactable = myTurn && !bombPending && !choosingDraw;
                Text drawLabel = _drawButton.GetComponentInChildren<Text>();
                if (drawLabel != null)
                    drawLabel.text = answeringAttack
                        ? _snapshot.PendingAttackEffect == (int)ExplodingKittensEffect.ElectricShock
                            ? "NHẬN CHÍCH ĐIỆN · BỐC 1"
                            : "NHẬN ĐÒN · BỐC 1 LÁ"
                        : shockPending
                            ? "CHÍCH ĐIỆN · BỐC TIẾP"
                            : "BỐC 1 LÁ";
            }
            bool canDefuseThisTurn = myTurn && bombPending && _snapshot.PendingBombPlayerId == _session.LocalClientId;
            if (_defusePanel != null) _defusePanel.SetActive(_defuseCount > 0 || canDefuseThisTurn);
            if (_defuseButton != null)
            {
                _defuseButton.gameObject.SetActive(canDefuseThisTurn);
                _defuseButton.interactable = canDefuseThisTurn && _defuseCount > 0;
            }
            if (_peekPanel != null) _peekPanel.SetActive(_peekedCards.Length > 0);
            for (int i = 0; i < _handButtons.Count; i++)
            {
                bool responseCard = i < _hand.Length &&
                    (_hand[i].Effect == ExplodingKittensEffect.CounterAttack || _hand[i].Effect == ExplodingKittensEffect.Attack);
                _handButtons[i].interactable = myTurn && !bombPending && !shockPending && !choosingDraw && (!answeringAttack || responseCard);
            }
            for (int i = 0; i < _drawChoiceButtons.Count; i++)
                _drawChoiceButtons[i].interactable = myTurn && choosingDraw && !bombPending && !_drawChoiceSubmitting;
            if (_comboButton != null)
            {
                var selectedCards = new List<ExplodingKittensCard>();
                for (int i = 0; i < _selectedColorCardIds.Count; i++)
                    for (int j = 0; j < _hand.Length; j++)
                        if (_hand[j].Id == _selectedColorCardIds[i]) { selectedCards.Add(_hand[j]); break; }
                bool validCombo = ExplodingKittensEngine.TryGetColorComboEffect(selectedCards.ToArray(), out ExplodingKittensEffect comboEffect);
                Text label = _comboButton.GetComponentInChildren<Text>();
                if (label != null)
                {
                    string comboName = validCombo ? ExplodingKittensEngine.CardName(comboEffect) :
                        _selectedColorCardIds.Count == 0 ? "GHÉP MÀU" : "CHỌN THÊM / ĐỔI BỘ";
                    label.text = _selectedColorCardIds.Count > 0
                        ? comboName + " · " + _selectedColorCardIds.Count
                        : comboName;
                }
                _comboButton.interactable = myTurn && !bombPending && !shockPending && !answeringAttack && !choosingDraw && validCombo;
            }
        }

        private string GetPlayerName()
        {
            return _nameInput != null && !string.IsNullOrWhiteSpace(_nameInput.text) ? _nameInput.text.Trim() : "Người chơi";
        }

        private void ShowGuide()
        {
            if (_guidePanel != null) _guidePanel.SetActive(true);
        }

        private void ShowHome()
        {
            if (_homePanel != null) _homePanel.SetActive(true);
            if (_lobbyPanel != null) _lobbyPanel.SetActive(false);
            if (_gamePanel != null) _gamePanel.SetActive(false);
            if (_guidePanel != null) _guidePanel.SetActive(false);
        }

        private void ShowLobby()
        {
            if (_homePanel != null) _homePanel.SetActive(false);
            if (_lobbyPanel != null) _lobbyPanel.SetActive(true);
            if (_gamePanel != null) _gamePanel.SetActive(false);
        }

        private void ShowGame()
        {
            if (_homePanel != null) _homePanel.SetActive(false);
            if (_lobbyPanel != null) _lobbyPanel.SetActive(false);
            if (_gamePanel != null) _gamePanel.SetActive(true);
        }

        private GameObject CreatePanel(string name, Color color)
        {
            GameObject panel = new GameObject(name);
            panel.transform.SetParent(_canvas.transform, false);
            RectTransform rect = panel.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            Image image = panel.AddComponent<Image>();
            Sprite backdrop = name == "RulesOverlay" || name == "Game" ? null : LoadArt("table_background");
            image.sprite = backdrop;
            image.color = name == "Game" ? new Color(0f, 0f, 0f, 0f) : backdrop != null ? Color.white : color;
            image.preserveAspect = false;
            image.raycastTarget = true;
            return panel;
        }

        private Image CreateArtImage(Transform parent, string name, string artName, Vector2 position, Vector2 size)
        {
            GameObject imageObject = new GameObject(name);
            imageObject.transform.SetParent(parent, false);
            RectTransform rect = imageObject.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            Image image = imageObject.AddComponent<Image>();
            image.sprite = LoadArt(artName);
            image.color = Color.white;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        private static Sprite LoadArt(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (ArtCache.TryGetValue(name, out Sprite cached)) return cached;
            Sprite sprite = Resources.Load<Sprite>("CatArt/" + name);
            ArtCache[name] = sprite;
            return sprite;
        }

        private static string CharacterArt(int characterId)
        {
            switch (characterId)
            {
                case 1: return "portrait_muop_ninja";
                case 2: return "portrait_banh_mi";
                case 3: return "portrait_phihanhgia";
                case 4: return "portrait_bong_dem";
                case 5: return "portrait_phu_thuy";
                default: return "portrait_cam_muu_meo";
            }
        }

        private static string CardArt(ExplodingKittensEffect effect)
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
                case ExplodingKittensEffect.Reverse: return "card_shuffle";
                case ExplodingKittensEffect.Shield: return "card_defuse";
                case ExplodingKittensEffect.StealTwo: return "card_favor";
                case ExplodingKittensEffect.PassAround: return "card_swap_paws";
                case ExplodingKittensEffect.SwapHands: return "card_swap_paws";
                case ExplodingKittensEffect.ShedFur: return "card_attack";
                case ExplodingKittensEffect.Scavenge: return "card_see_future";
                case ExplodingKittensEffect.PawSwipe: return "card_defuse";
                case ExplodingKittensEffect.FurStorm: return "card_shuffle";
                case ExplodingKittensEffect.SnackTime: return "card_favor";
                case ExplodingKittensEffect.CounterAttack: return "card_attack";
                case ExplodingKittensEffect.ElectricShock: return "card_attack";
                case ExplodingKittensEffect.SmokeBomb: return "card_shuffle";
                case ExplodingKittensEffect.FurBomb: return "card_exploding_cat";
                case ExplodingKittensEffect.ChooseDraw: return "card_see_future";
                default: return "card_back";
            }
        }

        private static string CardArt(ExplodingKittensCard card)
        {
            if (card == null) return "card_back";
            if (card.Effect != ExplodingKittensEffect.ColorCard) return CardArt(card.Effect);
            switch ((CatCardColor)card.ColorId)
            {
                case CatCardColor.Red: return "portrait_cam_muu_meo";
                case CatCardColor.Blue: return "portrait_muop_ninja";
                case CatCardColor.Green: return "portrait_banh_mi";
                default: return "portrait_phu_thuy";
            }
        }

        private GameObject CreatePanelChild(Transform parent, string name, Color color, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 pivot, Vector2 size, Vector2 position)
        {
            GameObject panel = new GameObject(name);
            panel.transform.SetParent(parent, false);
            RectTransform rect = panel.AddComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            Image image = panel.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return panel;
        }

        private Text CreateText(Transform parent, string name, string content, int fontSize, Vector2 position,
            Vector2 size, Color color, TextAnchor alignment)
        {
            GameObject textObject = new GameObject(name);
            textObject.transform.SetParent(parent, false);
            RectTransform rect = textObject.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            Text text = textObject.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = content;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private InputField CreateInputField(Transform parent, string name, string placeholderText, Vector2 position, Vector2 size)
        {
            GameObject inputObject = new GameObject(name);
            inputObject.transform.SetParent(parent, false);
            RectTransform rect = inputObject.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            Image image = inputObject.AddComponent<Image>();
            image.color = new Color(0.94f, 0.93f, 0.96f);
            InputField input = inputObject.AddComponent<InputField>();
            Text text = CreateText(inputObject.transform, "Text", string.Empty, 20, Vector2.zero, size - new Vector2(24f, 12f), new Color(0.09f, 0.07f, 0.12f), TextAnchor.MiddleLeft);
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(12f, 4f);
            text.rectTransform.offsetMax = new Vector2(-12f, -4f);
            Text placeholder = CreateText(inputObject.transform, "Placeholder", placeholderText, 17, Vector2.zero, size - new Vector2(24f, 12f), new Color(0.42f, 0.38f, 0.47f), TextAnchor.MiddleLeft);
            placeholder.rectTransform.anchorMin = Vector2.zero;
            placeholder.rectTransform.anchorMax = Vector2.one;
            placeholder.rectTransform.offsetMin = new Vector2(12f, 4f);
            placeholder.rectTransform.offsetMax = new Vector2(-12f, -4f);
            input.textComponent = text;
            input.placeholder = placeholder;
            input.targetGraphic = image;
            input.lineType = InputField.LineType.SingleLine;
            return input;
        }

        private Button CreateButton(Transform parent, string name, string label, Vector2 position,
            Vector2 size, Color color, Action onClick)
        {
            GameObject buttonObject = new GameObject(name);
            buttonObject.transform.SetParent(parent, false);
            RectTransform rect = buttonObject.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            Image image = buttonObject.AddComponent<Image>();
            image.color = color;
            Button button = buttonObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.gameObject.AddComponent<Outline>().effectColor = new Color(1f, 1f, 1f, 0.19f);
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(Mathf.Min(1f, color.r + 0.12f), Mathf.Min(1f, color.g + 0.12f), Mathf.Min(1f, color.b + 0.12f), color.a);
            colors.pressedColor = new Color(color.r * 0.78f, color.g * 0.78f, color.b * 0.78f, color.a);
            button.colors = colors;
            Text text = CreateText(buttonObject.transform, "Label", label, 17, Vector2.zero, size - new Vector2(16f, 10f), Color.white, TextAnchor.MiddleCenter);
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(6f, 4f);
            text.rectTransform.offsetMax = new Vector2(-6f, -4f);
            text.fontStyle = FontStyle.Bold;
            button.onClick.AddListener(() =>
            {
                PlaySoundVariants("ui_click", 3, 0.38f);
                onClick?.Invoke();
            });
            return button;
        }

        private static Color CardFaceColor(ExplodingKittensEffect effect, int colorId = 0)
        {
            if (effect == ExplodingKittensEffect.ColorCard)
            {
                switch ((CatCardColor)colorId)
                {
                    case CatCardColor.Red: return new Color(0.72f, 0.22f, 0.25f);
                    case CatCardColor.Blue: return new Color(0.22f, 0.40f, 0.72f);
                    case CatCardColor.Green: return new Color(0.20f, 0.55f, 0.38f);
                    default: return new Color(0.78f, 0.59f, 0.16f);
                }
            }
            switch (effect)
            {
                case ExplodingKittensEffect.Attack: return new Color(0.59f, 0.21f, 0.27f);
                case ExplodingKittensEffect.Skip: return new Color(0.20f, 0.40f, 0.63f);
                case ExplodingKittensEffect.Shuffle: return new Color(0.22f, 0.47f, 0.48f);
                case ExplodingKittensEffect.SeeFuture: return new Color(0.38f, 0.28f, 0.61f);
                case ExplodingKittensEffect.Favor: return new Color(0.55f, 0.36f, 0.21f);
                case ExplodingKittensEffect.SwapPaws: return new Color(0.39f, 0.47f, 0.23f);
                case ExplodingKittensEffect.ExplodingCat: return new Color(0.72f, 0.19f, 0.18f);
                case ExplodingKittensEffect.Reverse: return new Color(0.20f, 0.55f, 0.48f);
                case ExplodingKittensEffect.Shield: return new Color(0.16f, 0.61f, 0.56f);
                case ExplodingKittensEffect.StealTwo: return new Color(0.65f, 0.31f, 0.23f);
                case ExplodingKittensEffect.PassAround: return new Color(0.39f, 0.47f, 0.23f);
                case ExplodingKittensEffect.SwapHands: return new Color(0.48f, 0.33f, 0.62f);
                case ExplodingKittensEffect.ShedFur: return new Color(0.65f, 0.24f, 0.34f);
                case ExplodingKittensEffect.Scavenge: return new Color(0.22f, 0.52f, 0.57f);
                case ExplodingKittensEffect.PawSwipe: return new Color(0.25f, 0.60f, 0.55f);
                case ExplodingKittensEffect.FurStorm: return new Color(0.42f, 0.35f, 0.59f);
                case ExplodingKittensEffect.SnackTime: return new Color(0.70f, 0.48f, 0.22f);
                case ExplodingKittensEffect.CounterAttack: return new Color(0.18f, 0.52f, 0.67f);
                case ExplodingKittensEffect.ElectricShock: return new Color(0.23f, 0.53f, 0.79f);
                case ExplodingKittensEffect.SmokeBomb: return new Color(0.38f, 0.37f, 0.43f);
                case ExplodingKittensEffect.FurBomb: return new Color(0.69f, 0.27f, 0.21f);
                case ExplodingKittensEffect.ChooseDraw: return new Color(0.35f, 0.47f, 0.70f);
                default: return new Color(0.73f, 0.56f, 0.23f);
            }
        }
    }
}
