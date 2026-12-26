using System;
using System.Collections.Generic;
using UnityEngine;

namespace TikTokBattleChaos.Core
{
    public class DamageResolver
    {
        public bool IsMatchFinished { get; set; } = false;

        public event Action<UnitState, UnitState, float, bool> OnDamageDealt;
        public event Action<UnitState, BaseEntity, float> OnDamageToBaseDealt;
        public event Action<UnitState, UnitState> OnUnitKilled; // killer, victim

        public bool ResolveDamage(UnitState attacker, UnitState target, float damage, bool isAoE = false)
        {
            if (IsMatchFinished) return false;
            if (attacker == null || target == null) return false;
            if (!attacker.IsAlive || !target.IsAlive) return false;

            // Rule: No friendly fire
            if (attacker.Team == target.Team) return false;

            // Rule: Valid positive finite damage
            if (float.IsNaN(damage) || float.IsInfinity(damage) || damage <= 0f) return false;

            bool wasAliveBefore = target.IsAlive;
            float initialHp = target.CurrentHp;

            target.ApplyDamage(damage);
            float actualDamageDealt = initialHp - target.CurrentHp;

            OnDamageDealt?.Invoke(attacker, target, actualDamageDealt, isAoE);

            if (wasAliveBefore && !target.IsAlive)
            {
                attacker.Kills++;
                OnUnitKilled?.Invoke(attacker, target);
            }

            return true;
        }

        public bool ResolveDamageToBase(UnitState attacker, BaseEntity targetBase, float damage)
        {
            if (IsMatchFinished) return false;
            if (attacker == null || targetBase == null) return false;
            if (!attacker.IsAlive || !targetBase.IsAlive) return false;

            // Rule: No friendly fire
            if (attacker.Team == targetBase.Team) return false;

            if (float.IsNaN(damage) || float.IsInfinity(damage) || damage <= 0f) return false;

            targetBase.TakeDamage(damage);
            OnDamageToBaseDealt?.Invoke(attacker, targetBase, damage);
            return true;
        }

        public void ResolveAoEDamage(UnitState attacker, Vector2 center, float radius, float damage, IEnumerable<UnitState> allUnits)
        {
            if (IsMatchFinished || attacker == null || !attacker.IsAlive || damage <= 0f) return;

            float sqrRadius = radius * radius;
            foreach (var unit in allUnits)
            {
                if (unit == null || !unit.IsAlive) continue;
                if (unit.Team == attacker.Team) continue; // No friendly fire

                float sqrDist = (unit.Position - center).sqrMagnitude;
                if (sqrDist <= sqrRadius)
                {
                    ResolveDamage(attacker, unit, damage, isAoE: true);
                }
            }
        }
    }
}
