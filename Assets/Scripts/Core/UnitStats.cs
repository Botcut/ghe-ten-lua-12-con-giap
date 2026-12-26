using System;
using System.Collections.Generic;

namespace TikTokBattleChaos.Core
{
    [Serializable]
    public struct UnitStats
    {
        public float MaxHp;
        public float BaseDamage;
        public float AttackRange;
        public float MoveSpeed;
        public float AttackSpeed; // attacks per second
        public float SkillCooldown; // special skill cd (e.g. Mage AoE)
        public float SkillDamage;
        public float SkillRadius;

        public static UnitStats GetDefaultStats(UnitClass unitClass)
        {
            switch (unitClass)
            {
                case UnitClass.Warrior:
                    return new UnitStats
                    {
                        MaxHp = 180f,
                        BaseDamage = 18f,
                        AttackRange = 1.0f,
                        MoveSpeed = 2.8f,
                        AttackSpeed = 0.8f,
                        SkillCooldown = 6.0f,
                        SkillDamage = 25f,
                        SkillRadius = 1.2f
                    };
                case UnitClass.Archer:
                    return new UnitStats
                    {
                        MaxHp = 105f,
                        BaseDamage = 16f,
                        AttackRange = 6.0f,
                        MoveSpeed = 3.2f,
                        AttackSpeed = 1.2f,
                        SkillCooldown = 5.0f,
                        SkillDamage = 20f,
                        SkillRadius = 0f
                    };
                case UnitClass.Mage:
                    return new UnitStats
                    {
                        MaxHp = 100f,
                        BaseDamage = 24f,
                        AttackRange = 5.0f,
                        MoveSpeed = 2.9f,
                        AttackSpeed = 0.65f,
                        SkillCooldown = 4.5f,
                        SkillDamage = 35f,
                        SkillRadius = 2.0f // AoE blast
                    };
                case UnitClass.Assassin:
                    return new UnitStats
                    {
                        MaxHp = 110f,
                        BaseDamage = 22f,
                        AttackRange = 1.0f,
                        MoveSpeed = 3.8f,
                        AttackSpeed = 1.1f,
                        SkillCooldown = 5.0f,
                        SkillDamage = 30f,
                        SkillRadius = 0f
                    };
                default:
                    throw new ArgumentOutOfRangeException(nameof(unitClass), unitClass, null);
            }
        }
    }
}
