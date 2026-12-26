using System;
using System.Collections.Generic;
using UnityEngine;

namespace TikTokBattleChaos.Core
{
    [Serializable]
    public class UnitState
    {
        public int Id { get; set; }
        public string DisplayName { get; set; }
        public TeamId Team { get; set; }
        public UnitClass Class { get; set; }

        public Vector2 Position { get; set; }
        public Vector2 Velocity { get; set; }

        public UnitStats BaseStats { get; set; }

        public float CurrentHp { get; private set; }
        public float MaxHp => CalculateMaxHp();

        public float AttackDamage => CalculateDamage();
        public float AttackSpeed => CalculateAttackSpeed();
        public float MoveSpeed => CalculateMoveSpeed();
        public float AttackRange => BaseStats.AttackRange;

        public AiState State { get; set; } = AiState.Idle;
        public int CurrentTargetId { get; set; } = -1;
        public bool IsTargetingBase { get; set; } = false;
        public float TargetLockTimer { get; set; } = 0f;

        public float AttackCooldownRemaining { get; set; } = 0f;
        public float SkillCooldownRemaining { get; set; } = 0f;

        public int Kills { get; set; } = 0;
        public int Deaths { get; set; } = 0;
        public int Assists { get; set; } = 0;

        public bool IsAlive => CurrentHp > 0f;

        public List<BuffInstance> ActiveBuffs { get; } = new List<BuffInstance>();

        public event Action<UnitState, float> OnDamaged;
        public event Action<UnitState> OnDied;
        public event Action<UnitState> OnAttacked;

        public UnitState(int id, string displayName, TeamId team, UnitClass unitClass, Vector2 position, UnitStats? customStats = null)
        {
            Id = id;
            DisplayName = displayName;
            Team = team;
            Class = unitClass;
            Position = position;
            BaseStats = customStats ?? UnitStats.GetDefaultStats(unitClass);
            CurrentHp = BaseStats.MaxHp;
            State = AiState.Idle;
        }

        public void ApplyDamage(float damage)
        {
            if (!IsAlive || damage <= 0f) return;

            CurrentHp = Mathf.Max(0f, CurrentHp - damage);
            OnDamaged?.Invoke(this, damage);

            if (CurrentHp <= 0f)
            {
                State = AiState.Dead;
                CurrentTargetId = -1;
                IsTargetingBase = false;
                Velocity = Vector2.zero;
                Deaths++;
                OnDied?.Invoke(this);
            }
        }

        public void Heal(float amount)
        {
            if (!IsAlive || amount <= 0f) return;
            CurrentHp = Mathf.Min(MaxHp, CurrentHp + amount);
        }

        public void AddBuff(BuffInstance buff)
        {
            if (buff == null) return;
            ActiveBuffs.Add(buff);
        }

        public void RemoveBuff(string buffId)
        {
            ActiveBuffs.RemoveAll(b => b.BuffId == buffId);
        }

        public void ClearBuffs()
        {
            ActiveBuffs.Clear();
        }

        public void UpdateBuffsAndCooldowns(float dt)
        {
            if (!IsAlive) return;

            if (AttackCooldownRemaining > 0f)
            {
                AttackCooldownRemaining = Mathf.Max(0f, AttackCooldownRemaining - dt);
            }

            if (SkillCooldownRemaining > 0f)
            {
                SkillCooldownRemaining = Mathf.Max(0f, SkillCooldownRemaining - dt);
            }

            if (TargetLockTimer > 0f)
            {
                TargetLockTimer = Mathf.Max(0f, TargetLockTimer - dt);
            }

            for (int i = ActiveBuffs.Count - 1; i >= 0; i--)
            {
                if (!ActiveBuffs[i].Update(dt))
                {
                    ActiveBuffs.RemoveAt(i);
                }
            }
        }

        public void TriggerAttackCooldown()
        {
            float speed = AttackSpeed;
            AttackCooldownRemaining = speed > 0f ? (1f / speed) : 1f;
            OnAttacked?.Invoke(this);
        }

        public void TriggerSkillCooldown()
        {
            SkillCooldownRemaining = BaseStats.SkillCooldown;
        }

        public void Reset(Vector2 spawnPosition)
        {
            Position = spawnPosition;
            Velocity = Vector2.zero;
            CurrentHp = BaseStats.MaxHp;
            State = AiState.Idle;
            CurrentTargetId = -1;
            IsTargetingBase = false;
            TargetLockTimer = 0f;
            AttackCooldownRemaining = 0f;
            SkillCooldownRemaining = 0f;
            Kills = 0;
            Deaths = 0;
            Assists = 0;
            ActiveBuffs.Clear();
        }

        private float CalculateMaxHp()
        {
            float hp = BaseStats.MaxHp;
            float multiplier = 1f;
            float flat = 0f;

            for (int i = 0; i < ActiveBuffs.Count; i++)
            {
                if (ActiveBuffs[i].StatType == BuffStatType.MaxHp)
                {
                    multiplier *= ActiveBuffs[i].Multiplier;
                    flat += ActiveBuffs[i].FlatBonus;
                }
            }

            return (hp + flat) * multiplier;
        }

        private float CalculateDamage()
        {
            float dmg = BaseStats.BaseDamage;
            float multiplier = 1f;
            float flat = 0f;

            for (int i = 0; i < ActiveBuffs.Count; i++)
            {
                if (ActiveBuffs[i].StatType == BuffStatType.Damage)
                {
                    multiplier *= ActiveBuffs[i].Multiplier;
                    flat += ActiveBuffs[i].FlatBonus;
                }
            }

            return Mathf.Max(1f, (dmg + flat) * multiplier);
        }

        private float CalculateMoveSpeed()
        {
            float spd = BaseStats.MoveSpeed;
            float multiplier = 1f;
            float flat = 0f;

            for (int i = 0; i < ActiveBuffs.Count; i++)
            {
                if (ActiveBuffs[i].StatType == BuffStatType.MoveSpeed)
                {
                    multiplier *= ActiveBuffs[i].Multiplier;
                    flat += ActiveBuffs[i].FlatBonus;
                }
            }

            return Mathf.Max(0.5f, (spd + flat) * multiplier);
        }

        private float CalculateAttackSpeed()
        {
            float spd = BaseStats.AttackSpeed;
            float multiplier = 1f;

            for (int i = 0; i < ActiveBuffs.Count; i++)
            {
                if (ActiveBuffs[i].StatType == BuffStatType.AttackSpeed)
                {
                    multiplier *= ActiveBuffs[i].Multiplier;
                }
            }

            return Mathf.Max(0.2f, spd * multiplier);
        }
    }
}
