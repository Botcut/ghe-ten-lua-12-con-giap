using System;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using TikTokBattleChaos.Core;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

namespace TikTokBattleChaos.Presentation
{
    [Serializable]
    public sealed class RocketChatMessage
    {
        public int SenderPlayerId = -1;
        public string SenderName;
        public int ZodiacId;
        public string Text;
    }

    [Serializable]
    public sealed class RocketEmoteMessage
    {
        public int SenderPlayerId = -1;
        public string SenderName;
        public int ZodiacId;
        public int EmoteId;
    }

    public readonly struct RocketEmoteDef
    {
        public readonly int Id;
        public readonly string ButtonLabel;
        public readonly string BubbleText;
        public readonly ZodiacPose Pose;
        public readonly Color AccentColor;

        public RocketEmoteDef(int id, string buttonLabel, string bubbleText, ZodiacPose pose, Color accentColor)
        {
            Id = id;
            ButtonLabel = buttonLabel;
            BubbleText = bubbleText;
            Pose = pose;
            AccentColor = accentColor;
        }
    }

    public static class RocketEmoteCatalog
    {
        public static readonly RocketEmoteDef[] All =
        {
            new RocketEmoteDef(0, "Haha!", "Haha! Cà khịa nhẹ thôi!", ZodiacPose.GoofyDance, new Color(0.98f, 0.78f, 0.18f)),
            new RocketEmoteDef(1, "Dễ ợt", "Tưởng thế nào, dễ ợt!", ZodiacPose.PeaceSign, new Color(0.24f, 0.86f, 0.62f)),
            new RocketEmoteDef(2, "Xin tha", "Xin tha đi mà, đừng đánh tui!", ZodiacPose.Begging, new Color(0.42f, 0.74f, 0.98f)),
            new RocketEmoteDef(3, "Cay quá", "Cay thế nhờ, nhớ mặt đó!", ZodiacPose.AngryScowl, new Color(0.96f, 0.34f, 0.28f)),
            new RocketEmoteDef(4, "Gáy sớm", "Nhân phẩm đỉnh cao!", ZodiacPose.HappyJump, new Color(0.98f, 0.56f, 0.18f)),
            new RocketEmoteDef(5, "Hú hồn", "Hú hồn chim én, suýt bay màu!", ZodiacPose.CowerFear, new Color(0.76f, 0.48f, 0.98f))
        };

        public static RocketEmoteDef Get(int emoteId)
        {
            int idx = Mathf.Clamp(emoteId, 0, All.Length - 1);
            return All[idx];
        }
    }

    /// <summary>
    /// Unified Online + LAN Direct IP + Offline AI session layer for "Ghế Tên Lửa — 12 Con Giáp" v2.0.
    /// - Host runs RocketChairGameEngine authoritatively.
    /// - Supports Unity Relay rooms (join code), LAN/Localhost Direct IP (ip:port) for instant local 2-4 PC testing,
    ///   and 1-click Offline AI matches.
    /// - Enforces strict privacy: RocketPrivateSnapshot (hand + secret peeks) is sent ONLY to the owning client.
    /// - Optional Vivox voice chat + room text chat.
    /// </summary>
    public sealed class RocketOnlineSession : MonoBehaviour
    {
        private const string MsgCommand = "gtl_cmd_v2";
        private const string MsgState = "gtl_state_v2";
        private const string MsgPublic = "gtl_pub_v2";
        private const string MsgPrivate = "gtl_priv_v2";
        private const string MsgError = "gtl_err_v2";
        private const string MsgChat = "gtl_chat_v2";
        private const string MsgEmote = "gtl_emote_v2";
        private const string MsgPing = "gtl_ping_v2";
        private const string MsgVoice = "gtl_voice_v2";
        public const int MaxPlayers = RocketChairGameEngine.MaxSupportedPlayers;
        private const ushort DefaultLanPort = 7779;
        private int _roomMaxPlayers = 4;
        private RocketRoomRules _pendingRules = RocketRoomRules.Default();
        public int RoomMaxPlayers => _engine != null ? _engine.MaxRoomPlayers : _roomMaxPlayers;
        public RocketRoomRules ActiveRoomRules => _engine != null ? _engine.RoomRules : _pendingRules;

        [Serializable]
        private sealed class StateBundlePayload
        {
            public RocketPublicSnapshot Public;
            public RocketPrivateSnapshot Private;
        }

        private enum CmdKind
        {
            Hello,
            Rename,
            StartMatch,
            PlayCard,
            DrawCard,
            ResolveDotLua,
            PassReaction,
            BegGive,
            BlindPick,
            InfinityPick,
            AdvanceHeavenEye,
            ButReorder,
            TreasureBury,
            PlayColorCombo,
            GoldenWagerCards,
            GoldenWagerGuess,
            GoldenWagerReveal,
            TricksterPickOwn,
            TricksterPickTarget,
            SetRoomRules
        }

        [Serializable]
        private sealed class CmdPayload
        {
            public int Kind;
            public int CardId;
            public int TargetId;
            public int IndexArg;
            public bool BoolArg;
            public int[] IntArray;
            public int ZodiacId;
            public string DisplayName;
        }

        private NetworkManager _nm;
        private UnityTransport _transport;
        private GameObject _netObj;
        private RocketChairGameEngine _engine;

        private bool _host;
        private bool _offline;
        private bool _busy;
        private bool _messagesRegistered;
        private string _localName = "Người chơi";
        private int _localZodiacId = 3;
        private string _roomCode = string.Empty;
        private int _nextBotCounter = 1;
        private float _botThinkTimer = 0.75f;
        private float _pauseBotGuardTimer = 0f;
        private float _pingSendTimer = 1.0f;
        public bool PauseHostBots { get; set; }
        public int PingMs { get; private set; } = -1;
        public string RelayRegion { get; private set; } = string.Empty;

        // Built-in low-latency Voice Chat over Netcode/Relay/LAN (zero external Vivox config needed!)
        private RocketVoiceChat _voice;
        private bool _micEnabled;

        public event Action<RocketPublicSnapshot, RocketPrivateSnapshot> StateBundleReceived;
        public event Action<RocketPublicSnapshot> PublicSnapshotReceived;
        public event Action<RocketPrivateSnapshot> PrivateSnapshotReceived;
        public event Action<string> StatusChanged;
        public event Action<RocketChatMessage> ChatReceived;
        public event Action<RocketEmoteMessage> EmoteReceived;
        public event Action<bool, string> VoiceChanged;
        public event Action<bool, string> VoiceSpeakingChanged;
        public event Action VoiceSettingsChanged;
        public event Action<bool, string> MicPermissionRequired;

        public bool IsHost => _host;
        public bool IsOffline => _offline;
        public bool IsConnected => _offline || (_nm != null && _nm.IsListening);
        public string RoomCode => _roomCode;
        public bool IsMicEnabled => _micEnabled;
        public bool HasMicPermission => _voice == null || _voice.HasMicPermission;
        public RocketVoiceChat VoiceChat => _voice;
        public bool IsLocalSpeaking => _voice != null && _voice.IsLocalSpeaking;
        public float MicGain => _voice != null ? _voice.MicGain : RocketVoiceCodec.DefaultMicGain;
        public bool AutoBoostEnabled => _voice == null || _voice.AutoBoostEnabled;
        public float NoiseGate => _voice != null ? _voice.NoiseGate : RocketVoiceCodec.DefaultNoiseGate;
        public bool EchoCancellationEnabled => _voice == null || _voice.EchoCancellationEnabled;
        public bool IsHardwareAecActive => _voice != null && _voice.IsHardwareAecActive;
        public bool MicTestLoopbackEnabled => _voice != null && _voice.MicTestLoopbackEnabled;
        public float LocalMicLevel => _voice != null ? _voice.LocalMicLevel : 0f;
        public RocketChairGameEngine HostEngine => _host ? _engine : null;
        public int LocalPlayerId { get; private set; } = 0;

