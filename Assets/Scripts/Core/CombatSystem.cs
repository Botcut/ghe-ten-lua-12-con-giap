using System;
using System.Collections.Generic;
using UnityEngine;

namespace TikTokBattleChaos.Core
{
    public class CombatSystem
    {
        private readonly DamageResolver _damageResolver;
        private readonly List<Projectile> _activeProjectiles = new List<Projectile>();
        private int _nextProjectileId = 1;

        public IReadOnlyList<Projectile> ActiveProjectiles => _activeProjectiles;
        public DamageResolver Resolver => _damageResolver;

        public event Action<Projectile> OnProjectileSpawned;
        public event Action<Projectile> OnProjectileHit;
        public event Action<UnitState, Vector2, float> OnAoESkillUsed; // caster, targetPos, radius

        public CombatSystem(DamageResolver damageResolver)
        {
            _damageResolver = damageResolver ?? new DamageResolver();
        }

        public void ExecuteAttackOnUnit(UnitState attacker, UnitState target)
        {
            if (attacker == null || target == null || !attacker.IsAlive || !target.IsAlive) return;
            if (attacker.AttackCooldownRemaining > 0f) return;
            if (attacker.Team == target.Team) return;

            float dist = Vector2.Distance(attacker.Position, target.Position);
            if (dist > attacker.AttackRange + 0.5f) return;

            attacker.TriggerAttackCooldown();

            switch (attacker.Class)
            {
                case UnitClass.Warrior:
                case UnitClass.Assassin:
                    // Instant Melee damage
                    _damageResolver.ResolveDamage(attacker, target, attacker.AttackDamage);
                    break;

                case UnitClass.Archer:
                    // Spawn Ranged Projectile
                    SpawnProjectile(attacker, target.Position, target.Id, isTargetingBase: false,
                                    speed: 10f, damage: attacker.AttackDamage, isAoE: false, aoeRadius: 0f);
                    break;

                case UnitClass.Mage:
                    // Check if AoE Skill is ready
                    if (attacker.SkillCooldownRemaining <= 0f)
                    {
                        attacker.TriggerSkillCooldown();
                        // Mage casts AoE blast
                        SpawnProjectile(attacker, target.Position, target.Id, isTargetingBase: false,
                                        speed: 7.5f, damage: attacker.BaseStats.SkillDamage, isAoE: true, aoeRadius: attacker.BaseStats.SkillRadius);
                        OnAoESkillUsed?.Invoke(attacker, target.Position, attacker.BaseStats.SkillRadius);
                    }
                    else
                    {
                        // Normal magic missile
                        SpawnProjectile(attacker, target.Position, target.Id, isTargetingBase: false,
                                        speed: 8f, damage: attacker.AttackDamage, isAoE: false, aoeRadius: 0f);
                    }
                    break;
            }
        }

        public void ExecuteAttackOnBase(UnitState attacker, BaseEntity targetBase)
        {
            if (attacker == null || targetBase == null || !attacker.IsAlive || !targetBase.IsAlive) return;
            if (attacker.AttackCooldownRemaining > 0f) return;
            if (attacker.Team == targetBase.Team) return;

            float dist = Vector2.Distance(attacker.Position, targetBase.Position);
            if (dist > attacker.AttackRange + targetBase.Radius + 0.5f) return;

            attacker.TriggerAttackCooldown();

            if (attacker.Class == UnitClass.Warrior || attacker.Class == UnitClass.Assassin)
            {
                _damageResolver.ResolveDamageToBase(attacker, targetBase, attacker.AttackDamage);
            }
            else
            {
                // Ranged attack on base
                SpawnProjectile(attacker, targetBase.Position, -1, isTargetingBase: true,
                                speed: 9f, damage: attacker.AttackDamage, isAoE: false, aoeRadius: 0f);
            }
        }

        public Projectile SpawnProjectile(UnitState source, Vector2 targetPos, int targetUnitId, bool isTargetingBase,
                                          float speed, float damage, bool isAoE, float aoeRadius)
        {
            var p = new Projectile(_nextProjectileId++, source.Team, source.Id, targetUnitId, isTargetingBase,
                                   source.Position, targetPos, speed, damage, isAoE, aoeRadius);
            _activeProjectiles.Add(p);
            OnProjectileSpawned?.Invoke(p);
            return p;
        }

        public void UpdateProjectiles(float dt, IReadOnlyList<UnitState> allUnits, BaseEntity redBase, BaseEntity blueBase)
        {
            for (int i = _activeProjectiles.Count - 1; i >= 0; i--)
            {
                var p = _activeProjectiles[i];
                if (!p.IsActive)
                {
                    _activeProjectiles.RemoveAt(i);
                    continue;
                }

                // If target unit is moving and projectile is homing towards target unit
                if (!p.IsTargetingBase && p.TargetUnitId >= 0)
                {
                    var targetUnit = TargetingSystem.FindUnitById(p.TargetUnitId, allUnits);
                    if (targetUnit != null && targetUnit.IsAlive)
                    {
                        p.TargetPosition = targetUnit.Position;
                    }
                }

                p.UpdateMovement(dt);

                // Check hit
                if (Vector2.Distance(p.Position, p.TargetPosition) <= 0.25f || !p.IsActive)
                {
                    p.MarkAsHit();
                    OnProjectileHit?.Invoke(p);

                    var sourceUnit = TargetingSystem.FindUnitById(p.SourceUnitId, allUnits);
                    if (sourceUnit != null)
                    {
                        if (p.IsTargetingBase)
                        {
                            var targetBase = p.SourceTeam == TeamId.Red ? blueBase : redBase;
                            if (targetBase != null && targetBase.IsAlive)
                            {
                                _damageResolver.ResolveDamageToBase(sourceUnit, targetBase, p.Damage);
                            }
                        }
                        else if (p.IsAoE)
                        {
                            _damageResolver.ResolveAoEDamage(sourceUnit, p.Position, p.AoERadius, p.Damage, allUnits);
                        }
                        else
                        {
                            var target = TargetingSystem.FindUnitById(p.TargetUnitId, allUnits);
                            if (target != null && target.IsAlive)
                            {
                                _damageResolver.ResolveDamage(sourceUnit, target, p.Damage);
                            }
                        }
                    }

                    _activeProjectiles.RemoveAt(i);
                }
            }
        }

        public void ClearProjectiles()
        {
            _activeProjectiles.Clear();
        }
    }
}
