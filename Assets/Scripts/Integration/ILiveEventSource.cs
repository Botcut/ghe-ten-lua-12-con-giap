using System;

namespace TikTokBattleChaos.Integration
{
    public interface ILiveEventSource
    {
        bool IsConnected { get; }
        event Action<LiveEvent> OnEventReceived;

        void Connect();
        void Disconnect();
    }

    public class MockLiveEventSource : ILiveEventSource
    {
        public bool IsConnected { get; private set; }
        public event Action<LiveEvent> OnEventReceived;

        public void Connect()
        {
            IsConnected = true;
        }

        public void Disconnect()
        {
            IsConnected = false;
        }

        public void SimulateEvent(LiveEvent liveEvent)
        {
            if (IsConnected && liveEvent != null)
            {
                OnEventReceived?.Invoke(liveEvent);
            }
        }
    }
}
