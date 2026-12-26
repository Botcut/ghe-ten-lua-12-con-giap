using NUnit.Framework;
using UnityEngine;
using TikTokBattleChaos.Core;
using TikTokBattleChaos.Application;

namespace TikTokBattleChaos.Tests.EditMode
{
    [TestFixture]
    public class EditModeTests
    {
        // 1. Hai đơn vị khác phe có thể gây sát thương.
        [Test]
        public void Test01_TwoOpposingUnitsCanDealDamage()
        {
            var resolver = new DamageResolver();
            var redUnit = new UnitState(1, "Red_01", TeamId.Red, UnitClass.Warrior, Vector2.zero);
            var blueUnit = new UnitState(2, "Blue_01", TeamId.Blue, UnitClass.Warrior, new Vector2(1f, 0f));

            float initialBlueHp = blueUnit.CurrentHp;
            bool success = resolver.ResolveDamage(redUnit, blueUnit, 20f);

            Assert.IsTrue(success);
            Assert.AreEqual(initialBlueHp - 20f, blueUnit.CurrentHp);
        }

        // 2. Hai đơn vị cùng phe không thể gây sát thương (No Friendly Fire).
        [Test]
        public void Test02_SameTeamUnitsCannotDealDamage()
        {
            var resolver = new DamageResolver();
            var redUnit1 = new UnitState(1, "Red_01", TeamId.Red, UnitClass.Warrior, Vector2.zero);
            var redUnit2 = new UnitState(2, "Red_02", TeamId.Red, UnitClass.Warrior, new Vector2(1f, 0f));

            float initialHp = redUnit2.CurrentHp;
            bool success = resolver.ResolveDamage(redUnit1, redUnit2, 20f);

            Assert.IsFalse(success);
            Assert.AreEqual(initialHp, redUnit2.CurrentHp, "Friendly units should take zero damage.");
        }

        // 3. Không thể tấn công đơn vị đã chết.
        [Test]
        public void Test03_CannotAttackDeadUnit()
        {
            var resolver = new DamageResolver();
            var attacker = new UnitState(1, "Red_01", TeamId.Red, UnitClass.Warrior, Vector2.zero);
            var deadTarget = new UnitState(2, "Blue_01", TeamId.Blue, UnitClass.Warrior, new Vector2(1f, 0f));

            // Kill target
            deadTarget.ApplyDamage(deadTarget.MaxHp + 50f);
            Assert.IsFalse(deadTarget.IsAlive);

            bool success = resolver.ResolveDamage(attacker, deadTarget, 20f);
            Assert.IsFalse(success, "Cannot deal damage to dead unit.");
        }

        // 4. HP không âm.
        [Test]
        public void Test04_HpCannotBeNegative()
        {
            var resolver = new DamageResolver();
            var attacker = new UnitState(1, "Red_01", TeamId.Red, UnitClass.Warrior, Vector2.zero);
            var target = new UnitState(2, "Blue_01", TeamId.Blue, UnitClass.Warrior, new Vector2(1f, 0f));

            // Deal excessive damage
            resolver.ResolveDamage(attacker, target, 99999f);

            Assert.AreEqual(0f, target.CurrentHp, "CurrentHp must clamp to 0, never negative.");
            Assert.IsFalse(target.IsAlive);
        }

        // 5. Cooldown hoạt động chính xác.
        [Test]
        public void Test05_CooldownFunctionsAccurately()
        {
            var unit = new UnitState(1, "Red_01", TeamId.Red, UnitClass.Warrior, Vector2.zero);
            Assert.AreEqual(0f, unit.AttackCooldownRemaining);

            unit.TriggerAttackCooldown();
            float expectedCooldown = 1f / unit.AttackSpeed; // 1 / 0.8 = 1.25s
            Assert.AreEqual(expectedCooldown, unit.AttackCooldownRemaining, 0.001f);

            // Advance time
            unit.UpdateBuffsAndCooldowns(0.5f);
            Assert.AreEqual(expectedCooldown - 0.5f, unit.AttackCooldownRemaining, 0.001f);

            // Advance remaining time
            unit.UpdateBuffsAndCooldowns(expectedCooldown);
            Assert.AreEqual(0f, unit.AttackCooldownRemaining);
        }

