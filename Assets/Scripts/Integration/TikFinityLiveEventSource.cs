using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace TikTokBattleChaos.Integration
{
    /// <summary>
    /// Receives TikTok LIVE events from the local TikFinity desktop app.
    /// TikFinity and the game must run on the same computer.
    /// </summary>
    public sealed class TikFinityLiveEventSource : MonoBehaviour, ILiveEventSource
    {
        [SerializeField] private string _endpoint = "ws://localhost:21213/";
        [SerializeField, Min(0.25f)] private float _reconnectDelaySeconds = 2f;

        private readonly ConcurrentQueue<string> _incomingPayloads = new ConcurrentQueue<string>();
        private CancellationTokenSource _cancellation;
        private ClientWebSocket _activeSocket;
        private volatile bool _isConnected;
        private volatile string _lastError;

        public bool IsConnected => _isConnected;
        public string LastError => _lastError;
        public event Action<LiveEvent> OnEventReceived;

        public void Connect()
        {
            if (_cancellation != null) return;

            _lastError = string.Empty;
            _cancellation = new CancellationTokenSource();
            _ = RunConnectionLoop(_cancellation.Token);
        }

        public void Disconnect()
        {
            if (_cancellation != null)
            {
                _cancellation.Cancel();
                _cancellation.Dispose();
                _cancellation = null;
            }

            _isConnected = false;
            if (_activeSocket != null)
            {
                try { _activeSocket.Abort(); }
                catch (ObjectDisposedException) { }
                _activeSocket = null;
            }
        }

        private void Update()
        {
            while (_incomingPayloads.TryDequeue(out string payload))
            {
                LiveEvent liveEvent = ParsePayload(payload);
                if (liveEvent != null)
                {
                    OnEventReceived?.Invoke(liveEvent);
                }
            }
        }

        private async Task RunConnectionLoop(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                ClientWebSocket socket = new ClientWebSocket();
                socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
                _activeSocket = socket;

                try
                {
                    Uri endpoint = new Uri(_endpoint);
                    await socket.ConnectAsync(endpoint, cancellationToken).ConfigureAwait(false);
                    _isConnected = true;
                    _lastError = string.Empty;
                    await ReceiveMessages(socket, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception exception)
                {
                    _lastError = exception.Message;
                }
                finally
                {
                    _isConnected = false;
                    if (ReferenceEquals(_activeSocket, socket)) _activeSocket = null;
                    socket.Dispose();
                }

                if (!cancellationToken.IsCancellationRequested)
                {
                    double delaySeconds = Math.Max(0.25f, _reconnectDelaySeconds);
                    try
                    {
                        await Task.Delay(TimeSpan.FromSeconds(delaySeconds), cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }
        }

        private async Task ReceiveMessages(ClientWebSocket socket, CancellationToken cancellationToken)
        {
            byte[] buffer = new byte[4096];
            while (socket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
            {
                using (MemoryStream message = new MemoryStream())
                {
                    WebSocketReceiveResult result;
                    do
                    {
                        result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken).ConfigureAwait(false);
                        if (result.MessageType == WebSocketMessageType.Close) return;
                        if (result.MessageType != WebSocketMessageType.Text) return;

                        message.Write(buffer, 0, result.Count);
                        if (message.Length > 1024 * 1024) return;
                    }
                    while (!result.EndOfMessage);

                    _incomingPayloads.Enqueue(Encoding.UTF8.GetString(message.ToArray()));
                }
            }
        }

        private LiveEvent ParsePayload(string json)
        {
            try
            {
                TikFinityEnvelope envelope = JsonUtility.FromJson<TikFinityEnvelope>(json);
                if (envelope == null || envelope.data == null) return null;

                LiveEventType eventType;
                switch ((envelope.@event ?? string.Empty).ToLowerInvariant())
                {
                    case "gift": eventType = LiveEventType.Gift; break;
                    case "chat": eventType = LiveEventType.Comment; break;
                    case "like": eventType = LiveEventType.Like; break;
                    case "share": eventType = LiveEventType.Share; break;
                    case "follow": eventType = LiveEventType.Follow; break;
                    default: return null;
                }

                TikFinityUser user = envelope.data.user;
                string userId = user != null ? FirstValue(user.uniqueId, user.id) : string.Empty;
                string username = user != null ? FirstValue(user.nickname, user.uniqueId) : envelope.data.nickname;
                LiveEvent liveEvent = new LiveEvent(eventType, userId, username);

                if (eventType == LiveEventType.Gift)
                {
                    int giftType = envelope.data.giftType;
                    if (giftType == 0 && envelope.data.giftDetails != null)
                    {
                        giftType = envelope.data.giftDetails.giftType;
                    }

                    // Streakable gifts send interim updates. Apply the final count once.
                    if (giftType == 1 && !envelope.data.repeatEnd) return null;

                    string giftName = FirstValue(envelope.data.giftName,
                        envelope.data.giftDetails != null ? envelope.data.giftDetails.giftName : null);
                    liveEvent.GiftName = giftName;
                    liveEvent.GiftId = envelope.data.giftId > 0
                        ? envelope.data.giftId.ToString()
                        : giftName;
                    liveEvent.GiftCount = Mathf.Max(1, envelope.data.repeatCount);
                }
                else if (eventType == LiveEventType.Comment)
                {
                    liveEvent.CommentText = envelope.data.comment;
                }

                return liveEvent;
            }
            catch (Exception exception)
            {
                _lastError = "Không đọc được sự kiện TikFinity: " + exception.Message;
                return null;
            }
        }

        private static string FirstValue(string first, string second)
        {
            return !string.IsNullOrEmpty(first) ? first : (second ?? string.Empty);
        }

        private void OnDestroy()
        {
            Disconnect();
        }

        [Serializable]
        private sealed class TikFinityEnvelope
        {
            public string @event;
            public TikFinityData data;
        }

        [Serializable]
        private sealed class TikFinityData
        {
            public TikFinityUser user;
            public string nickname;
            public string giftName;
            public long giftId;
            public int giftType;
            public int repeatCount;
            public bool repeatEnd;
            public string comment;
            public TikFinityGiftDetails giftDetails;
        }

        [Serializable]
        private sealed class TikFinityGiftDetails
        {
            public string giftName;
            public int giftType;
        }

        [Serializable]
        private sealed class TikFinityUser
        {
            public string id;
            public string uniqueId;
            public string nickname;
        }
    }
}
