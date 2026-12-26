using System.Collections.Generic;
using TikTokBattleChaos.Core;

namespace TikTokBattleChaos.Integration
{
    public class PlayerRegistry
    {
        private readonly Dictionary<string, int> _userToUnitMap = new Dictionary<string, int>();
        private readonly Dictionary<string, TeamId> _userToTeamMap = new Dictionary<string, TeamId>();

        public void RegisterPlayer(string userId, TeamId team, int unitId)
        {
            if (string.IsNullOrEmpty(userId)) return;
            _userToUnitMap[userId] = unitId;
            _userToTeamMap[userId] = team;
        }

        public bool TryGetUnitId(string userId, out int unitId)
        {
            return _userToUnitMap.TryGetValue(userId, out unitId);
        }

        public bool TryGetTeam(string userId, out TeamId team)
        {
            return _userToTeamMap.TryGetValue(userId, out team);
        }

        public void Clear()
        {
            _userToUnitMap.Clear();
            _userToTeamMap.Clear();
        }
    }
}
