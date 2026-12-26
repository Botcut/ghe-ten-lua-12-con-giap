using System;
using System.Collections.Generic;
using TikTokBattleChaos.Core;

namespace TikTokBattleChaos.Application
{
    public class TeamManager
    {
        private readonly SimulationWorld _world;

        public TeamManager(SimulationWorld world)
        {
            _world = world;
        }

        public int GetAliveCount(TeamId team)
        {
            return _world != null ? _world.GetTeamAliveCount(team) : 0;
        }

        public int GetTotalKills(TeamId team)
        {
            return _world != null ? _world.GetTeamKills(team) : 0;
        }

        public float GetBaseHp(TeamId team)
        {
            if (_world == null) return 0f;
            return team == TeamId.Red ? _world.RedBase.CurrentHp : _world.BlueBase.CurrentHp;
        }

        public float GetBaseMaxHp(TeamId team)
        {
            if (_world == null) return MatchRules.DefaultBaseHp;
            return team == TeamId.Red ? _world.RedBase.MaxHp : _world.BlueBase.MaxHp;
        }

        public List<UnitState> GetUnitsByTeam(TeamId team)
        {
            var result = new List<UnitState>();
            if (_world == null) return result;

            for (int i = 0; i < _world.Units.Count; i++)
            {
                if (_world.Units[i].Team == team)
                {
                    result.Add(_world.Units[i]);
                }
            }
            return result;
        }
    }
}
