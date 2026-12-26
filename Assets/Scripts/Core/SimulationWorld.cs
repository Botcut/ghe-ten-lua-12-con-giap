using System;
using System.Collections.Generic;
using UnityEngine;

namespace TikTokBattleChaos.Core
{
    public class SimulationWorld
    {
        private readonly List<UnitState> _units = new List<UnitState>();
        private readonly List<Rect> _obstacles = new List<Rect>();

        public IReadOnlyList<UnitState> Units => _units;
        public IReadOnlyList<Rect> Obstacles => _obstacles;

        public BaseEntity RedBase { get; private set; }
        public BaseEntity BlueBase { get; private set; }

        public DamageResolver DamageResolver { get; private set; }
        public CombatSystem CombatSystem { get; private set; }
        public MatchRules MatchRules { get; private set; }
        public SimulationClock Clock { get; private set; }

        public Rect MapBounds { get; set; } = new Rect(-18f, -10f, 36f, 20f);

        public int Seed { get; private set; }
        public System.Random Random { get; private set; }

        public event Action<UnitState> OnUnitSpawned;
        public event Action<UnitState> OnUnitDied;

        public SimulationWorld(int seed = 12345, float fixedDt = 0.05f)
        {
            Seed = seed;
            Random = new System.Random(seed);
            Clock = new SimulationClock(fixedDt);
            DamageResolver = new DamageResolver();
            CombatSystem = new CombatSystem(DamageResolver);
            MatchRules = new MatchRules();

            RedBase = new BaseEntity(TeamId.Red, new Vector2(-15f, 0f), MatchRules.DefaultBaseHp);
            BlueBase = new BaseEntity(TeamId.Blue, new Vector2(15f, 0f), MatchRules.DefaultBaseHp);

            SetupDefaultObstacles();

            MatchRules.OnMatchFinished += HandleMatchFinished;
            DamageResolver.OnUnitKilled += HandleUnitKilled;
        }

        private void SetupDefaultObstacles()
        {
            _obstacles.Clear();
            // Two strategic pillars in center
            _obstacles.Add(new Rect(-1.5f, 3.0f, 3.0f, 2.5f));
            _obstacles.Add(new Rect(-1.5f, -5.5f, 3.0f, 2.5f));
        }

        private void HandleMatchFinished(MatchResult result)
        {
            DamageResolver.IsMatchFinished = true;
            CombatSystem.ClearProjectiles();

            for (int i = 0; i < _units.Count; i++)
            {
                if (_units[i].IsAlive)
                {
                    _units[i].State = AiState.Idle;
                    _units[i].Velocity = Vector2.zero;
                }
            }
        }

        private void HandleUnitKilled(UnitState killer, UnitState victim)
        {
            OnUnitDied?.Invoke(victim);
        }

        public void AddUnit(UnitState unit)
        {
            if (unit == null) return;
            _units.Add(unit);
            OnUnitSpawned?.Invoke(unit);
        }

        public void Step(float dt)
        {
            Clock.Tick(dt);

            // Update Match Rules and Base Status
            int redKills = GetTeamKills(TeamId.Red);
            int blueKills = GetTeamKills(TeamId.Blue);
            MatchRules.UpdateTimer(dt, RedBase, BlueBase, redKills, blueKills);

            if (MatchRules.State != MatchState.InProgress)
            {
                return;
            }

            // 1. Update Unit Cooldowns & Buffs
            for (int i = 0; i < _units.Count; i++)
            {
                _units[i].UpdateBuffsAndCooldowns(dt);
            }

            // 2. Update AI & Movement
            for (int i = 0; i < _units.Count; i++)
            {
                var unit = _units[i];
                if (!unit.IsAlive) continue;

                var enemyBase = unit.Team == TeamId.Red ? BlueBase : RedBase;
                AIController.UpdateUnitAI(unit, _units, enemyBase, MapBounds, _obstacles, dt, Clock.TickCount, CombatSystem);
            }

            // 3. Update Projectiles
            CombatSystem.UpdateProjectiles(dt, _units, RedBase, BlueBase);
        }

        public int GetTeamAliveCount(TeamId team)
        {
            int count = 0;
            for (int i = 0; i < _units.Count; i++)
            {
                if (_units[i].Team == team && _units[i].IsAlive) count++;
            }
            return count;
        }

        public int GetTeamKills(TeamId team)
        {
            int total = 0;
            for (int i = 0; i < _units.Count; i++)
            {
                if (_units[i].Team == team) total += _units[i].Kills;
            }
            return total;
        }

        public UnitState GetMVP()
        {
            UnitState mvp = null;
            int maxKills = -1;
            for (int i = 0; i < _units.Count; i++)
            {
                if (_units[i].Kills > maxKills)
                {
                    maxKills = _units[i].Kills;
                    mvp = _units[i];
                }
            }
            return mvp;
        }

        public void Reset(int? newSeed = null)
        {
            if (newSeed.HasValue)
            {
                Seed = newSeed.Value;
                Random = new System.Random(Seed);
            }
            else
            {
                Random = new System.Random(Seed);
            }

            Clock.Reset();
            MatchRules.Reset();
            DamageResolver.IsMatchFinished = false;
            CombatSystem.ClearProjectiles();
            _units.Clear();

            RedBase.Reset();
            BlueBase.Reset();
        }
    }
}
