using System;
using System.Collections.Generic;
using System.Linq;

namespace TikTokBattleChaos.Core
{
    /// <summary>Host-authoritative draw-and-survive card rules.</summary>
    public sealed class ExplodingKittensEngine
    {
        private sealed class Player
        {
            public ulong ClientId;
            public string Name;
            public int CharacterId;
            public bool IsBot;
            public bool IsEliminated;
            public bool BotActionPlayedThisTurn;
            public bool HasShield;
            public int DefuseCount;
            public int TurnsRemaining = 1;
            public readonly List<ExplodingKittensCard> Cards = new List<ExplodingKittensCard>();
            public readonly List<ExplodingKittensCard> PeekedCards = new List<ExplodingKittensCard>();
            public readonly List<ExplodingKittensCard> PendingDrawChoices = new List<ExplodingKittensCard>();
        }

        private readonly List<Player> _players = new List<Player>();
        private readonly List<ExplodingKittensCard> _drawPile = new List<ExplodingKittensCard>();
        private readonly List<ExplodingKittensCard> _discardPile = new List<ExplodingKittensCard>();
        private Random _random = new Random();
        private int _currentIndex;
        private int _turnDirection = 1;
        private int _nextCardId;
        private int _lastComboEffect = -1;
        private readonly List<ExplodingKittensCard> _lastComboCards = new List<ExplodingKittensCard>();
        private int _lastResolvedBombEffect = -1;
        private ulong? _pendingBombClientId;
        private ExplodingKittensCard _pendingBomb;
        private ulong? _pendingAttackPlayerId;
        private int _pendingAttackTurns;
        private int _pendingAttackEffect = -1;
        private ulong? _pendingShockPlayerId;
        private int _pendingShockDrawCount;

        public CatGamePhase Phase { get; private set; } = CatGamePhase.Lobby;
        public int PlayerCount => _players.Count;
        public int BotCount => _players.Count(player => player.IsBot);
        public int ActivePlayerCount => _players.Count(player => !player.IsEliminated);
        public bool IsBotTurn => Phase == CatGamePhase.Playing && _players.Count > 0 &&
            !_players[_currentIndex].IsEliminated && _players[_currentIndex].IsBot;
        public ulong? CurrentClientId => _players.Count > 0 && Phase == CatGamePhase.Playing &&
            !_players[_currentIndex].IsEliminated ? _players[_currentIndex].ClientId : (ulong?)null;
        public string LastAction { get; private set; } = "Đang chờ người chơi vào phòng.";
        public string WinnerName { get; private set; } = string.Empty;

        public bool AddPlayer(ulong clientId, string displayName, int characterId = 0)
        {
            return AddPlayer(clientId, displayName, characterId, false);
        }

        public bool AddBot(ulong clientId, string displayName, int characterId)
        {
            if (FindPlayer(clientId) != null) return false;
            return AddPlayer(clientId, displayName, characterId, true);
        }

        private bool AddPlayer(ulong clientId, string displayName, int characterId, bool isBot)
        {
            Player existing = FindPlayer(clientId);
            if (existing != null)
            {
                if (!string.IsNullOrWhiteSpace(displayName)) existing.Name = CleanName(displayName);
                existing.CharacterId = NormalizeCharacter(characterId);
                return true;
            }
            if (Phase != CatGamePhase.Lobby || _players.Count >= 4) return false;
            string name = CleanName(displayName);
            _players.Add(new Player
            {
                ClientId = clientId,
                Name = name,
                CharacterId = NormalizeCharacter(characterId),
                IsBot = isBot
            });
            LastAction = isBot ? $"{name} đã ngồi vào bàn." : $"{name} đã vào phòng.";
            return true;
        }

        public void RenamePlayer(ulong clientId, string displayName, int characterId)
        {
            Player player = FindPlayer(clientId);
            if (player == null) return;
            if (!string.IsNullOrWhiteSpace(displayName)) player.Name = CleanName(displayName);
            player.CharacterId = NormalizeCharacter(characterId);
            LastAction = $"{player.Name} đã sẵn sàng.";
        }

        public void RemovePlayer(ulong clientId)
        {
            Player player = FindPlayer(clientId);
            if (player == null) return;
            int index = IndexOf(clientId);
            if (Phase != CatGamePhase.Playing)
            {
                _players.Remove(player);
                if (index < _currentIndex) _currentIndex--;
                if (_players.Count > 0) _currentIndex = Math.Max(0, _currentIndex) % _players.Count;
                LastAction = $"{player.Name} đã rời phòng.";
                return;
            }

            bool wasCurrent = CurrentClientId == clientId;
            Eliminate(player, "đã rời ván.");
            if (_pendingBombClientId == clientId)
            {
                if (_pendingBomb != null) _drawPile.Insert(_random.Next(_drawPile.Count + 1), _pendingBomb);
                _pendingBomb = null;
                _pendingBombClientId = null;
            }
            if (_pendingAttackPlayerId == clientId)
            {
                _pendingAttackPlayerId = null;
                _pendingAttackTurns = 0;
                _pendingAttackEffect = -1;
            }
            if (_pendingShockPlayerId == clientId) ClearPendingShock();
            CheckForWinner();
            if (Phase == CatGamePhase.Playing && wasCurrent) AdvanceToNextPlayer();
        }

        public bool StartGame(int seed)
        {
            if (Phase != CatGamePhase.Lobby || _players.Count < 2) return false;
            _drawPile.Clear();
            _discardPile.Clear();
            _nextCardId = 0;
            _lastComboEffect = -1;
            _lastComboCards.Clear();
            _currentIndex = 0;
            _pendingBombClientId = null;
            _pendingBomb = null;
            _pendingAttackPlayerId = null;
            _pendingAttackTurns = 0;
            _pendingAttackEffect = -1;
            ClearPendingShock();
            _lastResolvedBombEffect = -1;
            WinnerName = string.Empty;
            int randomSeed = unchecked(seed ^ Guid.NewGuid().GetHashCode() ^ Environment.TickCount);
            _random = new Random(randomSeed);
            _turnDirection = 1;

            for (int i = 0; i < _players.Count; i++)
            {
                Player player = _players[i];
                player.Cards.Clear();
                player.PeekedCards.Clear();
                player.PendingDrawChoices.Clear();
                player.DefuseCount = 0;
                player.BotActionPlayedThisTurn = false;
                player.HasShield = false;
                player.TurnsRemaining = 1;
                player.IsEliminated = false;
            }

            BuildActionDeck();
            Shuffle(_drawPile);
            for (int i = 0; i < _players.Count; i++)
            {
                int defuseIndex = _drawPile.FindIndex(card => card.Effect == ExplodingKittensEffect.Defuse);
                if (defuseIndex >= 0)
                {
                    _players[i].DefuseCount++;
                    _drawPile.RemoveAt(defuseIndex);
                }
                for (int card = 0; card < 5; card++)
                {
                    ExplodingKittensCard drawn = TakeFromDrawPile();
                    if (drawn != null) GiveCard(_players[i], drawn);
                }
            }

            for (int i = 0; i < _players.Count - 1; i++) AddCard(ExplodingKittensEffect.ExplodingCat);
            AddCards(ExplodingKittensEffect.SmokeBomb, 3);
            AddCards(ExplodingKittensEffect.FurBomb, 3);
            Shuffle(_drawPile);
            Phase = CatGamePhase.Playing;
            LastAction = $"Ván bắt đầu! {CurrentPlayer.Name} được đi trước.";
            return true;
        }

