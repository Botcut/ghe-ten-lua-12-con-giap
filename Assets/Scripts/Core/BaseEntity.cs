using System;
using UnityEngine;

namespace TikTokBattleChaos.Core
{
    [Serializable]
    public class BaseEntity
    {
        public TeamId Team { get; private set; }
        public Vector2 Position { get; set; }
        public float MaxHp { get; private set; }
        public float CurrentHp { get; private set; }
        public float Radius { get; set; } = 1.5f;

        public bool IsAlive => CurrentHp > 0f;

        public event Action<BaseEntity, float> OnDamaged;
        public event Action<BaseEntity> OnDestroyed;

        public BaseEntity(TeamId team, Vector2 position, float maxHp = 2500f)
        {
            Team = team;
            Position = position;
            MaxHp = maxHp;
            CurrentHp = maxHp;
        }

        public void TakeDamage(float damage)
        {
            if (!IsAlive || damage <= 0f) return;

            CurrentHp = Mathf.Max(0f, CurrentHp - damage);
            OnDamaged?.Invoke(this, damage);

            if (CurrentHp <= 0f)
            {
                OnDestroyed?.Invoke(this);
            }
        }

        public void Reset(float? maxHp = null)
        {
            if (maxHp.HasValue) MaxHp = maxHp.Value;
            CurrentHp = MaxHp;
        }
    }
}
