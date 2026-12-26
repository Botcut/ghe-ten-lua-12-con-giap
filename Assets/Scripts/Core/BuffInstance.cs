using System;

namespace TikTokBattleChaos.Core
{
    public enum BuffStatType
    {
        Damage = 0,
        MoveSpeed = 1,
        AttackSpeed = 2,
        MaxHp = 3,
        Shield = 4
    }

    [Serializable]
    public class BuffInstance
    {
        public string BuffId { get; set; }
        public BuffStatType StatType { get; set; }
        public float Multiplier { get; set; } = 1.0f; // e.g. 1.25 = +25%
        public float FlatBonus { get; set; } = 0.0f;
        public float DurationRemaining { get; set; }
        public bool IsPermanent { get; set; }

        public BuffInstance(string buffId, BuffStatType statType, float multiplier, float flatBonus, float duration, bool isPermanent = false)
        {
            BuffId = buffId;
            StatType = statType;
            Multiplier = multiplier;
            FlatBonus = flatBonus;
            DurationRemaining = duration;
            IsPermanent = isPermanent;
        }

        public bool Update(float dt)
        {
            if (IsPermanent) return true;
            DurationRemaining -= dt;
            return DurationRemaining > 0f;
        }
    }
}