        public bool PlayCard(ulong actorId, int cardId, float now, out string error)
        {
            error = string.Empty;
            if (!IsPlayersTurn(actorId, out error)) return false;
            if (_pendingBombClientId.HasValue)
            {
                error = "Gỡ Mèo Nổ trước đã.";
                return false;
            }

            bool answeringAttack = _pendingAttackPlayerId.HasValue && _pendingAttackPlayerId.Value == actorId;
            if (_pendingAttackPlayerId.HasValue && !answeringAttack)
            {
                error = "Đối thủ đang chọn cách đáp trả đòn đánh.";
                return false;
            }
            if (_pendingShockPlayerId.HasValue)
            {
                error = "Đang bị CHÍCH ĐIỆN; hãy bốc lá tiếp theo trước đã.";
                return false;
            }

            Player actor = CurrentPlayer;
            if (actor.PendingDrawChoices.Count > 0)
            {
                error = "Chọn một lá từ BỐC TỰ CHỌN trước đã.";
                return false;
            }
            int cardIndex = actor.Cards.FindIndex(card => card.Id == cardId);
            if (cardIndex < 0)
            {
                error = "Lá bài này không còn trên tay bạn.";
                return false;
            }
            ExplodingKittensCard card = actor.Cards[cardIndex];
            if (card.Effect == ExplodingKittensEffect.CounterAttack && !answeringAttack)
            {
                error = "CHẶN ĐÒN chỉ dùng để đáp trả TẤN CÔNG hoặc CHÍCH ĐIỆN.";
                return false;
            }
            if (answeringAttack && card.Effect != ExplodingKittensEffect.CounterAttack &&
                card.Effect != ExplodingKittensEffect.Attack)
            {
                error = "Hãy đánh CHẶN ĐÒN, cộng dồn TẤN CÔNG hoặc bốc bài để nhận hiệu ứng.";
                return false;
            }
            if (card.Effect == ExplodingKittensEffect.ColorCard)
            {
                error = "Lá mèo màu phải được ghép thành bộ trước khi dùng.";
                return false;
            }
            if (card.Effect == ExplodingKittensEffect.Defuse || IsBomb(card.Effect))
            {
                error = "Lá Gỡ Bom và các lá Bom chỉ được xử lý khi bốc trúng.";
                return false;
            }

            _lastComboEffect = -1;
            _lastComboCards.Clear();
            _lastResolvedBombEffect = -1;
            actor.Cards.RemoveAt(cardIndex);
            actor.PeekedCards.Clear();
            _discardPile.Add(card);
            int targetIndex = NextActiveIndex(_currentIndex);
            Player target = _players[targetIndex];

            switch (card.Effect)
            {
                case ExplodingKittensEffect.Skip:
                    LastAction = $"{actor.Name} đánh BỎ LƯỢT và né lượt rút.";
                    ConsumeTurn(actor);
                    break;
                case ExplodingKittensEffect.Attack:
                    actor.TurnsRemaining = 1;
                    int incomingAttackTurns = answeringAttack ? _pendingAttackTurns : 0;
                    if (answeringAttack)
                    {
                        _pendingAttackPlayerId = null;
                        _pendingAttackTurns = 0;
                        _pendingAttackEffect = -1;
                    }
                    if (target.HasShield)
                    {
                        target.HasShield = false;
                        target.TurnsRemaining = 1;
                        _currentIndex = targetIndex;
                        LastAction = $"{actor.Name} tấn công {target.Name}, nhưng ÁO GIÁP MÈO đã chặn đòn!";
                        break;
                    }
                    _currentIndex = targetIndex;
                    _players[_currentIndex].BotActionPlayedThisTurn = false;
                    int attackTurns = answeringAttack
                        ? incomingAttackTurns + 2
                        : Math.Max(1, target.TurnsRemaining) + 1;
                    if (HasCard(target, ExplodingKittensEffect.CounterAttack) ||
                        HasCard(target, ExplodingKittensEffect.Attack))
                    {
                        _pendingAttackPlayerId = target.ClientId;
                        _pendingAttackTurns = attackTurns;
                        _pendingAttackEffect = (int)ExplodingKittensEffect.Attack;
                        LastAction = answeringAttack
                            ? $"{actor.Name} cộng dồn TẤN CÔNG! {target.Name} có thể chặn hoặc chuyển tiếp {attackTurns} lượt bốc."
                            : $"{actor.Name} tấn công {target.Name}! Có thể chặn, cộng dồn hoặc bốc 2 lượt.";
                    }
                    else
                    {
                        target.TurnsRemaining = attackTurns;
                        LastAction = $"{actor.Name} tấn công {target.Name}! Mục tiêu phải rút 2 lượt liên tiếp.";
                    }
                    break;
                case ExplodingKittensEffect.Shuffle:
                    Shuffle(_drawPile);
                    LastAction = $"{actor.Name} xào lại chồng bài rút.";
                    break;
                case ExplodingKittensEffect.SeeFuture:
                    actor.PeekedCards.Clear();
                    for (int i = _drawPile.Count - 1; i >= 0 && actor.PeekedCards.Count < 3; i--)
                        actor.PeekedCards.Add(_drawPile[i]);
                    LastAction = $"{actor.Name} bí mật xem trước {actor.PeekedCards.Count} lá.";
                    break;
                case ExplodingKittensEffect.ChooseDraw:
                    actor.PendingDrawChoices.Clear();
                    for (int i = 0; i < 3; i++)
                    {
                        ExplodingKittensCard choice = TakeFromDrawPile();
                        if (choice == null) break;
                        actor.PendingDrawChoices.Add(choice);
                    }
                    LastAction = actor.PendingDrawChoices.Count > 0
                        ? $"{actor.Name} dùng BỐC TỰ CHỌN và đang chọn 1 trong {actor.PendingDrawChoices.Count} lá úp."
                        : $"{actor.Name} dùng BỐC TỰ CHỌN nhưng chồng bài đã cạn.";
                    break;
                case ExplodingKittensEffect.Favor:
                    if (target.Cards.Count > 0)
                    {
                        int stolen = _random.Next(target.Cards.Count);
                        ExplodingKittensCard taken = target.Cards[stolen];
                        target.Cards.RemoveAt(stolen);
                        GiveCard(actor, taken);
                        LastAction = $"{actor.Name} xin một lá từ {target.Name}.";
                    }
                    else LastAction = $"{target.Name} không còn lá nào để cho.";
                    break;
                case ExplodingKittensEffect.SwapPaws:
                    if (target.Cards.Count > 0 && actor.Cards.Count > 0)
                    {
                        int ownIndex = _random.Next(actor.Cards.Count);
                        int targetCardIndex = _random.Next(target.Cards.Count);
                        ExplodingKittensCard own = actor.Cards[ownIndex];
                        actor.Cards[ownIndex] = target.Cards[targetCardIndex];
                        target.Cards[targetCardIndex] = own;
                        LastAction = $"{actor.Name} tráo một lá với {target.Name}.";
                    }
                    else LastAction = "Không đủ lá để dùng ĐỔI MÓNG.";
                    break;
                case ExplodingKittensEffect.SwapHands:
                    if (target.Cards.Count == 0 && actor.Cards.Count == 0)
                    {
                        LastAction = "Cả hai mèo đều không có bài để ĐỔI TAY.";
                        break;
                    }
                    List<ExplodingKittensCard> actorCards = new List<ExplodingKittensCard>(actor.Cards);
                    actor.Cards.Clear();
                    actor.Cards.AddRange(target.Cards);
                    target.Cards.Clear();
                    target.Cards.AddRange(actorCards);
                    actor.PeekedCards.Clear();
                    target.PeekedCards.Clear();
                    LastAction = $"{actor.Name} đánh ĐỔI TAY với {target.Name}!";
                    break;
                case ExplodingKittensEffect.ShedFur:
                    if (target.Cards.Count > 0)
                    {
                        int discardIndex = _random.Next(target.Cards.Count);
                        ExplodingKittensCard discarded = target.Cards[discardIndex];
                        target.Cards.RemoveAt(discardIndex);
                        _discardPile.Add(discarded);
                        LastAction = $"{actor.Name} đánh RỤNG LÔNG! {target.Name} bỏ {CardName(discarded.Effect)}.";
                    }
                    else LastAction = $"{target.Name} không có lá nào để làm rụng.";
                    break;
                case ExplodingKittensEffect.Scavenge:
                    int scavengeIndex = FindScavengableDiscardIndex(card.Id);
                    if (scavengeIndex >= 0)
                    {
                        ExplodingKittensCard recovered = _discardPile[scavengeIndex];
                        _discardPile.RemoveAt(scavengeIndex);
                        GiveCard(actor, recovered);
                        LastAction = $"{actor.Name} dùng ĐÀO KHO và nhặt lại {CardName(recovered.Effect)}.";
                    }
                    else LastAction = $"{actor.Name} dùng ĐÀO KHO nhưng chưa có lá chức năng nào để nhặt.";
                    break;
                case ExplodingKittensEffect.PawSwipe:
                    if (target.DefuseCount > 0)
                    {
                        target.DefuseCount--;
                        actor.DefuseCount++;
                        LastAction = $"{actor.Name} dùng MÓC GỠ BOM và lấy một GỠ BOM của {target.Name}.";
                    }
                    else LastAction = $"{target.Name} không có GỠ BOM để bị móc mất.";
                    break;
                case ExplodingKittensEffect.FurStorm:
                    int stormVictims = 0;
                    for (int i = 0; i < _players.Count; i++)
                    {
                        Player otherPlayer = _players[i];
                        if (otherPlayer == actor || otherPlayer.IsEliminated || otherPlayer.Cards.Count == 0) continue;
                        int stormCardIndex = _random.Next(otherPlayer.Cards.Count);
                        ExplodingKittensCard stormDiscard = otherPlayer.Cards[stormCardIndex];
                        otherPlayer.Cards.RemoveAt(stormCardIndex);
                        _discardPile.Add(stormDiscard);
                        stormVictims++;
                    }
                    LastAction = stormVictims > 0
                        ? $"{actor.Name} gọi BÃO LÔNG! {stormVictims} mèo đối thủ bỏ một lá ngẫu nhiên."
                        : $"{actor.Name} gọi BÃO LÔNG, nhưng không có đối thủ nào đang giữ bài.";
                    break;
                case ExplodingKittensEffect.SnackTime:
                    ExplodingKittensCard snackCard = TakeFromDrawPile();
                    if (snackCard == null)
                    {
                        LastAction = "Chồng bài đã cạn; CÁ HỘP không tìm được lá nào.";
                        break;
                    }
                    if (IsBomb(snackCard.Effect)) ResolveBombDraw(actor, snackCard, true);
                    else
                    {
                        GiveCard(actor, snackCard);
                        LastAction = $"{actor.Name} dùng CÁ HỘP và rút một lá úp; vẫn còn lượt rút thường.";
                    }
                    break;
                case ExplodingKittensEffect.CounterAttack:
                    int stoppedEffect = _pendingAttackEffect;
                    _pendingAttackPlayerId = null;
                    _pendingAttackTurns = 0;
                    _pendingAttackEffect = -1;
                    actor.TurnsRemaining = 1;
                    LastAction = stoppedEffect == (int)ExplodingKittensEffect.ElectricShock
                        ? $"{actor.Name} dùng CHẶN ĐÒN và né được CHÍCH ĐIỆN!"
                        : $"{actor.Name} dùng CHẶN ĐÒN, hủy TẤN CÔNG và chỉ còn lượt rút thường.";
                    break;
                case ExplodingKittensEffect.ElectricShock:
                    actor.TurnsRemaining = 1;
                    _lastResolvedBombEffect = -1;
                    _currentIndex = targetIndex;
                    _players[_currentIndex].BotActionPlayedThisTurn = false;
                    if (HasCard(target, ExplodingKittensEffect.CounterAttack) ||
                        HasCard(target, ExplodingKittensEffect.Attack))
                    {
                        _pendingAttackPlayerId = target.ClientId;
                        _pendingAttackTurns = 0;
                        _pendingAttackEffect = (int)ExplodingKittensEffect.ElectricShock;
                        LastAction = $"{actor.Name} dùng CHÍCH ĐIỆN! {target.Name} có thể CHẶN ĐÒN, chuyển thành TẤN CÔNG 2 lượt hoặc bắt đầu bốc từng lá (50% bốc tiếp).";
                    }
                    else
                    {
                        BeginElectricShock(target);
                        LastAction = $"{actor.Name} dùng CHÍCH ĐIỆN! {target.Name} bốc từng lá; sau mỗi lá có 50% cơ hội bốc tiếp.";
                    }
                    break;
                case ExplodingKittensEffect.Reverse:
                    _turnDirection *= -1;
                    LastAction = $"{actor.Name} đánh ĐẢO CHIỀU! Hướng chơi đã đổi.";
                    break;
                case ExplodingKittensEffect.Shield:
                    actor.HasShield = true;
                    LastAction = $"{actor.Name} bật ÁO GIÁP MÈO để chặn một lần nguy hiểm.";
                    break;
                case ExplodingKittensEffect.StealTwo:
                    int stolenCount = Math.Min(2, target.Cards.Count);
                    for (int i = 0; i < stolenCount; i++)
                    {
                        int stolenIndex = _random.Next(target.Cards.Count);
                        ExplodingKittensCard taken = target.Cards[stolenIndex];
                        target.Cards.RemoveAt(stolenIndex);
                        GiveCard(actor, taken);
                    }
                    LastAction = stolenCount > 0
                        ? $"{actor.Name} CÀO HAI LÁ và lấy {stolenCount} lá từ {target.Name}."
                        : $"{target.Name} không còn lá nào để bị cào.";
                    break;
                case ExplodingKittensEffect.PassAround:
                    PassOneCardAroundTable();
                    break;
            }
            return true;
        }

