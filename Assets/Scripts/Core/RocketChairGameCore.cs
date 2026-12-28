using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using UnityEngine;

namespace TikTokBattleChaos.Core
{
    /// <summary>22 official card types for "Ghế Tên Lửa — 12 Con Giáp" v2.0.</summary>
    public enum RocketCardType
    {
        // Nhóm 1: Lửa, Dầu & Áp lực
        DotLua = 0,
        DoDau = 1,
        QuatGio = 2,

        // Nhóm 2: Cứu hộ & Phản ứng
        DapLua = 3,
        TamXaPhong = 4,
        DuCuuSinh = 5,
        ChanDon = 6,   // Variant 0..4: Không pé ơi | Anh sủi đây | Amazing gút chóp em | STOP | Úm ba la zì bùm
        PhanDon = 7,   // Variant 0..2: Hoán đổi thân phận | Vua lật kèo | Ao nhâyyy

        // Nhóm 3: Tấn công & Thiên tai
        NiemVuiNhanDoi = 8,
        PhatSungBatNgo = 9,
        ChichDien = 10,
        HoiChieuTroiMua = 11,

        // Nhóm 4: Bỏ lượt & Điều khiển
        AiBietGiDau = 12,
        DaoChieu = 13,
        XaoTronTuongLai = 14,
        MoKimDayBe = 15,

        // Nhóm 5: 3 cấp Mượn
        AnMay = 16,
        NhamMatChonBua = 17,
        MuonTho = 18,

        // Nhóm 6: 3 cấp Soi
        ThienNhan = 19,
        TietLoCoDuyen = 20,
        ChonVuiKhoBau = 21
    }

    public enum RocketCardGroup
    {
        FireOil,
        Rescue,
        Attack,
        Control,
        Steal,
        Peek
    }

    public enum RocketGamePhase
    {
        Lobby = 0,
        Playing = 1,
        Finished = 2
    }

    public enum RocketInteractionKind
    {
        None = 0,
        FireDefusePrompt = 1,
        ReactionWindow = 2,
        BegGiveCard = 3,
        BlindPickCard = 4,
        InfinityPickCard = 5,
        HeavenEyeStep = 6,
        ButReorder3 = 7,
        TreasureBury3 = 8
    }

    public enum RocketAnimEventKind
    {
        None = 0,
        CardEffect = 1,
        DotLuaIgnite = 2,
        DoDauPour = 3,
        OilFireLaunch = 4,
        NormalLaunch = 5,
        ParachuteRescue = 6,
        DeckRefillTrapdoor = 7,
        ElectricShockStart = 8,
        ElectricShockTick = 9,
        RainLightningStrike = 10,
        CancelMeme = 11,
        CounterSwapAttack = 12,
        CardDraw = 13
    }

    /// <summary>100% unbiased CSPRNG wrapper (with optional seeded fallback ONLY for deterministic unit tests).</summary>
    public sealed class RocketRng
    {
        private readonly System.Random _seeded;

        public RocketRng(int? deterministicSeed = null)
        {
            if (deterministicSeed.HasValue)
                _seeded = new System.Random(deterministicSeed.Value);
        }

        public int NextInt(int maxExclusive)
        {
            if (maxExclusive <= 1) return 0;
            if (_seeded != null) return _seeded.Next(maxExclusive);
            return RandomNumberGenerator.GetInt32(0, maxExclusive);
        }

        public int NextRange(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) return minInclusive;
            if (_seeded != null) return _seeded.Next(minInclusive, maxExclusive);
            return RandomNumberGenerator.GetInt32(minInclusive, maxExclusive);
        }

        public bool CoinFlip50() => NextInt(2) == 0;

