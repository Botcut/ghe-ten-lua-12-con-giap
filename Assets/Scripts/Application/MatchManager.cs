using System;
using TikTokBattleChaos.Core;
using TikTokBattleChaos.Integration;

namespace TikTokBattleChaos.Application
{
    public class MatchManager
    {
        public SimulationWorld World { get; private set; }
        public TeamManager Teams { get; private set; }
        public ScoreService Scores { get; private set; }
        public BuffService Buffs { get; private set; }
        public GameEventDispatcher Events { get; private set; }

        public int ConfiguredTeamSize { get; private set; } = 15;
        public int RandomSeed { get; private set; } = 42;

        public event Action<MatchStatistics> OnMatchEnded;

        public MatchManager(int teamSize = 15, int seed = 42, float fixedDt = 0.05f)
        {
            ConfiguredTeamSize = teamSize;
            RandomSeed = seed;

            World = new SimulationWorld(seed, fixedDt);
            Teams = new TeamManager(World);
            Scores = new ScoreService(World);
            Buffs = new BuffService(World);
            Events = new GameEventDispatcher();

            World.MatchRules.OnMatchFinished += HandleMatchFinished;
            World.DamageResolver.OnUnitKilled += (killer, victim) => Events.DispatchUnitKilled(killer, victim);
            World.DamageResolver.OnDamageDealt += (attacker, target, dmg, isAoe) => Events.DispatchUnitDamaged(target, dmg);
        }

        public void StartMatch(int teamSize)
        {
            ConfiguredTeamSize = teamSize;
            World.Reset(RandomSeed);
            Buffs.RegisterWorld(World);

            SpawnService.SpawnBothTeams(World, ConfiguredTeamSize);
            World.MatchRules.StartMatch();
        }

        public void Tick(float dt)
        {
            if (World.MatchRules.State == MatchState.InProgress)
            {
                World.Step(dt);
            }
        }

        public void RestartMatch()
        {
            StartMatch(ConfiguredTeamSize);
        }

        private void HandleMatchFinished(MatchResult result)
        {
            Events.DispatchMatchFinished(result);
            var stats = Scores.GenerateStatistics();
            OnMatchEnded?.Invoke(stats);
        }
    }
}