        private bool ResolveBombDraw(Player player, ExplodingKittensCard bomb, bool fromSnack = false)
        {
            _lastResolvedBombEffect = (int)bomb.Effect;
            string source = fromSnack ? " trong CÁ HỘP" : string.Empty;
            if (player.HasShield)
            {
                player.HasShield = false;
                if (bomb.Effect == ExplodingKittensEffect.ExplodingCat)
                    _drawPile.Insert(_random.Next(_drawPile.Count + 1), bomb);
                else
                    _discardPile.Add(bomb);
                LastAction = $"ÁO GIÁP MÈO chặn được {CardName(bomb.Effect)} của {player.Name}{source}.";
                ConsumeTurn(player);
                return true;
            }

            if (player.DefuseCount > 0)
            {
                _pendingBombClientId = player.ClientId;
                _pendingBomb = bomb;
                LastAction = $"{player.Name} rút trúng {CardName(bomb.Effect)}{source}! Dùng GỠ BOM.";
                return true;
            }

            if (bomb.Effect == ExplodingKittensEffect.ExplodingCat)
            {
                _discardPile.Add(bomb);
                Eliminate(player, $"rút trúng Mèo Nổ{source} mà không còn Gỡ Bom.");
                CheckForWinner();
                if (Phase == CatGamePhase.Playing) AdvanceToNextPlayer();
                return true;
            }

            int lossCount = bomb.Effect == ExplodingKittensEffect.FurBomb ? 2 : 1;
            int lostCards = 0;
            while (lostCards < lossCount && player.Cards.Count > 0)
            {
                int index = _random.Next(player.Cards.Count);
                _discardPile.Add(player.Cards[index]);
                player.Cards.RemoveAt(index);
                lostCards++;
            }
            _discardPile.Add(bomb);
            LastAction = lostCards > 0
                ? $"{player.Name} rút trúng {CardName(bomb.Effect)}{source} và mất {lostCards} lá."
                : $"{player.Name} rút trúng {CardName(bomb.Effect)}{source}, nhưng trên tay không còn lá nào.";
            ConsumeTurn(player);
            return true;
        }

        private static bool IsBomb(ExplodingKittensEffect effect)
        {
            return effect == ExplodingKittensEffect.ExplodingCat ||
                   effect == ExplodingKittensEffect.SmokeBomb ||
                   effect == ExplodingKittensEffect.FurBomb;
        }

