using System;
using System.Collections.Generic;
using TikTokBattleChaos.Core;

namespace TikTokBattleChaos.Application
{
    [Serializable]
    public class MatchStatistics
    {
        public MatchResult Winner;
        public int RedKills;
        public int BlueKills;
        public int RedAlive;
        public int BlueAlive;
        public float RedBaseHp;
        public float BlueBaseHp;
        public UnitState MVP;
        public float MatchDurationElapsed;
    }

    public class ScoreService
    {
        private readonly SimulationWorld _world;

        public ScoreService(SimulationWorld world)
        {
            _world = world;
        }

        public MatchStatistics GenerateStatistics()
        {
            var stats = new MatchStatistics
            {
                Winner = _world.MatchRules.Result,
                RedKills = _world.GetTeamKills(TeamId.Red),
                BlueKills = _world.GetTeamKills(TeamId.Blue),
                RedAlive = _world.GetTeamAliveCount(TeamId.Red),
                BlueAlive = _world.GetTeamAliveCount(TeamId.Blue),
                RedBaseHp = _world.RedBase.CurrentHp,
                BlueBaseHp = _world.BlueBase.CurrentHp,
                MVP = _world.GetMVP(),
                MatchDurationElapsed = _world.Clock.ElapsedTime
            };
            return stats;
        }
    }
}
