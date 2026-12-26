using System;
using UnityEngine;

namespace TikTokBattleChaos.Core
{
    [CreateAssetMenu(fileName = "UnitDefinition", menuName = "TikTokBattleChaos/UnitDefinition")]
    public class UnitDefinition : ScriptableObject
    {
        public UnitClass Class;
        public string ClassDisplayName;
        public UnitStats Stats;
        public Color TeamTintRed = new Color(0.9f, 0.2f, 0.2f, 1f);
        public Color TeamTintBlue = new Color(0.2f, 0.4f, 0.95f, 1f);
    }
}