        public bool PlayColorCombo(ulong actorId, int[] cardIds, out string error)
        {
            error = string.Empty;
            if (!IsPlayersTurn(actorId, out error)) return false;
            if (_pendingBombClientId.HasValue)
            {
                error = "Gỡ Mèo Nổ trước đã.";
                return false;
            }
            if (_pendingAttackPlayerId.HasValue)
            {
                error = "Đang có đòn tấn công cần đáp trả trước.";
                return false;
            }
            if (_pendingShockPlayerId.HasValue)
            {
                error = "Đang bị CHÍCH ĐIỆN; hãy bốc lá tiếp theo trước đã.";
                return false;
            }
            if (cardIds == null || cardIds.Length < 2 || cardIds.Length > 4 ||
                cardIds.Distinct().Count() != cardIds.Length)
            {
                error = "Chọn từ 2 đến 4 lá màu khác nhau trên tay.";
                return false;
            }

            Player actor = CurrentPlayer;
            if (actor.PendingDrawChoices.Count > 0)
            {
                error = "Chọn một lá từ BỐC TỰ CHỌN trước đã.";
                return false;
            }
            var selected = new List<ExplodingKittensCard>(cardIds.Length);
            for (int i = 0; i < cardIds.Length; i++)
            {
                ExplodingKittensCard card = actor.Cards.Find(item => item.Id == cardIds[i]);
                if (card == null || card.Effect != ExplodingKittensEffect.ColorCard)
                {
                    error = "Bộ ghép chỉ được gồm các lá mèo màu thường.";
                    return false;
                }
                selected.Add(card);
            }
            if (!TryGetColorComboEffect(selected.ToArray(), out ExplodingKittensEffect comboEffect))
            {
                error = "Bộ màu chưa hợp lệ. Hãy ghép cùng màu hoặc đủ các màu khác nhau.";
                return false;
            }

            Player target = _players[NextActiveIndex(_currentIndex)];
            _lastComboEffect = (int)comboEffect;
            _lastComboCards.Clear();
            _lastComboCards.AddRange(selected);
            _lastResolvedBombEffect = -1;
            actor.PeekedCards.Clear();
            for (int i = 0; i < selected.Count; i++)
            {
                actor.Cards.Remove(selected[i]);
                _discardPile.Add(selected[i]);
            }

            switch (comboEffect)
            {
                case ExplodingKittensEffect.SeeFuture:
                    for (int i = _drawPile.Count - 1; i >= 0 && actor.PeekedCards.Count < 3; i--)
                        actor.PeekedCards.Add(_drawPile[i]);
                    LastAction = $"{actor.Name} ghép {selected.Count} lá mèo màu cùng màu để SOI BÀI.";
                    break;
                case ExplodingKittensEffect.Favor:
                    if (target.Cards.Count > 0)
                    {
                        int stolen = _random.Next(target.Cards.Count);
                        ExplodingKittensCard taken = target.Cards[stolen];
                        target.Cards.RemoveAt(stolen);
                        GiveCard(actor, taken);
                        LastAction = $"{actor.Name} ghép 2 màu khác nhau và cướp một lá của {target.Name}.";
                    }
                    else LastAction = $"{actor.Name} ghép 2 màu khác nhau, nhưng {target.Name} không còn lá để lấy.";
                    break;
                case ExplodingKittensEffect.StealTwo:
                    int stolenCount = Math.Min(2, target.Cards.Count);
                    for (int i = 0; i < stolenCount; i++)
                    {
                        int stolenIndex = _random.Next(target.Cards.Count);
                        ExplodingKittensCard taken = target.Cards[stolenIndex];
                        target.Cards.RemoveAt(stolenIndex);
                        GiveCard(actor, taken);
                    }
                    LastAction = $"{actor.Name} ghép 3 lá cùng màu và cào {stolenCount} lá từ {target.Name}.";
                    break;
                case ExplodingKittensEffect.Shield:
                    actor.HasShield = true;
                    LastAction = $"{actor.Name} ghép 3 màu khác nhau và nhận ÁO GIÁP MÈO.";
                    break;
                case ExplodingKittensEffect.SwapHands:
                    List<ExplodingKittensCard> actorCards = new List<ExplodingKittensCard>(actor.Cards);
                    actor.Cards.Clear();
                    actor.Cards.AddRange(target.Cards);
                    target.Cards.Clear();
                    target.Cards.AddRange(actorCards);
                    LastAction = $"{actor.Name} ghép 4 lá cùng màu và ĐỔI TAY với {target.Name}.";
                    break;
                case ExplodingKittensEffect.FurStorm:
                    int stormVictims = 0;
                    for (int i = 0; i < _players.Count; i++)
                    {
                        Player other = _players[i];
                        if (other == actor || other.IsEliminated || other.Cards.Count == 0) continue;
                        int discardIndex = _random.Next(other.Cards.Count);
                        _discardPile.Add(other.Cards[discardIndex]);
                        other.Cards.RemoveAt(discardIndex);
                        stormVictims++;
                    }
                    LastAction = $"{actor.Name} ghép đủ 4 màu và tung BÃO LÔNG vào {stormVictims} đối thủ!";
                    break;
            }
            return true;
        }

        public static bool TryGetColorComboEffect(ExplodingKittensCard[] cards, out ExplodingKittensEffect effect)
        {
            effect = ExplodingKittensEffect.ColorCard;
            if (cards == null || cards.Length < 2 || cards.Length > 4 ||
                cards.Any(card => card == null || card.Effect != ExplodingKittensEffect.ColorCard)) return false;
            int distinctColors = cards.Select(card => card.ColorId).Distinct().Count();
            if (cards.Length == 2)
            {
                effect = distinctColors == 1 ? ExplodingKittensEffect.SeeFuture : ExplodingKittensEffect.Favor;
                return true;
            }
            if (cards.Length == 3)
            {
                if (distinctColors == 1) effect = ExplodingKittensEffect.StealTwo;
                else if (distinctColors == 3) effect = ExplodingKittensEffect.Shield;
                else return false;
                return true;
            }
            if (distinctColors == 1) effect = ExplodingKittensEffect.SwapHands;
            else if (distinctColors == 4) effect = ExplodingKittensEffect.FurStorm;
            else return false;
            return true;
        }

        public bool DrawCard(ulong actorId, float now, out string error)
        {
            error = string.Empty;
            if (!IsPlayersTurn(actorId, out error)) return false;
            if (_pendingBombClientId.HasValue)
            {
                error = "Gỡ Mèo Nổ trước đã.";
                return false;
            }

            Player player = CurrentPlayer;
            if (player.PendingDrawChoices.Count > 0)
            {
                error = "Chọn một lá từ BỐC TỰ CHỌN trước đã.";
                return false;
            }
            _lastComboEffect = -1;
            _lastComboCards.Clear();
            _lastResolvedBombEffect = -1;
            bool acceptedAttack = _pendingAttackPlayerId.HasValue && _pendingAttackPlayerId.Value == actorId;
            bool acceptedShock = acceptedAttack && _pendingAttackEffect == (int)ExplodingKittensEffect.ElectricShock;
            if (acceptedAttack)
            {
                if (acceptedShock) BeginElectricShock(player);
                else player.TurnsRemaining = Math.Max(player.TurnsRemaining, _pendingAttackTurns);
                _pendingAttackPlayerId = null;
                _pendingAttackTurns = 0;
                _pendingAttackEffect = -1;
            }
            bool resolvingShock = _pendingShockPlayerId == actorId;
            ExplodingKittensCard card = TakeFromDrawPile();
            if (card == null)
            {
                if (resolvingShock)
                {
                    ClearPendingShock();
                    LastAction = $"{player.Name} không còn lá để bốc; CHÍCH ĐIỆN kết thúc.";
                    ConsumeTurn(player);
                    return true;
                }
                error = "Chồng bài đã cạn.";
                return false;
            }
            player.PeekedCards.Clear();
            if (IsBomb(card.Effect))
            {
                if (resolvingShock) ClearPendingShock();
                return ResolveBombDraw(player, card);
            }

            GiveCard(player, card);
            if (resolvingShock) return ResolveElectricShockDraw(player);
            LastAction = $"{player.Name} bốc 1 lá úp và kết thúc lượt.";
            if (acceptedAttack) LastAction = $"{player.Name} nhận hiệu ứng và bốc xong một lá úp. {LastAction}";
            ConsumeTurn(player);
            return true;
        }

        private bool ResolveElectricShockDraw(Player player)
        {
            _pendingShockDrawCount++;
            if (_random.Next(2) == 0)
            {
                LastAction = $"{player.Name} bốc 1 lá úp vì CHÍCH ĐIỆN (đã {_pendingShockDrawCount}); 50% trúng, bốc tiếp 1 lá.";
                return true;
            }

            int draws = _pendingShockDrawCount;
            ClearPendingShock();
            LastAction = $"{player.Name} bốc xong {draws} lá úp; hiệu ứng dừng (50%), lượt kết thúc.";
            ConsumeTurn(player);
            return true;
        }

