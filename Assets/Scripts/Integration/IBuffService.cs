using System;
using System.Collections.Generic;
using TikTokBattleChaos.Core;

namespace TikTokBattleChaos.Integration
{
    public interface IBuffService
    {
        void ApplyBuffToUnit(int unitId, BuffInstance buff);
        void ApplyBuffToTeam(TeamId team, BuffInstance buff);
        void RegisterWorld(SimulationWorld world);
    }

    public class BuffService : IBuffService
    {
        private SimulationWorld _world;

        public event Action<int, BuffInstance> OnBuffAppliedToUnit;
        public event Action<TeamId, BuffInstance> OnBuffAppliedToTeam;

        public BuffService(SimulationWorld world = null)
        {
            _world = world;
        }

        public void RegisterWorld(SimulationWorld world)
        {
            _world = world;
        }

        public void ApplyBuffToUnit(int unitId, BuffInstance buff)
        {
            if (_world == null || buff == null) return;

            var unit = TargetingSystem.FindUnitById(unitId, _world.Units);
            if (unit != null && unit.IsAlive)
            {
                unit.AddBuff(buff);
                OnBuffAppliedToUnit?.Invoke(unitId, buff);
            }
        }

        public void ApplyBuffToTeam(TeamId team, BuffInstance buff)
        {
            if (_world == null || buff == null) return;

            for (int i = 0; i < _world.Units.Count; i++)
            {
                var unit = _world.Units[i];
                if (unit != null && unit.IsAlive && unit.Team == team)
                {
                    // Create clone so duration is tracked independently if needed
                    var unitBuff = new BuffInstance(buff.BuffId, buff.StatType, buff.Multiplier, buff.FlatBonus, buff.DurationRemaining, buff.IsPermanent);
                    unit.AddBuff(unitBuff);
                }
            }

            OnBuffAppliedToTeam?.Invoke(team, buff);
        }
    }
}
