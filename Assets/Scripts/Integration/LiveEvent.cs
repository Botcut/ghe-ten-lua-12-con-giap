using System;
using TikTokBattleChaos.Core;

namespace TikTokBattleChaos.Integration
{
    public enum LiveEventType
    {
        Comment = 0,
        Gift = 1,
        Like = 2,
        Share = 3,
        Follow = 4
    }

    [Serializable]
    public class LiveEvent
    {
        public LiveEventType Type { get; set; }
        public string UserId { get; set; }
        public string Username { get; set; }
        public string GiftId { get; set; }
        public string GiftName { get; set; }
        public int GiftCount { get; set; } = 1;
        public string CommentText { get; set; }
        public int TargetUnitId { get; set; } = -1;
        public TeamId? TargetTeam { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;

        public LiveEvent(LiveEventType type, string userId, string username)
        {
            Type = type;
            UserId = userId;
            Username = username;
        }
    }
}
