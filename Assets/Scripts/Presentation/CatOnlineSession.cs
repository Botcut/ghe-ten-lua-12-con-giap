using System;
using System.Linq;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using Unity.Services.Vivox;
using UnityEngine;
using TikTokBattleChaos.Core;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>Relay rooms, host-authoritative Exploding Kittens rules, room chat, and Vivox voice.</summary>
    public sealed class CatOnlineSession : MonoBehaviour
    {
        private const string CommandMessage = "cat_game_command_v2";
        private const string SnapshotMessage = "cat_game_snapshot_v2";
        private const string HandMessage = "cat_game_hand_v2";
        private const string ErrorMessage = "cat_game_error_v2";
        private const string ChatMessage = "cat_game_chat_v2";
        private const int MaximumPlayers = 4;

        private enum CommandKind { Hello, Start, Play, Draw, Defuse, PlayCombo, ChooseDraw }

        [Serializable]
        private sealed class CommandPayload
        {
            public int Kind;
            public int CardId;
            public int[] CardIds;
            public int CharacterId;
            public string DisplayName;
        }

        private NetworkManager _networkManager;
        private UnityTransport _transport;
        private GameObject _networkObject;
        private ExplodingKittensEngine _engine;
        private string _localName = "Người chơi";
        private string _joinCode = string.Empty;
        private string _voiceChannel = string.Empty;
        private bool _host;
        private bool _busy;
        private bool _messagesRegistered;
        private bool _offlinePractice;
        private bool _vivoxInitialized;
        private bool _vivoxLoggedIn;
        private bool _voiceJoined;
        private bool _micEnabled;
        private bool _voiceConnecting;
        private bool _micBusy;
        private int _localCharacterId;
        private readonly ulong _offlineHumanId = 1;
        private ulong _nextBotClientId = ulong.MaxValue;
        private float _botActionAt;

        public event Action<CatGameSnapshot> SnapshotReceived;
        public event Action<CatHandSnapshot> HandReceived;
        public event Action<string> StatusChanged;
        public event Action<CatChatLine> ChatReceived;
        public event Action<bool, string> VoiceStateChanged;

        public bool IsHost => _host;
        public bool IsOfflinePractice => _offlinePractice;
        public bool IsVoiceReady => _voiceJoined;
        public bool IsMicEnabled => _micEnabled;
        public bool CanAddAIBot => _host && !_offlinePractice && _engine != null && _engine.Phase == CatGamePhase.Lobby && _engine.PlayerCount < MaximumPlayers;
        public bool IsConnected => _networkManager != null && _networkManager.IsListening;
        public string JoinCode => _joinCode;
        public string LocalClientId => _offlinePractice ? _offlineHumanId.ToString() : (_networkManager != null && _networkManager.IsListening ? _networkManager.LocalClientId.ToString() : string.Empty);

        private void Awake()
        {
            _engine = new ExplodingKittensEngine();
            ConfigureNetworkManager();
        }

        private void Update()
        {
            if (!_host || _engine == null || _engine.Phase != CatGamePhase.Playing || !_engine.IsBotTurn) return;
            if (Time.unscaledTime < _botActionAt) return;
            if (_engine.RunBotTurn(Time.unscaledTime)) BroadcastState();
            else _botActionAt = Time.unscaledTime + UnityEngine.Random.Range(1.25f, 2.1f);
        }

        public bool StartPracticeWithAI(string displayName, int botCount, int characterId = 0)
        {
            if (_busy || IsConnected || botCount < 1 || botCount > MaximumPlayers - 1) return false;
            _offlinePractice = true;
            _host = true;
            _localName = CleanName(displayName);
            _localCharacterId = NormalizeCharacter(characterId);
            _joinCode = string.Empty;
            _engine = new ExplodingKittensEngine();
            if (!_engine.AddPlayer(_offlineHumanId, _localName, _localCharacterId)) return ResetFailedPractice();
            for (int i = 0; i < botCount; i++)
            {
                int characterIdForBot = (characterId + i + 1) % CatCharacterCatalog.Count;
                if (!_engine.AddBot(_nextBotClientId--, $"AI {i + 1}", characterIdForBot)) return ResetFailedPractice();
            }
            if (!_engine.StartGame(Environment.TickCount)) return ResetFailedPractice();
            StatusChanged?.Invoke("Đang chơi Mèo Nổ ngoại tuyến với AI.");
            BroadcastState();
            return true;
        }

        public bool AddAIBotToRoom()
        {
            if (!CanAddAIBot) return false;
            int characterId = (_engine.BotCount + 1) % CatCharacterCatalog.Count;
            if (!_engine.AddBot(_nextBotClientId--, $"AI {_engine.BotCount + 1}", characterId)) return false;
            BroadcastState();
            return true;
        }

        private bool ResetFailedPractice()
        {
            _offlinePractice = false;
            _host = false;
            _engine = new ExplodingKittensEngine();
            StatusChanged?.Invoke("Không thể bắt đầu ván. Hãy thử lại.");
            return false;
        }

        public async void CreateRoom(string displayName, int characterId = 0)
        {
            if (_busy || IsConnected) return;
            _localName = CleanName(displayName);
            _localCharacterId = NormalizeCharacter(characterId);
            _busy = true;
            StatusChanged?.Invoke("Đang kết nối dịch vụ phòng chơi...");
            try
            {
                await EnsureServicesReady();
                Allocation allocation = await RelayService.Instance.CreateAllocationAsync(MaximumPlayers - 1);
                _joinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
                _transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, "dtls"));
                _host = true;
                if (!_networkManager.StartHost()) throw new InvalidOperationException("Không thể khởi động máy chủ phòng.");
                RegisterNetworkMessages();
                _engine.AddPlayer(_networkManager.LocalClientId, _localName, _localCharacterId);
                StatusChanged?.Invoke("Đã tạo phòng. Gửi mã cho bạn bè.");
                BroadcastState();
                _ = JoinVoiceChannelAsync(_localName);
            }
            catch (Exception exception)
            {
                _host = false;
                _joinCode = string.Empty;
                StatusChanged?.Invoke(ExplainConnectionError(exception));
            }
            finally { _busy = false; }
        }

        public async void JoinRoom(string displayName, string code, int characterId = 0)
        {
            if (_busy || IsConnected) return;
            _localName = CleanName(displayName);
            _localCharacterId = NormalizeCharacter(characterId);
            _joinCode = (code ?? string.Empty).Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(_joinCode))
            {
                StatusChanged?.Invoke("Nhập mã phòng trước khi tham gia.");
                return;
            }
            _busy = true;
            StatusChanged?.Invoke("Đang tìm phòng...");
            try
            {
                await EnsureServicesReady();
                JoinAllocation allocation = await RelayService.Instance.JoinAllocationAsync(_joinCode);
                _transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, "dtls"));
                _host = false;
                if (!_networkManager.StartClient()) throw new InvalidOperationException("Không thể kết nối tới phòng.");
                RegisterNetworkMessages();
                StatusChanged?.Invoke("Đang kết nối với chủ phòng...");
                _ = JoinVoiceChannelAsync(_localName);
            }
            catch (Exception exception)
            {
                _host = false;
                StatusChanged?.Invoke(ExplainConnectionError(exception));
            }
            finally { _busy = false; }
        }

        public void StartGame() => SendCommand(new CommandPayload { Kind = (int)CommandKind.Start });
        public void PlayCard(int cardId) => SendCommand(new CommandPayload { Kind = (int)CommandKind.Play, CardId = cardId });
        public void PlayCombo(int[] cardIds) => SendCommand(new CommandPayload { Kind = (int)CommandKind.PlayCombo, CardIds = cardIds });
        public void DrawCard() => SendCommand(new CommandPayload { Kind = (int)CommandKind.Draw });
        public void DefuseBomb() => SendCommand(new CommandPayload { Kind = (int)CommandKind.Defuse });
        public void ChooseDrawCard(int cardId) => SendCommand(new CommandPayload { Kind = (int)CommandKind.ChooseDraw, CardId = cardId });

        public void SendChatMessage(string message)
        {
            string cleaned = CleanChat(message);
            if (string.IsNullOrWhiteSpace(cleaned)) return;
            if (_offlinePractice)
            {
                ChatReceived?.Invoke(new CatChatLine { DisplayName = _localName, CharacterId = _localCharacterId, Message = cleaned });
                return;
            }
            if (!IsConnected)
            {
                StatusChanged?.Invoke("Vào phòng rồi mới chat được.");
                return;
            }
            if (_host)
            {
                BroadcastChat(new CatChatLine { DisplayName = _localName, CharacterId = _localCharacterId, Message = cleaned });
                return;
            }
            SendNamedJsonToServer(ChatMessage, JsonUtility.ToJson(new CatChatLine { DisplayName = _localName, CharacterId = _localCharacterId, Message = cleaned }));
        }

        public async void ToggleMicrophone()
        {
            if (_micBusy) return;
            if (!_voiceJoined)
            {
                VoiceStateChanged?.Invoke(false, "Mic sẽ bật khi dịch vụ voice chat đã kết nối.");
                return;
            }
            _micBusy = true;
            try
            {
                _micEnabled = !_micEnabled;
                await VivoxService.Instance.SetChannelTransmissionModeAsync(
                    _micEnabled ? TransmissionMode.Single : TransmissionMode.None,
                    _micEnabled ? _voiceChannel : null);
                VoiceStateChanged?.Invoke(_micEnabled, _micEnabled ? "Mic đang bật" : "Mic đang tắt");
            }
            catch (Exception exception)
            {
                _micEnabled = false;
                VoiceStateChanged?.Invoke(false, "Không bật được mic: " + exception.Message);
            }
            finally { _micBusy = false; }
        }

        public void LeaveRoom()
        {
            _ = LeaveVoiceAsync();
            UnregisterNetworkMessages();
            if (_networkManager != null && _networkManager.IsListening) _networkManager.Shutdown();
            _host = false;
            _offlinePractice = false;
            _joinCode = string.Empty;
            _engine = new ExplodingKittensEngine();
            HandReceived?.Invoke(new CatHandSnapshot { Cards = Array.Empty<ExplodingKittensCard>(), PeekedCards = Array.Empty<ExplodingKittensCard>() });
            SnapshotReceived?.Invoke(_engine.CreateSnapshot());
            VoiceStateChanged?.Invoke(false, "Đã rời voice chat.");
            StatusChanged?.Invoke("Đã rời phòng.");
        }

        private void ConfigureNetworkManager()
        {
            GameObject networkObject = _networkObject = new GameObject("CatGameNetwork");
            networkObject.SetActive(false);
            _transport = networkObject.AddComponent<UnityTransport>();
            _networkManager = networkObject.AddComponent<NetworkManager>();
            _networkManager.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = _transport,
                ConnectionApproval = false,
                EnableSceneManagement = false
            };
            _networkManager.OnClientConnectedCallback += HandleClientConnected;
            _networkManager.OnClientDisconnectCallback += HandleClientDisconnected;
            networkObject.SetActive(true);
        }

        private async Task EnsureServicesReady()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized) await UnityServices.InitializeAsync();
            if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        private async Task JoinVoiceChannelAsync(string displayName)
        {
            if (string.IsNullOrWhiteSpace(_joinCode) || _offlinePractice || _voiceConnecting) return;
            _voiceConnecting = true;
            try
            {
                await EnsureServicesReady();
                if (!_vivoxInitialized)
                {
                    await VivoxService.Instance.InitializeAsync();
                    _vivoxInitialized = true;
                }
                if (!_vivoxLoggedIn)
                {
                    await VivoxService.Instance.LoginAsync(new LoginOptions { DisplayName = CleanName(displayName) });
                    _vivoxLoggedIn = true;
                }
                _voiceChannel = "catroom" + new string(_joinCode.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
                await VivoxService.Instance.JoinGroupChannelAsync(_voiceChannel, ChatCapability.AudioOnly);
                _voiceJoined = true;
                await VivoxService.Instance.SetChannelTransmissionModeAsync(TransmissionMode.None);
                _micEnabled = false;
                VoiceStateChanged?.Invoke(false, "Voice đã kết nối · mic đang tắt");
            }
            catch (Exception exception)
            {
                if (_voiceJoined) await LeaveVoiceAsync();
                _micEnabled = false;
                VoiceStateChanged?.Invoke(false, "Voice chưa sẵn sàng. Bật Vivox trong Unity Services để dùng mic.");
                Debug.LogWarning("Vivox room join failed: " + exception.Message);
            }
            finally { _voiceConnecting = false; }
        }

        private async Task LeaveVoiceAsync()
        {
            string channel = _voiceChannel;
            _voiceJoined = false;
            _micEnabled = false;
            _voiceChannel = string.Empty;
            try
            {
                if (!string.IsNullOrEmpty(channel)) await VivoxService.Instance.LeaveChannelAsync(channel);
            }
            catch (Exception exception) { Debug.LogWarning("Vivox leave failed: " + exception.Message); }
        }

        private void RegisterNetworkMessages()
        {
            if (_messagesRegistered) return;
            CustomMessagingManager messages = _networkManager.CustomMessagingManager;
            messages.RegisterNamedMessageHandler(CommandMessage, HandleCommandMessage);
            messages.RegisterNamedMessageHandler(SnapshotMessage, HandleSnapshotMessage);
            messages.RegisterNamedMessageHandler(HandMessage, HandleHandMessage);
            messages.RegisterNamedMessageHandler(ErrorMessage, HandleErrorMessage);
            messages.RegisterNamedMessageHandler(ChatMessage, HandleChatMessage);
            _messagesRegistered = true;
        }

        private void HandleClientConnected(ulong clientId)
        {
            if (_host)
            {
                if (clientId == _networkManager.LocalClientId)
                {
                    if (_engine.AddPlayer(clientId, _localName, _localCharacterId)) BroadcastState();
                    return;
                }
                if (_engine.Phase != CatGamePhase.Lobby || _engine.PlayerCount >= MaximumPlayers)
                {
                    _networkManager.DisconnectClient(clientId);
                    return;
                }
                _engine.AddPlayer(clientId, $"Người chơi {_engine.PlayerCount + 1}");
                BroadcastState();
                return;
            }
            if (clientId == _networkManager.LocalClientId)
            {
                SendCommand(new CommandPayload { Kind = (int)CommandKind.Hello, DisplayName = _localName, CharacterId = _localCharacterId });
                StatusChanged?.Invoke("Đã vào phòng. Mic đang tắt.");
            }
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            if (_host)
            {
                _engine.RemovePlayer(clientId);
                BroadcastState();
            }
            else if (clientId == NetworkManager.ServerClientId || clientId == _networkManager.LocalClientId)
            {
                _ = LeaveVoiceAsync();
                StatusChanged?.Invoke("Kết nối với chủ phòng đã ngắt. Hãy rời về màn hình chính.");
            }
        }

        private void SendCommand(CommandPayload payload)
        {
            if (_offlinePractice)
            {
                HandleCommand(_offlineHumanId, payload);
                return;
            }
            if (!IsConnected)
            {
                StatusChanged?.Invoke("Bạn chưa kết nối phòng.");
                return;
            }
            if (_host) HandleCommand(_networkManager.LocalClientId, payload);
            else SendNamedJsonToServer(CommandMessage, JsonUtility.ToJson(payload));
        }

        private void SendNamedJsonToServer(string messageName, string json)
        {
            using (var writer = new FastBufferWriter(8192, Allocator.Temp))
            {
                writer.WriteValueSafe(json);
                _networkManager.CustomMessagingManager.SendNamedMessage(messageName, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        private void HandleCommandMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (!_host) return;
            reader.ReadValueSafe(out string json);
            CommandPayload payload = JsonUtility.FromJson<CommandPayload>(json);
            if (payload != null) HandleCommand(senderClientId, payload);
        }

        private void HandleCommand(ulong senderClientId, CommandPayload payload)
        {
            string error = string.Empty;
            bool accepted = false;
            CommandKind kind = (CommandKind)payload.Kind;
            if (kind == CommandKind.Hello)
            {
                if (_engine.Phase == CatGamePhase.Lobby && _engine.AddPlayer(senderClientId, payload.DisplayName, payload.CharacterId))
                {
                    _engine.RenamePlayer(senderClientId, payload.DisplayName, payload.CharacterId);
                    accepted = true;
                }
                else error = "Phòng đã đủ người hoặc ván đã bắt đầu.";
            }
            else if (kind == CommandKind.Start)
            {
                if (senderClientId != NetworkManager.ServerClientId) error = "Chỉ chủ phòng mới được bắt đầu.";
                else if (!_engine.StartGame(Environment.TickCount)) error = "Cần ít nhất 2 người để chơi.";
                else accepted = true;
            }
            else if (kind == CommandKind.Play) accepted = _engine.PlayCard(senderClientId, payload.CardId, Time.unscaledTime, out error);
            else if (kind == CommandKind.PlayCombo) accepted = _engine.PlayColorCombo(senderClientId, payload.CardIds, out error);
            else if (kind == CommandKind.Draw) accepted = _engine.DrawCard(senderClientId, Time.unscaledTime, out error);
            else if (kind == CommandKind.Defuse) accepted = _engine.DefuseBomb(senderClientId, out error);
            else if (kind == CommandKind.ChooseDraw) accepted = _engine.ChooseDrawCard(senderClientId, payload.CardId, out error);

            if (accepted) BroadcastState();
            else if (!string.IsNullOrEmpty(error))
            {
                bool isLocalPlayer = _offlinePractice
                    ? senderClientId == _offlineHumanId
                    : _networkManager != null && senderClientId == _networkManager.LocalClientId;
                if (isLocalPlayer) StatusChanged?.Invoke(error);
                else SendTextToClient(senderClientId, ErrorMessage, error);
            }
        }

        private void HandleChatMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (!_host) return;
            reader.ReadValueSafe(out string json);
            CatChatLine line = JsonUtility.FromJson<CatChatLine>(json);
            if (line == null) return;
            CatPlayerSnapshot[] players = _engine.CreateSnapshot().Players;
            CatPlayerSnapshot player = players.FirstOrDefault(item => item.ClientId == senderClientId.ToString());
            if (player == null || player.IsEliminated) return;
            line.DisplayName = player.DisplayName;
            line.CharacterId = player.CharacterId;
            line.Message = CleanChat(line.Message);
            if (string.IsNullOrWhiteSpace(line.Message)) return;
            BroadcastChat(line);
        }

        private void BroadcastChat(CatChatLine line)
        {
            ChatReceived?.Invoke(line);
            if (!_networkManager.IsListening || !_host) return;
            string json = JsonUtility.ToJson(line);
            foreach (ulong clientId in _networkManager.ConnectedClientsIds)
                if (clientId != _networkManager.LocalClientId) SendTextToClient(clientId, ChatMessage, json);
        }

        private void BroadcastState()
        {
            if (_engine == null) return;
            CatGameSnapshot snapshot = _engine.CreateSnapshot();
            string json = JsonUtility.ToJson(snapshot);
            SnapshotReceived?.Invoke(snapshot);
            if (_engine.IsBotTurn) _botActionAt = Time.unscaledTime + UnityEngine.Random.Range(1.35f, 2.35f);
            if (_offlinePractice)
            {
                HandReceived?.Invoke(_engine.CreateHandSnapshot(_offlineHumanId));
                return;
            }
            if (!_networkManager.IsListening || !_host) return;
            foreach (ulong clientId in _networkManager.ConnectedClientsIds)
            {
                if (clientId != _networkManager.LocalClientId) SendTextToClient(clientId, SnapshotMessage, json);
                CatHandSnapshot hand = _engine.CreateHandSnapshot(clientId);
                string handJson = JsonUtility.ToJson(hand);
                if (clientId == _networkManager.LocalClientId) HandReceived?.Invoke(hand);
                else SendTextToClient(clientId, HandMessage, handJson);
            }
        }

        private void SendTextToClient(ulong clientId, string messageName, string value)
        {
            if (!_networkManager.IsListening || !_networkManager.ConnectedClientsIds.Contains(clientId)) return;
            using (var writer = new FastBufferWriter(8192, Allocator.Temp))
            {
                writer.WriteValueSafe(value);
                _networkManager.CustomMessagingManager.SendNamedMessage(messageName, clientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        private void HandleSnapshotMessage(ulong senderClientId, FastBufferReader reader)
        {
            reader.ReadValueSafe(out string json);
            CatGameSnapshot snapshot = JsonUtility.FromJson<CatGameSnapshot>(json);
            if (snapshot != null) SnapshotReceived?.Invoke(snapshot);
        }

        private void HandleHandMessage(ulong senderClientId, FastBufferReader reader)
        {
            reader.ReadValueSafe(out string json);
            CatHandSnapshot hand = JsonUtility.FromJson<CatHandSnapshot>(json);
            if (hand == null) return;
            if (hand.Cards == null) hand.Cards = Array.Empty<ExplodingKittensCard>();
            if (hand.PeekedCards == null) hand.PeekedCards = Array.Empty<ExplodingKittensCard>();
            if (hand.DrawChoices == null) hand.DrawChoices = Array.Empty<ExplodingKittensCard>();
            HandReceived?.Invoke(hand);
        }

        private void HandleErrorMessage(ulong senderClientId, FastBufferReader reader)
        {
            reader.ReadValueSafe(out string message);
            StatusChanged?.Invoke(message);
        }

        private void UnregisterNetworkMessages()
        {
            if (!_messagesRegistered || _networkManager == null || _networkManager.CustomMessagingManager == null) return;
            CustomMessagingManager messages = _networkManager.CustomMessagingManager;
            messages.UnregisterNamedMessageHandler(CommandMessage);
            messages.UnregisterNamedMessageHandler(SnapshotMessage);
            messages.UnregisterNamedMessageHandler(HandMessage);
            messages.UnregisterNamedMessageHandler(ErrorMessage);
            messages.UnregisterNamedMessageHandler(ChatMessage);
            _messagesRegistered = false;
        }

        private void OnDestroy()
        {
            _ = LeaveVoiceAsync();
            UnregisterNetworkMessages();
            if (_networkManager != null)
            {
                _networkManager.OnClientConnectedCallback -= HandleClientConnected;
                _networkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
                if (_networkManager.IsListening) _networkManager.Shutdown();
            }
            if (_networkObject != null) Destroy(_networkObject);
        }

        private static int NormalizeCharacter(int id) => ((id % CatCharacterCatalog.Count) + CatCharacterCatalog.Count) % CatCharacterCatalog.Count;

        private static string CleanName(string name)
        {
            string value = string.IsNullOrWhiteSpace(name) ? "Người chơi" : name.Trim();
            return value.Length > 18 ? value.Substring(0, 18) : value;
        }

        private static string CleanChat(string message)
        {
            string value = string.IsNullOrWhiteSpace(message) ? string.Empty : message.Trim().Replace("\n", " ").Replace("\r", " ");
            return value.Length > 120 ? value.Substring(0, 120) : value;
        }

        private static string ExplainConnectionError(Exception exception)
        {
            string detail = exception != null ? exception.Message : "Không rõ lỗi";
            return "Không kết nối được dịch vụ online. Kiểm tra Unity Services/Relay và thử lại. " + detail;
        }
    }
}
