using System;
using System.Collections.Generic;
using UnityEngine;

namespace TikTokBattleChaos.Core
{
    public class AIController
    {
        public const float DecisionInterval = 0.25f; // 4Hz strategic evaluation
        public const float SafeDistanceArcher = 2.5f;
        public const float SafeDistanceMage = 2.0f;

        public static void UpdateUnitAI(UnitState unit,
                                        IReadOnlyList<UnitState> allUnits,
                                        BaseEntity enemyBase,
                                        Rect mapBounds,
                                        IReadOnlyList<Rect> obstacles,
                                        float dt,
                                        int currentTick,
                                        CombatSystem combatSystem)
        {
            if (unit == null || !unit.IsAlive)
            {
                if (unit != null) unit.State = AiState.Dead;
                return;
            }

            // Staggered strategic targeting decision (~0.25s interval)
            int ticksPerDecision = Mathf.Max(1, Mathf.RoundToInt(DecisionInterval / dt));
            bool shouldEvaluateStrategy = ((currentTick + unit.Id * 3) % ticksPerDecision) == 0;

            UnitState targetUnit = null;

            if (shouldEvaluateStrategy || unit.CurrentTargetId < 0 && !unit.IsTargetingBase)
            {
                targetUnit = TargetingSystem.FindTarget(unit, allUnits, enemyBase);
            }
            else
            {
                if (!unit.IsTargetingBase && unit.CurrentTargetId >= 0)
                {
                    targetUnit = TargetingSystem.FindUnitById(unit.CurrentTargetId, allUnits);
                    if (targetUnit == null || !targetUnit.IsAlive)
                    {
                        // Target lost/dead, evaluate immediately
                        targetUnit = TargetingSystem.FindTarget(unit, allUnits, enemyBase);
                    }
                }
            }

            // Determine tactical state & movement
            Vector2 desiredVelocity = Vector2.zero;

            if (unit.IsTargetingBase && enemyBase != null && enemyBase.IsAlive)
            {
                // Targeting Base
                float distToBase = Vector2.Distance(unit.Position, enemyBase.Position);
                float effectiveRange = unit.AttackRange + enemyBase.Radius;

                if (distToBase <= effectiveRange)
                {
                    unit.State = AiState.Attack;
                    desiredVelocity = Vector2.zero;

                    if (unit.AttackCooldownRemaining <= 0f)
                    {
                        combatSystem?.ExecuteAttackOnBase(unit, enemyBase);
                    }
                }
                else
                {
                    unit.State = AiState.Chase;
                    Vector2 dir = (enemyBase.Position - unit.Position).normalized;
                    desiredVelocity = dir * unit.MoveSpeed;
                }
            }
            else if (targetUnit != null && targetUnit.IsAlive)
            {
                float dist = Vector2.Distance(unit.Position, targetUnit.Position);

                // Archer / Mage Kiting Behavior (Retreat)
                bool wantsRetreat = false;
                if (unit.Class == UnitClass.Archer && dist < SafeDistanceArcher)
                {
                    wantsRetreat = true;
                }
                else if (unit.Class == UnitClass.Mage && dist < SafeDistanceMage)
                {
                    wantsRetreat = true;
                }

                if (wantsRetreat)
                {
                    Vector2 retreatDir = (unit.Position - targetUnit.Position).normalized;
                    Vector2 candidatePos = unit.Position + retreatDir * (unit.MoveSpeed * dt);

                    // Check if candidate position is inside bounds and not colliding with obstacle
                    if (mapBounds.Contains(candidatePos) && !IsInsideAnyObstacle(candidatePos, obstacles))
                    {
                        unit.State = AiState.Retreat;
                        desiredVelocity = retreatDir * (unit.MoveSpeed * 0.9f);
                    }
                    else
                    {
                        // Flank/Reposition sideways
                        Vector2 flankDir = new Vector2(-retreatDir.y, retreatDir.x).normalized;
                        unit.State = AiState.Reposition;
                        desiredVelocity = flankDir * (unit.MoveSpeed * 0.7f);
                    }

                    // Still attack while kiting if cooldown is ready and within attack range
                    if (dist <= unit.AttackRange && unit.AttackCooldownRemaining <= 0f)
                    {
                        combatSystem?.ExecuteAttackOnUnit(unit, targetUnit);
                    }
                }
                else if (dist <= unit.AttackRange)
                {
                    // In attack range
                    unit.State = AiState.Attack;
                    desiredVelocity = Vector2.zero;

                    if (unit.AttackCooldownRemaining <= 0f)
                    {
                        combatSystem?.ExecuteAttackOnUnit(unit, targetUnit);
                    }
                }
                else
                {
                    // Chase target
                    unit.State = AiState.Chase;
                    Vector2 dir = (targetUnit.Position - unit.Position).normalized;
                    desiredVelocity = dir * unit.MoveSpeed;
                }
            }
            else
            {
                // No target found -> IDLE or SEARCH
                unit.State = AiState.Search;
                desiredVelocity = Vector2.zero;
            }

            // Flocking / Soft avoidance among allies to prevent stacking
            Vector2 separation = ComputeSeparation(unit, allUnits);
            desiredVelocity += separation;

            // Apply movement step
            ApplyMovement(unit, desiredVelocity, mapBounds, obstacles, dt);
        }