        private void BeginElectricShock(Player player)
        {
            _pendingShockPlayerId = player.ClientId;
            _pendingShockDrawCount = 0;
        }

        private void ClearPendingShock()
        {
            _pendingShockPlayerId = null;
            _pendingShockDrawCount = 0;
        }

        public bool ChooseDrawCard(ulong actorId, int cardId, out string error)
        {
            error = string.Empty;
            if (!IsPlayersTurn(actorId, out error)) return false;
            if (_pendingBombClientId.HasValue)
            {
                error = "Gỡ Mèo Nổ trước đã.";
                return false;
            }
            if (_pendingShockPlayerId.HasValue)
            {
                error = "Đang bị CHÍCH ĐIỆN; hãy bốc lá tiếp theo trước đã.";
                return false;
            }

            Player player = CurrentPlayer;
            ExplodingKittensCard chosen = player.PendingDrawChoices.Find(card => card.Id == cardId);
            if (chosen == null)
            {
                error = "Lá này không nằm trong các lựa chọn.";
                return false;
            }

            ReturnPendingDrawChoices(player, chosen.Id);
            player.PeekedCards.Clear();
            _lastComboEffect = -1;
            _lastComboCards.Clear();
            _lastResolvedBombEffect = -1;

            if (IsBomb(chosen.Effect)) return ResolveBombDraw(player, chosen);

            GiveCard(player, chosen);
            LastAction = $"{player.Name} chọn một lá úp từ BỐC TỰ CHỌN.";
            ConsumeTurn(player);
            return true;
        }

        public bool DefuseBomb(ulong actorId, out string error)
        {
            error = string.Empty;
            if (Phase != CatGamePhase.Playing || !_pendingBombClientId.HasValue || _pendingBombClientId.Value != actorId)
            {
                error = "Hiện bạn không cần gỡ Mèo Nổ.";
                return false;
            }
            Player player = FindPlayer(actorId);
            if (player == null || player.IsEliminated || player.DefuseCount <= 0 || _pendingBomb == null)
            {
                error = "Bạn không còn Gỡ Bom.";
                return false;
            }

            player.DefuseCount--;
            _lastComboEffect = -1;
            _lastComboCards.Clear();
            string defusedName = CardName(_pendingBomb.Effect);
            int insertionIndex = _random.Next(_drawPile.Count + 1);
            _drawPile.Insert(insertionIndex, _pendingBomb);
            _pendingBomb = null;
            _pendingBombClientId = null;
            LastAction = $"{player.Name} gỡ {defusedName} thành công và giấu lại trong chồng bài.";
            ConsumeTurn(player);
            return true;
        }

        public bool RunBotTurn(float now)
        {
            if (!IsBotTurn) return false;
            Player bot = CurrentPlayer;
            if (_pendingBombClientId == bot.ClientId) return DefuseBomb(bot.ClientId, out _);
            if (_pendingAttackPlayerId == bot.ClientId)
            {
                ExplodingKittensCard response = FindCard(bot, ExplodingKittensEffect.Attack) ??
                    FindCard(bot, ExplodingKittensEffect.CounterAttack);
                if (response != null)
                {
                    bool responded = PlayCard(bot.ClientId, response.Id, now, out _);
                    if (responded && response.Effect == ExplodingKittensEffect.CounterAttack)
                        bot.BotActionPlayedThisTurn = true;
                    return responded;
                }
            }
            if (_pendingShockPlayerId == bot.ClientId) return DrawCard(bot.ClientId, now, out _);
            if (bot.PendingDrawChoices.Count > 0)
            {
                ExplodingKittensCard choice = bot.PendingDrawChoices.Find(card => card.Effect == ExplodingKittensEffect.Defuse) ??
                    bot.PendingDrawChoices.Find(card => !IsBomb(card.Effect)) ?? bot.PendingDrawChoices[0];
                return ChooseDrawCard(bot.ClientId, choice.Id, out _);
            }
            if (bot.BotActionPlayedThisTurn) return DrawCard(bot.ClientId, now, out _);

            ExplodingKittensEffect comboEffect;
            int[] comboIds = ChooseBotColorCombo(bot, out comboEffect);
            if (comboIds != null)
            {
                bool combined = PlayColorCombo(bot.ClientId, comboIds, out _);
                if (combined && comboEffect != ExplodingKittensEffect.SeeFuture)
                    bot.BotActionPlayedThisTurn = true;
                return combined;
            }

            ExplodingKittensCard action = ChooseBotAction(bot);
            if (action != null)
            {
                bool played = PlayCard(bot.ClientId, action.Id, now, out _);
                if (played && action.Effect != ExplodingKittensEffect.SeeFuture)
                    bot.BotActionPlayedThisTurn = true;
                return played;
            }
            return DrawCard(bot.ClientId, now, out _);
        }

        public CatGameSnapshot CreateSnapshot()
        {
            var snapshot = new CatGameSnapshot
            {
                Phase = (int)Phase,
                TopCard = _discardPile.Count > 0 ? _discardPile[_discardPile.Count - 1] : null,
                CurrentPlayerId = CurrentClientId.HasValue ? CurrentClientId.Value.ToString() : string.Empty,
                PendingBombPlayerId = _pendingBombClientId.HasValue ? _pendingBombClientId.Value.ToString() : string.Empty,
                PendingBombEffect = _pendingBomb != null ? (int)_pendingBomb.Effect : -1,
                LastBombEffect = _lastResolvedBombEffect,
                PendingAttackPlayerId = _pendingAttackPlayerId.HasValue ? _pendingAttackPlayerId.Value.ToString() : string.Empty,
                PendingAttackTurns = _pendingAttackTurns,
                PendingAttackEffect = _pendingAttackEffect,
                PendingShockPlayerId = _pendingShockPlayerId.HasValue ? _pendingShockPlayerId.Value.ToString() : string.Empty,
                PendingShockDrawCount = _pendingShockDrawCount,
                DrawPileCount = _drawPile.Count,
                TurnDirection = _turnDirection,
                LastComboEffect = _lastComboEffect,
                LastComboCards = _lastComboCards.ToArray(),
                WinnerName = WinnerName,
                LastAction = LastAction,
                Players = new CatPlayerSnapshot[_players.Count]
            };
            for (int i = 0; i < _players.Count; i++)
            {
                Player player = _players[i];
                snapshot.Players[i] = new CatPlayerSnapshot
                {
                    ClientId = player.ClientId.ToString(),
                    DisplayName = player.Name,
                    CharacterId = player.CharacterId,
                    CardCount = player.Cards.Count,
                    TotalCardCount = player.Cards.Count + player.DefuseCount,
                    TurnsRemaining = player.TurnsRemaining,
                    IsCurrentTurn = Phase == CatGamePhase.Playing && i == _currentIndex && !player.IsEliminated,
                    IsEliminated = player.IsEliminated,
                    IsBot = player.IsBot,
                    HasShield = player.HasShield
                };
            }
            return snapshot;
        }

        public CatHandSnapshot CreateHandSnapshot(ulong clientId)
        {
            Player player = FindPlayer(clientId);
            return new CatHandSnapshot
            {
                Cards = player != null ? player.Cards.ToArray() : Array.Empty<ExplodingKittensCard>(),
                PeekedCards = player != null ? player.PeekedCards.ToArray() : Array.Empty<ExplodingKittensCard>(),
                DrawChoices = player != null ? player.PendingDrawChoices.ToArray() : Array.Empty<ExplodingKittensCard>(),
                DefuseCount = player != null && !player.IsEliminated ? player.DefuseCount : 0,
                CanDefuse = player != null && !player.IsEliminated && player.DefuseCount > 0
            };
        }