        public bool CanAddBot => _host && !_offline && _engine != null &&
            _engine.Phase == RocketGamePhase.Lobby && _engine.Players.Count < _engine.MaxRoomPlayers;

        private void Awake()
        {
            // Keep Host & Client ticking smoothly at full speed even when PC window isn't focused!
            UnityEngine.Application.runInBackground = true;
            EnsureInitialized();
        }

        private void Start()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 2; i++)
            {
                if (args[i] == "-gtl-net-smoke")
                {
                    StartCoroutine(RunNetSmokeCoroutine(args[i + 1], args[i + 2]));
                    break;
                }
            }
        }

        private System.Collections.IEnumerator RunNetSmokeCoroutine(string mode, string dir)
        {
            RocketPublicSnapshot lastPub = null;
            RocketPrivateSnapshot lastPriv = null;
            string lastStatus = "";
            string lastChat = "";
            PublicSnapshotReceived += p => lastPub = p;
            PrivateSnapshotReceived += p => lastPriv = p;
            StatusChanged += s => { lastStatus = s; Debug.Log("[GTL-SMOKE] STATUS: " + s); };
            ChatReceived += c => { lastChat = c.SenderName + ":" + c.Text; Debug.Log("[GTL-SMOKE] CHAT: " + lastChat); };

            yield return new WaitForSeconds(0.5f);
            string codeFile = System.IO.Path.Combine(dir, "room_code.txt");
            string resultFile = System.IO.Path.Combine(dir, mode.StartsWith("host") ? "host_result.txt" : "client_result.txt");

            if (mode == "host-relay" || mode == "host-lan")
            {
                if (mode == "host-relay") CreateOnlineRoom("HostPlayer", 3);
                else CreateLanRoom("HostPlayer", 3);

                float t = 0f;
                while (string.IsNullOrEmpty(_roomCode) && t < 20f) { t += Time.deltaTime; yield return null; }
                if (string.IsNullOrEmpty(_roomCode))
                {
                    System.IO.File.WriteAllText(resultFile, "FAIL|no_room_code|status=" + lastStatus);
                    UnityEngine.Application.Quit(1);
                    yield break;
                }
                string shareCode = mode == "host-lan" ? "127.0.0.1:7779" : _roomCode;
                System.IO.File.WriteAllText(codeFile, shareCode);
                Debug.Log("[GTL-SMOKE] HOST READY code=" + _roomCode + " share=" + shareCode);

                // Wait for remote client to join & send Hello
                t = 0f;
                while ((_engine == null || _engine.Players.Count < 2 || _engine.Players[1].Name != "FriendPlayer") && t < 25f)
                {
                    t += Time.deltaTime;
                    yield return null;
                }
                if (_engine == null || _engine.Players.Count < 2)
                {
                    System.IO.File.WriteAllText(resultFile, "FAIL|client_never_joined|code=" + _roomCode + "|players=" + (_engine?.Players.Count ?? 0) + "|status=" + lastStatus);
                    UnityEngine.Application.Quit(2);
                    yield break;
                }

                RequestStartMatch();
                t = 0f;
                while (string.IsNullOrEmpty(lastChat) && t < 10f) { t += Time.deltaTime; yield return null; }
                int hostHand = lastPriv?.Hand?.Length ?? 0;
                System.IO.File.WriteAllText(resultFile,
                    $"PASS|mode={mode}|code={_roomCode}|players={_engine.Players.Count}|p1={_engine.Players[1].Name}|phase={_engine.Phase}|hostHand={hostHand}|chat={lastChat}");
                yield return new WaitForSeconds(1.0f);
                LeaveRoomInternal(true);
                UnityEngine.Application.Quit(0);
            }
            else if (mode == "client-relay" || mode == "client-lan")
            {
                float t = 0f;
                while (!System.IO.File.Exists(codeFile) && t < 25f) { t += Time.deltaTime; yield return null; }
                if (!System.IO.File.Exists(codeFile))
                {
                    System.IO.File.WriteAllText(resultFile, "FAIL|no_code_file");
                    UnityEngine.Application.Quit(1);
                    yield break;
                }
                string code = System.IO.File.ReadAllText(codeFile).Trim();
                JoinOnlineRoom("FriendPlayer", code, 7);

                t = 0f;
                while ((lastPub == null || (RocketGamePhase)lastPub.Phase != RocketGamePhase.Playing || lastPriv == null || lastPriv.Hand == null || lastPriv.Hand.Length == 0) && t < 30f)
                {
                    t += Time.deltaTime;
                    yield return null;
                }
                if (lastPub == null || (RocketGamePhase)lastPub.Phase != RocketGamePhase.Playing || lastPriv == null || lastPriv.Hand == null || lastPriv.Hand.Length == 0)
                {
                    System.IO.File.WriteAllText(resultFile,
                        $"FAIL|never_entered_playing|code={code}|phase={(lastPub != null ? ((RocketGamePhase)lastPub.Phase).ToString() : "null")}|pid={lastPriv?.PlayerId ?? -1}|hand={lastPriv?.Hand?.Length ?? 0}|status={lastStatus}");
                    UnityEngine.Application.Quit(2);
                    yield break;
                }

                SendChat("HelloOnlineOK");
                System.IO.File.WriteAllText(resultFile,
                    $"PASS|mode={mode}|code={code}|pid={lastPriv.PlayerId}|players={lastPub.Players?.Length ?? 0}|phase={(RocketGamePhase)lastPub.Phase}|clientHand={lastPriv.Hand.Length}|status={lastStatus}");
                yield return new WaitForSeconds(1.5f);
                LeaveRoomInternal(true);
                UnityEngine.Application.Quit(0);
            }
        }

        public void EnsureInitialized()
        {
            if (_engine == null) _engine = new RocketChairGameEngine();
            if (UnityEngine.Application.isPlaying && _nm == null)
                ConfigureNetwork();
            if (_voice == null)
            {
                _voice = gameObject.GetComponent<RocketVoiceChat>() ?? gameObject.AddComponent<RocketVoiceChat>();
                _voice.LoadAudioPreferences();
                _voice.EncodedFrameReady += OnLocalVoiceFrameReady;
                _voice.MicStateChanged += OnLocalMicStateChanged;
                _voice.SpeakingStateChanged += OnVoiceSpeakingStateChanged;
                _voice.VoiceSettingsChanged += OnVoiceSettingsChanged;
                _voice.MicPermissionRequired += OnMicPermissionRequired;
            }
        }

        private void Update()
        {
            // Lightweight RTT Ping measurement every 2.5s for remote Online/LAN clients
            if (!_offline && !_host && _nm != null && _nm.IsListening && _nm.IsConnectedClient)
            {
                _pingSendTimer -= Time.unscaledDeltaTime;
                if (_pingSendTimer <= 0f)
                {
                    _pingSendTimer = 2.5f;
                    SendPingToServer();
                }
            }

            if (!_host || _engine == null || !_engine.IsPlaying) return;

            // Tick 15s disconnect grace -> automatic AI takeover!
            if (_engine.TickReconnectGrace(Time.deltaTime))
                BroadcastAll();

            if (_engine.ActiveInteraction == RocketInteractionKind.ReactionWindow)
            {
                if (_engine.TickReactionTimer(Time.deltaTime))
                    BroadcastAll();
                return;
            }

            if (PauseHostBots)
            {
                _pauseBotGuardTimer += Time.deltaTime;
                if (_pauseBotGuardTimer < 16.0f) return;
                PauseHostBots = false;
                _pauseBotGuardTimer = 0f;
            }
            else
            {
                _pauseBotGuardTimer = 0f;
            }

            // Tick turn/interaction timeout timer (auto-draws or auto-resolves AFK player)
            if (_engine.TickTurnTimer(Time.deltaTime))
            {
                _botThinkTimer = 0.72f;
                BroadcastAll();
                return;
            }

            // Drive Bots AND Disconnected Players under Temporary AI Takeover!
            bool shouldBotAct = false;
            if (_engine.ActiveInteraction != RocketInteractionKind.None)
            {
                RocketPlayerState owner = _engine.GetPlayer(_engine.InteractionOwnerId);
                shouldBotAct = owner != null && (owner.IsBot || owner.AiTakeoverActive);
            }
            else if (_engine.CurrentPlayer != null)
            {
                shouldBotAct = _engine.CurrentPlayer.IsBot || _engine.CurrentPlayer.AiTakeoverActive;
            }

            if (shouldBotAct)
            {
                _botThinkTimer -= Time.deltaTime;
                if (_botThinkTimer <= 0f)
                {
                    _botThinkTimer = UnityEngine.Random.Range(0.65f, 1.05f);
                    _engine.ExecuteBotStep();
                    BroadcastAll();
                }
            }
        }

        // ============================================================
        // SESSION START / JOIN / LEAVE
        // ============================================================
        public void StartOfflineWithAI(string playerName, int zodiacId, int botCount = 3, int? seed = null, RocketRoomRules rules = null)
        {
            EnsureInitialized();
            LeaveRoomInternal(silent: true);
            _offline = true;
            _host = true;
            _localName = CleanName(playerName);
            _localZodiacId = ((zodiacId % 12) + 12) % 12;
            _roomCode = "OFFLINE";
            _engine = new RocketChairGameEngine();
            RocketRoomRules applied = rules != null
                ? rules.Clone()
                : new RocketRoomRules
                {
                    StartingFuseTurns = _pendingRules.StartingFuseTurns,
                    HellHazardMode = _pendingRules.HellHazardMode,
                    QuickMode = _pendingRules.QuickMode,
                    TurnTimerSeconds = 0f
                };
            _engine.SetRoomRules(applied);
            _engine.StartNewOfflineMatch(_localName, _localZodiacId, botCount, seed);
            LocalPlayerId = 0;
            _botThinkTimer = 1.0f;
            StatusChanged?.Invoke("Đang chơi ngoại tuyến với AI.");
            BroadcastAll();
        }

        public async void CreateOnlineRoom(string playerName, int zodiacId, int maxPlayers = 4, RocketRoomRules rules = null)
        {
            EnsureInitialized();
            if (_busy) return;
            LeaveRoomInternal(silent: true);
            await WaitForNetworkShutdownAsync();
            _localName = CleanName(playerName);
            _localZodiacId = ((zodiacId % 12) + 12) % 12;
            _roomMaxPlayers = Mathf.Clamp(maxPlayers, RocketChairGameEngine.MinSupportedPlayers, MaxPlayers);
            if (rules != null) _pendingRules = rules.Clone();
            _busy = true;
            StatusChanged?.Invoke($"Đang tạo phòng Online ({_roomMaxPlayers} người) qua Unity Relay...");
            try
            {
                await EnsureUnityServicesAsync();
                // Always allocate up to MaxPlayers-1 Relay connections so the Host can freely adjust room capacity (2..10) live in Lobby!
                Allocation alloc = await RelayService.Instance.CreateAllocationAsync(MaxPlayers - 1);
                RelayRegion = alloc.Region ?? string.Empty;
                _roomCode = await RelayService.Instance.GetJoinCodeAsync(alloc.AllocationId);
                _transport.SetRelayServerData(AllocationUtils.ToRelayServerData(alloc, "dtls"));
                _host = true;
                _offline = false;
                PingMs = 0;
                if (!_nm.StartHost()) throw new InvalidOperationException("Không khởi động được Host.");
                RegisterMessages();
                _engine = new RocketChairGameEngine { MaxRoomPlayers = _roomMaxPlayers };
                _engine.SetRoomRules(_pendingRules);
                RocketPlayerState p = _engine.AddLobbyPlayer(_nm.LocalClientId.ToString(), _localName, _localZodiacId, false);
                LocalPlayerId = p != null ? p.Id : 0;
                string regInfo = string.IsNullOrEmpty(RelayRegion) ? "" : $" [{RelayRegion}]";
                StatusChanged?.Invoke($"Đã tạo phòng Online ({_roomMaxPlayers} chỗ){regInfo}! Gửi mã [{_roomCode}] cho bạn bè vào chơi cùng!");
                BroadcastAll();
            }
            catch (Exception ex)
            {
                Debug.LogError("[GheTenLua Online] CreateOnlineRoom failed: " + ex);
                _host = false;
                _roomCode = string.Empty;
                StatusChanged?.Invoke($"Lỗi tạo phòng Online: {ex.Message} (Hoặc dùng 'TẠO PHÒNG LAN').");
            }
            finally { _busy = false; }
        }

        public async void JoinOnlineRoom(string playerName, string codeOrIp, int zodiacId)
        {
            EnsureInitialized();
            if (_busy) return;
            string cleaned = (codeOrIp ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(cleaned))
            {
                StatusChanged?.Invoke("Hãy nhập Mã phòng (Relay) hoặc địa chỉ IP LAN (vd: 192.168.1.x hoặc 127.0.0.1).");
                return;
            }

            // Auto-detect Direct LAN IP (contains '.' or ':') vs Unity Relay Join Code!
            if (cleaned.Contains(".") || cleaned.Contains(":") || cleaned.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            {
                JoinLanRoom(playerName, cleaned, zodiacId);
                return;
            }

            LeaveRoomInternal(silent: true);
            await WaitForNetworkShutdownAsync();
            _localName = CleanName(playerName);
            _localZodiacId = ((zodiacId % 12) + 12) % 12;
            _roomCode = cleaned.ToUpperInvariant();
            _busy = true;
            StatusChanged?.Invoke($"Đang vào phòng Online {_roomCode}...");
            try
            {
                await EnsureUnityServicesAsync();
                JoinAllocation alloc = await RelayService.Instance.JoinAllocationAsync(_roomCode);
                RelayRegion = alloc.Region ?? string.Empty;
                _transport.SetRelayServerData(AllocationUtils.ToRelayServerData(alloc, "dtls"));
                _host = false;
                _offline = false;
                PingMs = -1;
                _pingSendTimer = 0.4f;
                if (!_nm.StartClient()) throw new InvalidOperationException("Không kết nối được tới phòng.");
                RegisterMessages();
                StatusChanged?.Invoke($"Đã nối Relay phòng {_roomCode}, đang bắt tay với chủ phòng...");
            }
            catch (Exception ex)
            {
                Debug.LogError("[GheTenLua Online] JoinOnlineRoom failed: " + ex);
                _host = false;
                StatusChanged?.Invoke($"Không vào được phòng {_roomCode}: {ex.Message}");
            }
            finally { _busy = false; }
        }

        public async void CreateLanRoom(string playerName, int zodiacId, int maxPlayers = 4, RocketRoomRules rules = null)
        {
            EnsureInitialized();
            if (_busy) return;
            LeaveRoomInternal(silent: true);
            await WaitForNetworkShutdownAsync();
            _localName = CleanName(playerName);
            _localZodiacId = ((zodiacId % 12) + 12) % 12;
            _roomMaxPlayers = Mathf.Clamp(maxPlayers, RocketChairGameEngine.MinSupportedPlayers, MaxPlayers);
            if (rules != null) _pendingRules = rules.Clone();
            _transport.SetConnectionData("127.0.0.1", DefaultLanPort, "0.0.0.0");
            _host = true;
            _offline = false;
            if (!_nm.StartHost())
            {
                _host = false;
                StatusChanged?.Invoke("Không mở được cổng LAN 7779 (có thể đã có phòng khác đang mở).");
                return;
            }
            RegisterMessages();
            string lanIp = DetectLocalLanIpv4();
            _roomCode = $"{lanIp}:{DefaultLanPort}";
            _engine = new RocketChairGameEngine { MaxRoomPlayers = _roomMaxPlayers };
            _engine.SetRoomRules(_pendingRules);
            RocketPlayerState p = _engine.AddLobbyPlayer(_nm.LocalClientId.ToString(), _localName, _localZodiacId, false);
            LocalPlayerId = p != null ? p.Id : 0;
            StatusChanged?.Invoke($"Đã mở phòng LAN ({_roomMaxPlayers} chỗ)! Bạn cùng Wi-Fi nhập [{lanIp}] (cùng máy nhập 127.0.0.1) để vào!");
            BroadcastAll();
        }

        public async void JoinLanRoom(string playerName, string ipWithOptionalPort, int zodiacId)
        {
            EnsureInitialized();
            if (_busy) return;
            LeaveRoomInternal(silent: true);
            await WaitForNetworkShutdownAsync();
            _localName = CleanName(playerName);
            _localZodiacId = ((zodiacId % 12) + 12) % 12;
            string ip = ipWithOptionalPort.Trim();
            ushort port = DefaultLanPort;
            if (ip.Contains(":"))
            {
                string[] parts = ip.Split(':');
                ip = parts[0];
                ushort.TryParse(parts[1], out port);
            }
            if (ip.Equals("localhost", StringComparison.OrdinalIgnoreCase)) ip = "127.0.0.1";

            _transport.SetConnectionData(ip, port);
            _host = false;
            _offline = false;
            _roomCode = $"{ip}:{port}";
            if (!_nm.StartClient())
            {
                StatusChanged?.Invoke($"Không kết nối được tới {ip}:{port}.");
                return;
            }
            RegisterMessages();
            StatusChanged?.Invoke($"Đang kết nối LAN tới {ip}:{port}...");
        }

        public bool AddBotToOnlineLobby()
        {
            if (!CanAddBot) return false;
            var used = _engine.Players.Select(p => p.ZodiacId).ToHashSet();
            int z = Enumerable.Range(0, 12).FirstOrDefault(id => !used.Contains(id));
            _engine.AddLobbyPlayer($"bot_online_{_nextBotCounter}", $"AI {_nextBotCounter}", z, true);
            _nextBotCounter++;
            BroadcastAll();
            return true;
        }

        public bool SetOnlineLobbyMaxPlayers(int newMaxPlayers)
        {
            if (!_host || _engine == null || _engine.Phase != RocketGamePhase.Lobby) return false;
            int minAllowed = Mathf.Max(RocketChairGameEngine.MinSupportedPlayers, _engine.Players.Count);
            int clamped = Mathf.Clamp(newMaxPlayers, minAllowed, MaxPlayers);
            if (clamped == _engine.MaxRoomPlayers && clamped == _roomMaxPlayers) return false;
            _roomMaxPlayers = clamped;
            _engine.MaxRoomPlayers = clamped;
            StatusChanged?.Invoke($"Chủ phòng đã chỉnh giới hạn phòng thành {clamped} người!");
            BroadcastAll();
            return true;
        }

        public bool SetRoomRules(RocketRoomRules rules)
        {
            if (rules == null) return false;
            _pendingRules = rules.Clone();
            if (_host && _engine != null && _engine.Phase == RocketGamePhase.Lobby)
            {
                _engine.SetRoomRules(_pendingRules);
                BroadcastAll();
                return true;
            }
            return true;
        }

        public void LeaveRoom() => LeaveRoomInternal(silent: false);

        private void LeaveRoomInternal(bool silent)
        {
            if (_voice != null)
            {
                _voice.StopMic(silent ? string.Empty : "Mic: TẮT");
                _voice.ClearAllRemoteSpeakers();
            }
            _micEnabled = false;
            UnregisterMessages();
            if (_nm != null && _nm.IsListening) _nm.Shutdown();
            _host = false;
            _offline = false;
            _roomCode = string.Empty;
            RelayRegion = string.Empty;
            PingMs = -1;
            LocalPlayerId = 0;
            _engine = new RocketChairGameEngine();
            if (!silent)
            {
                StatusChanged?.Invoke("Đã rời phòng.");
                DeliverLocalState(_engine.CreatePublicSnapshot(), null);
            }
        }

        // ============================================================
        // GAMEPLAY COMMANDS (same API for Offline & Online!)
        // ============================================================
        public void RequestStartMatch() => SendCmd(new CmdPayload { Kind = (int)CmdKind.StartMatch });
        public void RequestRename(string newName)
        {
            string cleaned = RocketChairGameEngine.SanitizePlayerName(newName);
            if (string.IsNullOrEmpty(cleaned)) return;
            _localName = cleaned;
            if (!IsConnected) return;
            SendCmd(new CmdPayload { Kind = (int)CmdKind.Rename, DisplayName = cleaned });
        }
        public void RequestPlayCard(int cardId, int targetId = -1) => SendCmd(new CmdPayload { Kind = (int)CmdKind.PlayCard, CardId = cardId, TargetId = targetId });
        public void RequestDrawCard() => SendCmd(new CmdPayload { Kind = (int)CmdKind.DrawCard });
        public void RequestResolveDotLua(bool useDefuse, int insertIndex) => SendCmd(new CmdPayload { Kind = (int)CmdKind.ResolveDotLua, BoolArg = useDefuse, IndexArg = insertIndex });
        public void RequestPassReaction() => SendCmd(new CmdPayload { Kind = (int)CmdKind.PassReaction });
        public void RequestBegGive(int cardId) => SendCmd(new CmdPayload { Kind = (int)CmdKind.BegGive, CardId = cardId });
        public void RequestBlindPick(int index) => SendCmd(new CmdPayload { Kind = (int)CmdKind.BlindPick, IndexArg = index });
        public void RequestInfinityPick(int cardId) => SendCmd(new CmdPayload { Kind = (int)CmdKind.InfinityPick, CardId = cardId });
        public void RequestAdvanceHeavenEye() => SendCmd(new CmdPayload { Kind = (int)CmdKind.AdvanceHeavenEye });
        public void RequestButReorder(int[] cardIds) => SendCmd(new CmdPayload { Kind = (int)CmdKind.ButReorder, IntArray = cardIds });
        public void RequestTreasureBury(int topIdx) => SendCmd(new CmdPayload { Kind = (int)CmdKind.TreasureBury, IndexArg = topIdx });
        public void RequestPlayColorCombo(int[] cardIds, int targetId) =>
            SendCmd(new CmdPayload { Kind = (int)CmdKind.PlayColorCombo, IntArray = cardIds, TargetId = targetId });
        public void RequestGoldenWagerCards(int[] cardIds) =>
            SendCmd(new CmdPayload { Kind = (int)CmdKind.GoldenWagerCards, IntArray = cardIds });
        public void RequestGoldenWagerGuess(bool guessEven) =>
            SendCmd(new CmdPayload { Kind = (int)CmdKind.GoldenWagerGuess, BoolArg = guessEven });
        public void RequestGoldenWagerReveal() =>
            SendCmd(new CmdPayload { Kind = (int)CmdKind.GoldenWagerReveal });
        public void RequestTricksterPickOwn(int ownCardId) =>
            SendCmd(new CmdPayload { Kind = (int)CmdKind.TricksterPickOwn, CardId = ownCardId });
        public void RequestTricksterPickTarget(int targetIndex) =>
            SendCmd(new CmdPayload { Kind = (int)CmdKind.TricksterPickTarget, IndexArg = targetIndex });

        public void SendChat(string text)
        {
            string cleaned = (text ?? string.Empty).Trim().Replace("\n", " ").Replace("<", "").Replace(">", "");
            if (string.IsNullOrEmpty(cleaned)) return;
            if (cleaned.Length > 100) cleaned = cleaned.Substring(0, 100);
            string senderName = _localName;
            int senderZodiac = _localZodiacId;
            if (_host && _engine != null)
            {
                RocketPlayerState lp = _engine.GetPlayer(LocalPlayerId);
                if (lp != null) { senderName = lp.Name; senderZodiac = lp.ZodiacId; }
            }
            var msg = new RocketChatMessage
            {
                SenderPlayerId = LocalPlayerId,
                SenderName = senderName,
                ZodiacId = senderZodiac,
                Text = cleaned
            };
            if (_offline) { ChatReceived?.Invoke(msg); return; }
            if (!_nm.IsListening) return;
            if (_host) BroadcastChat(msg);
            else SendToServer(MsgChat, JsonUtility.ToJson(msg));
        }

        public void SendEmote(int emoteId)
        {
            int clamped = Mathf.Clamp(emoteId, 0, RocketEmoteCatalog.All.Length - 1);
            string senderName = _localName;
            int senderZodiac = _localZodiacId;
            if (_host && _engine != null)
            {
                RocketPlayerState lp = _engine.GetPlayer(LocalPlayerId);
                if (lp != null) { senderName = lp.Name; senderZodiac = lp.ZodiacId; }
            }
            var msg = new RocketEmoteMessage
            {
                SenderPlayerId = LocalPlayerId,
                SenderName = senderName,
                ZodiacId = senderZodiac,
                EmoteId = clamped
            };
            if (_offline) { EmoteReceived?.Invoke(msg); return; }
            if (_nm == null || !_nm.IsListening) return;
            if (_host) BroadcastEmote(msg);
            else SendToServer(MsgEmote, JsonUtility.ToJson(msg));
        }

        public void ToggleMic()
        {
            EnsureInitialized();
            if (_voice == null)
            {
                VoiceChanged?.Invoke(false, "Voice chat không khả dụng.");
                return;
            }
            _voice.ToggleMic();
        }

        public void RequestMicPermissionAgain()
        {
            EnsureInitialized();
            _voice?.RequestMicPermissionAgain();
        }

        public void OpenMicPermissionSettings()
        {
            EnsureInitialized();
            _voice?.OpenMicPermissionSettings();
        }

        private void OnMicPermissionRequired(bool needsSettings, string msg)
        {
            MicPermissionRequired?.Invoke(needsSettings, msg);
        }

        public void SetMicGain(float gain)
        {
            EnsureInitialized();
            _voice?.SetMicGain(gain);
        }

        public void SetAutoBoost(bool enabled)
        {
            EnsureInitialized();
            _voice?.SetAutoBoost(enabled);
        }

        public void SetNoiseGate(float gate)
        {
            EnsureInitialized();
            _voice?.SetNoiseGate(gate);
        }

        public void SetEchoCancellation(bool enabled)
        {
            EnsureInitialized();
            _voice?.SetEchoCancellation(enabled);
        }

        public void SetMicTestLoopback(bool enabled)
        {
            EnsureInitialized();
            _voice?.SetMicTestLoopback(enabled);
        }

        public float GetPlayerVoiceVolume(int playerId)
        {
            EnsureInitialized();
            return _voice != null ? _voice.GetPlayerVolume(playerId) : RocketVoiceCodec.DefaultPlayerVolume;
        }

        public bool IsPlayerVoiceMuted(int playerId)
        {
            EnsureInitialized();
            return _voice != null && _voice.IsPlayerMuted(playerId);
        }

        public float GetEffectivePlayerVoiceVolume(int playerId)
        {
            EnsureInitialized();
            return _voice != null ? _voice.GetEffectivePlayerVolume(playerId) : RocketVoiceCodec.DefaultPlayerVolume;
        }

        public void SetPlayerVoiceVolume(int playerId, float volume)
        {
            EnsureInitialized();
            _voice?.SetPlayerVolume(playerId, volume);
        }

        public void SetPlayerVoiceMuted(int playerId, bool muted)
        {
            EnsureInitialized();
            _voice?.SetPlayerMuted(playerId, muted);
        }

        public bool IsPlayerVoiceSpeaking(int playerId)
            => _voice != null && _voice.IsPlayerSpeaking(playerId);

        public float GetPlayerVoiceLevel(int playerId)
            => _voice != null ? _voice.GetPlayerVoiceLevel(playerId) : 0f;

        public void ResetVoiceMixerSettings()
        {
            EnsureInitialized();
            _voice?.ResetAllAudioSettings();
        }

        private void OnVoiceSettingsChanged()
        {
            VoiceSettingsChanged?.Invoke();
        }

        private void OnLocalMicStateChanged(bool on, string status)
        {
            _micEnabled = on;
            VoiceChanged?.Invoke(on, status);
            if (!on || _offline) return;
            StatusChanged?.Invoke(status);
        }

        private void OnVoiceSpeakingStateChanged(bool localSpeaking, string label)
        {
            VoiceSpeakingChanged?.Invoke(localSpeaking, label);
        }

        private void OnLocalVoiceFrameReady(byte[] encodedAdpcm)
        {
            if (encodedAdpcm == null || encodedAdpcm.Length < 6) return;
            if (_offline || _nm == null || !_nm.IsListening) return;

            if (_host)
            {
                foreach (ulong cid in _nm.ConnectedClientsIds)
                {
                    if (cid == _nm.LocalClientId) continue;
                    SendVoicePacket(cid, LocalPlayerId, _localName, encodedAdpcm);
                }
            }
            else if (_nm.IsConnectedClient)
            {
                SendVoicePacket(NetworkManager.ServerClientId, LocalPlayerId, _localName, encodedAdpcm);
            }
        }

        private void SendVoicePacket(ulong targetClientId, int speakerId, string speakerName, byte[] encodedAdpcm)
        {
            if (_nm == null || !_nm.IsListening) return;
            int cap = encodedAdpcm.Length + 96;
            using (var w = new FastBufferWriter(cap, Allocator.Temp, 4096))
            {
                w.WriteValueSafe(speakerId);
                w.WriteValueSafe(speakerName ?? string.Empty);
                w.WriteValueSafe(encodedAdpcm.Length);
                w.WriteBytesSafe(encodedAdpcm, encodedAdpcm.Length);
                _nm.CustomMessagingManager.SendNamedMessage(MsgVoice, targetClientId, w, NetworkDelivery.Unreliable);
            }
        }

        private void OnVoiceMsg(ulong senderId, FastBufferReader reader)
        {
            if (!reader.TryBeginRead(sizeof(int))) return;
            reader.ReadValueSafe(out int speakerId);
            reader.ReadValueSafe(out string speakerName);
            reader.ReadValueSafe(out int len);
            if (len <= 0 || len > 2048) return;
            byte[] adpcm = new byte[len];
            reader.ReadBytesSafe(ref adpcm, len);

            if (_host)
            {
                // Resolve authoritative player ID/name on Host so remote clients see the exact speaker
                RocketPlayerState ps = _engine?.GetPlayerByClientKey(senderId.ToString());
                if (ps != null)
                {
                    speakerId = ps.Id;
                    speakerName = ps.Name;
                }
                // Relay immediately to all other connected clients (skip sender so they never hear echo!)
                if (_nm != null && _nm.IsListening)
                {
                    foreach (ulong cid in _nm.ConnectedClientsIds)
                    {
                        if (cid == _nm.LocalClientId || cid == senderId) continue;
                        SendVoicePacket(cid, speakerId, speakerName, adpcm);
                    }
                }
            }

            if (_voice != null)
                _voice.ReceiveRemoteVoice(speakerId, speakerName, adpcm);
        }

        // ============================================================
        // INTERNAL NETWORKING
        // ============================================================
        private void ConfigureNetwork()
        {
            // CRITICAL for Netcode for GameObjects 2.x:
            // NetworkManager MUST be a root GameObject (NEVER parented under another Transform),
            // otherwise NetworkManagerCheckForParent(true) aborts Initialize() and throws NullReferenceException!
            _netObj = new GameObject("GheTenLuaNetwork");
            _netObj.SetActive(false);
            _transport = _netObj.AddComponent<UnityTransport>();
            _nm = _netObj.AddComponent<NetworkManager>();
            _nm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = _transport,
                TickRate = 60, // 60Hz message pump halves Netcode poll delay (16ms vs 33ms)!
                ConnectionApproval = false,
                EnableSceneManagement = false
            };
            _nm.OnClientConnectedCallback += OnClientConnected;
            _nm.OnClientDisconnectCallback += OnClientDisconnected;
            _netObj.SetActive(true);
        }

        private async Task WaitForNetworkShutdownAsync()
        {
            if (_nm == null) return;
            int guard = 0;
            while ((_nm.ShutdownInProgress || _nm.IsListening) && guard++ < 40)
                await Task.Delay(25);
        }

        private static string DetectLocalLanIpv4()
        {
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    foreach (UnicastIPAddressInformation ip in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ip.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip.Address))
                            return ip.Address.ToString();
                    }
                }
            }
            catch { }
            return "127.0.0.1";
        }

        private void RegisterMessages()
        {
            if (_messagesRegistered || _nm == null || _nm.CustomMessagingManager == null) return;
            var cm = _nm.CustomMessagingManager;
            cm.RegisterNamedMessageHandler(MsgCommand, OnServerCommandMsg);
            cm.RegisterNamedMessageHandler(MsgState, OnClientStateBundleMsg);
            cm.RegisterNamedMessageHandler(MsgPublic, OnClientPublicMsg);
            cm.RegisterNamedMessageHandler(MsgPrivate, OnClientPrivateMsg);
            cm.RegisterNamedMessageHandler(MsgError, OnClientErrorMsg);
            cm.RegisterNamedMessageHandler(MsgChat, OnChatMsg);
            cm.RegisterNamedMessageHandler(MsgEmote, OnEmoteMsg);
            cm.RegisterNamedMessageHandler(MsgPing, OnPingMsg);
            cm.RegisterNamedMessageHandler(MsgVoice, OnVoiceMsg);
            _messagesRegistered = true;
        }

        private void UnregisterMessages()
        {
            bool wasRegistered = _messagesRegistered;
            _messagesRegistered = false;
            if (!wasRegistered || _nm == null || _nm.CustomMessagingManager == null) return;
            var cm = _nm.CustomMessagingManager;
            cm.UnregisterNamedMessageHandler(MsgCommand);
            cm.UnregisterNamedMessageHandler(MsgState);
            cm.UnregisterNamedMessageHandler(MsgPublic);
            cm.UnregisterNamedMessageHandler(MsgPrivate);
            cm.UnregisterNamedMessageHandler(MsgError);
            cm.UnregisterNamedMessageHandler(MsgChat);
            cm.UnregisterNamedMessageHandler(MsgEmote);
            cm.UnregisterNamedMessageHandler(MsgPing);
            cm.UnregisterNamedMessageHandler(MsgVoice);
        }

        private void OnClientConnected(ulong clientId)
        {
            if (_host)
            {
                if (clientId == _nm.LocalClientId) return;
                // Allow reconnect during an active match if a disconnected human seat exists!
                if (_engine.Phase == RocketGamePhase.Playing)
                {
                    if (!_engine.HasDisconnectedHumanSeat())
                        _nm.DisconnectClient(clientId);
                    return;
                }
                if (_engine.Phase != RocketGamePhase.Lobby || _engine.Players.Count >= _engine.MaxRoomPlayers)
                {
                    _nm.DisconnectClient(clientId);
                    return;
                }
                var usedZ = _engine.Players.Select(x => x.ZodiacId).ToHashSet();
                int freeZ = Enumerable.Range(0, 12).FirstOrDefault(id => !usedZ.Contains(id));
                _engine.AddLobbyPlayer(clientId.ToString(), $"Người chơi {_engine.Players.Count + 1}", freeZ, false);
                BroadcastAll();
            }
            else if (clientId == _nm.LocalClientId)
            {
                SendCmd(new CmdPayload { Kind = (int)CmdKind.Hello, DisplayName = _localName, ZodiacId = _localZodiacId });
                StatusChanged?.Invoke("Đã kết nối vào phòng!");
            }
        }

        private void OnClientDisconnected(ulong clientId)
        {
            if (_host)
            {
                if (_engine != null && _engine.IsPlaying)
                    _engine.MarkPlayerDisconnected(clientId.ToString());
                else
                    _engine?.RemovePlayerByClientKey(clientId.ToString());
                BroadcastAll();
            }
            else if (clientId == NetworkManager.ServerClientId || clientId == _nm.LocalClientId)
            {
                _messagesRegistered = false;
                StatusChanged?.Invoke("Mất kết nối với chủ phòng! Nhập lại mã phòng với CÙNG TÊN để nối lại ghế.");
            }
        }

        private void SendCmd(CmdPayload payload)
        {
            if (_offline)
            {
                ExecuteHostCommand("local_human", payload);
                return;
            }
            if (_nm == null || !_nm.IsListening) { StatusChanged?.Invoke("Chưa kết nối phòng."); return; }
            if (_host) ExecuteHostCommand(_nm.LocalClientId.ToString(), payload);
            else SendToServer(MsgCommand, JsonUtility.ToJson(payload));
        }

        private void OnServerCommandMsg(ulong senderId, FastBufferReader reader)
        {
            if (!_host) return;
            reader.ReadValueSafe(out string json);
            CmdPayload p = JsonUtility.FromJson<CmdPayload>(json);
            if (p != null) ExecuteHostCommand(senderId.ToString(), p, senderId);
        }

        private void ExecuteHostCommand(string clientKey, CmdPayload cmd, ulong senderNetId = 0)
        {
            RocketPlayerState player = _engine.GetPlayerByClientKey(clientKey);
            int pid = player != null ? player.Id : -1;
            string error = string.Empty;
            bool ok = false;

            switch ((CmdKind)cmd.Kind)
            {
                case CmdKind.Hello:
                    if (_engine.IsPlaying)
                    {
                        RocketPlayerState rejoined = _engine.TryReconnectPlayer(clientKey, cmd.DisplayName);
                        ok = rejoined != null;
                        if (!ok)
                        {
                            error = "Ván đã bắt đầu và không tìm thấy ghế rớt mạng nào để nối lại!";
                            if (_nm != null && senderNetId != 0 && senderNetId != _nm.LocalClientId)
                                _nm.DisconnectClient(senderNetId);
                        }
                    }
                    else
                    {
                        ok = _engine.AddLobbyPlayer(clientKey, cmd.DisplayName, cmd.ZodiacId, false) != null;
                        if (!ok) error = "Phòng đã đầy hoặc ván đã bắt đầu.";
                    }
                    break;
                case CmdKind.Rename:
                    ok = _engine.RenamePlayer(clientKey, cmd.DisplayName, out error);
                    break;
                case CmdKind.StartMatch:
                    if (!_offline && senderNetId != 0 && senderNetId != NetworkManager.ServerClientId)
                        error = "Chỉ chủ phòng mới bắt đầu được.";
                    else
                    {
                        ok = _engine.StartMatchFromLobby();
                        if (!ok) error = "Cần ít nhất 2 người (hoặc thêm AI) để bắt đầu.";
                    }
                    break;
                case CmdKind.PlayCard:
                    ok = _engine.PlayCard(pid, cmd.CardId, cmd.TargetId, out error);
                    break;
                case CmdKind.DrawCard:
                    ok = _engine.DrawCard(pid, out error);
                    break;
                case CmdKind.ResolveDotLua:
                    ok = _engine.ResolveDotLua(pid, cmd.BoolArg, cmd.IndexArg);
                    break;
                case CmdKind.PassReaction:
                    ok = _engine.PassReaction(pid);
                    break;
                case CmdKind.BegGive:
                    ok = _engine.ResolveBegGiveCard(pid, cmd.CardId);
                    break;
                case CmdKind.BlindPick:
                    ok = _engine.ResolveBlindPick(pid, cmd.IndexArg);
                    break;
                case CmdKind.InfinityPick:
                    ok = _engine.ResolveInfinityPick(pid, cmd.CardId);
                    break;
                case CmdKind.AdvanceHeavenEye:
                    ok = _engine.AdvanceHeavenEye(pid);
                    break;
                case CmdKind.ButReorder:
                    ok = _engine.ResolveButReorder(pid, cmd.IntArray);
                    break;
                case CmdKind.TreasureBury:
                    ok = _engine.ResolveTreasureBury(pid, cmd.IndexArg);
                    break;
                case CmdKind.PlayColorCombo:
                    ok = _engine.PlayColorCombo(pid, cmd.IntArray, cmd.TargetId, out error);
                    break;
                case CmdKind.GoldenWagerCards:
                    ok = _engine.ResolveGoldenWagerCards(pid, cmd.IntArray, out error);
                    break;
                case CmdKind.GoldenWagerGuess:
                    ok = _engine.ResolveGoldenWagerGuess(pid, cmd.BoolArg);
                    break;
                case CmdKind.GoldenWagerReveal:
                    ok = _engine.ResolveGoldenWagerReveal(pid);
                    break;
                case CmdKind.TricksterPickOwn:
                    ok = _engine.ResolveTricksterPickOwn(pid, cmd.CardId);
                    break;
                case CmdKind.TricksterPickTarget:
                    ok = _engine.ResolveTricksterPickTarget(pid, cmd.IndexArg);
                    break;
            }

            if (ok)
            {
                _botThinkTimer = 0.72f;
                BroadcastAll();
            }
            else if (!string.IsNullOrEmpty(error))
            {
                bool isLocal = _offline || (_nm != null && senderNetId == _nm.LocalClientId) || clientKey == (_nm != null ? _nm.LocalClientId.ToString() : "");
                if (isLocal) StatusChanged?.Invoke(error);
                else SendToClient(senderNetId, MsgError, error);
            }
        }

        public void BroadcastAll()
        {
            if (_engine == null) return;
            RocketPublicSnapshot pub = _engine.CreatePublicSnapshot(_roomCode);

            if (_offline)
            {
                LocalPlayerId = 0;
                RocketPrivateSnapshot localPriv = _engine.CreatePrivateSnapshot(0);
                DeliverLocalState(pub, localPriv);
                return;
            }

            if (_nm == null || !_nm.IsListening || !_host)
            {
                PublicSnapshotReceived?.Invoke(pub);
                return;
            }

            foreach (ulong cid in _nm.ConnectedClientsIds)
            {
                RocketPlayerState ps = _engine.GetPlayerByClientKey(cid.ToString());
                int pid = ps != null ? ps.Id : -1;
                RocketPrivateSnapshot priv = _engine.CreatePrivateSnapshot(pid);

                if (cid == _nm.LocalClientId)
                {
                    LocalPlayerId = pid;
                    DeliverLocalState(pub, priv);
                }
                else
                {
                    // Single atomic state packet -> eliminates double UI refresh & cuts Relay round-trip overhead in half!
                    string bundleJson = JsonUtility.ToJson(new StateBundlePayload { Public = pub, Private = priv });
                    SendToClient(cid, MsgState, bundleJson);
                }
            }
        }

        private void DeliverLocalState(RocketPublicSnapshot pub, RocketPrivateSnapshot priv)
        {
            StateBundleReceived?.Invoke(pub, priv);
            PublicSnapshotReceived?.Invoke(pub);
            if (priv != null) PrivateSnapshotReceived?.Invoke(priv);
        }

        private void BroadcastChat(RocketChatMessage msg)
        {
            ChatReceived?.Invoke(msg);
            if (_nm == null || !_nm.IsListening || !_host) return;
            string json = JsonUtility.ToJson(msg);
            foreach (ulong cid in _nm.ConnectedClientsIds)
                if (cid != _nm.LocalClientId) SendToClient(cid, MsgChat, json);
        }

        private void BroadcastEmote(RocketEmoteMessage msg)
        {
            EmoteReceived?.Invoke(msg);
            if (_nm == null || !_nm.IsListening || !_host) return;
            string json = JsonUtility.ToJson(msg);
            foreach (ulong cid in _nm.ConnectedClientsIds)
                if (cid != _nm.LocalClientId) SendToClient(cid, MsgEmote, json);
        }

        private void OnEmoteMsg(ulong senderId, FastBufferReader reader)
        {
            reader.ReadValueSafe(out string json);
            RocketEmoteMessage msg = JsonUtility.FromJson<RocketEmoteMessage>(json);
            if (msg == null) return;
            if (_host)
            {
                if (_engine != null)
                {
                    RocketPlayerState sp = _engine.GetPlayerByClientKey(senderId.ToString());
                    if (sp != null)
                    {
                        msg.SenderPlayerId = sp.Id;
                        msg.SenderName = sp.Name;
                        msg.ZodiacId = sp.ZodiacId;
                    }
                }
                BroadcastEmote(msg);
            }
            else
            {
                EmoteReceived?.Invoke(msg);
            }
        }

        private void OnChatMsg(ulong senderId, FastBufferReader reader)
        {
            reader.ReadValueSafe(out string json);
            RocketChatMessage msg = JsonUtility.FromJson<RocketChatMessage>(json);
            if (msg == null) return;
            if (_host)
            {
                if (_engine != null)
                {
                    RocketPlayerState sp = _engine.GetPlayerByClientKey(senderId.ToString());
                    if (sp != null)
                    {
                        msg.SenderPlayerId = sp.Id;
                        msg.SenderName = sp.Name;
                        msg.ZodiacId = sp.ZodiacId;
                    }
                }
                BroadcastChat(msg);
            }
            else
            {
                ChatReceived?.Invoke(msg);
            }
        }

        private void OnClientStateBundleMsg(ulong senderId, FastBufferReader reader)
        {
            reader.ReadValueSafe(out string json);
            StateBundlePayload bundle = JsonUtility.FromJson<StateBundlePayload>(json);
            if (bundle == null || bundle.Public == null) return;
            if (bundle.Private != null) LocalPlayerId = bundle.Private.PlayerId;
            DeliverLocalState(bundle.Public, bundle.Private);
        }

        private void OnClientPublicMsg(ulong senderId, FastBufferReader reader)
        {
            reader.ReadValueSafe(out string json);
            RocketPublicSnapshot pub = JsonUtility.FromJson<RocketPublicSnapshot>(json);
            if (pub != null) PublicSnapshotReceived?.Invoke(pub);
        }

        private void OnClientPrivateMsg(ulong senderId, FastBufferReader reader)
        {
            reader.ReadValueSafe(out string json);
            RocketPrivateSnapshot priv = JsonUtility.FromJson<RocketPrivateSnapshot>(json);
            if (priv != null)
            {
                LocalPlayerId = priv.PlayerId;
                PrivateSnapshotReceived?.Invoke(priv);
            }
        }

        private void SendPingToServer()
        {
            if (_nm == null || !_nm.IsListening) return;
            using (var w = new FastBufferWriter(16, Allocator.Temp))
            {
                w.WriteValueSafe(Time.realtimeSinceStartup);
                _nm.CustomMessagingManager.SendNamedMessage(MsgPing, NetworkManager.ServerClientId, w, NetworkDelivery.Unreliable);
            }
        }

        private void OnPingMsg(ulong senderId, FastBufferReader reader)
        {
            reader.ReadValueSafe(out float sentTime);
            if (_host)
            {
                if (_nm == null || !_nm.IsListening || !_nm.ConnectedClientsIds.Contains(senderId)) return;
                using (var w = new FastBufferWriter(16, Allocator.Temp))
                {
                    w.WriteValueSafe(sentTime);
                    _nm.CustomMessagingManager.SendNamedMessage(MsgPing, senderId, w, NetworkDelivery.Unreliable);
                }
            }
            else
            {
                int rtt = Mathf.Clamp(Mathf.RoundToInt((Time.realtimeSinceStartup - sentTime) * 1000f), 1, 999);
                PingMs = PingMs < 0 ? rtt : Mathf.RoundToInt(PingMs * 0.55f + rtt * 0.45f);
            }
        }

        private void OnClientErrorMsg(ulong senderId, FastBufferReader reader)
        {
            reader.ReadValueSafe(out string err);
            StatusChanged?.Invoke(err);
        }

        private void SendToServer(string msgName, string json)
        {
            if (_nm == null || !_nm.IsListening) return;
            int byteLen = System.Text.Encoding.UTF8.GetByteCount(json ?? string.Empty);
            // Use zero-fragmentation ReliableSequenced for small packets (<= 1050 bytes) for minimum latency!
            NetworkDelivery delivery = byteLen <= 1050
                ? NetworkDelivery.ReliableSequenced
                : NetworkDelivery.ReliableFragmentedSequenced;
            using (var w = new FastBufferWriter(Mathf.Clamp(byteLen + 64, 512, 4096), Allocator.Temp, 131072))
            {
                w.WriteValueSafe(json);
                _nm.CustomMessagingManager.SendNamedMessage(msgName, NetworkManager.ServerClientId, w, delivery);
            }
        }

        private void SendToClient(ulong clientId, string msgName, string json)
        {
            if (_nm == null || !_nm.IsListening || !_nm.ConnectedClientsIds.Contains(clientId)) return;
            int byteLen = System.Text.Encoding.UTF8.GetByteCount(json ?? string.Empty);
            NetworkDelivery delivery = byteLen <= 1050
                ? NetworkDelivery.ReliableSequenced
                : NetworkDelivery.ReliableFragmentedSequenced;
            using (var w = new FastBufferWriter(Mathf.Clamp(byteLen + 64, 512, 4096), Allocator.Temp, 131072))
            {
                w.WriteValueSafe(json);
                _nm.CustomMessagingManager.SendNamedMessage(msgName, clientId, w, delivery);
            }
        }

        private async Task EnsureUnityServicesAsync()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                // Unique per-process anonymous profile so even 2 windows on the same PC (or any 2 friends across the Internet!)
                // get distinct Unity Auth IDs without colliding!
                string profile = "gtl_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                var opts = new InitializationOptions().SetProfile(profile);
                await UnityServices.InitializeAsync(opts);
            }
            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        private static string CleanName(string n)
        {
            string s = RocketChairGameEngine.SanitizePlayerName(n);
            return string.IsNullOrEmpty(s) ? "Người chơi" : s;
        }

        private void OnDestroy()
        {
            if (_voice != null)
            {
                _voice.EncodedFrameReady -= OnLocalVoiceFrameReady;
                _voice.MicStateChanged -= OnLocalMicStateChanged;
                _voice.SpeakingStateChanged -= OnVoiceSpeakingStateChanged;
                _voice.VoiceSettingsChanged -= OnVoiceSettingsChanged;
            }
            LeaveRoomInternal(silent: true);
            if (_nm != null)
            {
                _nm.OnClientConnectedCallback -= OnClientConnected;
                _nm.OnClientDisconnectCallback -= OnClientDisconnected;
            }
            if (_netObj != null)
            {
                Destroy(_netObj);
                _netObj = null;
            }
        }
    }
}