        private static Vector2 ComputeSeparation(UnitState unit, IReadOnlyList<UnitState> allUnits)
        {
            Vector2 push = Vector2.zero;
            const float personalRadius = 0.6f;
            float personalRadiusSqr = personalRadius * personalRadius;

            for (int i = 0; i < allUnits.Count; i++)
            {
                var other = allUnits[i];
                if (other == null || other.Id == unit.Id || !other.IsAlive) continue;

                Vector2 diff = unit.Position - other.Position;
                float sqrDist = diff.sqrMagnitude;
                if (sqrDist < personalRadiusSqr && sqrDist > 0.0001f)
                {
                    float dist = Mathf.Sqrt(sqrDist);
                    push += (diff / dist) * ((personalRadius - dist) * 2.5f);
                }
            }

            return push;
        }

        private static void ApplyMovement(UnitState unit, Vector2 desiredVelocity, Rect mapBounds, IReadOnlyList<Rect> obstacles, float dt)
        {
            Vector2 nextPos = unit.Position + desiredVelocity * dt;

            // Clamp to map boundaries
            const float margin = 0.5f;
            nextPos.x = Mathf.Clamp(nextPos.x, mapBounds.xMin + margin, mapBounds.xMax - margin);
            nextPos.y = Mathf.Clamp(nextPos.y, mapBounds.yMin + margin, mapBounds.yMax - margin);

            // Obstacle resolution
            if (obstacles != null)
            {
                for (int i = 0; i < obstacles.Count; i++)
                {
                    var obs = obstacles[i];
                    if (obs.Contains(nextPos))
                    {
                        // Push out to nearest edge
                        float leftDist = Mathf.Abs(nextPos.x - obs.xMin);
                        float rightDist = Mathf.Abs(nextPos.x - obs.xMax);
                        float bottomDist = Mathf.Abs(nextPos.y - obs.yMin);
                        float topDist = Mathf.Abs(nextPos.y - obs.yMax);

                        float min = Mathf.Min(Mathf.Min(leftDist, rightDist), Mathf.Min(bottomDist, topDist));
                        if (min == leftDist) nextPos.x = obs.xMin - 0.1f;
                        else if (min == rightDist) nextPos.x = obs.xMax + 0.1f;
                        else if (min == bottomDist) nextPos.y = obs.yMin - 0.1f;
                        else nextPos.y = obs.yMax + 0.1f;
                    }
                }
            }

            unit.Velocity = (nextPos - unit.Position) / (dt > 0 ? dt : 1f);
            unit.Position = nextPos;
        }

        private static bool IsInsideAnyObstacle(Vector2 point, IReadOnlyList<Rect> obstacles)
        {
            if (obstacles == null) return false;
            for (int i = 0; i < obstacles.Count; i++)
            {
                if (obstacles[i].Contains(point)) return true;
            }
            return false;
        }
    }
}