        // 6. Projectile không gây sát thương lặp.
        [Test]
        public void Test06_ProjectileDoesNotHitMultipleTimes()
        {
            var resolver = new DamageResolver();
            var combat = new CombatSystem(resolver);

            var archer = new UnitState(1, "Red_Archer", TeamId.Red, UnitClass.Archer, Vector2.zero);
            var target = new UnitState(2, "Blue_Target", TeamId.Blue, UnitClass.Warrior, new Vector2(2f, 0f));
            var allUnits = new[] { archer, target };
            var redBase = new BaseEntity(TeamId.Red, new Vector2(-15f, 0f));
            var blueBase = new BaseEntity(TeamId.Blue, new Vector2(15f, 0f));

            var proj = combat.SpawnProjectile(archer, target.Position, target.Id, isTargetingBase: false,
                                              speed: 10f, damage: 16f, isAoE: false, aoeRadius: 0f);

            float initialHp = target.CurrentHp;

            // Tick 1: Projectile reaches target and hits
            combat.UpdateProjectiles(0.5f, allUnits, redBase, blueBase);
            Assert.AreEqual(initialHp - 16f, target.CurrentHp, "First hit applies damage.");
            Assert.IsTrue(proj.HasHit);
            Assert.IsFalse(proj.IsActive);

            // Tick 2: Update again, projectile should NOT deal damage again
            combat.UpdateProjectiles(0.5f, allUnits, redBase, blueBase);
            Assert.AreEqual(initialHp - 16f, target.CurrentHp, "Second update must not cause second damage.");
        }

        // 7. AI chọn mục tiêu hợp lệ.
        [Test]
        public void Test07_AiSelectsValidTarget()
        {
            var warrior = new UnitState(1, "Red_Warrior", TeamId.Red, UnitClass.Warrior, Vector2.zero);
            var friendly = new UnitState(2, "Red_Ally", TeamId.Red, UnitClass.Archer, new Vector2(1f, 0f));
            var enemy = new UnitState(3, "Blue_Enemy", TeamId.Blue, UnitClass.Archer, new Vector2(3f, 0f));
            var blueBase = new BaseEntity(TeamId.Blue, new Vector2(15f, 0f));

            var allUnits = new[] { warrior, friendly, enemy };

            var target = TargetingSystem.FindTarget(warrior, allUnits, blueBase);

            Assert.IsNotNull(target);
            Assert.AreEqual(enemy.Id, target.Id);
            Assert.AreEqual(TeamId.Blue, target.Team, "AI must choose enemy unit, not friendly.");
        }

        // 8. AI đổi mục tiêu khi mục tiêu chết.
        [Test]
        public void Test08_AiRetargetsWhenTargetDies()
        {
            var warrior = new UnitState(1, "Red_Warrior", TeamId.Red, UnitClass.Warrior, Vector2.zero);
            var enemy1 = new UnitState(2, "Blue_Enemy1", TeamId.Blue, UnitClass.Archer, new Vector2(2f, 0f));
            var enemy2 = new UnitState(3, "Blue_Enemy2", TeamId.Blue, UnitClass.Mage, new Vector2(4f, 0f));
            var blueBase = new BaseEntity(TeamId.Blue, new Vector2(15f, 0f));

            var allUnits = new[] { warrior, enemy1, enemy2 };

            // First target is enemy1
            var firstTarget = TargetingSystem.FindTarget(warrior, allUnits, blueBase);
            Assert.AreEqual(enemy1.Id, firstTarget.Id);

            // Kill enemy1
            enemy1.ApplyDamage(enemy1.MaxHp + 10f);
            Assert.IsFalse(enemy1.IsAlive);

            // Next evaluation should retarget to enemy2
            var secondTarget = TargetingSystem.FindTarget(warrior, allUnits, blueBase);
            Assert.IsNotNull(secondTarget);
            Assert.AreEqual(enemy2.Id, secondTarget.Id, "AI should retarget to living enemy.");
        }