        private ExplodingKittensCard ChooseBotAction(Player bot)
        {
            if (_players.Count < 2) return null;
            Player next = _players[NextActiveIndex(_currentIndex)];
            bool hasSkip = HasCard(bot, ExplodingKittensEffect.Skip);
            bool hasShuffle = HasCard(bot, ExplodingKittensEffect.Shuffle);
            bool hasSeeFuture = HasCard(bot, ExplodingKittensEffect.SeeFuture);

            // A Peek action is a one-step plan: inspect, then avoid a known bomb if possible.
            if (bot.PeekedCards.Count > 0)
            {
                bool bombIsNext = IsBomb(bot.PeekedCards[0].Effect);
                if (bombIsNext && bot.TurnsRemaining > 1 && hasShuffle)
                    return FindCard(bot, ExplodingKittensEffect.Shuffle);
                if (bombIsNext && bot.TurnsRemaining <= 1 && hasSkip)
                    return FindCard(bot, ExplodingKittensEffect.Skip);
                if (bombIsNext && hasShuffle) return FindCard(bot, ExplodingKittensEffect.Shuffle);
                if (bombIsNext && hasSkip) return FindCard(bot, ExplodingKittensEffect.Skip);
                if (bombIsNext && HasCard(bot, ExplodingKittensEffect.Attack))
                    return FindCard(bot, ExplodingKittensEffect.Attack);
                return null;
            }

            // Save a Skip for danger unless this bot still owes draws from an Attack.
            if (bot.TurnsRemaining > 1 && hasSkip && _random.NextDouble() < 0.75)
                return FindCard(bot, ExplodingKittensEffect.Skip);

            if (HasCard(bot, ExplodingKittensEffect.Favor) &&
                next.Cards.Count > 0 && next.Cards.Count >= bot.Cards.Count)
                return FindCard(bot, ExplodingKittensEffect.Favor);

            if (HasCard(bot, ExplodingKittensEffect.StealTwo) && next.Cards.Count > 0 &&
                next.Cards.Count >= bot.Cards.Count)
                return FindCard(bot, ExplodingKittensEffect.StealTwo);

            if (HasCard(bot, ExplodingKittensEffect.ShedFur) && next.Cards.Count > 0 &&
                (next.Cards.Count >= bot.Cards.Count || next.Cards.Count <= 2))
                return FindCard(bot, ExplodingKittensEffect.ShedFur);

            if (HasCard(bot, ExplodingKittensEffect.SwapHands) && next.Cards.Count > bot.Cards.Count + 1)
                return FindCard(bot, ExplodingKittensEffect.SwapHands);

            if (HasCard(bot, ExplodingKittensEffect.Scavenge) && bot.Cards.Count <= 3 &&
                FindScavengableDiscardIndex(-1) >= 0)
                return FindCard(bot, ExplodingKittensEffect.Scavenge);

            if (HasCard(bot, ExplodingKittensEffect.PawSwipe) && next.DefuseCount > 0)
                return FindCard(bot, ExplodingKittensEffect.PawSwipe);

            if (HasCard(bot, ExplodingKittensEffect.FurStorm) && ActivePlayerCount >= 3 &&
                _players.Count(player => player != bot && !player.IsEliminated && player.Cards.Count > 0) >= 2)
                return FindCard(bot, ExplodingKittensEffect.FurStorm);

            if (HasCard(bot, ExplodingKittensEffect.SnackTime) &&
                (bot.DefuseCount > 0 || bot.HasShield || !_drawPile.Exists(card => IsBomb(card.Effect))) &&
                _random.NextDouble() < 0.75)
                return FindCard(bot, ExplodingKittensEffect.SnackTime);

            if (HasCard(bot, ExplodingKittensEffect.ChooseDraw) &&
                (_drawPile.Count > 0 || _discardPile.Count > 0) && _random.NextDouble() < 0.55)
                return FindCard(bot, ExplodingKittensEffect.ChooseDraw);

            if (HasCard(bot, ExplodingKittensEffect.SwapPaws) &&
                bot.Cards.Count > 1 && next.Cards.Count > bot.Cards.Count)
                return FindCard(bot, ExplodingKittensEffect.SwapPaws);

            if (HasCard(bot, ExplodingKittensEffect.Attack) &&
                (next.DefuseCount == 0 || _random.NextDouble() < 0.55))
                return FindCard(bot, ExplodingKittensEffect.Attack);

            if (HasCard(bot, ExplodingKittensEffect.ElectricShock) &&
                (!HasCard(next, ExplodingKittensEffect.CounterAttack) || _random.NextDouble() < 0.4))
                return FindCard(bot, ExplodingKittensEffect.ElectricShock);

            if (HasCard(bot, ExplodingKittensEffect.Shield) && !bot.HasShield && _random.NextDouble() < 0.45)
                return FindCard(bot, ExplodingKittensEffect.Shield);

            if (HasCard(bot, ExplodingKittensEffect.PassAround) && _players.Count >= 3 && _random.NextDouble() < 0.38)
                return FindCard(bot, ExplodingKittensEffect.PassAround);

            if (HasCard(bot, ExplodingKittensEffect.Reverse) && ActivePlayerCount >= 3)
            {
                Player secondNext = _players[NextActiveIndex(NextActiveIndex(_currentIndex))];
                if (secondNext.Cards.Count < next.Cards.Count && _random.NextDouble() < 0.55)
                    return FindCard(bot, ExplodingKittensEffect.Reverse);
            }

            // Looking ahead is useful when an avoid or shuffle card can answer a bomb.
            if (hasSeeFuture && (hasSkip || hasShuffle) && _random.NextDouble() < 0.65)
                return FindCard(bot, ExplodingKittensEffect.SeeFuture);

            return null;
        }

        private int[] ChooseBotColorCombo(Player bot, out ExplodingKittensEffect effect)
        {
            effect = ExplodingKittensEffect.ColorCard;
            List<ExplodingKittensCard> colored = bot.Cards
                .Where(card => card.Effect == ExplodingKittensEffect.ColorCard).ToList();
            if (colored.Count < 2) return null;

            List<List<ExplodingKittensCard>> groups = colored
                .GroupBy(card => card.ColorId)
                .Select(group => group.ToList()).ToList();
            Player next = _players[NextActiveIndex(_currentIndex)];

            if (groups.Count >= 4 && ActivePlayerCount >= 3)
            {
                ExplodingKittensCard[] cards = groups.Take(4).Select(group => group[0]).ToArray();
                if (TryGetColorComboEffect(cards, out effect) && effect == ExplodingKittensEffect.FurStorm &&
                    _players.Any(player => player != bot && !player.IsEliminated && player.Cards.Count > 0))
                    return cards.Select(card => card.Id).ToArray();
            }

            List<ExplodingKittensCard> fourSame = groups.FirstOrDefault(group => group.Count >= 4);
            if (fourSame != null && next.Cards.Count > Math.Max(0, bot.Cards.Count - 4))
            {
                ExplodingKittensCard[] cards = fourSame.Take(4).ToArray();
                if (TryGetColorComboEffect(cards, out effect)) return cards.Select(card => card.Id).ToArray();
            }

            List<ExplodingKittensCard> threeSame = groups.FirstOrDefault(group => group.Count >= 3);
            if (threeSame != null && next.Cards.Count > 0)
            {
                ExplodingKittensCard[] cards = threeSame.Take(3).ToArray();
                if (TryGetColorComboEffect(cards, out effect)) return cards.Select(card => card.Id).ToArray();
            }

            if (groups.Count >= 3 && !bot.HasShield)
            {
                ExplodingKittensCard[] cards = groups.Take(3).Select(group => group[0]).ToArray();
                if (TryGetColorComboEffect(cards, out effect)) return cards.Select(card => card.Id).ToArray();
            }

            if (groups.Count >= 2 && next.Cards.Count > 0)
            {
                ExplodingKittensCard[] cards = new[] { groups[0][0], groups[1][0] };
                if (TryGetColorComboEffect(cards, out effect)) return cards.Select(card => card.Id).ToArray();
            }

            List<ExplodingKittensCard> twoSame = groups.FirstOrDefault(group => group.Count >= 2);
            if (twoSame != null)
            {
                ExplodingKittensCard[] cards = twoSame.Take(2).ToArray();
                if (TryGetColorComboEffect(cards, out effect)) return cards.Select(card => card.Id).ToArray();
            }
            return null;
        }

