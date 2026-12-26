using System;
using UnityEngine;

namespace TikTokBattleChaos.Core
{
    [Serializable]
    public class Projectile
    {
        public int Id { get; set; }
        public TeamId SourceTeam { get; set; }
        public int SourceUnitId { get; set; }
        public int TargetUnitId { get; set; }
        public bool IsTargetingBase { get; set; }

        public Vector2 Position { get; set; }
        public Vector2 TargetPosition { get; set; }
        public float Speed { get; set; } = 8.0f;
        public float Damage { get; set; } = 10.0f;

        public bool IsAoE { get; set; } = false;
        public float AoERadius { get; set; } = 0f;

        public bool HasHit { get; private set; } = false;
        public bool IsActive => !HasHit && LifetimeRemaining > 0f;

        public float LifetimeRemaining { get; set; } = 4.0f;

        public Projectile(int id, TeamId sourceTeam, int sourceUnitId, int targetUnitId, bool isTargetingBase,
                          Vector2 startPos, Vector2 targetPos, float speed, float damage, bool isAoE = false, float aoeRadius = 0f)
        {
            Id = id;
            SourceTeam = sourceTeam;
            SourceUnitId = sourceUnitId;
            TargetUnitId = targetUnitId;
            IsTargetingBase = isTargetingBase;
            Position = startPos;
            TargetPosition = targetPos;
            Speed = speed > 0f ? speed : 8.0f;
            Damage = damage;
            IsAoE = isAoE;
            AoERadius = aoeRadius;
            HasHit = false;
            LifetimeRemaining = 4.0f;
        }

        public void MarkAsHit()
        {
            HasHit = true;
        }

        public void UpdateMovement(float dt)
        {
            if (!IsActive) return;

            LifetimeRemaining -= dt;
            if (LifetimeRemaining <= 0f)
            {
                HasHit = true;
                return;
            }

            Vector2 diff = TargetPosition - Position;
            float dist = diff.magnitude;
            float step = Speed * dt;

            if (dist <= step || dist <= 0.1f)
            {
                Position = TargetPosition;
            }
            else
            {
                Position += diff.normalized * step;
            }
        }
    }
}