        // 9. Archer duy trì khoảng cách khi có không gian phù hợp (Kiting).
        [Test]
        public void Test09_ArcherRetreatsWhenThreatenedWithSpace()
        {
            var archer = new UnitState(1, "Red_Archer", TeamId.Red, UnitClass.Archer, new Vector2(-5f, 0f));
            // Enemy enters threat distance (< 2.5f)
            var closeEnemy = new UnitState(2, "Blue_Threat", TeamId.Blue, UnitClass.Warrior, new Vector2(-3.5f, 0f));
            var allUnits = new[] { archer, closeEnemy };
            var blueBase = new BaseEntity(TeamId.Blue, new Vector2(15f, 0f));

            Rect bounds = new Rect(-18f, -10f, 36f, 20f);
            var obstacles = new Rect[0];

            Vector2 initialPos = archer.Position;
            AIController.UpdateUnitAI(archer, allUnits, blueBase, bounds, obstacles, dt: 0.1f, currentTick: 0, combatSystem: null);

            Assert.AreEqual(AiState.Retreat, archer.State, "Archer must enter Retreat state when enemy is too close.");
            Assert.Less(archer.Position.x, initialPos.x, "Archer should move away (backwards) from close threat.");
        }

        // 10. Warrior tiếp cận mục tiêu cận chiến.
        [Test]
        public void Test10_WarriorApproachesMeleeTarget()
        {
            var warrior = new UnitState(1, "Red_Warrior", TeamId.Red, UnitClass.Warrior, new Vector2(-5f, 0f));
            var distantEnemy = new UnitState(2, "Blue_Enemy", TeamId.Blue, UnitClass.Warrior, new Vector2(0f, 0f));
            var allUnits = new[] { warrior, distantEnemy };
            var blueBase = new BaseEntity(TeamId.Blue, new Vector2(15f, 0f));

            Rect bounds = new Rect(-18f, -10f, 36f, 20f);
            var obstacles = new Rect[0];

            float initialDist = Vector2.Distance(warrior.Position, distantEnemy.Position);
            AIController.UpdateUnitAI(warrior, allUnits, blueBase, bounds, obstacles, dt: 0.2f, currentTick: 0, combatSystem: null);

            Assert.AreEqual(AiState.Chase, warrior.State, "Warrior should enter Chase state to close distance.");
            float newDist = Vector2.Distance(warrior.Position, distantEnemy.Position);
            Assert.Less(newDist, initialDist, "Warrior must move towards melee target.");
        }

        // 11. Căn cứ về 0 kết thúc trận.
        [Test]
        public void Test11_BaseReachingZeroEndsMatch()
        {
            var rules = new MatchRules();
            var redBase = new BaseEntity(TeamId.Red, new Vector2(-15f, 0f), 2500f);
            var blueBase = new BaseEntity(TeamId.Blue, new Vector2(15f, 0f), 2500f);

            rules.StartMatch();
            Assert.AreEqual(MatchState.InProgress, rules.State);

            // Destroy Blue base
            blueBase.TakeDamage(2500f);
            Assert.IsFalse(blueBase.IsAlive);

            rules.UpdateTimer(0.1f, redBase, blueBase, 0, 0);

            Assert.AreEqual(MatchState.Finished, rules.State);
            Assert.AreEqual(MatchResult.RedVictory, rules.Result, "Red should win when Blue base is destroyed.");
        }

        // 12. Hết thời gian áp dụng đúng luật phân thắng bại.
        [Test]
        public void Test12_TimeoutAppliesCorrectWinLossRules()
        {
            var rules = new MatchRules();
            var redBase = new BaseEntity(TeamId.Red, new Vector2(-15f, 0f), 2500f);
            var blueBase = new BaseEntity(TeamId.Blue, new Vector2(15f, 0f), 2500f);

            // Scenario A: Higher Base HP wins
            redBase.TakeDamage(500f); // Red 2000, Blue 2500
            MatchResult resA = rules.DetermineWinnerByStats(redBase, blueBase, 5, 2);
            Assert.AreEqual(MatchResult.BlueVictory, resA, "Blue has higher Base HP, so Blue wins.");

            // Scenario B: Equal Base HP, higher kills wins
            redBase.Reset(2500f);
            blueBase.Reset(2500f);
            MatchResult resB = rules.DetermineWinnerByStats(redBase, blueBase, 12, 8);
            Assert.AreEqual(MatchResult.RedVictory, resB, "Equal base HP, Red has more kills, so Red wins.");

            // Scenario C: Equal Base HP, equal kills -> Draw
            MatchResult resC = rules.DetermineWinnerByStats(redBase, blueBase, 10, 10);
            Assert.AreEqual(MatchResult.Draw, resC, "Equal base HP and equal kills must produce Draw.");
        }