        private static bool HasCard(Player player, ExplodingKittensEffect effect)
        {
            return player.Cards.Exists(card => card.Effect == effect);
        }

        private static ExplodingKittensCard FindCard(Player player, ExplodingKittensEffect effect)
        {
            return player.Cards.Find(card => card.Effect == effect);
        }

        private void BuildActionDeck()
        {
            AddCards(ExplodingKittensEffect.Attack, 10);
            AddCards(ExplodingKittensEffect.Skip, 9);
            AddCards(ExplodingKittensEffect.Shuffle, 7);
            AddCards(ExplodingKittensEffect.SeeFuture, 8);
            AddCards(ExplodingKittensEffect.Favor, 8);
            AddCards(ExplodingKittensEffect.SwapPaws, 7);
            AddCards(ExplodingKittensEffect.Reverse, 7);
            AddCards(ExplodingKittensEffect.Shield, 8);
            AddCards(ExplodingKittensEffect.StealTwo, 6);
            AddCards(ExplodingKittensEffect.PassAround, 6);
            AddCards(ExplodingKittensEffect.SwapHands, 5);
            AddCards(ExplodingKittensEffect.ShedFur, 6);
            AddCards(ExplodingKittensEffect.Scavenge, 5);
            AddCards(ExplodingKittensEffect.PawSwipe, 5);
            AddCards(ExplodingKittensEffect.FurStorm, 4);
            AddCards(ExplodingKittensEffect.SnackTime, 6);
            AddCards(ExplodingKittensEffect.CounterAttack, 8);
            AddCards(ExplodingKittensEffect.ElectricShock, 6);
            AddCards(ExplodingKittensEffect.ChooseDraw, 6);
            AddCards(ExplodingKittensEffect.Defuse, Math.Max(10, _players.Count + 4));
            AddColorCards(CatCardColor.Red, 6);
            AddColorCards(CatCardColor.Blue, 6);
            AddColorCards(CatCardColor.Green, 6);
            AddColorCards(CatCardColor.Yellow, 6);
        }

        private void AddColorCards(CatCardColor color, int count)
        {
            for (int number = 1; number <= count; number++)
                _drawPile.Add(new ExplodingKittensCard(_nextCardId++, ExplodingKittensEffect.ColorCard)
                {
                    ColorId = (int)color,
                    Number = number
                });
        }

        private int FindScavengableDiscardIndex(int excludedCardId)
        {
            int eligibleCount = 0;
            int chosenIndex = -1;
            for (int i = 0; i < _discardPile.Count; i++)
            {
                ExplodingKittensCard candidate = _discardPile[i];
                if (candidate.Id == excludedCardId ||
                    candidate.Effect == ExplodingKittensEffect.Defuse || IsBomb(candidate.Effect)) continue;
                eligibleCount++;
                if (_random.Next(eligibleCount) == 0) chosenIndex = i;
            }
            return chosenIndex;
        }

        private void AddCards(ExplodingKittensEffect effect, int count)
        {
            for (int i = 0; i < count; i++) AddCard(effect);
        }

        private void AddCard(ExplodingKittensEffect effect)
        {
            _drawPile.Add(new ExplodingKittensCard(_nextCardId++, effect));
        }

        private ExplodingKittensCard TakeFromDrawPile()
        {
            if (_drawPile.Count == 0 && _discardPile.Count > 0)
            {
                _drawPile.AddRange(_discardPile);
                _discardPile.Clear();
                Shuffle(_drawPile);
            }
            if (_drawPile.Count == 0) return null;
            int last = _drawPile.Count - 1;
            ExplodingKittensCard card = _drawPile[last];
            _drawPile.RemoveAt(last);
            return card;
        }

        private void GiveCard(Player player, ExplodingKittensCard card)
        {
            if (card.Effect == ExplodingKittensEffect.Defuse) player.DefuseCount++;
            else player.Cards.Add(card);
        }

        private void ConsumeTurn(Player player)
        {
            player.PeekedCards.Clear();
            player.TurnsRemaining--;
            if (player.TurnsRemaining > 0)
            {
                LastAction += $" {player.Name} còn {player.TurnsRemaining} lượt phải rút.";
                return;
            }
            player.TurnsRemaining = 1;
            AdvanceToNextPlayer();
        }

        private void AdvanceToNextPlayer()
        {
            if (_players.Count == 0) return;
            _currentIndex = NextActiveIndex(_currentIndex);
            _players[_currentIndex].BotActionPlayedThisTurn = false;
            _players[_currentIndex].PeekedCards.Clear();
        }

        private int NextActiveIndex(int from)
        {
            if (_players.Count == 0) return 0;
            for (int step = 1; step <= _players.Count; step++)
            {
                int index = (from + _turnDirection * step) % _players.Count;
                if (index < 0) index += _players.Count;
                if (!_players[index].IsEliminated) return index;
            }
            return from;
        }

        private void PassOneCardAroundTable()
        {
            List<Player> activePlayers = _players.Where(player => !player.IsEliminated).ToList();
            if (activePlayers.Count < 2)
            {
                LastAction = "Chưa đủ mèo để dùng CHUYỀN BÀI.";
                return;
            }

            var passedCards = new List<ExplodingKittensCard>(activePlayers.Count);
            for (int i = 0; i < activePlayers.Count; i++)
            {
                Player player = activePlayers[i];
                if (player.Cards.Count == 0)
                {
                    passedCards.Add(null);
                    continue;
                }
                int cardIndex = _random.Next(player.Cards.Count);
                passedCards.Add(player.Cards[cardIndex]);
                player.Cards.RemoveAt(cardIndex);
            }

            for (int i = 0; i < activePlayers.Count; i++)
            {
                ExplodingKittensCard card = passedCards[i];
                if (card == null) continue;
                int targetIndex = (i + _turnDirection + activePlayers.Count) % activePlayers.Count;
                GiveCard(activePlayers[targetIndex], card);
            }
            LastAction = $"{CurrentPlayer.Name} đánh CHUYỀN BÀI! Mỗi mèo chuyền một lá theo chiều chơi.";
        }

        private void Eliminate(Player player, string reason)
        {
            ReturnPendingDrawChoices(player);
            if (_pendingShockPlayerId == player.ClientId) ClearPendingShock();
            player.IsEliminated = true;
            player.Cards.Clear();
            player.PeekedCards.Clear();
            player.DefuseCount = 0;
            player.HasShield = false;
            player.TurnsRemaining = 0;
            LastAction = $"{player.Name} {reason}";
        }

        private void ReturnPendingDrawChoices(Player player, int selectedCardId = -1)
        {
            if (player == null || player.PendingDrawChoices.Count == 0) return;
            for (int i = 0; i < player.PendingDrawChoices.Count; i++)
            {
                ExplodingKittensCard card = player.PendingDrawChoices[i];
                if (card.Id != selectedCardId) _drawPile.Add(card);
            }
            player.PendingDrawChoices.Clear();
            Shuffle(_drawPile);
        }

        private void CheckForWinner()
        {
            if (ActivePlayerCount > 1) return;
            Phase = CatGamePhase.Finished;
            Player winner = _players.FirstOrDefault(player => !player.IsEliminated);
            WinnerName = winner != null ? winner.Name : string.Empty;
            LastAction = winner != null
                ? $"{winner.Name} là mèo sống sót cuối cùng và chiến thắng!"
                : "Không còn mèo nào sống sót.";
        }

        private bool IsPlayersTurn(ulong actorId, out string error)
        {
            error = string.Empty;
            if (Phase != CatGamePhase.Playing)
            {
                error = "Ván chơi chưa bắt đầu.";
                return false;
            }
            if (!CurrentClientId.HasValue || CurrentClientId.Value != actorId)
            {
                error = "Chưa đến lượt bạn.";
                return false;
            }
            return true;
        }

        private void Shuffle(List<ExplodingKittensCard> cards)
        {
            for (int i = cards.Count - 1; i > 0; i--)
            {
                int other = _random.Next(i + 1);
                ExplodingKittensCard temp = cards[i];
                cards[i] = cards[other];
                cards[other] = temp;
            }
        }

        private int IndexOf(ulong clientId)
        {
            for (int i = 0; i < _players.Count; i++) if (_players[i].ClientId == clientId) return i;
            return 0;
        }

