using System;
using System.Collections.Generic;

namespace TikTokBattleChaos.Core
{
    public class MatchRules
    {
        public const float DefaultMatchDuration = 180f;
        public const float DefaultBaseHp = 2500f;

        public float MatchDuration { get; set; } = DefaultMatchDuration;
        public float TimeRemaining { get; set; } = DefaultMatchDuration;

        public MatchState State { get; private set; } = MatchState.NotStarted;
        public MatchResult Result { get; private set; } = MatchResult.Undecided;

        public event Action OnMatchStarted;
        public event Action<MatchResult> OnMatchFinished;

        public void StartMatch(float duration = DefaultMatchDuration)
        {
            MatchDuration = duration;
            TimeRemaining = duration;
            State = MatchState.InProgress;
            Result = MatchResult.Undecided;
            OnMatchStarted?.Invoke();
        }

        public void UpdateTimer(float dt, BaseEntity redBase, BaseEntity blueBase, int redKills, int blueKills)
        {
            if (State != MatchState.InProgress) return;

            // Check immediate base destruction
            if (!redBase.IsAlive)
            {
                FinishMatch(MatchResult.BlueVictory);
                return;
            }

            if (!blueBase.IsAlive)
            {
                FinishMatch(MatchResult.RedVictory);
                return;
            }

            TimeRemaining -= dt;
            if (TimeRemaining <= 0f)
            {
                TimeRemaining = 0f;
                MatchResult timeOutResult = DetermineWinnerByStats(redBase, blueBase, redKills, blueKills);
                FinishMatch(timeOutResult);
            }
        }

        public MatchResult DetermineWinnerByStats(BaseEntity redBase, BaseEntity blueBase, int redKills, int blueKills)
        {
            // 1. Higher base HP wins
            if (redBase.CurrentHp > blueBase.CurrentHp)
            {
                return MatchResult.RedVictory;
            }
            if (blueBase.CurrentHp > redBase.CurrentHp)
            {
                return MatchResult.BlueVictory;
            }

            // 2. If base HP tied, higher kills wins
            if (redKills > blueKills)
            {
                return MatchResult.RedVictory;
            }
            if (blueKills > redKills)
            {
                return MatchResult.BlueVictory;
            }

            // 3. Otherwise draw
            return MatchResult.Draw;
        }

        public void FinishMatch(MatchResult result)
        {
            if (State == MatchState.Finished) return;
            State = MatchState.Finished;
            Result = result;
            OnMatchFinished?.Invoke(result);
        }

        public void Reset()
        {
            State = MatchState.NotStarted;
            Result = MatchResult.Undecided;
            TimeRemaining = MatchDuration;
        }
    }
}
