using System;
using System.Collections.Generic;
using UnityEngine;

namespace TikTokBattleChaos.Core
{
    public class TargetingSystem
    {
        public const float TargetLockDuration = 1.0f;
        public const float SwitchTargetThreshold = 35f;

        public static UnitState FindTarget(UnitState unit, IReadOnlyList<UnitState> allUnits, BaseEntity enemyBase)
        {
            if (unit == null || !unit.IsAlive) return null;

            // Check current target lock
            UnitState currentTarget = null;
            if (unit.CurrentTargetId >= 0 && !unit.IsTargetingBase)
            {
                currentTarget = FindUnitById(unit.CurrentTargetId, allUnits);
                if (currentTarget != null && currentTarget.IsAlive)
                {
                    // Target still valid and lock timer active
                    if (unit.TargetLockTimer > 0f)
                    {
                        // Check distance - if not extremely far, keep locked
                        float currentDist = Vector2.Distance(unit.Position, currentTarget.Position);
                        if (currentDist <= unit.AttackRange * 2.5f + 4f)
                        {
                            return currentTarget;
                        }
                    }
                }
                else
                {
                    // Current target died or is missing
                    unit.CurrentTargetId = -1;
                    unit.TargetLockTimer = 0f;
                    currentTarget = null;
                }
            }

            float bestScore = float.MinValue;
            UnitState bestUnit = null;

            float currentTargetScore = currentTarget != null ? EvaluateUnitScore(unit, currentTarget, allUnits) : float.MinValue;

            for (int i = 0; i < allUnits.Count; i++)
            {
                var candidate = allUnits[i];
                if (candidate == null || !candidate.IsAlive) continue;
                if (candidate.Team == unit.Team) continue; // Skip allies

                float score = EvaluateUnitScore(unit, candidate, allUnits);

                if (score > bestScore)
                {
                    bestScore = score;
                    bestUnit = candidate;
                }
            }

            // Check if enemy base is a valid objective
            float baseScore = float.MinValue;
            if (enemyBase != null && enemyBase.IsAlive)
            {
                baseScore = EvaluateBaseScore(unit, enemyBase, bestUnit != null);
            }

            // Decide between best unit, current target with lock threshold, or enemy base
            if (baseScore > bestScore && baseScore > currentTargetScore)
            {
                unit.IsTargetingBase = true;
                unit.CurrentTargetId = -1;
                unit.TargetLockTimer = TargetLockDuration;
                return null;
            }

            if (bestUnit != null)
            {
                if (currentTarget != null && currentTarget.IsAlive)
                {
                    // Require threshold to switch away from locked target
                    if (bestScore > currentTargetScore + SwitchTargetThreshold)
                    {
                        unit.CurrentTargetId = bestUnit.Id;
                        unit.IsTargetingBase = false;
                        unit.TargetLockTimer = TargetLockDuration;
                        return bestUnit;
                    }
                    return currentTarget;
                }

                unit.CurrentTargetId = bestUnit.Id;
                unit.IsTargetingBase = false;
                unit.TargetLockTimer = TargetLockDuration;
                return bestUnit;
            }

            // Fallback to enemy base if no units available
            if (enemyBase != null && enemyBase.IsAlive)
            {
                unit.IsTargetingBase = true;
                unit.CurrentTargetId = -1;
                unit.TargetLockTimer = TargetLockDuration;
                return null;
            }

            unit.CurrentTargetId = -1;
            unit.IsTargetingBase = false;
            return null;
        }

        public static float EvaluateUnitScore(UnitState attacker, UnitState target, IReadOnlyList<UnitState> allUnits)
        {
            float dist = Vector2.Distance(attacker.Position, target.Position);
            // Base score decreases with distance
            float score = 100f - dist * 4.0f;

            // Health percentage (0 to 1)
            float hpRatio = target.CurrentHp / Mathf.Max(1f, target.MaxHp);

            switch (attacker.Class)
            {
                case UnitClass.Warrior:
                    // Warrior prioritizes enemies threatening backline allies (Archer/Mage)
                    float peelBonus = 0f;
                    for (int i = 0; i < allUnits.Count; i++)
                    {
                        var ally = allUnits[i];
                        if (ally != null && ally.IsAlive && ally.Team == attacker.Team)
                        {
                            if (ally.Class == UnitClass.Archer || ally.Class == UnitClass.Mage)
                            {
                                float distToAlly = Vector2.Distance(target.Position, ally.Position);
                                if (distToAlly <= 3.5f)
                                {
                                    peelBonus = Mathf.Max(peelBonus, 45f * (1f - distToAlly / 3.5f));
                                }
                            }
                        }
                    }
                    score += peelBonus;

                    // Closes distance aggressively
                    if (dist <= attacker.AttackRange + 0.5f) score += 20f;
                    break;

                case UnitClass.Archer:
                    // Archer prefers sweet spot around attack range (4.0 - 6.0)
                    if (dist >= 3.0f && dist <= attacker.AttackRange)
                    {
                        score += 30f;
                    }
                    else if (dist < 2.0f)
                    {
                        // Too close, priority slightly reduced to encourage kiting
                        score -= 15f;
                    }
                    break;

                case UnitClass.Mage:
                    // Mage prioritizes clusters for AoE
                    int nearbyEnemies = 0;
                    for (int i = 0; i < allUnits.Count; i++)
                    {
                        var other = allUnits[i];
                        if (other != null && other.IsAlive && other.Team == target.Team && other.Id != target.Id)
                        {
                            if (Vector2.Distance(target.Position, other.Position) <= 2.2f)
                            {
                                nearbyEnemies++;
                            }
                        }
                    }
                    score += nearbyEnemies * 25f;

                    if (dist <= attacker.AttackRange && dist >= 2.5f)
                    {
                        score += 20f;
                    }
                    break;

                case UnitClass.Assassin:
                    // Assassin targets low HP
                    score += (1.0f - hpRatio) * 60f;

                    // Target squishy backline (Archer / Mage)
                    if (target.Class == UnitClass.Archer || target.Class == UnitClass.Mage)
                    {
                        score += 40f;
                    }
                    break;
            }

            return score;
        }

        public static float EvaluateBaseScore(UnitState attacker, BaseEntity enemyBase, bool hasEnemyUnits)
        {
            float dist = Vector2.Distance(attacker.Position, enemyBase.Position);
            float score = 60f - dist * 2.5f;

            // If no enemy units are nearby, base priority increases heavily
            if (!hasEnemyUnits)
            {
                score += 50f;
            }
            else if (dist <= attacker.AttackRange + 1.0f)
            {
                score += 35f;
            }

            return score;
        }

        public static UnitState FindUnitById(int unitId, IReadOnlyList<UnitState> allUnits)
        {
            if (unitId < 0 || allUnits == null) return null;
            for (int i = 0; i < allUnits.Count; i++)
            {
                if (allUnits[i] != null && allUnits[i].Id == unitId)
                {
                    return allUnits[i];
                }
            }
            return null;
        }
    }
}