        private Player FindPlayer(ulong clientId) => _players.FirstOrDefault(player => player.ClientId == clientId);
        private Player CurrentPlayer => _players[_currentIndex];
        private static int NormalizeCharacter(int id) => ((id % CatCharacterCatalog.Count) + CatCharacterCatalog.Count) % CatCharacterCatalog.Count;
        private static string CleanName(string name)
        {
            string value = string.IsNullOrWhiteSpace(name) ? "Người chơi" : name.Trim();
            return value.Length > 18 ? value.Substring(0, 18) : value;
        }

        public static string CardName(ExplodingKittensEffect effect)
        {
            switch (effect)
            {
                case ExplodingKittensEffect.Attack: return "TẤN CÔNG";
                case ExplodingKittensEffect.Skip: return "BỎ LƯỢT";
                case ExplodingKittensEffect.Shuffle: return "XÀO BÀI";
                case ExplodingKittensEffect.SeeFuture: return "SOI TƯƠNG LAI";
                case ExplodingKittensEffect.Favor: return "XIN MỘT LÁ";
                case ExplodingKittensEffect.SwapPaws: return "ĐỔI MÓNG";
                case ExplodingKittensEffect.ExplodingCat: return "MÈO NỔ";
                case ExplodingKittensEffect.Defuse: return "GỠ BOM";
                case ExplodingKittensEffect.Reverse: return "ĐẢO CHIỀU";
                case ExplodingKittensEffect.Shield: return "ÁO GIÁP MÈO";
                case ExplodingKittensEffect.StealTwo: return "CÀO HAI LÁ";
                case ExplodingKittensEffect.PassAround: return "CHUYỀN BÀI";
                case ExplodingKittensEffect.SwapHands: return "ĐỔI TAY";
                case ExplodingKittensEffect.ShedFur: return "RỤNG LÔNG";
                case ExplodingKittensEffect.Scavenge: return "ĐÀO KHO";
                case ExplodingKittensEffect.PawSwipe: return "MÓC GỠ BOM";
                case ExplodingKittensEffect.FurStorm: return "BÃO LÔNG";
                case ExplodingKittensEffect.SnackTime: return "CÁ HỘP";
                case ExplodingKittensEffect.ColorCard: return "MÈO MÀU";
                case ExplodingKittensEffect.CounterAttack: return "CHẶN ĐÒN";
                case ExplodingKittensEffect.ElectricShock: return "CHÍCH ĐIỆN";
                case ExplodingKittensEffect.SmokeBomb: return "BOM KHÓI";
                case ExplodingKittensEffect.FurBomb: return "BOM LÔNG";
                case ExplodingKittensEffect.ChooseDraw: return "BỐC TỰ CHỌN";
                default: return "LÁ BÀI";
            }
        }

        public static string CardEmoji(ExplodingKittensEffect effect)
        {
            switch (effect)
            {
                case ExplodingKittensEffect.Attack: return "💥";
                case ExplodingKittensEffect.Skip: return "🏃";
                case ExplodingKittensEffect.Shuffle: return "🌀";
                case ExplodingKittensEffect.SeeFuture: return "🔮";
                case ExplodingKittensEffect.Favor: return "🐾";
                case ExplodingKittensEffect.SwapPaws: return "🧤";
                case ExplodingKittensEffect.ExplodingCat: return "💣";
                case ExplodingKittensEffect.Defuse:
                case ExplodingKittensEffect.Shield: return "🛡️";
                case ExplodingKittensEffect.Reverse: return "🔄";
                case ExplodingKittensEffect.StealTwo: return "🐾";
                case ExplodingKittensEffect.PassAround: return "🔁";
                case ExplodingKittensEffect.SwapHands: return "🃏";
                case ExplodingKittensEffect.ShedFur: return "🐈";
                case ExplodingKittensEffect.Scavenge: return "🔎";
                case ExplodingKittensEffect.PawSwipe: return "🛡️";
                case ExplodingKittensEffect.FurStorm: return "🌪️";
                case ExplodingKittensEffect.SnackTime: return "🐟";
                case ExplodingKittensEffect.ColorCard: return "🐱";
                case ExplodingKittensEffect.CounterAttack: return "🛑";
                case ExplodingKittensEffect.ElectricShock: return "⚡";
                case ExplodingKittensEffect.SmokeBomb: return "💨";
                case ExplodingKittensEffect.FurBomb: return "💣";
                case ExplodingKittensEffect.ChooseDraw: return "🃏";
                default: return "🐱";
            }
        }

        public static string CardRule(ExplodingKittensEffect effect)
        {
            switch (effect)
            {
                case ExplodingKittensEffect.Attack: return "Người kế tiếp nhận 2 lượt bốc. Có thể chồng thêm TẤN CÔNG (+2 lượt mỗi lá) hoặc dùng CHẶN ĐÒN.";
                case ExplodingKittensEffect.Skip: return "Kết thúc lượt mà không rút.";
                case ExplodingKittensEffect.Shuffle: return "Xáo lại chồng bài rút.";
                case ExplodingKittensEffect.SeeFuture: return "Xem trước 3 lá trên cùng.";
                case ExplodingKittensEffect.Favor: return "Xin ngẫu nhiên 1 lá người kế tiếp.";
                case ExplodingKittensEffect.SwapPaws: return "Tráo ngẫu nhiên 1 lá với người kế.";
                case ExplodingKittensEffect.ExplodingCat: return "Rút trúng là bị loại nếu không có Gỡ Bom.";
                case ExplodingKittensEffect.Defuse: return "Dùng khi rút trúng Mèo Nổ.";
                case ExplodingKittensEffect.Reverse: return "Đổi chiều chơi cho các lượt tiếp theo.";
                case ExplodingKittensEffect.Shield: return "Chặn một đòn Tấn Công hoặc một Mèo Nổ.";
                case ExplodingKittensEffect.StealTwo: return "Lấy ngẫu nhiên tối đa 2 lá của người kế.";
                case ExplodingKittensEffect.PassAround: return "Mỗi mèo chuyền 1 lá theo chiều chơi.";
                case ExplodingKittensEffect.SwapHands: return "Đổi toàn bộ bài chức năng với người kế; Gỡ Bom được giữ riêng.";
                case ExplodingKittensEffect.ShedFur: return "Người kế bỏ ngẫu nhiên 1 lá chức năng.";
                case ExplodingKittensEffect.Scavenge: return "Nhặt ngẫu nhiên 1 lá chức năng từ chồng bỏ.";
                case ExplodingKittensEffect.PawSwipe: return "Lấy 1 Gỡ Bom của người kế nếu họ có.";
                case ExplodingKittensEffect.FurStorm: return "Mỗi đối thủ còn bài bỏ ngẫu nhiên 1 lá.";
                case ExplodingKittensEffect.SnackTime: return "Rút thêm 1 lá ngay; Mèo Nổ vẫn phải xử lý.";
                case ExplodingKittensEffect.ColorCard: return "Ghép 2–4 lá màu để kích hoạt kỹ năng bộ.";
                case ExplodingKittensEffect.CounterAttack: return "Phản đòn khi bị Tấn Công hoặc Chích Điện.";
                case ExplodingKittensEffect.ElectricShock: return "Bốc từng lá; sau mỗi lá có 50% bốc tiếp 1 lá. Có thể bị CHẶN ĐÒN hoặc chuyển thành TẤN CÔNG.";
                case ExplodingKittensEffect.SmokeBomb: return "Nếu không Gỡ Bom, bỏ ngẫu nhiên 1 lá trên tay.";
                case ExplodingKittensEffect.FurBomb: return "Nếu không Gỡ Bom, bỏ ngẫu nhiên tối đa 2 lá trên tay.";
                case ExplodingKittensEffect.ChooseDraw: return "Xem 3 lá đầu, chọn 1 lá nhận vào tay; 2 lá kia được xáo lại. Lượt bốc này kết thúc lượt.";
                default: return "Lá chức năng đặc biệt.";
            }
        }

        public static int CardTint(ExplodingKittensEffect effect)
        {
            return (int)effect;
        }
    }
}