        public void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = NextInt(i + 1);
                T tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }
    }

    [Serializable]
    public sealed class RocketCard
    {
        public int Id;
        public RocketCardType Type;
        public int Variant;

        public RocketCard() { }

        public RocketCard(int id, RocketCardType type, int variant = 0)
        {
            Id = id;
            Type = type;
            Variant = variant;
        }
    }

    public static class RocketCardCatalog
    {
        private static readonly string[] CancelNames =
        {
            "Không pé ơi",
            "Anh sủi đây",
            "Amazing gút chóp em",
            "STOP",
            "Úm ba la zì bùm"
        };

        private static readonly string[] CounterNames =
        {
            "Hoán đổi thân phận",
            "Vua lật kèo",
            "Ao nhâyyy"
        };

        public static string DisplayName(RocketCard card)
            => card == null ? "" : DisplayName(card.Type, card.Variant);

        public static string DisplayName(RocketCardType type, int variant = 0)
        {
            switch (type)
            {
                case RocketCardType.DotLua: return "Đốt Lửa";
                case RocketCardType.DoDau: return "Đổ Dầu";
                case RocketCardType.QuatGio: return "Quạt Gió";
                case RocketCardType.DapLua: return "Dập Lửa";
                case RocketCardType.TamXaPhong: return "Tắm Xà Phòng";
                case RocketCardType.DuCuuSinh: return "Dù Cứu Sinh";
                case RocketCardType.ChanDon: return CancelNames[((variant % CancelNames.Length) + CancelNames.Length) % CancelNames.Length];
                case RocketCardType.PhanDon: return CounterNames[((variant % CounterNames.Length) + CounterNames.Length) % CounterNames.Length];
                case RocketCardType.NiemVuiNhanDoi: return "Niềm vui nhân đôi";
                case RocketCardType.PhatSungBatNgo: return "Phát súng bất ngờ";
                case RocketCardType.ChichDien: return "Chích điện";
                case RocketCardType.HoiChieuTroiMua: return "Hồi chiều trời mưa";
                case RocketCardType.AiBietGiDau: return "Ai biết gì đâu";
                case RocketCardType.DaoChieu: return "Đảo Chiều";
                case RocketCardType.XaoTronTuongLai: return "Xáo trộn tương lai";
                case RocketCardType.MoKimDayBe: return "Mò kim đáy bể";
                case RocketCardType.AnMay: return "Ăn mày";
                case RocketCardType.NhamMatChonBua: return "Nhắm mắt chọn bừa";
                case RocketCardType.MuonTho: return "Mượn thọ";
                case RocketCardType.ThienNhan: return "Thiên nhãn";
                case RocketCardType.TietLoCoDuyen: return "Tiết lộ cơ duyên";
                case RocketCardType.ChonVuiKhoBau: return "Chôn vùi kho báu";
                default: return type.ToString();
            }
        }

        public static string ShortDesc(RocketCardType type, int variant = 0)
        {
            switch (type)
            {
                case RocketCardType.DotLua: return "Châm ngòi tên lửa\n(2 vòng nổ · gặp Dầu nổ luôn)";
                case RocketCardType.DoDau: return "Đổ dầu lên tên lửa\n(Gặp Lửa = phóng ngay!)";
                case RocketCardType.QuatGio: return "Rút ngắn 1 vòng ngòi\ncủa mọi ghế đang cháy";
                case RocketCardType.DapLua: return "Dội nước tắt lửa\n(Không reset ngòi ngắn)";
                case RocketCardType.TamXaPhong: return "Vào nhà tắm di động\nrửa sạch hoàn toàn dầu";
                case RocketCardType.DuCuuSinh: return "Tự bung dù khi phóng\nĐốt Lửa & đổi ghế mới";
                case RocketCardType.ChanDon: return variant == 3 ? "BIỂN STOP! Chặn bài nhắm\nvào bạn hoặc chung bàn" : "Chặn & hủy bài nhắm vào\nbạn hoặc bài chung bàn";
                case RocketCardType.PhanDon: return "Hoán đổi chỗ ngay\ndội ngược đòn tấn công";
                case RocketCardType.NiemVuiNhanDoi: return "Quà nổ! Người kế đi\n2 lượt (cộng dồn được)";
                case RocketCardType.PhatSungBatNgo: return "Chọn 1 người bắn tỉa\nbắt nhận 2 lá trên cùng";
                case RocketCardType.ChichDien: return "Người kế bốc liên tiếp\n(50% giật tiếp từng lá)";
                case RocketCardType.HoiChieuTroiMua: return "Sét ngẫu nhiên 1 ai\n(kể cả bạn) bốc 5 lá!";
                case RocketCardType.AiBietGiDau: return "Bỏ qua lượt hiện tại\nkhông cần rút bài";
                case RocketCardType.DaoChieu: return "Lật gương 180° đổi\nchiều vòng đánh";
                case RocketCardType.XaoTronTuongLai: return "Xáo ngẫu nhiên 100%\ntoàn bộ chồng rút";
                case RocketCardType.MoKimDayBe: return "Bắn tơ nhện rút lá\ndưới đáy chồng bài";
                case RocketCardType.AnMay: return "Xin 1 lá từ đối thủ\n(Đối thủ tự chọn đưa)";
                case RocketCardType.NhamMatChonBua: return "Rút mù 1 lá ngẫu nhiên\ntừ bài bị bôi đen";
                case RocketCardType.MuonTho: return "Găng Vô Cực xem bài\n& chọn lấy đúng 1 lá";
                case RocketCardType.ThienNhan: return "Soi xuyên thấu lần lượt\n5 lá đầu chồng rút";
                case RocketCardType.TietLoCoDuyen: return "Ông Bụt cho xem &\nsắp xếp lại 3 lá đầu";
                case RocketCardType.ChonVuiKhoBau: return "Xem 3 lá đầu & bí mật\nchôn 1 lá xuống đáy";
                default: return "";
            }
        }

        public static RocketCardGroup Group(RocketCardType type)
        {
            switch (type)
            {
                case RocketCardType.DotLua:
                case RocketCardType.DoDau:
                case RocketCardType.QuatGio:
                    return RocketCardGroup.FireOil;
                case RocketCardType.DapLua:
                case RocketCardType.TamXaPhong:
                case RocketCardType.DuCuuSinh:
                case RocketCardType.ChanDon:
                    return RocketCardGroup.Rescue;
                case RocketCardType.PhanDon:
                case RocketCardType.NiemVuiNhanDoi:
                case RocketCardType.PhatSungBatNgo:
                case RocketCardType.ChichDien:
                case RocketCardType.HoiChieuTroiMua:
                    return RocketCardGroup.Attack;
                case RocketCardType.AnMay:
                case RocketCardType.NhamMatChonBua:
                case RocketCardType.MuonTho:
                    return RocketCardGroup.Steal;
                case RocketCardType.ThienNhan:
                case RocketCardType.TietLoCoDuyen:
                case RocketCardType.ChonVuiKhoBau:
                    return RocketCardGroup.Peek;
                default:
                    return RocketCardGroup.Control;
            }
        }

        public static Color GroupColor(RocketCardType type, int variant = 0)
        {
            if (type == RocketCardType.ChanDon && variant == 3)
                return new Color(0.84f, 0.14f, 0.14f); // Iconic STOP red!
            switch (Group(type))
            {
                case RocketCardGroup.FireOil: return new Color(0.86f, 0.27f, 0.16f);
                case RocketCardGroup.Rescue: return new Color(0.16f, 0.62f, 0.46f);
                case RocketCardGroup.Attack: return new Color(0.76f, 0.20f, 0.46f);
                case RocketCardGroup.Steal: return new Color(0.78f, 0.52f, 0.16f);
                case RocketCardGroup.Peek: return new Color(0.20f, 0.52f, 0.78f);
                default: return new Color(0.38f, 0.34f, 0.74f);
            }
        }

        public static bool NeedsTarget(RocketCardType type)
        {
            return type == RocketCardType.PhatSungBatNgo ||
                   type == RocketCardType.AnMay ||
                   type == RocketCardType.NhamMatChonBua ||
                   type == RocketCardType.MuonTho;
        }

        public static bool IsCounterableAttack(RocketCardType type)
        {
            return type == RocketCardType.NiemVuiNhanDoi ||
                   type == RocketCardType.PhatSungBatNgo ||
                   type == RocketCardType.ChichDien;
        }

        public static bool IsCancellable(RocketCardType type)
        {
            return type != RocketCardType.DotLua &&
                   type != RocketCardType.DoDau &&
                   type != RocketCardType.DapLua &&
                   type != RocketCardType.DuCuuSinh &&
                   type != RocketCardType.HoiChieuTroiMua &&
                   type != RocketCardType.ChanDon;
        }
    }

    [Serializable]
    public sealed class RocketAnimEvent
    {
        public int SeqId;
        public int Kind; // RocketAnimEventKind
        public int CardType; // RocketCardType
        public int CardVariant;
        public int ActorId;
        public int TargetId;
        public int[] ExtraTargetIds;
        public int VictimZodiacId;
        public int VictimSeatSlot;
        public int RandomVariant; // e.g., 0/1/2 for AiBietGiDau
        public int CountValue;    // e.g., 2 sniper cards, 5 rain cards, oil+fire type
        public bool IsOilAndPersonFire;
        public string Summary;
    }

    [Serializable]
    public sealed class RocketPlayerPublicSnapshot
    {
        public int Id;
        public string ClientKey;
        public string Name;
        public int ZodiacId;
        public int SeatSlot;
        public bool IsBot;
        public bool IsEliminated;
        public int FuseTurns;
        public int MaxFuseMemory;
        public bool IsOiled;
        public int TurnsRemaining;
        public int HandCount;
        public bool IsShocked;
        public bool IsCurrentTurn;
    }

    [Serializable]
    public sealed class RocketPublicSnapshot
    {
        public int Phase;
        public string RoomCode;
        public int MaxRoomPlayers;
        public int CurrentPlayerId;
        public int PlayDirection;
        public int DrawPileCount;
        public int DeckRefillCount;
        public int InteractionKind;
        public int InteractionOwnerId; // Who must respond right now (-1 = any eligible player in ReactionWindow)
        public int PendingActionActorId;
        public int PendingActionTargetId;
        public int PendingActionCardType;
        public int PendingActionCardVariant;
        public int PendingCancelCount;
        public bool PendingCounterSwapped;
        public int PendingCounterActorId;
        public int PendingCounterCardVariant;
        public int PendingCounterCancelCount;
        public int PendingTargetHandCount;
        public int PendingHeavenEyeStep;
        public float ReactionSecondsLeft;
        public int WinnerId;
        public string WinnerName;
        public int WinnerZodiacId;
        public string LastMessage;
        public RocketPlayerPublicSnapshot[] Players;
        public RocketAnimEvent[] RecentEvents;
    }

    [Serializable]
    public sealed class RocketPrivateSnapshot
    {
        public int PlayerId;
        public RocketCard[] Hand;
        public RocketCard[] PrivateRevealCards; // Only sent to owner (Peek / Mượn thọ / Thiên nhãn / Bụt / Hòm)
        public bool CanReactCancel;
        public bool CanReactCounter;
        public bool CanPlayDuringShock;
    }

    public sealed class RocketPlayerState
    {
        public int Id;
        public string ClientKey = string.Empty;
        public string Name;
        public int ZodiacId;
        public int SeatSlot;
        public bool IsBot;
        public bool IsEliminated;
        public int FuseTurns;
        public int MaxFuseMemory = 2; // Permanently drops to 1 if burned 1 round; resets to 2 ONLY via Dù Cứu Sinh!
        public bool IsOiled;
        public int TurnsRemaining = 1;
        public bool InNormalAttackChain;
        public readonly List<RocketCard> Hand = new List<RocketCard>();

        public int CountCards(RocketCardType type) => Hand.Count(c => c.Type == type);
    }

    /// <summary>
    /// Host-authoritative rules engine for "Ghế Tên Lửa — 12 Con Giáp" v2.0.
    /// Supports 22 card types (~96-card balanced deck), 100% CSPRNG randomness,
    /// trapdoor deck refill, Fire x Oil 2-case lethal combo, turn-start fuse countdown
    /// without reset on DapLua, Parachute rescue, priority Cancel/Counter reaction window,
    /// Electric Shock 50% chain, Rain Lightning 5-card disaster, 3 Steal tiers, 3 Peek tiers,
    /// and full Online public/private snapshot generation.
    /// </summary>
    public sealed class RocketChairGameEngine
    {
        public const int MinSupportedPlayers = 2;
        public const int MaxSupportedPlayers = 10;
        public const int DefaultFuseTurns = 2;
        public const float DefaultReactionWindowSeconds = 5.0f;

        private int _maxRoomPlayers = MaxSupportedPlayers;
        public int MaxRoomPlayers
        {
            get => _maxRoomPlayers;
            set => _maxRoomPlayers = Mathf.Clamp(value, MinSupportedPlayers, MaxSupportedPlayers);
        }

        public readonly List<RocketPlayerState> Players = new List<RocketPlayerState>();
        public readonly List<RocketCard> DrawPile = new List<RocketCard>();
        public readonly List<RocketCard> DiscardPile = new List<RocketCard>();

        private readonly List<RocketAnimEvent> _eventLog = new List<RocketAnimEvent>();
        private RocketRng _rng = new RocketRng();
        private int _nextCardId;
        private int _nextEventSeq = 1;

        public RocketGamePhase Phase { get; private set; } = RocketGamePhase.Lobby;
        public bool IsPlaying => Phase == RocketGamePhase.Playing;
        public bool IsFinished => Phase == RocketGamePhase.Finished;
        public int CurrentPlayerId { get; private set; }
        public int PlayDirection { get; private set; } = 1;
        public int DeckRefillCount { get; private set; }
        public int WinnerId { get; private set; } = -1;
        public string LastMessage { get; private set; } = "Đang chờ người chơi vào phòng.";

        // Active interaction state machine
        public RocketInteractionKind ActiveInteraction { get; private set; } = RocketInteractionKind.None;
        public int InteractionOwnerId { get; private set; } = -1;

        // Pending DotLua (clean chair)
        private RocketCard _pendingFireCard;
        private int _pendingForcedDrawsAfterPrompt;
        private int _pendingForcedDrawsOwnerId = -1;

        // Priority Reaction Window (before action/attack resolves!)
        private int _pendingActActorId = -1;
        private int _pendingActTargetId = -1;
        private RocketCard _pendingActCard;
        private int _pendingCancelCount;
        private bool _pendingCounterSwapped;
        private bool _pendingCounterSwappedBeforeThis;
        private int _pendingCounterActorId = -1;
        private RocketCard _pendingCounterCard;
        private int _pendingCounterCancelCount;
        private bool _pendingShockReflect;
        private float _reactionTimer;
        private readonly HashSet<int> _passedReactionPlayers = new HashSet<int>();

        // Electric Shock chain state
        public int ShockTargetId { get; private set; } = -1;
        public int ShockAttackerId { get; private set; } = -1;

        // Private reveal buffers (strictly sent ONLY to InteractionOwnerId!)
        private readonly List<RocketCard> _privateReveal = new List<RocketCard>();
        private int _heavenEyeStep;
        private int _stealTargetId = -1;

        public RocketPlayerState CurrentPlayer => GetPlayer(CurrentPlayerId);
        public RocketPlayerState Winner => WinnerId >= 0 ? GetPlayer(WinnerId) : null;
        public int AliveCount => Players.Count(p => !p.IsEliminated);
        public IReadOnlyList<RocketAnimEvent> EventLog => _eventLog;

        public RocketPlayerState GetPlayer(int id) => Players.FirstOrDefault(p => p.Id == id);
        public RocketPlayerState GetPlayerByClientKey(string key) => Players.FirstOrDefault(p => p.ClientKey == key);
        public RocketPlayerState GetPlayerAtSeat(int seatSlot) => Players.FirstOrDefault(p => p.SeatSlot == seatSlot && !p.IsEliminated);

        // ============================================================
        // LOBBY MANAGEMENT (Online + Offline)
        // ============================================================
        public void ResetToLobby()
        {
            Phase = RocketGamePhase.Lobby;
            Players.Clear();
            DrawPile.Clear();
            DiscardPile.Clear();
            _eventLog.Clear();
            ClearInteraction();
            ShockTargetId = -1;
            ShockAttackerId = -1;
            _pendingForcedDrawsAfterPrompt = 0;
            _pendingForcedDrawsOwnerId = -1;
            WinnerId = -1;
            DeckRefillCount = 0;
            PlayDirection = 1;
            LastMessage = "Đang chờ người chơi vào phòng.";
        }

        public RocketPlayerState AddLobbyPlayer(string clientKey, string displayName, int zodiacId, bool isBot)
        {
            RocketPlayerState existing = GetPlayerByClientKey(clientKey);
            if (existing != null)
            {
                if (!string.IsNullOrWhiteSpace(displayName))
                    existing.Name = MakeUniquePlayerName(CleanName(displayName), existing.Id);
                existing.ZodiacId = NormalizeZodiac(zodiacId);
                return existing;
            }
            if (Phase != RocketGamePhase.Lobby || Players.Count >= _maxRoomPlayers) return null;

            int newId = Players.Count;
            var p = new RocketPlayerState
            {
                Id = newId,
                ClientKey = clientKey,
                Name = MakeUniquePlayerName(CleanName(displayName), -1),
                ZodiacId = NormalizeZodiac(zodiacId),
                SeatSlot = newId,
                IsBot = isBot
            };
            Players.Add(p);
            LastMessage = isBot ? $"{p.Name} đã ngồi vào bàn." : $"{p.Name} đã vào phòng.";
            return p;
        }

        public bool RenamePlayer(string clientKey, string newDisplayName, out string error)
        {
            error = string.Empty;
            RocketPlayerState p = GetPlayerByClientKey(clientKey);
            if (p == null) { error = "Không tìm thấy người chơi trong phòng."; return false; }

            string cleaned = SanitizePlayerName(newDisplayName);
            if (string.IsNullOrEmpty(cleaned))
            {
                error = "Tên không được để trống (1–18 ký tự).";
                return false;
            }

            string unique = MakeUniquePlayerName(cleaned, p.Id);
            string oldName = p.Name;
            p.Name = unique;
            if (!string.Equals(oldName, unique, StringComparison.Ordinal))
                LastMessage = $"{oldName} đã đổi tên thành {unique}!";
            return true;
        }

        private string MakeUniquePlayerName(string baseName, int excludePlayerId)
        {
            string candidate = baseName;
            int suffix = 2;
            while (Players.Any(x => x.Id != excludePlayerId && string.Equals(x.Name, candidate, StringComparison.OrdinalIgnoreCase)))
            {
                string tag = $" #{suffix++}";
                int maxBase = Mathf.Max(1, 18 - tag.Length);
                candidate = (baseName.Length > maxBase ? baseName.Substring(0, maxBase).TrimEnd() : baseName) + tag;
            }
            return candidate;
        }

        public static string SanitizePlayerName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            // Strip full <...> rich-text tags and stray angle brackets / control characters!
            var sb = new System.Text.StringBuilder(raw.Length);
            bool inTag = false;
            foreach (char ch in raw.Trim())
            {
                if (ch == '<') { inTag = true; continue; }
                if (ch == '>') { inTag = false; continue; }
                if (inTag || char.IsControl(ch)) continue;
                sb.Append(ch);
            }
            string s = sb.ToString().Trim();
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            return s.Length > 18 ? s.Substring(0, 18).TrimEnd() : s;
        }

        public bool RemovePlayerByClientKey(string clientKey)
        {
            RocketPlayerState p = GetPlayerByClientKey(clientKey);
            if (p == null) return false;
            if (Phase != RocketGamePhase.Playing)
            {
                Players.Remove(p);
                for (int i = 0; i < Players.Count; i++)
                {
                    Players[i].Id = i;
                    Players[i].SeatSlot = i;
                }
                LastMessage = $"{p.Name} đã rời phòng.";
                return true;
            }

            bool wasCurrent = CurrentPlayerId == p.Id;
            EliminatePlayer(p, "đã rời phòng", isOilCombo: false, allowParachute: false);
            if (ActiveInteraction != RocketInteractionKind.None && InteractionOwnerId == p.Id)
                ClearInteraction();
            if (IsPlaying && wasCurrent) AdvanceToNextAliveFrom(p.SeatSlot);
            return true;
        }

        public void StartNewOfflineMatch(string humanName, int humanZodiacId, int botCount = 3, int? deterministicSeed = null)
        {
            ResetToLobby();
            int bots = Mathf.Clamp(botCount, 1, MaxSupportedPlayers - 1);
            MaxRoomPlayers = bots + 1;
            _rng = new RocketRng(deterministicSeed);
            int normZ = NormalizeZodiac(humanZodiacId);
            AddLobbyPlayer("local_human", string.IsNullOrWhiteSpace(humanName) ? "Bạn" : humanName, normZ, false);

            List<int> pool = Enumerable.Range(0, 12).Where(z => z != normZ).ToList();
            _rng.Shuffle(pool);
            for (int i = 0; i < bots; i++)
            {
                int z = pool[i % pool.Count];
                AddLobbyPlayer($"bot_{i + 1}", $"{ZodiacShortName(z)} (AI)", z, true);
            }
            StartMatchFromLobby(deterministicSeed);
        }

        public bool StartMatchFromLobby(int? deterministicSeed = null)
        {
            if (Players.Count < 2) return false;
            _rng = new RocketRng(deterministicSeed);
            _nextCardId = 0;
            DrawPile.Clear();
            DiscardPile.Clear();
            _eventLog.Clear();
            ClearInteraction();
            ShockTargetId = -1;
            ShockAttackerId = -1;
            _pendingForcedDrawsAfterPrompt = 0;
            _pendingForcedDrawsOwnerId = -1;
            DeckRefillCount = 0;
            PlayDirection = 1;
            WinnerId = -1;

            for (int i = 0; i < Players.Count; i++)
            {
                RocketPlayerState p = Players[i];
                p.Id = i;
                p.SeatSlot = i;
                p.IsEliminated = false;
                p.FuseTurns = 0;
                p.MaxFuseMemory = DefaultFuseTurns;
                p.IsOiled = false;
                p.TurnsRemaining = 1;
                p.InNormalAttackChain = false;
                p.Hand.Clear();
            }

            BuildBalancedActionDeck(forRefill: false);
            _rng.Shuffle(DrawPile);

            // Deal 1 DapLua + 5 random action cards to every player
            foreach (RocketPlayerState p in Players)
            {
                int dapIdx = DrawPile.FindIndex(c => c.Type == RocketCardType.DapLua);
                if (dapIdx >= 0)
                {
                    p.Hand.Add(DrawPile[dapIdx]);
                    DrawPile.RemoveAt(dapIdx);
                }
                for (int k = 0; k < 5; k++)
                {
                    RocketCard c = PopTopRaw();
                    if (c != null) p.Hand.Add(c);
                }
            }

            // Insert Fire & Oil hazards and CSPRNG shuffle!
            int hazardCount = Mathf.Max(Players.Count + 2, 4); // 4p -> 6 DotLua + 6 DoDau = 12 hazards (~17% of 72-card draw pile)
            AddCards(RocketCardType.DotLua, hazardCount);
            AddCards(RocketCardType.DoDau, hazardCount);
            _rng.Shuffle(DrawPile);

            // Randomize starting player fairly in online/real games (deterministic seed keeps 0 for predictable tests)
            CurrentPlayerId = deterministicSeed.HasValue ? 0 : _rng.NextInt(Players.Count);
            Players[CurrentPlayerId].TurnsRemaining = 1;
            Phase = RocketGamePhase.Playing;
            LastMessage = $"Ván bắt đầu! {CurrentPlayer.Name} đi lượt đầu tiên ({DrawPile.Count} lá trong chồng rút).";
            return true;
        }

        /// <summary>
        /// Builds the large, balanced deck that scales smoothly from 2 up to 10 players:
        ///   - 2–4 players: classic ~96-card deck (84 action cards + hazards)
        ///   - 5–7 players: 2x scaled action deck (~175 cards) so draw pile stays rich after dealing
        ///   - 8–10 players: 3x scaled action deck (~255 cards) with guaranteed 1 DapLua per player!
        /// On refill, pushes a fresh CSPRNG-shuffled deck up from under the table trapdoor!
        /// </summary>
        private void BuildBalancedActionDeck(bool forRefill)
        {
            int activeCount = forRefill ? Mathf.Max(2, AliveCount) : Mathf.Max(2, Players.Count);
            int mult = activeCount <= 4 ? 1 : (activeCount <= 7 ? 2 : 3);

            // Survival & Counters (guarantee every player gets 1 starting DapLua + extra in draw pile!)
            int dapCount = forRefill
                ? Mathf.Max(4, activeCount)
                : (activeCount <= 4 ? 8 : activeCount + Mathf.Max(4, activeCount / 2 + 2));
            AddCards(RocketCardType.DapLua, dapCount);
            AddCards(RocketCardType.TamXaPhong, 6 * mult);
            AddCards(RocketCardType.DuCuuSinh, 3 * mult);

            for (int m = 0; m < mult; m++)
            {
                // 5 meme Cancel variants + 1 extra STOP = 6 cards per set
                for (int v = 0; v < 5; v++) DrawPile.Add(NewCard(RocketCardType.ChanDon, v));
                DrawPile.Add(NewCard(RocketCardType.ChanDon, 3)); // extra STOP!

                // 3 Counter variants = 5 cards per set
                DrawPile.Add(NewCard(RocketCardType.PhanDon, 0));
                DrawPile.Add(NewCard(RocketCardType.PhanDon, 0));
                DrawPile.Add(NewCard(RocketCardType.PhanDon, 1));
                DrawPile.Add(NewCard(RocketCardType.PhanDon, 1));
                DrawPile.Add(NewCard(RocketCardType.PhanDon, 2));
            }

            // Attacks & Disaster
            AddCards(RocketCardType.NiemVuiNhanDoi, 5 * mult);
            AddCards(RocketCardType.PhatSungBatNgo, 4 * mult);
            AddCards(RocketCardType.ChichDien, 3 * mult);
            AddCards(RocketCardType.HoiChieuTroiMua, 3 * mult);

            // Pressure, Skip & Control
            AddCards(RocketCardType.QuatGio, 4 * mult);
            AddCards(RocketCardType.AiBietGiDau, 6 * mult);
            AddCards(RocketCardType.DaoChieu, 4 * mult);
            AddCards(RocketCardType.XaoTronTuongLai, 5 * mult);
            AddCards(RocketCardType.MoKimDayBe, 4 * mult);

            // 3 Steal tiers
            AddCards(RocketCardType.AnMay, 4 * mult);
            AddCards(RocketCardType.NhamMatChonBua, 3 * mult);
            AddCards(RocketCardType.MuonTho, 2 * mult);

            // 3 Peek tiers
            AddCards(RocketCardType.ThienNhan, 3 * mult);
            AddCards(RocketCardType.TietLoCoDuyen, 3 * mult);
            AddCards(RocketCardType.ChonVuiKhoBau, 3 * mult);

            if (forRefill)
            {
                int h = Mathf.Max(AliveCount + 2, 4);
                AddCards(RocketCardType.DotLua, h);
                AddCards(RocketCardType.DoDau, h);
                _rng.Shuffle(DrawPile);
            }
        }

        private void AddCards(RocketCardType type, int count)
        {
            for (int i = 0; i < count; i++) DrawPile.Add(NewCard(type));
        }

        private RocketCard NewCard(RocketCardType type, int variant = 0)
            => new RocketCard(_nextCardId++, type, variant);

        private RocketCard PopTopRaw()
        {
            if (DrawPile.Count == 0) return null;
            RocketCard c = DrawPile[0];
            DrawPile.RemoveAt(0);
            return c;
        }

        private void EnsureDrawPilePopulated()
        {
            if (DrawPile.Count > 0) return;
            DeckRefillCount++;
            DiscardPile.Clear();
            BuildBalancedActionDeck(forRefill: true);
            LastMessage = $"Hết chồng bài! Bàn thụt lỗ đẩy lên bộ bài mới tinh ({DrawPile.Count} lá)!";
            EmitEvent(RocketAnimEventKind.DeckRefillTrapdoor, RocketCardType.XaoTronTuongLai, 0,
                CurrentPlayerId, -1, LastMessage, countValue: DrawPile.Count);
        }

        // ============================================================
        // TICK (drives Reaction Window timeout & Bot auto-reactions)
        // ============================================================
        public bool TickReactionTimer(float dt)
        {
            if (!IsPlaying || ActiveInteraction != RocketInteractionKind.ReactionWindow) return false;
            _reactionTimer -= dt;
            if (_reactionTimer <= 0f)
            {
                ResolveReactionWindow();
                return true;
            }
            return false;
        }

        // ============================================================
        // PLAYING CARDS & PRIORITY REACTIONS
        // ============================================================
        public bool PlayCard(int actorId, int cardId, int targetId, out string error, bool skipReactionWindow = false)
        {
            error = string.Empty;
            if (!IsPlaying) { error = "Ván đấu chưa bắt đầu."; return false; }

            RocketPlayerState actor = GetPlayer(actorId);
            if (actor == null || actor.IsEliminated) { error = "Người chơi không hợp lệ."; return false; }

            RocketCard card = actor.Hand.FirstOrDefault(c => c.Id == cardId);
            if (card == null) { error = "Không tìm thấy lá bài này trên tay bạn."; return false; }

            // 1. PRIORITY REACTION WINDOW: Cancel (5 meme cards) or Counter (3 swap cards)!
            if (ActiveInteraction == RocketInteractionKind.ReactionWindow)
            {
                return HandleReactionPlay(actor, card, out error);
            }

            if (ActiveInteraction != RocketInteractionKind.None)
            {
                error = "Đang chờ xử lý hành động hiện tại!";
                return false;
            }

            // 2. ELECTRIC SHOCK SPECIAL RULE: while shocked, target can ONLY play ChanDon or PhanDon to escape/reflect!
            if (ShockTargetId == actorId)
            {
                if (card.Type == RocketCardType.ChanDon)
                {
                    actor.Hand.Remove(card);
                    DiscardPile.Add(card);
                    ShockTargetId = -1;
                    ShockAttackerId = -1;
                    LastMessage = $"{actor.Name} tung [{RocketCardCatalog.DisplayName(card)}] — thoát khỏi CHÍCH ĐIỆN!";
                    EmitEvent(RocketAnimEventKind.CancelMeme, card.Type, card.Variant, actorId, -1, LastMessage);
                    AdvanceTurnOrNextPlayer(actor);
                    return true;
                }
                if (card.Type == RocketCardType.PhanDon)
                {
                    RocketPlayerState origAttacker = GetPlayer(ShockAttackerId);
                    actor.Hand.Remove(card);
                    DiscardPile.Add(card);
                    if (origAttacker != null && !origAttacker.IsEliminated)
                    {
                        // ONLY the victim of the shock reflect (origAttacker) can Cancel this Counter — bystanders cannot block for them!
                        if (!skipReactionWindow && origAttacker.CountCards(RocketCardType.ChanDon) > 0)
                        {
                            ActiveInteraction = RocketInteractionKind.ReactionWindow;
                            InteractionOwnerId = -1;
                            _pendingShockReflect = true;
                            _pendingActActorId = origAttacker.Id;
                            _pendingActTargetId = actorId;
                            _pendingActCard = card;
                            _pendingCancelCount = 0;
                            _pendingCounterSwappedBeforeThis = false;
                            _pendingCounterSwapped = true;
                            _pendingCounterActorId = actorId;
                            _pendingCounterCard = card;
                            _pendingCounterCancelCount = 0;
                            _reactionTimer = DefaultReactionWindowSeconds;
                            _passedReactionPlayers.Clear();
                            LastMessage = $"{actor.Name} tung [{RocketCardCatalog.DisplayName(card)}] dội ngược CHÍCH ĐIỆN sang {origAttacker.Name}! Đang chờ Chặn Phản Đòn...";
                            EvaluateBotCancelOnCounter();
                            CheckIfAllHumansPassedOrIneligible();
                            return true;
                        }

                        ShockTargetId = origAttacker.Id;
                        ShockAttackerId = actorId;
                        LastMessage = $"{actor.Name} tung [{RocketCardCatalog.DisplayName(card)}] — dội ngược CHÍCH ĐIỆN sang {origAttacker.Name}!";
                        EmitEvent(RocketAnimEventKind.CounterSwapAttack, RocketCardType.ChichDien, card.Variant, actorId, origAttacker.Id, LastMessage);
                        SwitchTurnTo(origAttacker, 1, fromNormalAttack: false, tickFuse: false);
                    }
                    else
                    {
                        ShockTargetId = -1;
                        ShockAttackerId = -1;
                        AdvanceTurnOrNextPlayer(actor);
                    }
                    return true;
                }
                error = "Đang bị CHÍCH ĐIỆN! Hãy bốc bài hoặc dùng lá Chặn / Phản Đòn để thoát!";
                return false;
            }

            if (actorId != CurrentPlayerId) { error = "Chưa tới lượt bạn."; return false; }

            // Self-only rescue cards (never need reaction window)
            if (card.Type == RocketCardType.DapLua)
            {
                if (actor.FuseTurns <= 0)
                {
                    error = "Ghế của bạn chưa cháy — giữ Dập Lửa lại phòng thân!";
                    return false;
                }
                actor.Hand.Remove(card);
                DiscardPile.Add(card);
                actor.FuseTurns = 0; // NOTE: Does NOT reset MaxFuseMemory!
                LastMessage = actor.MaxFuseMemory == 1
                    ? $"{actor.Name} dội xô nước DẬP LỬA! (Ngòi đã ngắn còn 1 vòng — không reset!)"
                    : $"{actor.Name} dội xô nước DẬP LỬA — ghế đã tắt lửa an toàn!";
                EmitEvent(RocketAnimEventKind.CardEffect, RocketCardType.DapLua, 0, actorId, actorId, LastMessage);
                return true;
            }

            if (card.Type == RocketCardType.TamXaPhong)
            {
                if (!actor.IsOiled)
                {
                    error = "Bạn chưa bị dính dầu — giữ Tắm Xà Phòng lại nhé!";
                    return false;
                }
                actor.Hand.Remove(card);
                DiscardPile.Add(card);
                actor.IsOiled = false;
                LastMessage = $"{actor.Name} vào nhà tắm di động TẮM XÀ PHÒNG sạch bóng dầu!";
                EmitEvent(RocketAnimEventKind.CardEffect, RocketCardType.TamXaPhong, 0, actorId, actorId, LastMessage);
                return true;
            }

            if (card.Type == RocketCardType.DotLua || card.Type == RocketCardType.DoDau || card.Type == RocketCardType.DuCuuSinh)
            {
                error = "Lá này chỉ tự kích hoạt khi có sự kiện tương ứng!";
                return false;
            }

            if (card.Type == RocketCardType.ChanDon || card.Type == RocketCardType.PhanDon)
            {
                error = "Chỉ dùng Chặn / Phản Đòn khi có người vừa đánh bài nhắm tới!";
                return false;
            }

            // Resolve default target if needed
            int resolvedTarget = targetId;
            if (card.Type == RocketCardType.NiemVuiNhanDoi || card.Type == RocketCardType.ChichDien)
            {
                RocketPlayerState nextP = FindNextAliveFrom(actor.SeatSlot);
                resolvedTarget = nextP != null ? nextP.Id : -1;
            }
            else if (RocketCardCatalog.NeedsTarget(card.Type))
            {
                RocketPlayerState tgt = GetPlayer(targetId);
                if (tgt == null || tgt.IsEliminated || tgt.Id == actorId)
                    tgt = FirstOtherAlive(actorId);
                resolvedTarget = tgt != null ? tgt.Id : -1;
            }

            actor.Hand.Remove(card);
            DiscardPile.Add(card);

            // Check if ANY rival can react (ChanDon or PhanDon) BEFORE animation fires!
            if (!skipReactionWindow && RocketCardCatalog.IsCancellable(card.Type) && HasAnyEligibleReactor(actorId, resolvedTarget, card.Type))
            {
                OpenReactionWindow(actorId, resolvedTarget, card);
                return true;
            }

            ExecuteCommittedCard(actor, card, resolvedTarget, wasCounterSwapped: false);
            return true;
        }

        private static bool IsTargetedCard(RocketCardType type, int targetId)
        {
            return targetId >= 0 && (RocketCardCatalog.IsCounterableAttack(type) || RocketCardCatalog.NeedsTarget(type));
        }

        private bool HasAnyEligibleReactor(int actorId, int targetId, RocketCardType type)
        {
            // Targeted attacks & steals: ONLY the direct target can Cancel or Counter — bystanders CANNOT cancel on their behalf!
            if (IsTargetedCard(type, targetId))
            {
                RocketPlayerState target = GetPlayer(targetId);
                if (target == null || target.IsEliminated || target.Id == actorId) return false;
                if (target.CountCards(RocketCardType.ChanDon) > 0) return true;
                if (RocketCardCatalog.IsCounterableAttack(type) && target.CountCards(RocketCardType.PhanDon) > 0) return true;
                return false;
            }

            // QuatGio only hits players currently on fire -> safe bystanders cannot cancel for burning players!
            if (type == RocketCardType.QuatGio)
            {
                foreach (RocketPlayerState p in Players)
                {
                    if (p.IsEliminated || p.Id == actorId || p.FuseTurns <= 0) continue;
                    if (p.CountCards(RocketCardType.ChanDon) > 0) return true;
                }
                return false;
            }

            // Global deck/turn cards (DaoChieu, AiBietGiDau, ThienNhan, etc.) affect everyone -> any rival may cancel
            foreach (RocketPlayerState p in Players)
            {
                if (p.IsEliminated || p.Id == actorId) continue;
                if (p.CountCards(RocketCardType.ChanDon) > 0) return true;
            }
            return false;
        }

        private void OpenReactionWindow(int actorId, int targetId, RocketCard card)
        {
            ActiveInteraction = RocketInteractionKind.ReactionWindow;
            InteractionOwnerId = -1; // multiple players may react
            _pendingShockReflect = false;
            _pendingActActorId = actorId;
            _pendingActTargetId = targetId;
            _pendingActCard = card;
            _pendingCancelCount = 0;
            _pendingCounterSwapped = false;
            _pendingCounterSwappedBeforeThis = false;
            _pendingCounterActorId = -1;
            _pendingCounterCard = null;
            _pendingCounterCancelCount = 0;
            _reactionTimer = DefaultReactionWindowSeconds;
            _passedReactionPlayers.Clear();

            RocketPlayerState actor = GetPlayer(actorId);
            RocketPlayerState target = GetPlayer(targetId);
            string tgtStr = target != null ? $" nhắm vào {target.Name}" : "";
            LastMessage = $"{actor?.Name} tung [{RocketCardCatalog.DisplayName(card)}]{tgtStr}! Đang chờ Chặn / Phản Đòn...";

            // Let bots react instantly with realistic probability if no human can react, or give humans the window!
            EvaluateBotReactions();
            CheckIfAllHumansPassedOrIneligible();
        }

        private bool HandleReactionPlay(RocketPlayerState reactor, RocketCard card, out string error)
        {
            error = string.Empty;
            if (card.Type == RocketCardType.ChanDon)
            {
                if (!CanPlayerReactCancel(reactor.Id))
                {
                    error = "Bạn không thể dùng Chặn Đòn lúc này!";
                    return false;
                }
                reactor.Hand.Remove(card);
                DiscardPile.Add(card);
                _reactionTimer = 3.5f; // comfortable window for counter-cancel chain!
                _passedReactionPlayers.Clear();

                if (_pendingCounterCard != null)
                {
                    _pendingCounterCancelCount++;
                    RocketPlayerState counterOwner = GetPlayer(_pendingCounterActorId);
                    string state = (_pendingCounterCancelCount % 2 == 1) ? "HỦY PHẢN ĐÒN" : "KHÔI PHỤC PHẢN ĐÒN";
                    LastMessage = $"{reactor.Name} tung [{RocketCardCatalog.DisplayName(card)}] → {state} [{RocketCardCatalog.DisplayName(_pendingCounterCard)}] của {counterOwner?.Name}!";
                    EmitEvent(RocketAnimEventKind.CancelMeme, card.Type, card.Variant, reactor.Id, _pendingCounterActorId, LastMessage);
                }
                else
                {
                    _pendingCancelCount++;
                    string state = (_pendingCancelCount % 2 == 1) ? "HỦY" : "KHÔI PHỤC";
                    LastMessage = $"{reactor.Name} tung [{RocketCardCatalog.DisplayName(card)}] → {state} lá [{RocketCardCatalog.DisplayName(_pendingActCard)}]!";
                    EmitEvent(RocketAnimEventKind.CancelMeme, card.Type, card.Variant, reactor.Id, _pendingActActorId, LastMessage);
                }
                CheckIfAllHumansPassedOrIneligible();
                return true;
            }

            if (card.Type == RocketCardType.PhanDon)
            {
                if (_pendingShockReflect || !RocketCardCatalog.IsCounterableAttack(_pendingActCard.Type))
                {
                    error = "Phản Đòn chỉ dùng trước đòn Tấn Công hoặc Chích Điện!";
                    return false;
                }
                if (_pendingCancelCount % 2 == 1 || (_pendingCounterCard != null && _pendingCounterCancelCount % 2 == 1))
                {
                    error = "Hành động hiện tại đang bị chặn!";
                    return false;
                }
                int currentVictim = _pendingCounterSwapped ? _pendingActActorId : _pendingActTargetId;
                if (reactor.Id != currentVictim)
                {
                    error = "Chỉ người đang bị nhắm đòn mới dùng được Phản Đòn!";
                    return false;
                }
                reactor.Hand.Remove(card);
                DiscardPile.Add(card);
                _pendingCounterSwappedBeforeThis = _pendingCounterSwapped;
                _pendingCounterSwapped = !_pendingCounterSwapped;
                _pendingCounterActorId = reactor.Id;
                _pendingCounterCard = card;
                _pendingCounterCancelCount = 0;
                _pendingCancelCount = 0; // counter overrides pending attack directly!
                _reactionTimer = DefaultReactionWindowSeconds; // 5s window so attacker/rivals can Cancel the Counter!
                _passedReactionPlayers.Clear();
                LastMessage = $"{reactor.Name} tung [{RocketCardCatalog.DisplayName(card)}] — HOÁN ĐỔI THÂN PHẬN! Đang chờ Chặn Phản Đòn...";
                EvaluateBotCancelOnCounter();
                CheckIfAllHumansPassedOrIneligible();
                return true;
            }

            error = "Chỉ có thể đánh lá Chặn hoặc Phản Đòn lúc này!";
            return false;
        }

        private void EvaluateBotCancelOnCounter()
        {
            if (ActiveInteraction != RocketInteractionKind.ReactionWindow || _pendingCounterCard == null) return;
            // If a bot is now about to eat the reflected attack and holds ChanDon, give it a smart ~45% chance to Cancel the Counter!
            int reflectedVictimId = _pendingShockReflect
                ? _pendingActActorId
                : (_pendingCounterSwapped ? _pendingActActorId : _pendingActTargetId);
            RocketPlayerState botVictim = GetPlayer(reflectedVictimId);
            if (botVictim != null && botVictim.IsBot && !botVictim.IsEliminated &&
                botVictim.Id != _pendingCounterActorId &&
                botVictim.CountCards(RocketCardType.ChanDon) > 0 && _rng.NextInt(100) < 45)
            {
                RocketCard cancel = botVictim.Hand.First(c => c.Type == RocketCardType.ChanDon);
                HandleReactionPlay(botVictim, cancel, out _);
            }
        }

        public bool PassReaction(int playerId)
        {
            if (ActiveInteraction != RocketInteractionKind.ReactionWindow) return false;
            _passedReactionPlayers.Add(playerId);
            CheckIfAllHumansPassedOrIneligible();
            return true;
        }

        public void ForceResolveReactionWindow()
        {
            if (ActiveInteraction == RocketInteractionKind.ReactionWindow)
                ResolveReactionWindow();
        }

        private void EvaluateBotReactions()
        {
            if (ActiveInteraction != RocketInteractionKind.ReactionWindow || _pendingActCard == null) return;

            // Priority 1: Bot target counter-swaps an attack (~68% chance)
            RocketPlayerState target = GetPlayer(_pendingActTargetId);
            if (target != null && target.IsBot && !target.IsEliminated &&
                RocketCardCatalog.IsCounterableAttack(_pendingActCard.Type) &&
                target.CountCards(RocketCardType.PhanDon) > 0 && _rng.NextInt(100) < 68)
            {
                RocketCard counter = target.Hand.First(c => c.Type == RocketCardType.PhanDon);
                HandleReactionPlay(target, counter, out _);
                return;
            }

            // Priority 2: Bot cancels ONLY if eligible (never cancels targeted attacks/steals on behalf of another player!)
            foreach (RocketPlayerState p in Players)
            {
                if (!p.IsBot || p.IsEliminated || !CanPlayerReactCancel(p.Id)) continue;
                bool highThreat = p.Id == _pendingActTargetId || (_pendingActCard.Type == RocketCardType.QuatGio && p.FuseTurns > 0);
                if (_rng.NextInt(100) < (highThreat ? 42 : 16))
                {
                    RocketCard cancel = p.Hand.First(c => c.Type == RocketCardType.ChanDon);
                    HandleReactionPlay(p, cancel, out _);
                    return;
                }
            }
        }

        private void CheckIfAllHumansPassedOrIneligible()
        {
            if (ActiveInteraction != RocketInteractionKind.ReactionWindow) return;
            bool anyHumanCanReact = false;
            foreach (RocketPlayerState p in Players)
            {
                if (p.IsBot || p.IsEliminated || _passedReactionPlayers.Contains(p.Id)) continue;
                if (CanPlayerReactNow(p.Id)) { anyHumanCanReact = true; break; }
            }
            if (!anyHumanCanReact) ResolveReactionWindow();
        }

        public bool CanPlayerReactCancel(int playerId)
        {
            if (ActiveInteraction != RocketInteractionKind.ReactionWindow || _pendingActCard == null) return false;
            RocketPlayerState p = GetPlayer(playerId);
            if (p == null || p.IsEliminated || p.CountCards(RocketCardType.ChanDon) <= 0) return false;

            // 1. Pending Counter: ONLY the player being counter-attacked can Cancel it (and counter owner can chain-restore once cancelled)!
            if (_pendingCounterCard != null)
            {
                int reflectedVictimId = _pendingShockReflect
                    ? _pendingActActorId
                    : (_pendingCounterSwapped ? _pendingActActorId : _pendingActTargetId);
                if (_pendingCounterCancelCount == 0)
                    return p.Id == reflectedVictimId;
                return (_pendingCounterCancelCount % 2 == 1)
                    ? p.Id == _pendingCounterActorId
                    : p.Id == reflectedVictimId;
            }

            // 2. Targeted Attack or Steal: ONLY the direct target can Cancel (and actor can chain-restore once cancelled) — NO blocking for others!
            if (IsTargetedCard(_pendingActCard.Type, _pendingActTargetId))
            {
                if (_pendingCancelCount == 0)
                    return p.Id == _pendingActTargetId;
                return (_pendingCancelCount % 2 == 1)
                    ? p.Id == _pendingActActorId
                    : p.Id == _pendingActTargetId;
            }

            // 3. QuatGio: ONLY players currently on fire can Cancel (and actor can chain-restore once cancelled)!
            if (_pendingActCard.Type == RocketCardType.QuatGio)
            {
                if (_pendingCancelCount == 0)
                    return p.Id != _pendingActActorId && p.FuseTurns > 0;
                return (_pendingCancelCount % 2 == 1)
                    ? p.Id == _pendingActActorId
                    : (p.Id != _pendingActActorId && p.FuseTurns > 0);
            }

            // 4. Global deck/turn cards: any rival can Cancel, and original actor can chain-restore once cancelled!
            if (_pendingCancelCount == 0 && p.Id == _pendingActActorId) return false;
            return true;
        }

        public bool CanPlayerReactCounter(int playerId)
        {
            if (ActiveInteraction != RocketInteractionKind.ReactionWindow || _pendingActCard == null) return false;
            if (_pendingShockReflect) return false;
            if (!RocketCardCatalog.IsCounterableAttack(_pendingActCard.Type)) return false;
            if (_pendingCancelCount % 2 == 1) return false; // already cancelled
            if (_pendingCounterCard != null && _pendingCounterCancelCount % 2 == 1) return false; // counter currently cancelled
            RocketPlayerState p = GetPlayer(playerId);
            if (p == null || p.IsEliminated) return false;
            int currentVictim = _pendingCounterSwapped ? _pendingActActorId : _pendingActTargetId;
            return p.Id == currentVictim && p.CountCards(RocketCardType.PhanDon) > 0;
        }

        private bool CanPlayerReactNow(int playerId) => CanPlayerReactCancel(playerId) || CanPlayerReactCounter(playerId);

        private void ResolveReactionWindow()
        {
            RocketPlayerState actor = GetPlayer(_pendingActActorId);
            RocketCard card = _pendingActCard;
            int targetId = _pendingActTargetId;
            bool cancelled = (_pendingCancelCount % 2) == 1;
            bool swapped = _pendingCounterSwapped;
            bool swappedBeforeCounter = _pendingCounterSwappedBeforeThis;
            bool wasShockReflect = _pendingShockReflect;
            RocketCard counterCard = _pendingCounterCard;
            RocketPlayerState counterActor = GetPlayer(_pendingCounterActorId);
            int counterCancelCount = _pendingCounterCancelCount;

            ClearInteraction();
            if (actor == null || card == null) return;

            if (wasShockReflect)
            {
                bool counterCancelled = (counterCancelCount % 2) == 1;
                if (counterCancelled)
                {
                    LastMessage = $"Phản Đòn [{RocketCardCatalog.DisplayName(counterCard)}] của {counterActor?.Name} đã bị CHẶN! {counterActor?.Name} vẫn bị CHÍCH ĐIỆN!";
                    return;
                }
                if (counterActor != null && !actor.IsEliminated)
                {
                    ShockTargetId = actor.Id;
                    ShockAttackerId = counterActor.Id;
                    LastMessage = $"{counterActor.Name} tung [{RocketCardCatalog.DisplayName(counterCard)}] — dội ngược CHÍCH ĐIỆN sang {actor.Name}!";
                    EmitEvent(RocketAnimEventKind.CounterSwapAttack, RocketCardType.ChichDien, counterCard.Variant, counterActor.Id, actor.Id, LastMessage);
                    SwitchTurnTo(actor, 1, fromNormalAttack: false, tickFuse: false);
                }
                return;
            }

            if (counterCard != null)
            {
                bool counterCancelled = (counterCancelCount % 2) == 1;
                swapped = counterCancelled ? swappedBeforeCounter : swapped;
                if (counterCancelled)
                    LastMessage = $"Phản Đòn [{RocketCardCatalog.DisplayName(counterCard)}] của {counterActor?.Name} đã bị CHẶN! Đòn [{RocketCardCatalog.DisplayName(card)}] vẫn giáng xuống mục tiêu!";
                ExecuteCommittedCard(actor, card, targetId, wasCounterSwapped: swapped);
                return;
            }

            if (cancelled)
            {
                LastMessage = $"Lá [{RocketCardCatalog.DisplayName(card)}] của {actor.Name} đã bị CHẶN thành công!";
                return;
            }

            ExecuteCommittedCard(actor, card, targetId, wasCounterSwapped: swapped);
        }

        // ============================================================
        // COMMITTED CARD EXECUTION (ALL 22 CARDS!)
        // ============================================================
        private void ExecuteCommittedCard(RocketPlayerState actor, RocketCard card, int targetId, bool wasCounterSwapped)
        {
            RocketPlayerState target = targetId >= 0 ? GetPlayer(targetId) : null;
            if (target != null && target.IsEliminated) target = null;

            // If Counter-Swapped ("Hoán đổi thân phận"): the ATTACKER eats their own attack & animation!
            RocketPlayerState effectiveVictim = wasCounterSwapped ? actor : target;

            switch (card.Type)
            {
                case RocketCardType.QuatGio:
                {
                    var burning = Players.Where(p => !p.IsEliminated && p.FuseTurns > 0).OrderBy(p => p.SeatSlot).ToList();
                    int[] hitIds = burning.Select(p => p.Id).ToArray();
                    LastMessage = burning.Count > 0
                        ? $"{actor.Name} móc QUẠT ĐỨNG RÈ đặt sau {burning.Count} người đang cháy — lửa bùng to giảm 1 vòng ngòi!"
                        : $"{actor.Name} bật QUẠT GIÓ nhưng chưa có ghế nào đang cháy!";
                    EmitEvent(RocketAnimEventKind.CardEffect, RocketCardType.QuatGio, 0, actor.Id,
                        hitIds.Length > 0 ? hitIds[0] : -1, LastMessage, extraTargets: hitIds);

                    foreach (RocketPlayerState p in burning)
                    {
                        p.FuseTurns = Mathf.Max(0, p.FuseTurns - 1);
                        if (p.FuseTurns == 1) p.MaxFuseMemory = 1;
                        if (p.FuseTurns == 0)
                            TriggerRocketLaunch(p, "bị Quạt Gió thổi bùng!", isOilCombo: false);
                    }
                    if (!IsFinished && actor.IsEliminated && CurrentPlayerId == actor.Id)
                        AdvanceToNextAliveFrom(actor.SeatSlot);
                    break;
                }

                case RocketCardType.DaoChieu:
                    PlayDirection = -PlayDirection;
                    LastMessage = $"{actor.Name} lật gương ĐẢO CHIỀU vòng đánh ({(PlayDirection > 0 ? "↻" : "↺")})!";
                    EmitEvent(RocketAnimEventKind.CardEffect, RocketCardType.DaoChieu, 0, actor.Id, -1, LastMessage);
                    break;

                case RocketCardType.XaoTronTuongLai:
                    EnsureDrawPilePopulated();
                    _rng.Shuffle(DrawPile);
                    LastMessage = $"{actor.Name} mở vòng xoáy XÁO TRỘN TƯƠNG LAI — chồng bài đã xáo 100% ngẫu nhiên!";
                    EmitEvent(RocketAnimEventKind.CardEffect, RocketCardType.XaoTronTuongLai, 0, actor.Id, -1, LastMessage);
                    break;

                case RocketCardType.AiBietGiDau:
                {
                    int skipVariant = _rng.NextInt(3); // 0=phone whistle, 1=stomach run, 2=goofy wave
                    string[] desc =
                    {
                        "giả vờ nghe điện thoại huýt sáo!",
                        "ôm bụng giả vờ mắc ẻ chạy vội ra ngoài!",
                        "khua tay múa chân giả ngốc!"
                    };
                    LastMessage = $"{actor.Name} đánh AI BIẾT GÌ ĐÂU — {desc[skipVariant]}";
                    EmitEvent(RocketAnimEventKind.CardEffect, RocketCardType.AiBietGiDau, 0, actor.Id, -1, LastMessage, randomVariant: skipVariant);
                    AdvanceTurnOrNextPlayer(actor);
                    break;
                }

                case RocketCardType.MoKimDayBe:
                    LastMessage = $"{actor.Name} bắn tơ nhện MÒ KIM ĐÁY BỂ kéo lá dưới cùng!";
                    EmitEvent(RocketAnimEventKind.CardEffect, RocketCardType.MoKimDayBe, 0, actor.Id, -1, LastMessage);
                    DrawCardInternal(actor, fromBottom: true, endTurnAfterSafe: true);
                    return;

                case RocketCardType.NiemVuiNhanDoi:
                {
                    if (effectiveVictim == null) { AdvanceTurnOrNextPlayer(actor); break; }
                    int nextTurns = actor.InNormalAttackChain ? actor.TurnsRemaining + 2 : 2;
                    LastMessage = wasCounterSwapped
                        ? $"HOÁN ĐỔI THÂN PHẬN! {actor.Name} tự mở hộp quà NIỀM VUI NHÂN ĐÔI nổ đen mặt — phải đi {nextTurns} lượt!"
                        : $"{actor.Name} tặng hộp quà NIỀM VUI NHÂN ĐÔI nổ đen mặt {effectiveVictim.Name} — phải đi {nextTurns} lượt!";
                    EmitEvent(wasCounterSwapped ? RocketAnimEventKind.CounterSwapAttack : RocketAnimEventKind.CardEffect,
                        RocketCardType.NiemVuiNhanDoi, 0, actor.Id, target != null ? target.Id : effectiveVictim.Id,
                        LastMessage, countValue: nextTurns);
                    actor.TurnsRemaining = 0;
                    actor.InNormalAttackChain = false;
                    SwitchTurnTo(effectiveVictim, nextTurns, fromNormalAttack: true, tickFuse: !wasCounterSwapped);
                    break;
                }

                case RocketCardType.PhatSungBatNgo:
                {
                    if (effectiveVictim == null) { AdvanceTurnOrNextPlayer(actor); break; }
                    // Special stacking rule: ONLY stacks if actor was currently under NiemVuiNhanDoi!
                    int shotCards = actor.InNormalAttackChain ? actor.TurnsRemaining + 2 : 2;
                    LastMessage = wasCounterSwapped
                        ? $"HOÁN ĐỔI THÂN PHẬN! Xạ thủ bắn tỉa bắn thẳng {shotCards} lá vào tay {actor.Name}!"
                        : $"{actor.Name} chỉ tay — xạ thủ bắn tỉa PHÁT SÚNG BẤT NGỜ bắn {shotCards} lá vào tay {effectiveVictim.Name}!";
                    EmitEvent(wasCounterSwapped ? RocketAnimEventKind.CounterSwapAttack : RocketAnimEventKind.CardEffect,
                        RocketCardType.PhatSungBatNgo, 0, actor.Id, target != null ? target.Id : effectiveVictim.Id,
                        LastMessage, countValue: shotCards);

                    actor.TurnsRemaining = 0;
                    actor.InNormalAttackChain = false;
                    ExecuteForcedDraws(effectiveVictim, shotCards, passTurnToNextAfterFromSeat: actor.SeatSlot);
                    break;
                }

                case RocketCardType.ChichDien:
                {
                    if (effectiveVictim == null) { AdvanceTurnOrNextPlayer(actor); break; }
                    ShockTargetId = effectiveVictim.Id;
                    ShockAttackerId = wasCounterSwapped ? (target != null ? target.Id : actor.Id) : actor.Id;
                    LastMessage = wasCounterSwapped
                        ? $"HOÁN ĐỔI THÂN PHẬN! 2 bóng đen quay sang CHÍCH ĐIỆN chính {actor.Name} (50% bốc tiếp)!"
                        : $"2 bóng đen đứng 2 bên ghế CHÍCH ĐIỆN {effectiveVictim.Name} — phải bốc từng lá (50% giật tiếp)!";
                    EmitEvent(wasCounterSwapped ? RocketAnimEventKind.CounterSwapAttack : RocketAnimEventKind.ElectricShockStart,
                        RocketCardType.ChichDien, 0, actor.Id, target != null ? target.Id : effectiveVictim.Id, LastMessage);
                    actor.TurnsRemaining = 0;
                    actor.InNormalAttackChain = false;
                    SwitchTurnTo(effectiveVictim, 1, fromNormalAttack: false, tickFuse: !wasCounterSwapped);
                    break;
                }

                case RocketCardType.HoiChieuTroiMua:
                {
                    // 100% CSPRNG random among ALL alive players INCLUDING the caster! Unblockable!
                    var alive = Players.Where(p => !p.IsEliminated).ToList();
                    if (alive.Count == 0) break;
                    RocketPlayerState struck = alive[_rng.NextInt(alive.Count)];
                    LastMessage = $"HỒI CHIỀU TRỜI MƯA! Cả bàn bật ô — SÉT ĐOÀNG trúng ngay {struck.Name} phải bốc 5 lá!";
                    EmitEvent(RocketAnimEventKind.RainLightningStrike, RocketCardType.HoiChieuTroiMua, 0,
                        actor.Id, struck.Id, LastMessage, extraTargets: alive.Select(x => x.Id).ToArray(), countValue: 5);
                    actor.TurnsRemaining = 0;
                    actor.InNormalAttackChain = false;
                    ExecuteForcedDraws(struck, 5, passTurnToNextAfterFromSeat: actor.SeatSlot);
                    break;
                }

                case RocketCardType.AnMay:
                {
                    if (target == null || target.Hand.Count == 0)
                    {
                        LastMessage = $"{actor.Name} chìa đĩa ĂN MÀY nhưng đối thủ hết sạch bài!";
                        EmitEvent(RocketAnimEventKind.CardEffect, RocketCardType.AnMay, 0, actor.Id, target != null ? target.Id : -1, LastMessage);
                        break;
                    }
                    if (target.IsBot)
                    {
                        RocketCard gift = PickBotGiftCard(target);
                        TransferStealCard(actor, target, gift, RocketCardType.AnMay);
                    }
                    else
                    {
                        ActiveInteraction = RocketInteractionKind.BegGiveCard;
                        InteractionOwnerId = target.Id;
                        _pendingActActorId = actor.Id;
                        _stealTargetId = target.Id;
                        LastMessage = $"{actor.Name} chìa đĩa cười tươi ĂN MÀY {target.Name} — chọn 1 lá đặt lên đĩa!";
                        EmitEvent(RocketAnimEventKind.CardEffect, RocketCardType.AnMay, 0, actor.Id, target.Id, LastMessage, countValue: 1);
                    }
                    break;
                }

                case RocketCardType.NhamMatChonBua:
                {
                    if (target == null || target.Hand.Count == 0)
                    {
                        LastMessage = $"{actor.Name} làm phép NHẮM MẮT CHỌN BỪA nhưng đối thủ không còn bài!";
                        break;
                    }
                    if (actor.IsBot)
                    {
                        int idx = _rng.NextInt(target.Hand.Count);
                        TransferStealCard(actor, target, target.Hand[idx], RocketCardType.NhamMatChonBua);
                    }
                    else
                    {
                        ActiveInteraction = RocketInteractionKind.BlindPickCard;
                        InteractionOwnerId = actor.Id;
                        _pendingActActorId = actor.Id;
                        _stealTargetId = target.Id;
                        LastMessage = $"{actor.Name} làm phép NHẮM MẮT CHỌN BỪA — chọn 1 trong {target.Hand.Count} lá đang bôi đen của {target.Name}!";
                        EmitEvent(RocketAnimEventKind.CardEffect, RocketCardType.NhamMatChonBua, 0, actor.Id, target.Id, LastMessage, countValue: 1);
                    }
                    break;
                }

                case RocketCardType.MuonTho:
                {
                    if (target == null || target.Hand.Count == 0)
                    {
                        LastMessage = $"{actor.Name} đeo Găng Vô Cực MƯỢN THỌ nhưng đối thủ không còn bài!";
                        break;
                    }
                    if (actor.IsBot)
                    {
                        RocketCard best = PickBestCardToSteal(target);
                        TransferStealCard(actor, target, best, RocketCardType.MuonTho);
                    }
                    else
                    {
                        ActiveInteraction = RocketInteractionKind.InfinityPickCard;
                        InteractionOwnerId = actor.Id;
                        _pendingActActorId = actor.Id;
                        _stealTargetId = target.Id;
                        _privateReveal.Clear();
                        _privateReveal.AddRange(target.Hand);
                        LastMessage = $"{actor.Name} đeo Găng Vô Cực búng tay MƯỢN THỌ — chọn đúng 1 lá từ tay {target.Name}!";
                        EmitEvent(RocketAnimEventKind.CardEffect, RocketCardType.MuonTho, 0, actor.Id, target.Id, LastMessage, countValue: 1);
                    }
                    break;
                }

                case RocketCardType.ThienNhan:
                {
                    EnsureDrawPilePopulated();
                    int count = Math.Min(5, DrawPile.Count);
                    LastMessage = $"{actor.Name} mở THIÊN NHÃN trên bầu trời soi xuyên thấu {count} lá đỉnh!";
                    EmitEvent(RocketAnimEventKind.CardEffect, RocketCardType.ThienNhan, 0, actor.Id, -1, LastMessage, countValue: count);
                    if (!actor.IsBot && count > 0)
                    {
                        ActiveInteraction = RocketInteractionKind.HeavenEyeStep;
                        InteractionOwnerId = actor.Id;
                        _heavenEyeStep = 0;
                        _privateReveal.Clear();
                        for (int i = 0; i < count; i++) _privateReveal.Add(DrawPile[i]);
                    }
                    break;
                }

                case RocketCardType.TietLoCoDuyen:
                {
                    EnsureDrawPilePopulated();
                    int count = Math.Min(3, DrawPile.Count);
                    LastMessage = $"{actor.Name} gọi Ông Bụt TIẾT LỘ CƠ DUYÊN nâng {count} lá đỉnh!";
                    EmitEvent(RocketAnimEventKind.CardEffect, RocketCardType.TietLoCoDuyen, 0, actor.Id, -1, LastMessage, countValue: count);
                    if (actor.IsBot && count >= 2)
                    {
                        // Smart bot pushes Fire/Oil down to index 1 or 2 so it doesn't draw it!
                        int hazIdx = -1;
                        for (int i = 0; i < count; i++)
                            if (DrawPile[i].Type == RocketCardType.DotLua || DrawPile[i].Type == RocketCardType.DoDau) { hazIdx = i; break; }
                        if (hazIdx == 0 && count > 1)
                        {
                            RocketCard tmp = DrawPile[0];
                            DrawPile[0] = DrawPile[1];
                            DrawPile[1] = tmp;
                        }
                    }
                    else if (!actor.IsBot && count > 0)
                    {
                        ActiveInteraction = RocketInteractionKind.ButReorder3;
                        InteractionOwnerId = actor.Id;
                        _privateReveal.Clear();
                        for (int i = 0; i < count; i++) _privateReveal.Add(DrawPile[i]);
                    }
                    break;
                }

                case RocketCardType.ChonVuiKhoBau:
                {
                    EnsureDrawPilePopulated();
                    int count = Math.Min(3, DrawPile.Count);
                    LastMessage = $"{actor.Name} mở rương CHÔN VÙI KHO BÁU xem bản đồ {count} lá đỉnh!";
                    EmitEvent(RocketAnimEventKind.CardEffect, RocketCardType.ChonVuiKhoBau, 0, actor.Id, -1, LastMessage, countValue: count);
                    if (actor.IsBot && count > 0)
                    {
                        int buryIdx = 0;
                        for (int i = 0; i < count; i++)
                            if (DrawPile[i].Type == RocketCardType.DotLua || DrawPile[i].Type == RocketCardType.DoDau) { buryIdx = i; break; }
                        RocketCard buried = DrawPile[buryIdx];
                        DrawPile.RemoveAt(buryIdx);
                        DrawPile.Add(buried);
                        LastMessage = $"{actor.Name} chôn hòm kho báu — 1 lá đã lặng lẽ trượt xuống đáy chồng bài!";
                    }
                    else if (!actor.IsBot && count > 0)
                    {
                        ActiveInteraction = RocketInteractionKind.TreasureBury3;
                        InteractionOwnerId = actor.Id;
                        _privateReveal.Clear();
                        for (int i = 0; i < count; i++) _privateReveal.Add(DrawPile[i]);
                    }
                    break;
                }
            }

            CheckWinner();
        }

        // ============================================================
        // INTERACTIVE RESOLVERS (Steal, Peek, Defuse)
        // ============================================================
        public bool ResolveBegGiveCard(int targetPlayerId, int cardId)
        {
            if (ActiveInteraction != RocketInteractionKind.BegGiveCard || InteractionOwnerId != targetPlayerId) return false;
            RocketPlayerState target = GetPlayer(targetPlayerId);
            RocketPlayerState actor = GetPlayer(_pendingActActorId);
            if (target == null || actor == null) { ClearInteraction(); return false; }

            RocketCard chosen = target.Hand.FirstOrDefault(c => c.Id == cardId) ?? target.Hand.FirstOrDefault();
            ClearInteraction();
            if (chosen != null) TransferStealCard(actor, target, chosen, RocketCardType.AnMay);
            return true;
        }

        public bool ResolveBlindPick(int actorId, int chosenIndex)
        {
            if (ActiveInteraction != RocketInteractionKind.BlindPickCard || InteractionOwnerId != actorId) return false;
            RocketPlayerState actor = GetPlayer(actorId);
            RocketPlayerState target = GetPlayer(_stealTargetId);
            ClearInteraction();
            if (actor == null || target == null || target.Hand.Count == 0) return false;

            // Even if client passes an index, shuffle/offset or honor CSPRNG index fairly
            int idx = Mathf.Clamp(chosenIndex, 0, target.Hand.Count - 1);
            TransferStealCard(actor, target, target.Hand[idx], RocketCardType.NhamMatChonBua);
            return true;
        }

        public bool ResolveInfinityPick(int actorId, int cardId)
        {
            if (ActiveInteraction != RocketInteractionKind.InfinityPickCard || InteractionOwnerId != actorId) return false;
            RocketPlayerState actor = GetPlayer(actorId);
            RocketPlayerState target = GetPlayer(_stealTargetId);
            ClearInteraction();
            if (actor == null || target == null || target.Hand.Count == 0) return false;

            RocketCard chosen = target.Hand.FirstOrDefault(c => c.Id == cardId) ?? target.Hand[0];
            TransferStealCard(actor, target, chosen, RocketCardType.MuonTho);
            return true;
        }

        public bool AdvanceHeavenEye(int actorId)
        {
            if (ActiveInteraction != RocketInteractionKind.HeavenEyeStep || InteractionOwnerId != actorId) return false;
            _heavenEyeStep++;
            if (_heavenEyeStep >= _privateReveal.Count) ClearInteraction();
            return true;
        }

        public bool ResolveButReorder(int actorId, int[] orderedCardIds)
        {
            if (ActiveInteraction != RocketInteractionKind.ButReorder3 || InteractionOwnerId != actorId) return false;
            int count = Math.Min(_privateReveal.Count, DrawPile.Count);
            if (orderedCardIds != null && orderedCardIds.Length == count)
            {
                List<RocketCard> top = DrawPile.Take(count).ToList();
                List<RocketCard> reordered = new List<RocketCard>();
                foreach (int id in orderedCardIds)
                {
                    RocketCard match = top.FirstOrDefault(c => c.Id == id);
                    if (match != null && !reordered.Contains(match)) reordered.Add(match);
                }
                foreach (RocketCard leftover in top)
                    if (!reordered.Contains(leftover)) reordered.Add(leftover);
                for (int i = 0; i < count; i++) DrawPile[i] = reordered[i];
            }
            ClearInteraction();
            RocketPlayerState actor = GetPlayer(actorId);
            LastMessage = $"{actor?.Name} đã sắp xếp xong 3 lá đỉnh với Ông Bụt!";
            return true;
        }

        public bool ResolveTreasureBury(int actorId, int topIndexToBury)
        {
            if (ActiveInteraction != RocketInteractionKind.TreasureBury3 || InteractionOwnerId != actorId) return false;
            int count = Math.Min(_privateReveal.Count, DrawPile.Count);
            if (count > 0)
            {
                int idx = Mathf.Clamp(topIndexToBury, 0, count - 1);
                RocketCard buried = DrawPile[idx];
                DrawPile.RemoveAt(idx);
                DrawPile.Add(buried);
            }
            ClearInteraction();
            RocketPlayerState actor = GetPlayer(actorId);
            LastMessage = $"{actor?.Name} đã chôn hòm kho báu — 1 lá lặng lẽ trượt xuống đáy chồng bài!";
            return true;
        }

        private void TransferStealCard(RocketPlayerState actor, RocketPlayerState target, RocketCard stolen, RocketCardType viaCard)
        {
            target.Hand.Remove(stolen);
            actor.Hand.Add(stolen);
            switch (viaCard)
            {
                case RocketCardType.AnMay:
                    LastMessage = $"{target.Name} đặt 1 lá lên đĩa của {actor.Name} rồi giơ ngón giữa!";
                    break;
                case RocketCardType.NhamMatChonBua:
                    LastMessage = $"{actor.Name} NHẮM MẮT CHỌN BỪA rút được 1 lá từ tay {target.Name}!";
                    break;
                case RocketCardType.MuonTho:
                    LastMessage = $"{actor.Name} búng tay tua ngược thời gian — MƯỢN THỌ 1 lá của {target.Name}!";
                    break;
            }
            EmitEvent(RocketAnimEventKind.CardEffect, viaCard, 0, actor.Id, target.Id, LastMessage, countValue: 2);
        }

        // ============================================================
        // DRAWING, FIRE x OIL, ELECTRIC SHOCK & FORCED DRAWS
        // ============================================================
        public bool DrawCard(int actorId, out string error)
        {
            error = string.Empty;
            if (!IsPlaying) { error = "Ván đấu chưa bắt đầu."; return false; }
            if (ActiveInteraction != RocketInteractionKind.None) { error = "Hãy hoàn tất thao tác hiện tại trước!"; return false; }
            if (actorId != CurrentPlayerId) { error = "Chưa tới lượt bạn."; return false; }

            RocketPlayerState actor = CurrentPlayer;
            if (ShockTargetId == actorId)
            {
                DrawCardDuringElectricShock(actor);
                return true;
            }

            DrawCardInternal(actor, fromBottom: false, endTurnAfterSafe: true);
            return true;
        }

        private void DrawCardDuringElectricShock(RocketPlayerState actor)
        {
            EnsureDrawPilePopulated();
            RocketCard drawn = PopTopRaw();
            if (drawn == null) { ShockTargetId = -1; ShockAttackerId = -1; AdvanceTurnOrNextPlayer(actor); return; }

            if (drawn.Type == RocketCardType.DotLua || drawn.Type == RocketCardType.DoDau)
            {
                ShockTargetId = -1;
                ShockAttackerId = -1;
                HandleDrawnHazard(actor, drawn, isForcedMultiDraw: false);
                return;
            }

            actor.Hand.Add(drawn);
            // 50% CSPRNG chance shock continues!
            if (_rng.CoinFlip50())
            {
                LastMessage = $"TẸT TẸT! {actor.Name} vẫn bị CHÍCH ĐIỆN — phải bốc tiếp! (Có Chặn/Phản Đòn thì đánh ngay!)";
                EmitEvent(RocketAnimEventKind.ElectricShockTick, RocketCardType.ChichDien, 0, ShockAttackerId, actor.Id, LastMessage);
            }
            else
            {
                ShockTargetId = -1;
                ShockAttackerId = -1;
                LastMessage = $"{actor.Name} thoát khỏi CHÍCH ĐIỆN an toàn!";
                EmitEvent(RocketAnimEventKind.CardDraw, drawn.Type, drawn.Variant, actor.Id, -1, LastMessage);
                AdvanceTurnOrNextPlayer(actor);
            }
        }

        private void ExecuteForcedDraws(RocketPlayerState victim, int count, int passTurnToNextAfterFromSeat)
        {
            for (int i = 0; i < count; i++)
            {
                if (IsFinished || victim.IsEliminated) break;
                EnsureDrawPilePopulated();
                RocketCard drawn = PopTopRaw();
                if (drawn == null) break;

                if (drawn.Type == RocketCardType.DotLua || drawn.Type == RocketCardType.DoDau)
                {
                    int remaining = count - 1 - i;
                    HandleDrawnHazard(victim, drawn, isForcedMultiDraw: true, remainingForcedDraws: remaining, resumePassFromSeat: passTurnToNextAfterFromSeat);
                    if (ActiveInteraction == RocketInteractionKind.FireDefusePrompt)
                        return; // Will finish remaining forced draws right after ResolveDotLua!
                    if (victim.IsEliminated || IsFinished) break;
                }
                else
                {
                    victim.Hand.Add(drawn);
                }
            }

            if (!IsFinished)
                AdvanceToNextAliveFrom(passTurnToNextAfterFromSeat);
        }

        private void DrawCardInternal(RocketPlayerState actor, bool fromBottom, bool endTurnAfterSafe)
        {
            EnsureDrawPilePopulated();
            RocketCard drawn;
            if (fromBottom)
            {
                int last = DrawPile.Count - 1;
                drawn = DrawPile[last];
                DrawPile.RemoveAt(last);
            }
            else
            {
                drawn = PopTopRaw();
            }

            if (drawn == null)
            {
                if (endTurnAfterSafe) AdvanceTurnOrNextPlayer(actor);
                return;
            }

            if (drawn.Type == RocketCardType.DotLua || drawn.Type == RocketCardType.DoDau)
            {
                HandleDrawnHazard(actor, drawn, isForcedMultiDraw: false);
                return;
            }

            actor.Hand.Add(drawn);
            if (!fromBottom)
            {
                LastMessage = $"{actor.Name} rút 1 lá bài an toàn.";
                EmitEvent(RocketAnimEventKind.CardDraw, drawn.Type, drawn.Variant, actor.Id, -1, LastMessage);
            }
            if (endTurnAfterSafe) AdvanceTurnOrNextPlayer(actor);
        }

        private void HandleDrawnHazard(RocketPlayerState actor, RocketCard drawn, bool isForcedMultiDraw,
            int remainingForcedDraws = 0, int resumePassFromSeat = -1)
        {
            if (drawn.Type == RocketCardType.DoDau)
            {
                DiscardPile.Add(drawn);
                // CASE 1: Chair is ALREADY burning -> Oil hits fire -> ENTIRE ROCKET ENGULFED -> INSTANT LAUNCH (NO DEFUSE / NO PARACHUTE)!
                if (actor.FuseTurns > 0)
                {
                    LastMessage = $"{actor.Name} đang cháy lại rút ĐỔ DẦU — BÙNG CHÁY CẢ TÊN LỬA, PHÓNG LUÔN KHÔNG ĐƯỢC DẬP!";
                    TriggerRocketLaunch(actor, "đang cháy dính Đổ Dầu!", isOilCombo: true, isOilAndPersonFire: false);
                    if (!IsFinished && !isForcedMultiDraw && CurrentPlayerId == actor.Id)
                        AdvanceToNextAliveFrom(actor.SeatSlot);
                    return;
                }

                // CASE 2: Chair is NOT burning -> ONLY pours oil (no fire yet!)
                actor.IsOiled = true;
                LastMessage = $"{actor.Name} bị ĐỔ DẦU ướt ghế & tên lửa! (Chưa cháy — hãy tìm Tắm Xà Phòng trước khi gặp lửa!)";
                EmitEvent(RocketAnimEventKind.DoDauPour, RocketCardType.DoDau, 0, actor.Id, actor.Id, LastMessage);
                if (!isForcedMultiDraw) AdvanceTurnOrNextPlayer(actor);
                return;
            }

            // drawn.Type == RocketCardType.DotLua
            // CASE 2 (reverse order): Chair was ALREADY OILED -> Fire hits oil -> ROCKET + PERSON BOTH BURN -> INSTANT LAUNCH (NO DEFUSE / NO PARACHUTE)!
            if (actor.IsOiled)
            {
                DiscardPile.Add(drawn);
                LastMessage = $"{actor.Name} đang DÍNH DẦU lại rút ĐỐT LỬA — CHÁY CẢ TÊN LỬA LẪN NGƯỜI, KHÔNG THỂ DẬP!";
                TriggerRocketLaunch(actor, "dính dầu gặp Đốt Lửa!", isOilCombo: true, isOilAndPersonFire: true);
                if (!IsFinished && !isForcedMultiDraw && CurrentPlayerId == actor.Id)
                    AdvanceToNextAliveFrom(actor.SeatSlot);
                return;
            }

            // Already burning + drew another DotLua -> Instant launch (Parachute CAN still save since it's pure DotLua!)
            if (actor.FuseTurns > 0)
            {
                DiscardPile.Add(drawn);
                LastMessage = $"{actor.Name} đang cháy lại rút thêm ĐỐT LỬA — PHÓNG NGAY!";
                TriggerRocketLaunch(actor, "dính 2 lá Đốt Lửa!", isOilCombo: false);
                if (!IsFinished && !isForcedMultiDraw && CurrentPlayerId == actor.Id)
                    AdvanceToNextAliveFrom(actor.SeatSlot);
                return;
            }

            // Clean chair drew DotLua -> Camera rotates behind rocket & fuse ignites!
            EmitEvent(RocketAnimEventKind.DotLuaIgnite, RocketCardType.DotLua, 0, actor.Id, actor.Id,
                $"{actor.Name} rút trúng ĐỐT LỬA — dây ngòi sau tên lửa bùng cháy!");

            if (actor.IsBot)
            {
                if (actor.CountCards(RocketCardType.DapLua) > 0)
                {
                    RocketCard dap = actor.Hand.First(c => c.Type == RocketCardType.DapLua);
                    actor.Hand.Remove(dap);
                    DiscardPile.Add(dap);
                    DrawPile.Insert(_rng.NextInt(DrawPile.Count + 1), drawn);
                    LastMessage = $"{actor.Name} dội xô nước DẬP LỬA và giấu lại lá Đốt Lửa vào chồng bài!";
                    EmitEvent(RocketAnimEventKind.CardEffect, RocketCardType.DapLua, 0, actor.Id, actor.Id, LastMessage);
                }
                else
                {
                    DiscardPile.Add(drawn);
                    actor.FuseTurns = actor.MaxFuseMemory;
                    LastMessage = $"{actor.Name} không có Dập Lửa — CHÁY NGÒI ({actor.FuseTurns} vòng)!";
                }
                if (!isForcedMultiDraw) AdvanceTurnOrNextPlayer(actor);
                return;
            }

            // Human choice: Use DapLua or endure Burning Fuse (at MaxFuseMemory: 2 or 1 if previously burned!)
            ActiveInteraction = RocketInteractionKind.FireDefusePrompt;
            InteractionOwnerId = actor.Id;
            _pendingFireCard = drawn;
            _pendingForcedDrawsAfterPrompt = isForcedMultiDraw ? remainingForcedDraws : 0;
            _pendingForcedDrawsOwnerId = isForcedMultiDraw ? actor.Id : -1;
            _pendingActActorId = resumePassFromSeat;
            LastMessage = $"{actor.Name} rút trúng ĐỐT LỬA! Dùng Dập Lửa hoặc chịu Cháy Ngòi ({actor.MaxFuseMemory} vòng)!";
        }

        public bool ResolveDotLua(int playerId, bool useDefuse, int insertIndex)
        {
            if (ActiveInteraction != RocketInteractionKind.FireDefusePrompt || InteractionOwnerId != playerId || _pendingFireCard == null)
                return false;
            RocketPlayerState p = GetPlayer(playerId);
            RocketCard fireCard = _pendingFireCard;
            int remForced = _pendingForcedDrawsAfterPrompt;
            int resumeSeat = _pendingActActorId;
            ClearInteraction();
            _pendingForcedDrawsAfterPrompt = 0;
            _pendingForcedDrawsOwnerId = -1;
            if (p == null) return false;

            if (useDefuse && p.CountCards(RocketCardType.DapLua) > 0)
            {
                RocketCard dap = p.Hand.First(c => c.Type == RocketCardType.DapLua);
                p.Hand.Remove(dap);
                DiscardPile.Add(dap);
                int idx = Mathf.Clamp(insertIndex, 0, DrawPile.Count);
                DrawPile.Insert(idx, fireCard);
                LastMessage = $"{p.Name} dội xô nước DẬP LỬA và giấu lại lá Đốt Lửa vào chồng bài!";
                EmitEvent(RocketAnimEventKind.CardEffect, RocketCardType.DapLua, 0, playerId, playerId, LastMessage);
            }
            else
            {
                DiscardPile.Add(fireCard);
                p.FuseTurns = p.MaxFuseMemory; // Respects non-reset rule!
                LastMessage = $"{p.Name} chịu CHÁY NGÒI ({p.FuseTurns} vòng) — chưa phóng ngay!";
            }

            if (remForced > 0)
            {
                ExecuteForcedDraws(p, remForced, resumeSeat >= 0 ? resumeSeat : p.SeatSlot);
            }
            else if (resumeSeat >= 0)
            {
                AdvanceToNextAliveFrom(resumeSeat);
            }
            else
            {
                AdvanceTurnOrNextPlayer(p);
            }
            return true;
        }

        // ============================================================
        // LAUNCH, PARACHUTE RESCUE & TURN-START FUSE COUNTDOWN
        // ============================================================
        private void TriggerRocketLaunch(RocketPlayerState p, string reason, bool isOilCombo, bool isOilAndPersonFire = false)
        {
            if (p.IsEliminated) return;

            // DÙ CỨU SINH: auto-triggers ONLY on pure DotLua rocket launch (NOT Oil x Fire combo!)
            if (!isOilCombo && p.CountCards(RocketCardType.DuCuuSinh) > 0)
            {
                RocketCard chute = p.Hand.First(c => c.Type == RocketCardType.DuCuuSinh);
                p.Hand.Remove(chute);
                DiscardPile.Add(chute);
                // Brand new chair & rocket -> FULL RESET!
                p.FuseTurns = 0;
                p.MaxFuseMemory = DefaultFuseTurns;
                p.IsOiled = false;
                LastMessage = $"{p.Name} phóng lên ngoài Trái Đất rồi bung DÙ CỨU SINH đáp 'BỊCH!' — nhận ghế & tên lửa mới reset đầy!";
                EmitEvent(RocketAnimEventKind.ParachuteRescue, RocketCardType.DuCuuSinh, 0, p.Id, p.Id,
                    LastMessage, victimZodiac: p.ZodiacId, victimSeat: p.SeatSlot);
                return;
            }

            EliminatePlayer(p, reason, isOilCombo, allowParachute: false, isOilAndPersonFire: isOilAndPersonFire);
        }

        private void EliminatePlayer(RocketPlayerState p, string reason, bool isOilCombo, bool allowParachute, bool isOilAndPersonFire = false)
        {
            if (p.IsEliminated) return;
            p.IsEliminated = true;
            p.FuseTurns = 0;
            p.IsOiled = false;
            p.TurnsRemaining = 0;
            p.InNormalAttackChain = false;
            if (ShockTargetId == p.Id) { ShockTargetId = -1; ShockAttackerId = -1; }

            LastMessage = $"{p.Name} PHÓNG THẲNG LÊN TRỜI NỔ PHÁO HOA ({reason})!";
            EmitEvent(isOilCombo ? RocketAnimEventKind.OilFireLaunch : RocketAnimEventKind.NormalLaunch,
                isOilCombo ? RocketCardType.DoDau : RocketCardType.DotLua, 0, p.Id, p.Id,
                LastMessage, victimZodiac: p.ZodiacId, victimSeat: p.SeatSlot, isOilAndPersonFire: isOilAndPersonFire);
            CheckWinner();
        }

        private void AdvanceTurnOrNextPlayer(RocketPlayerState actor)
        {
            if (IsFinished) return;
            actor.TurnsRemaining = Mathf.Max(0, actor.TurnsRemaining - 1);
            if (actor.TurnsRemaining > 0 && !actor.IsEliminated)
            {
                LastMessage += $" ({actor.Name} còn {actor.TurnsRemaining} lượt)";
                return;
            }
            actor.InNormalAttackChain = false;
            AdvanceToNextAliveFrom(actor.SeatSlot);
        }

        private void AdvanceToNextAliveFrom(int seatSlot)
        {
            int currentSeat = seatSlot;
            int maxSteps = Mathf.Max(Players.Count, 1);
            for (int guard = 0; guard < maxSteps; guard++)
            {
                CheckWinner();
                if (IsFinished) return;
                RocketPlayerState next = FindNextAliveFrom(currentSeat);
                if (next == null) return;

                SwitchTurnTo(next, 1, fromNormalAttack: false, tickFuse: true);
                if (!next.IsEliminated) return;
                currentSeat = next.SeatSlot;
            }
            CheckWinner();
        }

        private void SwitchTurnTo(RocketPlayerState next, int turns, bool fromNormalAttack, bool tickFuse)
        {
            CurrentPlayerId = next.Id;
            next.TurnsRemaining = turns;
            next.InNormalAttackChain = fromNormalAttack;

            // Fuse counts down ONLY when the turn cycle arrives at this player's turn!
            if (tickFuse && next.FuseTurns > 0)
            {
                next.FuseTurns = Mathf.Max(0, next.FuseTurns - 1);
                if (next.FuseTurns == 1)
                {
                    next.MaxFuseMemory = 1; // Permanently shortened unless Parachute resets chair!
                    LastMessage += $" — Ngòi của {next.Name} còn 1 vòng!";
                }
                else if (next.FuseTurns == 0)
                {
                    // Reached 0 at start of turn -> launch immediately (no draw/play allowed; Parachute may auto-save!)
                    TriggerRocketLaunch(next, "ngòi cháy hết!", isOilCombo: false);
                }
            }
        }

        private RocketPlayerState FindNextAliveFrom(int fromSeat)
        {
            int seatCount = Mathf.Max(Players.Count, 1);
            for (int step = 1; step <= seatCount; step++)
            {
                int slot = ((fromSeat + PlayDirection * step) % seatCount + seatCount) % seatCount;
                RocketPlayerState c = GetPlayerAtSeat(slot);
                if (c != null) return c;
            }
            return Players.FirstOrDefault(p => !p.IsEliminated);
        }

        private RocketPlayerState FirstOtherAlive(int actorId)
            => Players.FirstOrDefault(p => !p.IsEliminated && p.Id != actorId);

        private void CheckWinner()
        {
            var alive = Players.Where(p => !p.IsEliminated).ToList();
            if (alive.Count == 1 && Players.Count >= 2)
            {
                Phase = RocketGamePhase.Finished;
                WinnerId = alive[0].Id;
                ClearInteraction();
                LastMessage = $"🏆 CHIẾN THẮNG! {alive[0].Name} là người cuối cùng còn ngồi trên mặt đất!";
            }
        }

        private void ClearInteraction()
        {
            ActiveInteraction = RocketInteractionKind.None;
            InteractionOwnerId = -1;
            _pendingFireCard = null;
            _pendingActCard = null;
            _pendingActActorId = -1;
            _pendingActTargetId = -1;
            _pendingCancelCount = 0;
            _pendingCounterSwapped = false;
            _pendingCounterSwappedBeforeThis = false;
            _pendingCounterActorId = -1;
            _pendingCounterCard = null;
            _pendingCounterCancelCount = 0;
            _pendingShockReflect = false;
            _stealTargetId = -1;
            _heavenEyeStep = 0;
            _privateReveal.Clear();
            _passedReactionPlayers.Clear();
        }

        private void EmitEvent(RocketAnimEventKind kind, RocketCardType cardType, int cardVariant, int actorId, int targetId,
            string summary, int[] extraTargets = null, int victimZodiac = -1, int victimSeat = -1,
            int randomVariant = 0, int countValue = 0, bool isOilAndPersonFire = false)
        {
            _eventLog.Add(new RocketAnimEvent
            {
                SeqId = _nextEventSeq++,
                Kind = (int)kind,
                CardType = (int)cardType,
                CardVariant = cardVariant,
                ActorId = actorId,
                TargetId = targetId,
                ExtraTargetIds = extraTargets ?? Array.Empty<int>(),
                VictimZodiacId = victimZodiac,
                VictimSeatSlot = victimSeat,
                RandomVariant = randomVariant,
                CountValue = countValue,
                IsOilAndPersonFire = isOilAndPersonFire,
                Summary = summary
            });
            if (_eventLog.Count > 6) _eventLog.RemoveAt(0);
        }

        // ============================================================
        // SMART AI BOT STEP (handles all 22 cards + shock + survival)
        // ============================================================
        public void ExecuteBotStep()
        {
            if (!IsPlaying) return;
            if (ActiveInteraction == RocketInteractionKind.ReactionWindow)
            {
                TickReactionTimer(DefaultReactionWindowSeconds);
                return;
            }
            if (ActiveInteraction != RocketInteractionKind.None) return;

            RocketPlayerState bot = CurrentPlayer;
            if (bot == null || !bot.IsBot || bot.IsEliminated) return;

            // During Electric Shock: escape with Cancel/Counter if holding one!
            if (ShockTargetId == bot.Id)
            {
                RocketCard counter = bot.Hand.FirstOrDefault(c => c.Type == RocketCardType.PhanDon);
                if (counter != null) { PlayCard(bot.Id, counter.Id, -1, out _); return; }
                RocketCard cancel = bot.Hand.FirstOrDefault(c => c.Type == RocketCardType.ChanDon);
                if (cancel != null) { PlayCard(bot.Id, cancel.Id, -1, out _); return; }
                DrawCard(bot.Id, out _);
                return;
            }

            // Priority 1: Wash off Oil immediately!
            if (bot.IsOiled)
            {
                RocketCard soap = bot.Hand.FirstOrDefault(c => c.Type == RocketCardType.TamXaPhong);
                if (soap != null) { PlayCard(bot.Id, soap.Id, -1, out _); return; }
            }

            // Priority 2: Extinguish burning fuse!
            if (bot.FuseTurns > 0)
            {
                RocketCard dap = bot.Hand.FirstOrDefault(c => c.Type == RocketCardType.DapLua);
                if (dap != null) { PlayCard(bot.Id, dap.Id, -1, out _); return; }
            }

            // Priority 3: Blow standing fan at burning rivals!
            if (Players.Any(p => !p.IsEliminated && p.Id != bot.Id && p.FuseTurns > 0))
            {
                RocketCard fan = bot.Hand.FirstOrDefault(c => c.Type == RocketCardType.QuatGio);
                if (fan != null) { PlayCard(bot.Id, fan.Id, -1, out _); return; }
            }

            // Priority 4: Play tactical action (~55% chance)
            if (_rng.NextInt(100) < 55)
            {
                RocketCardType[] priority =
                {
                    RocketCardType.MuonTho,
                    RocketCardType.NhamMatChonBua,
                    RocketCardType.AnMay,
                    RocketCardType.PhatSungBatNgo,
                    RocketCardType.NiemVuiNhanDoi,
                    RocketCardType.ChichDien,
                    RocketCardType.TietLoCoDuyen,
                    RocketCardType.ChonVuiKhoBau,
                    RocketCardType.ThienNhan,
                    RocketCardType.AiBietGiDau,
                    RocketCardType.DaoChieu,
                    RocketCardType.XaoTronTuongLai,
                    RocketCardType.MoKimDayBe,
                    RocketCardType.HoiChieuTroiMua
                };
                foreach (RocketCardType t in priority)
                {
                    RocketCard c = bot.Hand.FirstOrDefault(x => x.Type == t);
                    if (c == null) continue;
                    // Avoid rain disaster if bot is burning/oiled unless desperate
                    if (t == RocketCardType.HoiChieuTroiMua && (bot.FuseTurns > 0 || bot.IsOiled)) continue;
                    RocketPlayerState tgt = PickBestTargetForBot(bot.Id, t);
                    if (PlayCard(bot.Id, c.Id, tgt != null ? tgt.Id : -1, out _))
                        return;
                }
            }

            DrawCard(bot.Id, out _);
        }

        private RocketPlayerState PickBestTargetForBot(int botId, RocketCardType type)
        {
            var others = Players.Where(p => !p.IsEliminated && p.Id != botId).ToList();
            if (others.Count == 0) return null;
            if (type == RocketCardType.PhatSungBatNgo)
                return others.OrderByDescending(p => (p.IsOiled ? 10 : 0) + (p.FuseTurns > 0 ? 8 : 0) + p.Hand.Count).First();
            return others.OrderByDescending(p => p.Hand.Count).First();
        }

        private RocketCard PickBotGiftCard(RocketPlayerState bot)
        {
            var lowVal = bot.Hand.Where(c => c.Type != RocketCardType.DapLua && c.Type != RocketCardType.DuCuuSinh && c.Type != RocketCardType.TamXaPhong).ToList();
            return lowVal.Count > 0 ? lowVal[_rng.NextInt(lowVal.Count)] : bot.Hand[0];
        }

        private RocketCard PickBestCardToSteal(RocketPlayerState target)
        {
            RocketCardType[] want = { RocketCardType.DuCuuSinh, RocketCardType.DapLua, RocketCardType.TamXaPhong, RocketCardType.PhanDon, RocketCardType.ChanDon };
            foreach (RocketCardType t in want)
            {
                RocketCard found = target.Hand.FirstOrDefault(c => c.Type == t);
                if (found != null) return found;
            }
            return target.Hand[_rng.NextInt(target.Hand.Count)];
        }

        // ============================================================
        // ONLINE SNAPSHOT BUILDERS (strict privacy separation!)
        // ============================================================
        public RocketPublicSnapshot CreatePublicSnapshot(string roomCode = "")
        {
            int targetHandCount = 0;
            if (_stealTargetId >= 0)
            {
                RocketPlayerState st = GetPlayer(_stealTargetId);
                if (st != null) targetHandCount = st.Hand.Count;
            }

            return new RocketPublicSnapshot
            {
                Phase = (int)Phase,
                RoomCode = roomCode ?? string.Empty,
                MaxRoomPlayers = _maxRoomPlayers,
                CurrentPlayerId = CurrentPlayerId,
                PlayDirection = PlayDirection,
                DrawPileCount = DrawPile.Count,
                DeckRefillCount = DeckRefillCount,
                InteractionKind = (int)ActiveInteraction,
                InteractionOwnerId = InteractionOwnerId,
                PendingActionActorId = _pendingActActorId,
                PendingActionTargetId = _pendingActTargetId,
                PendingActionCardType = _pendingActCard != null ? (int)_pendingActCard.Type : -1,
                PendingActionCardVariant = _pendingActCard != null ? _pendingActCard.Variant : 0,
                PendingCancelCount = _pendingCancelCount,
                PendingCounterSwapped = _pendingCounterSwapped,
                PendingCounterActorId = _pendingCounterCard != null ? _pendingCounterActorId : -1,
                PendingCounterCardVariant = _pendingCounterCard != null ? _pendingCounterCard.Variant : 0,
                PendingCounterCancelCount = _pendingCounterCancelCount,
                PendingTargetHandCount = targetHandCount,
                PendingHeavenEyeStep = _heavenEyeStep,
                ReactionSecondsLeft = Mathf.Max(0f, _reactionTimer),
                WinnerId = WinnerId,
                WinnerName = Winner != null ? Winner.Name : string.Empty,
                WinnerZodiacId = Winner != null ? Winner.ZodiacId : 0,
                LastMessage = LastMessage,
                Players = Players.Select(p => new RocketPlayerPublicSnapshot
                {
                    Id = p.Id,
                    ClientKey = p.ClientKey,
                    Name = p.Name,
                    ZodiacId = p.ZodiacId,
                    SeatSlot = p.SeatSlot,
                    IsBot = p.IsBot,
                    IsEliminated = p.IsEliminated,
                    FuseTurns = p.FuseTurns,
                    MaxFuseMemory = p.MaxFuseMemory,
                    IsOiled = p.IsOiled,
                    TurnsRemaining = p.TurnsRemaining,
                    HandCount = p.Hand.Count,
                    IsShocked = ShockTargetId == p.Id,
                    IsCurrentTurn = IsPlaying && CurrentPlayerId == p.Id
                }).ToArray(),
                RecentEvents = _eventLog.ToArray()
            };
        }

        public RocketPrivateSnapshot CreatePrivateSnapshot(int playerId)
        {
            RocketPlayerState p = GetPlayer(playerId);
            if (p == null)
            {
                return new RocketPrivateSnapshot
                {
                    PlayerId = -1,
                    Hand = Array.Empty<RocketCard>(),
                    PrivateRevealCards = Array.Empty<RocketCard>()
                };
            }

            RocketCard[] reveal = Array.Empty<RocketCard>();
            if (InteractionOwnerId == playerId && _privateReveal.Count > 0)
            {
                if (ActiveInteraction == RocketInteractionKind.HeavenEyeStep)
                {
                    int idx = Mathf.Clamp(_heavenEyeStep, 0, _privateReveal.Count - 1);
                    reveal = new[] { _privateReveal[idx] };
                }
                else
                {
                    reveal = _privateReveal.ToArray();
                }
            }

            return new RocketPrivateSnapshot
            {
                PlayerId = playerId,
                Hand = p.Hand.ToArray(),
                PrivateRevealCards = reveal,
                CanReactCancel = CanPlayerReactCancel(playerId),
                CanReactCounter = CanPlayerReactCounter(playerId),
                CanPlayDuringShock = ShockTargetId == playerId &&
                    (p.CountCards(RocketCardType.ChanDon) > 0 || p.CountCards(RocketCardType.PhanDon) > 0)
            };
        }

        private static int NormalizeZodiac(int id) => ((id % 12) + 12) % 12;

        private static string CleanName(string name)
        {
            string v = SanitizePlayerName(name);
            return string.IsNullOrEmpty(v) ? "Người chơi" : v;
        }

        private static string ZodiacShortName(int id)
        {
            string[] names = { "Tý", "Sửu", "Dần", "Mão", "Thìn", "Tỵ", "Ngọ", "Mùi", "Thân", "Dậu", "Tuất", "Hợi" };
            return names[NormalizeZodiac(id)];
        }
    }
}
