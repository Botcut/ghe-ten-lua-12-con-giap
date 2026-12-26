using System;
using TikTokBattleChaos.Core;

namespace TikTokBattleChaos.Integration
{
    public interface IGameEventDispatcher
    {
        event Action<UnitState, UnitState> OnUnitKilled;
        event Action<MatchResult> OnMatchFinished;
        event Action<UnitState, float> OnUnitDamaged;

        void DispatchUnitKilled(UnitState killer, UnitState victim);
        void DispatchMatchFinished(MatchResult result);
        void DispatchUnitDamaged(UnitState unit, float damage);
    }

    public class GameEventDispatcher : IGameEventDispatcher
    {
        public event Action<UnitState, UnitState> OnUnitKilled;
        public event Action<MatchResult> OnMatchFinished;
        public event Action<UnitState, float> OnUnitDamaged;

        public void DispatchUnitKilled(UnitState killer, UnitState victim)
        {
            OnUnitKilled?.Invoke(killer, victim);
        }

        public void DispatchMatchFinished(MatchResult result)
        {
            OnMatchFinished?.Invoke(result);
        }

        public void DispatchUnitDamaged(UnitState unit, float damage)
        {
            OnUnitDamaged?.Invoke(unit, damage);
        }
    }
}
