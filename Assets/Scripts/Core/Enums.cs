namespace TikTokBattleChaos.Core
{
    public enum TeamId
    {
        Red = 0,
        Blue = 1
    }

    public enum UnitClass
    {
        Warrior = 0,
        Archer = 1,
        Mage = 2,
        Assassin = 3
    }

    public enum AiState
    {
        Idle = 0,
        Search = 1,
        Chase = 2,
        Attack = 3,
        Retreat = 4,
        Reposition = 5,
        Dead = 6
    }

    public enum MatchState
    {
        NotStarted = 0,
        InProgress = 1,
        Finished = 2
    }

    public enum MatchResult
    {
        Undecided = 0,
        RedVictory = 1,
        BlueVictory = 2,
        Draw = 3
    }

    public enum AttackType
    {
        Melee = 0,
        Ranged = 1,
        MagicAoE = 2
    }
}
