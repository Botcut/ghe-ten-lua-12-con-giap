using System;

namespace TikTokBattleChaos.Core
{
    public enum CatGamePhase
    {
        Lobby,
        Playing,
        Finished
    }

    public enum ExplodingKittensEffect
    {
        Attack,
        Skip,
        Shuffle,
        SeeFuture,
        Favor,
        SwapPaws,
        ExplodingCat,
        Defuse,
        Reverse,
        Shield,
        StealTwo,
        PassAround,
        SwapHands,
        ShedFur,
        Scavenge,
        PawSwipe,
        FurStorm,
        SnackTime,
        ColorCard,
        CounterAttack,
        SmokeBomb,
        FurBomb,
        ElectricShock,
        ChooseDraw
    }

    public enum CatCardColor
    {
        Red,
        Blue,
        Green,
        Yellow
    }

    [Serializable]
    public sealed class ExplodingKittensCard
    {
        public int Id;
        public ExplodingKittensEffect Effect;
        public int ColorId;
        public int Number;

        public ExplodingKittensCard() { }

        public ExplodingKittensCard(int id, ExplodingKittensEffect effect)
        {
            Id = id;
            Effect = effect;
        }
    }

    [Serializable]
    public sealed class CatPlayerSnapshot
    {
        public string ClientId;
        public string DisplayName;
        public int CharacterId;
        public int CardCount;
        public int TotalCardCount;
        public int TurnsRemaining;
        public bool IsCurrentTurn;
        public bool IsEliminated;
        public bool IsBot;
        public bool HasShield;
    }

    [Serializable]
    public sealed class CatGameSnapshot
    {
        public int Phase;
        public ExplodingKittensCard TopCard;
        public string CurrentPlayerId;
        public string PendingBombPlayerId;
        public int PendingBombEffect = -1;
        public int LastBombEffect = -1;
        public string PendingAttackPlayerId;
        public int PendingAttackTurns;
        public int PendingAttackEffect = -1;
        public string PendingShockPlayerId;
        public int PendingShockDrawCount;
        public int DrawPileCount;
        public int TurnDirection;
        public int LastComboEffect = -1;
        public ExplodingKittensCard[] LastComboCards;
        public string WinnerName;
        public string LastAction;
        public CatPlayerSnapshot[] Players;
    }

    [Serializable]
    public sealed class CatHandSnapshot
    {
        public ExplodingKittensCard[] Cards;
        public ExplodingKittensCard[] PeekedCards;
        public ExplodingKittensCard[] DrawChoices;
        public int DefuseCount;
        public bool CanDefuse;
    }

    [Serializable]
    public sealed class CatChatLine
    {
        public string DisplayName;
        public int CharacterId;
        public string Message;
    }

    public static class CatCharacterCatalog
    {
        public const int Count = 6;

        public static string Name(int id)
        {
            switch (id)
            {
                case 1: return "Mướp Ninja";
                case 2: return "Bánh Mì";
                case 3: return "Mèo Phi Hành Gia";
                case 4: return "Bóng Đêm";
                case 5: return "Mèo Phù Thủy";
                default: return "Cam Mưu Mẹo";
            }
        }

        public static string Emoji(int id)
        {
            switch (id)
            {
                case 1: return "🐈‍⬛";
                case 2: return "🐱";
                case 3: return "👩‍🚀";
                case 4: return "😼";
                case 5: return "🧙‍♀️";
                default: return "😺";
            }
        }

        public static string Description(int id)
        {
            switch (id)
            {
                case 1: return "Nhanh nhẹn, ít nói và thích bóng tối.";
                case 2: return "Mê đồ ăn vặt và những giấc ngủ dài.";
                case 3: return "Nhà thám hiểm đầu tiên của vũ trụ mèo.";
                case 4: return "Tinh quái, luôn có một kế hoạch bí mật.";
                case 5: return "Một chút phép thuật, rất nhiều lông mèo.";
                default: return "Tò mò, lanh lợi và khó đoán.";
            }
        }
    }

    public static class CatCardCatalog
    {
        public static string ColorName(int id)
        {
            switch ((CatCardColor)id)
            {
                case CatCardColor.Red: return "ĐỎ";
                case CatCardColor.Blue: return "XANH DƯƠNG";
                case CatCardColor.Green: return "XANH LÁ";
                case CatCardColor.Yellow: return "VÀNG";
                default: return "MÀU LẠ";
            }
        }
    }
}