        // 13. Restart đặt lại toàn bộ trạng thái trận.
        [Test]
        public void Test13_RestartResetsFullMatchState()
        {
            var matchMgr = new MatchManager(10, seed: 100);
            matchMgr.StartMatch(10);

            // Advance match
            for (int i = 0; i < 20; i++)
            {
                matchMgr.Tick(0.05f);
            }

            Assert.Greater(matchMgr.World.Clock.ElapsedTime, 0f);

            // Damage red base
            matchMgr.World.RedBase.TakeDamage(300f);
            Assert.Less(matchMgr.World.RedBase.CurrentHp, 2500f);

            // Restart match
            matchMgr.RestartMatch();

            Assert.AreEqual(0f, matchMgr.World.Clock.ElapsedTime);
            Assert.AreEqual(MatchRules.DefaultBaseHp, matchMgr.World.RedBase.CurrentHp);
            Assert.AreEqual(MatchRules.DefaultBaseHp, matchMgr.World.BlueBase.CurrentHp);
            Assert.AreEqual(MatchState.InProgress, matchMgr.World.MatchRules.State);
            Assert.AreEqual(20, matchMgr.World.Units.Count, "10 vs 10 = 20 total units.");
        }

        // 14. Spawn đúng số lượng và đúng phe.
        [Test]
        public void Test14_SpawnGeneratesCorrectCountAndTeams()
        {
            var world = new SimulationWorld();
            int teamSize = 15;

            SpawnService.SpawnBothTeams(world, teamSize);

            Assert.AreEqual(30, world.Units.Count);
            int redCount = 0;
            int blueCount = 0;

            for (int i = 0; i < world.Units.Count; i++)
            {
                var unit = world.Units[i];
                if (unit.Team == TeamId.Red)
                {
                    redCount++;
                    Assert.Less(unit.Position.x, 0f, "Red units must spawn on the left side.");
                }
                else
                {
                    blueCount++;
                    Assert.Greater(unit.Position.x, 0f, "Blue units must spawn on the right side.");
                }
            }

            Assert.AreEqual(teamSize, redCount);
            Assert.AreEqual(teamSize, blueCount);
        }

        // 15. Cùng seed và cùng input tạo kết quả simulation giống nhau (Determinism).
        [Test]
        public void Test15_SameSeedAndInputProduceDeterministicResult()
        {
            const int seed = 9999;
            const int steps = 50;
            const float dt = 0.05f;

            // Run Simulation 1
            var world1 = new SimulationWorld(seed);
            SpawnService.SpawnBothTeams(world1, 10);
            world1.MatchRules.StartMatch();
            for (int i = 0; i < steps; i++)
            {
                world1.Step(dt);
            }

            // Run Simulation 2
            var world2 = new SimulationWorld(seed);
            SpawnService.SpawnBothTeams(world2, 10);
            world2.MatchRules.StartMatch();
            for (int i = 0; i < steps; i++)
            {
                world2.Step(dt);
            }

            // Compare states
            Assert.AreEqual(world1.Units.Count, world2.Units.Count);
            for (int i = 0; i < world1.Units.Count; i++)
            {
                var u1 = world1.Units[i];
                var u2 = world2.Units[i];

                Assert.AreEqual(u1.Position.x, u2.Position.x, 0.001f, $"Unit {i} Pos.x mismatch");
                Assert.AreEqual(u1.Position.y, u2.Position.y, 0.001f, $"Unit {i} Pos.y mismatch");
                Assert.AreEqual(u1.CurrentHp, u2.CurrentHp, 0.001f, $"Unit {i} HP mismatch");
                Assert.AreEqual(u1.State, u2.State, $"Unit {i} State mismatch");
            }

            Assert.AreEqual(world1.RedBase.CurrentHp, world2.RedBase.CurrentHp, 0.001f);
            Assert.AreEqual(world1.BlueBase.CurrentHp, world2.BlueBase.CurrentHp, 0.001f);
        }
    }
}
