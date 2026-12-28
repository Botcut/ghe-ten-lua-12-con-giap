using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TikTokBattleChaos.Core;

namespace TikTokBattleChaos.Tests.EditMode
{
    [TestFixture]
    public class RocketChairGameTests
    {
        [Test]
        public void StartMatch_CreatesLargeBalanced96CardDeck_AndCsprngVaries()
        {
            var e1 = new RocketChairGameEngine();
            e1.StartNewOfflineMatch("Minh", 3, botCount: 3, deterministicSeed: 101);

            Assert.AreEqual(4, e1.Players.Count);
            foreach (var p in e1.Players)
            {
                Assert.AreEqual(6, p.Hand.Count, "Every player starts with 1 DapLua + 5 action cards.");
                Assert.GreaterOrEqual(p.CountCards(RocketCardType.DapLua), 1);
                Assert.AreEqual(0, p.FuseTurns);
                Assert.AreEqual(2, p.MaxFuseMemory);
                Assert.IsFalse(p.IsOiled);
            }

            int total = e1.DrawPile.Count + e1.Players.Sum(p => p.Hand.Count);
            Assert.AreEqual(96, total, "4-player v2.0 balanced deck must total 96 cards.");
            Assert.AreEqual(6, e1.DrawPile.Count(c => c.Type == RocketCardType.DotLua));
            Assert.AreEqual(6, e1.DrawPile.Count(c => c.Type == RocketCardType.DoDau));

            // Verify 100% unbiased CSPRNG produces distinct shuffles across unseeded matches
            var a = new RocketChairGameEngine();
            a.StartNewOfflineMatch("A", 0, botCount: 3, deterministicSeed: null);
            var b = new RocketChairGameEngine();
            b.StartNewOfflineMatch("B", 0, botCount: 3, deterministicSeed: null);
            bool different = !a.DrawPile.Select(c => c.Type).SequenceEqual(b.DrawPile.Select(c => c.Type));
            Assert.IsTrue(different, "Unseeded CSPRNG shuffles must produce distinct card orders.");
        }

        [Test]
        public void FuseCountdown_TicksAtTurnStart_AndDapLuaDoesNotResetShortenedFuse()
        {
            var engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("Minh", 3, botCount: 2, deterministicSeed: 88);
            var p0 = engine.Players[0];
            var p1 = engine.Players[1];
            p0.Hand.Clear();
            p0.Hand.Add(new RocketCard(800, RocketCardType.DapLua));
            p1.Hand.Clear();
            p1.FuseTurns = 2;

            // Turn moves from p0 -> p1: p1's fuse ticks 2 -> 1 (MaxFuseMemory permanently drops to 1!)
            engine.DrawPile.Insert(0, new RocketCard(901, RocketCardType.XaoTronTuongLai));
            Assert.IsTrue(engine.DrawCard(0, out _));
            Assert.AreEqual(1, engine.CurrentPlayerId);
            Assert.AreEqual(1, p1.FuseTurns);
            Assert.AreEqual(1, p1.MaxFuseMemory, "Burning down to 1 round must shorten MaxFuseMemory to 1.");

            // p1 uses DapLua to extinguish safely -> fire out, BUT MaxFuseMemory MUST STAY 1!
            var dap = new RocketCard(902, RocketCardType.DapLua);
            p1.Hand.Add(dap);
            Assert.IsTrue(engine.PlayCard(1, dap.Id, -1, out _));
            Assert.AreEqual(0, p1.FuseTurns);
            Assert.AreEqual(1, p1.MaxFuseMemory, "DapLua must NOT reset shortened fuse memory!");

            // p1 draws DotLua again without DapLua -> fuse must resume at 1 (not 2!)
            engine.DrawPile.Insert(0, new RocketCard(903, RocketCardType.DotLua));
            Assert.IsTrue(engine.DrawCard(1, out _));
            Assert.AreEqual(1, p1.FuseTurns, "Re-ignited chair with shortened fuse must start at 1 round.");
        }

        [Test]
        public void FireOilCombo_Case1_BurningThenDoDau_LaunchesImmediately_BlocksParachute()
        {
            var engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 12);
            var p0 = engine.Players[0];
            p0.Hand.Clear();
            p0.Hand.Add(new RocketCard(801, RocketCardType.DapLua));
            p0.Hand.Add(new RocketCard(802, RocketCardType.DuCuuSinh));
            p0.FuseTurns = 2;

            engine.DrawPile.Insert(0, new RocketCard(910, RocketCardType.DoDau));
            Assert.IsTrue(engine.DrawCard(0, out _));

            Assert.IsTrue(p0.IsEliminated, "Burning + DoDau must launch immediately without DapLua or Parachute!");
            Assert.IsTrue(engine.EventLog.Any(e => (RocketAnimEventKind)e.Kind == RocketAnimEventKind.OilFireLaunch));
        }

        [Test]
        public void FireOilCombo_Case2_DoDauOnlyOils_TamXaPhongCleans_OiledThenDotLuaBurnsBoth()
        {
            var engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 15);
            var p0 = engine.Players[0];
            var p1 = engine.Players[1];
            p0.Hand.Clear();
            p1.Hand.Clear();

            // Drawing DoDau on clean chair ONLY pours oil (never ignites!)
            engine.DrawPile.Insert(0, new RocketCard(920, RocketCardType.DoDau));
            Assert.IsTrue(engine.DrawCard(0, out _));
            Assert.IsTrue(p0.IsOiled);
            Assert.AreEqual(0, p0.FuseTurns, "DoDau alone must NOT ignite fire.");
            Assert.IsFalse(p0.IsEliminated);

            // p1 draws safe so turn returns to p0
            engine.DrawPile.Insert(0, new RocketCard(921, RocketCardType.XaoTronTuongLai));
            Assert.IsTrue(engine.DrawCard(1, out _));

            // TamXaPhong removes oil completely!
            var soap = new RocketCard(922, RocketCardType.TamXaPhong);
            p0.Hand.Add(soap);
            Assert.IsTrue(engine.PlayCard(0, soap.Id, -1, out _));
            Assert.IsFalse(p0.IsOiled, "TamXaPhong must wash off oil.");

            // Re-oil p0, give Parachute + DapLua, then draw DotLua -> BOTH rocket & person burn -> instant launch!
            p0.IsOiled = true;
            p0.Hand.Add(new RocketCard(923, RocketCardType.DapLua));
            p0.Hand.Add(new RocketCard(924, RocketCardType.DuCuuSinh));
            engine.DrawPile.Insert(0, new RocketCard(925, RocketCardType.DotLua));
            Assert.IsTrue(engine.DrawCard(0, out _));

            Assert.IsTrue(p0.IsEliminated, "Oiled + DotLua must launch immediately with NO defuse and NO parachute!");
            Assert.IsTrue(engine.EventLog.Any(e =>
                (RocketAnimEventKind)e.Kind == RocketAnimEventKind.OilFireLaunch && e.IsOilAndPersonFire));
        }

        [Test]
        public void DuCuuSinh_AutoRescuesPureDotLuaLaunch_AndResetsChairTo2()
        {
            var engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 20);
            var p0 = engine.Players[0];
            var p1 = engine.Players[1];
            p1.Hand.Clear();
            p1.Hand.Add(new RocketCard(930, RocketCardType.DuCuuSinh));
            p1.FuseTurns = 1;
            p1.MaxFuseMemory = 1;

            // p0 ends turn -> p1's turn starts -> fuse ticks 1 -> 0 -> Parachute auto-triggers!
            engine.DrawPile.Insert(0, new RocketCard(931, RocketCardType.XaoTronTuongLai));
            Assert.IsTrue(engine.DrawCard(0, out _));

            Assert.IsFalse(p1.IsEliminated, "DuCuuSinh must rescue pure DotLua launch!");
            Assert.AreEqual(0, p1.FuseTurns);
            Assert.AreEqual(2, p1.MaxFuseMemory, "New chair from Parachute must reset MaxFuseMemory to 2!");
            Assert.AreEqual(0, p1.CountCards(RocketCardType.DuCuuSinh), "Parachute card is consumed.");
            Assert.IsTrue(engine.EventLog.Any(e => (RocketAnimEventKind)e.Kind == RocketAnimEventKind.ParachuteRescue));
        }

        [Test]
        public void QuatGio_LowersAllBurningFusesWithoutReversing_AndDaoChieuReversesOnly()
        {
            var engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("Minh", 3, botCount: 3, deterministicSeed: 22);
            engine.Players[1].Hand.Clear();
            engine.Players[1].FuseTurns = 2;
            engine.Players[2].Hand.Clear();
            engine.Players[2].FuseTurns = 1;
            var fan = new RocketCard(940, RocketCardType.QuatGio);
            var rev = new RocketCard(941, RocketCardType.DaoChieu);
            engine.Players[0].Hand.Add(fan);
            engine.Players[0].Hand.Add(rev);

            Assert.IsTrue(engine.PlayCard(0, fan.Id, -1, out _, skipReactionWindow: true));
            Assert.AreEqual(1, engine.PlayDirection, "QuatGio must NOT reverse play direction anymore.");
            Assert.AreEqual(1, engine.Players[1].FuseTurns);
            Assert.IsTrue(engine.Players[2].IsEliminated, "Burning fuse 1 fanned by QuatGio must launch!");

            Assert.IsTrue(engine.PlayCard(0, rev.Id, -1, out _, skipReactionWindow: true));
            Assert.AreEqual(-1, engine.PlayDirection, "DaoChieu must reverse play direction.");
        }

        [Test]
        public void PriorityReactionWindow_CancelMeme_AndCounterSwap_WorkBeforeAttackResolves()
        {
            var engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("P0", 0, botCount: 1, deterministicSeed: 31);
            var p0 = engine.Players[0];
            var p1 = engine.Players[1];
            p1.IsBot = false; // Human rival so ReactionWindow stays open for explicit control!
            p0.Hand.Clear();
            p1.Hand.Clear();

            // 1. Test Cancel ("STOP") cancelling DaoChieu
            var rev = new RocketCard(950, RocketCardType.DaoChieu);
            var stop = new RocketCard(951, RocketCardType.ChanDon, 3); // STOP!
            p0.Hand.Add(rev);
            p1.Hand.Add(stop);

            Assert.IsTrue(engine.PlayCard(0, rev.Id, -1, out _));
            Assert.AreEqual(RocketInteractionKind.ReactionWindow, engine.ActiveInteraction);
            Assert.AreEqual(1, engine.PlayDirection, "Card must NOT resolve before ReactionWindow closes!");
            Assert.IsTrue(engine.CanPlayerReactCancel(1));

            Assert.IsTrue(engine.PlayCard(1, stop.Id, -1, out _));
            Assert.AreEqual(RocketInteractionKind.None, engine.ActiveInteraction);
            Assert.AreEqual(1, engine.PlayDirection, "Cancelled DaoChieu must not reverse direction.");

            // 2. Test Counter ("Hoán đổi thân phận") reversing NiemVuiNhanDoi back onto p0!
            var gift = new RocketCard(952, RocketCardType.NiemVuiNhanDoi);
            var counter = new RocketCard(953, RocketCardType.PhanDon, 0);
            p0.Hand.Add(gift);
            p1.Hand.Add(counter);

            Assert.IsTrue(engine.PlayCard(0, gift.Id, -1, out _));
            Assert.AreEqual(RocketInteractionKind.ReactionWindow, engine.ActiveInteraction);
            Assert.IsTrue(engine.CanPlayerReactCounter(1));

            Assert.IsTrue(engine.PlayCard(1, counter.Id, -1, out _));
            Assert.AreEqual(0, engine.CurrentPlayerId, "Countered NiemVuiNhanDoi must force attacker p0 to take 2 turns!");
            Assert.AreEqual(2, p0.TurnsRemaining);
            Assert.IsTrue(engine.EventLog.Any(e => (RocketAnimEventKind)e.Kind == RocketAnimEventKind.CounterSwapAttack));
        }

        [Test]
        public void AttackStacking_NiemVuiStacks_AndPhatSungStacksOnlyUnderNiemVui()
        {
            var engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("P0", 0, botCount: 2, deterministicSeed: 40);
            var p0 = engine.Players[0];
            var p1 = engine.Players[1];
            var p2 = engine.Players[2];
            p0.Hand.Clear(); p1.Hand.Clear(); p2.Hand.Clear();

            // Put safe cards on top of draw pile
            for (int i = 0; i < 8; i++) engine.DrawPile.Insert(0, new RocketCard(960 + i, RocketCardType.XaoTronTuongLai));

            // p0 attacks p1 with NiemVuiNhanDoi -> p1 has 2 turns & InNormalAttackChain=true
            var a1 = new RocketCard(970, RocketCardType.NiemVuiNhanDoi);
            p0.Hand.Add(a1);
            Assert.IsTrue(engine.PlayCard(0, a1.Id, -1, out _, skipReactionWindow: true));
            Assert.AreEqual(1, engine.CurrentPlayerId);
            Assert.AreEqual(2, p1.TurnsRemaining);
            Assert.IsTrue(p1.InNormalAttackChain);

            // p1 chains PhatSungBatNgo onto p2 -> stacks 2+2 = 4 cards directly into p2's hand!
            var sniper = new RocketCard(971, RocketCardType.PhatSungBatNgo);
            p1.Hand.Add(sniper);
            int p2Before = p2.Hand.Count;
            Assert.IsTrue(engine.PlayCard(1, sniper.Id, p2.Id, out _, skipReactionWindow: true));
            Assert.AreEqual(p2Before + 4, p2.Hand.Count, "PhatSungBatNgo played while under NiemVuiNhanDoi must stack (2+2=4 cards)!");
            Assert.IsFalse(p2.InNormalAttackChain, "Targeted sniper does not create a normal attack chain.");
        }

        [Test]
        public void ChichDien_CanBeEscapedOrReflectedDuringShock()
        {
            var engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("P0", 0, botCount: 1, deterministicSeed: 55);
            var p0 = engine.Players[0];
            var p1 = engine.Players[1];
            p1.IsBot = false;
            p0.Hand.Clear(); p1.Hand.Clear();

            var zap = new RocketCard(980, RocketCardType.ChichDien);
            p0.Hand.Add(zap);
            Assert.IsTrue(engine.PlayCard(0, zap.Id, -1, out _, skipReactionWindow: true));
            Assert.AreEqual(1, engine.ShockTargetId);
            Assert.AreEqual(1, engine.CurrentPlayerId);

            // p1 receives a PhanDon mid-shock and plays it -> reflects shock straight onto p0!
            var reflect = new RocketCard(981, RocketCardType.PhanDon, 1);
            p1.Hand.Add(reflect);
            Assert.IsTrue(engine.PlayCard(1, reflect.Id, -1, out _));
            Assert.AreEqual(0, engine.ShockTargetId, "PhanDon during shock must reflect shock onto original attacker!");
            Assert.AreEqual(0, engine.CurrentPlayerId);

            // p0 escapes with ChanDon!
            var cancel = new RocketCard(982, RocketCardType.ChanDon, 0);
            p0.Hand.Add(cancel);
            Assert.IsTrue(engine.PlayCard(0, cancel.Id, -1, out _));
            Assert.AreEqual(-1, engine.ShockTargetId, "ChanDon during shock must cancel shock cleanly!");
        }

        [Test]
        public void HoiChieuTroiMua_Unblockable_Forces5DrawsOnRandomAlivePlayer()
        {
            var engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("P0", 0, botCount: 2, deterministicSeed: 60);
            foreach (var p in engine.Players)
            {
                p.IsBot = false;
                p.Hand.Clear();
                p.Hand.Add(new RocketCard(990 + p.Id, RocketCardType.ChanDon, 0));
                p.Hand.Add(new RocketCard(995 + p.Id, RocketCardType.PhanDon, 0));
            }
            for (int i = 0; i < 6; i++) engine.DrawPile.Insert(0, new RocketCard(1000 + i, RocketCardType.XaoTronTuongLai));

            var rain = new RocketCard(1010, RocketCardType.HoiChieuTroiMua);
            engine.Players[0].Hand.Add(rain);
            int beforeTotal = engine.Players.Sum(p => p.Hand.Count) - 1; // excluding played rain card

            Assert.IsTrue(engine.PlayCard(0, rain.Id, -1, out _));
            Assert.AreEqual(RocketInteractionKind.None, engine.ActiveInteraction, "HoiChieuTroiMua must bypass ReactionWindow (unblockable)!");
            Assert.AreEqual(beforeTotal + 5, engine.Players.Sum(p => p.Hand.Count), "Exactly 5 cards must be forced onto the struck player.");
        }

        [Test]
        public void ThreePeekTiers_AndThreeStealTiers_PreserveStrictPrivacy()
        {
            var engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("P0", 0, botCount: 1, deterministicSeed: 70);
            var p0 = engine.Players[0];
            var p1 = engine.Players[1];
            p1.IsBot = false;
            p0.Hand.Clear(); p1.Hand.Clear();

            var cTop1 = new RocketCard(1101, RocketCardType.DapLua);
            var cTop2 = new RocketCard(1102, RocketCardType.QuatGio);
            var cTop3 = new RocketCard(1103, RocketCardType.TamXaPhong);
            engine.DrawPile.Insert(0, cTop3);
            engine.DrawPile.Insert(0, cTop2);
            engine.DrawPile.Insert(0, cTop1);

            // 1. ThienNhan (5 steps) + Privacy check
            var eye = new RocketCard(1110, RocketCardType.ThienNhan);
            p0.Hand.Add(eye);
            Assert.IsTrue(engine.PlayCard(0, eye.Id, -1, out _, skipReactionWindow: true));
            Assert.AreEqual(RocketInteractionKind.HeavenEyeStep, engine.ActiveInteraction);
            Assert.AreEqual(1, engine.CreatePrivateSnapshot(0).PrivateRevealCards.Length);
            Assert.AreEqual(0, engine.CreatePrivateSnapshot(1).PrivateRevealCards.Length, "Opponent must NEVER receive owner's peek cards!");
            for (int step = 0; step < 5; step++) Assert.IsTrue(engine.AdvanceHeavenEye(0));
            Assert.AreEqual(RocketInteractionKind.None, engine.ActiveInteraction);

            // 2. TietLoCoDuyen (Reorder top 3)
            var but = new RocketCard(1111, RocketCardType.TietLoCoDuyen);
            p0.Hand.Add(but);
            Assert.IsTrue(engine.PlayCard(0, but.Id, -1, out _, skipReactionWindow: true));
            Assert.IsTrue(engine.ResolveButReorder(0, new[] { cTop3.Id, cTop1.Id, cTop2.Id }));
            Assert.AreEqual(cTop3.Id, engine.DrawPile[0].Id);
            Assert.AreEqual(cTop1.Id, engine.DrawPile[1].Id);

            // 3. ChonVuiKhoBau (Bury index 0 to very bottom!)
            var chest = new RocketCard(1112, RocketCardType.ChonVuiKhoBau);
            p0.Hand.Add(chest);
            Assert.IsTrue(engine.PlayCard(0, chest.Id, -1, out _, skipReactionWindow: true));
            Assert.IsTrue(engine.ResolveTreasureBury(0, 0));
            Assert.AreEqual(cTop3.Id, engine.DrawPile[engine.DrawPile.Count - 1].Id, "Buried card must sit at very bottom of deck!");

            // 4. MuonTho (Infinity pick + privacy)
            var secret = new RocketCard(1120, RocketCardType.DuCuuSinh);
            p1.Hand.Add(secret);
            var gauntlet = new RocketCard(1121, RocketCardType.MuonTho);
            p0.Hand.Add(gauntlet);
            Assert.IsTrue(engine.PlayCard(0, gauntlet.Id, p1.Id, out _, skipReactionWindow: true));
            Assert.AreEqual(1, engine.CreatePrivateSnapshot(0).PrivateRevealCards.Length);
            Assert.AreEqual(0, engine.CreatePrivateSnapshot(1).PrivateRevealCards.Length);
            Assert.IsTrue(engine.ResolveInfinityPick(0, secret.Id));
            Assert.IsTrue(p0.Hand.Any(c => c.Id == secret.Id));
        }

        [Test]
        public void EmptyDrawPile_TriggersTrapdoorRefillEvent()
        {
            var engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("P0", 0, botCount: 1, deterministicSeed: 80);
            engine.DrawPile.Clear();
            Assert.AreEqual(0, engine.DeckRefillCount);

            Assert.IsTrue(engine.DrawCard(0, out _));
            Assert.AreEqual(1, engine.DeckRefillCount);
            Assert.Greater(engine.DrawPile.Count, 70, "Trapdoor refill must push a brand-new large balanced deck up!");
            Assert.IsTrue(engine.EventLog.Any(e => (RocketAnimEventKind)e.Kind == RocketAnimEventKind.DeckRefillTrapdoor));
        }

        [Test]
        public void Full4BotMatch_CompletesCleanlyToSingleWinner()
        {
            var engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("Bot0", 0, botCount: 3, deterministicSeed: 777);
            foreach (var p in engine.Players) p.IsBot = true;

            int safety = 1200;
            while (!engine.IsFinished && safety-- > 0)
                engine.ExecuteBotStep();

            Assert.IsTrue(engine.IsFinished, "Full 4-bot v2.0 match must conclude cleanly.");
            Assert.AreEqual(1, engine.AliveCount);
            Assert.IsNotNull(engine.Winner);
        }

        [Test]
        public void Supports_Up_To_10_Players_DeckScaling_TurnCycle_And_FullBotMatch()
        {
            var engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("Host", 3, botCount: 9, deterministicSeed: 999);

            Assert.AreEqual(10, engine.Players.Count, "Should start a full 10-player match.");
            Assert.AreEqual(10, engine.Players.Select(p => p.ZodiacId).Distinct().Count(), "All 10 players should get distinct Zodiac characters.");
            foreach (var p in engine.Players)
            {
                Assert.AreEqual(6, p.Hand.Count, $"Player {p.Name} should start with 6 cards.");
                Assert.IsTrue(p.Hand.Any(c => c.Type == RocketCardType.DapLua), $"Player {p.Name} must start with 1 DapLua.");
            }
            Assert.Greater(engine.DrawPile.Count, 180, "10-player match must scale deck so draw pile stays rich.");

            // Verify clockwise turn cycle wraps cleanly across ALL 10 seats (0 -> 1 -> ... -> 9 -> 0)
            var visited = new HashSet<int> { engine.CurrentPlayerId };
            for (int step = 0; step < 10; step++)
            {
                // Ensure top card is safe so we test pure turn advance
                engine.DrawPile.Insert(0, new RocketCard(9000 + step, RocketCardType.AiBietGiDau));
                Assert.IsTrue(engine.DrawCard(engine.CurrentPlayerId, out _));
                visited.Add(engine.CurrentPlayerId);
            }
            Assert.AreEqual(10, visited.Count, "Turn cycle must visit all 10 seats without stopping at 4!");

            // Simulate full 10-bot match to completion
            foreach (var p in engine.Players) p.IsBot = true;
            int safety = 4000;
            while (!engine.IsFinished && safety-- > 0)
                engine.ExecuteBotStep();

            Assert.IsTrue(engine.IsFinished, "Full 10-bot match must conclude cleanly to 1 winner.");
            Assert.AreEqual(1, engine.AliveCount);
            Assert.IsNotNull(engine.Winner);
        }

        [Test]
        public void Lobby_Respects_Custom_MaxRoomPlayers_From_2_To_10()
        {
            var engine = new RocketChairGameEngine { MaxRoomPlayers = 6 };
            for (int i = 0; i < 6; i++)
                Assert.IsNotNull(engine.AddLobbyPlayer($"p{i}", $"Player {i}", i, false));
            Assert.IsNull(engine.AddLobbyPlayer("p6", "Overflow", 6, false), "7th player must be rejected when MaxRoomPlayers is 6.");

            engine.MaxRoomPlayers = 10;
            for (int i = 6; i < 10; i++)
                Assert.IsNotNull(engine.AddLobbyPlayer($"p{i}", $"Player {i}", i, false));
            Assert.AreEqual(10, engine.Players.Count);
            Assert.IsNull(engine.AddLobbyPlayer("p10", "Overflow11", 10, false), "11th player must be rejected at hard cap 10.");
            Assert.AreEqual(10, engine.CreatePublicSnapshot("ROOM10").MaxRoomPlayers);
        }

        [Test]
        public void All_22_CardTypes_StopVariant_And_CardBack_Have_Valid_ArtAssets()
        {
            foreach (RocketCardType cardType in System.Enum.GetValues(typeof(RocketCardType)))
            {
                UnityEngine.Texture2D tex = UnityEngine.Resources.Load<UnityEngine.Texture2D>("CardArt/" + cardType);
                Assert.IsNotNull(tex, $"Missing card artwork texture Resources/CardArt/{cardType}.png");
                Assert.GreaterOrEqual(tex.width, 128, $"Card artwork {cardType} should be crisp high-res.");
            }
            Assert.IsNotNull(UnityEngine.Resources.Load<UnityEngine.Texture2D>("CardArt/ChanDon_Stop"), "Missing STOP variant artwork.");
            Assert.IsNotNull(UnityEngine.Resources.Load<UnityEngine.Texture2D>("CardArt/CardBack"), "Missing CardBack artwork.");
        }

        [Test]
        public void PlayerNaming_SanitizesRichText_Deduplicates_And_RenamesLiveInLobby()
        {
            Assert.AreEqual("Minh Pro", RocketChairGameEngine.SanitizePlayerName("  <color=red>Minh</color>   Pro  "));
            Assert.AreEqual(string.Empty, RocketChairGameEngine.SanitizePlayerName("   <>  "));
            Assert.AreEqual(18, RocketChairGameEngine.SanitizePlayerName("TenDaiHonMuoiTamKyTu123456").Length);

            var engine = new RocketChairGameEngine { MaxRoomPlayers = 4 };
            RocketPlayerState p0 = engine.AddLobbyPlayer("c0", "Minh", 0, false);
            RocketPlayerState p1 = engine.AddLobbyPlayer("c1", "Minh", 1, false);
            Assert.AreEqual("Minh", p0.Name);
            Assert.AreEqual("Minh #2", p1.Name, "Duplicate player names in the same room should auto-deduplicate.");

            Assert.IsFalse(engine.RenamePlayer("c1", "   ", out _), "Blank rename must be rejected.");
            Assert.IsTrue(engine.RenamePlayer("c1", "Rồng Hỏa Tiễn", out _));
            Assert.AreEqual("Rồng Hỏa Tiễn", p1.Name);
        }

        [Test]
        public void Counter_CanBeCancelled_AndRestoredByChainCancel_AndWorksOnShockReflect()
        {
            var engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("P0", 0, botCount: 1, deterministicSeed: 77);
            var p0 = engine.Players[0];
            var p1 = engine.Players[1];
            p1.IsBot = false;
            p0.Hand.Clear();
            p1.Hand.Clear();
            for (int i = 0; i < 8; i++) engine.DrawPile.Insert(0, new RocketCard(8500 + i, RocketCardType.AiBietGiDau));

            // 1. P0 shoots P1 (PhatSungBatNgo) -> P1 plays PhanDon -> P0 cancels P1's PhanDon with ChanDon -> P1 eats 2 cards!
            var sniper = new RocketCard(8601, RocketCardType.PhatSungBatNgo);
            var cancelP0 = new RocketCard(8602, RocketCardType.ChanDon, 0);
            var counterP1 = new RocketCard(8603, RocketCardType.PhanDon, 0);
            p0.Hand.Add(sniper);
            p0.Hand.Add(cancelP0);
            p1.Hand.Add(counterP1);

            Assert.IsTrue(engine.PlayCard(0, sniper.Id, p1.Id, out _));
            Assert.AreEqual(RocketInteractionKind.ReactionWindow, engine.ActiveInteraction);
            Assert.IsTrue(engine.PlayCard(1, counterP1.Id, -1, out _));
            Assert.AreEqual(RocketInteractionKind.ReactionWindow, engine.ActiveInteraction, "ReactionWindow must stay open so P0 can Cancel P1's Counter!");
            Assert.IsTrue(engine.CanPlayerReactCancel(0), "Original attacker P0 must be allowed to cancel P1's Counter.");
            Assert.IsFalse(engine.CanPlayerReactCancel(1), "Counter player P1 should not cancel their own uncancelled Counter.");

            Assert.IsTrue(engine.PlayCard(0, cancelP0.Id, -1, out _));
            Assert.AreEqual(RocketInteractionKind.None, engine.ActiveInteraction, "No one else can chain-cancel, so window resolves immediately.");
            Assert.AreEqual(2, p1.Hand.Count, "Cancelled Counter means original victim P1 must receive the 2 sniper cards!");
            Assert.AreEqual(0, p0.Hand.Count);

            // 2. Chain Cancel on Counter: fresh match -> P0 attacks P1 -> P1 Counters -> P0 Cancels Counter -> P1 Restores Counter with STOP -> P0 eats 2 turns!
            engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("P0", 0, botCount: 1, deterministicSeed: 78);
            p0 = engine.Players[0];
            p1 = engine.Players[1];
            p1.IsBot = false;
            p0.Hand.Clear();
            p1.Hand.Clear();
            var gift = new RocketCard(8610, RocketCardType.NiemVuiNhanDoi);
            var cancelA = new RocketCard(8611, RocketCardType.ChanDon, 1);
            var counterB = new RocketCard(8612, RocketCardType.PhanDon, 1);
            var restoreB = new RocketCard(8613, RocketCardType.ChanDon, 3); // STOP!
            p0.Hand.Add(gift);
            p0.Hand.Add(cancelA);
            p1.Hand.Add(counterB);
            p1.Hand.Add(restoreB);

            Assert.IsTrue(engine.PlayCard(0, gift.Id, -1, out _));
            Assert.IsTrue(engine.PlayCard(1, counterB.Id, -1, out _));
            Assert.IsTrue(engine.PlayCard(0, cancelA.Id, -1, out _));
            Assert.AreEqual(RocketInteractionKind.ReactionWindow, engine.ActiveInteraction, "P1 holds STOP to restore their cancelled Counter!");
            Assert.IsTrue(engine.CanPlayerReactCancel(1));
            Assert.IsTrue(engine.PlayCard(1, restoreB.Id, -1, out _));
            Assert.AreEqual(RocketInteractionKind.None, engine.ActiveInteraction);
            Assert.AreEqual(0, engine.CurrentPlayerId, "Restored Counter must reflect NiemVuiNhanDoi back onto P0!");
            Assert.AreEqual(2, p0.TurnsRemaining);

            // 3. Active Electric Shock reflect can ALSO be cancelled! (Currently P0's turn from Part 2!)
            p0.Hand.Clear();
            p1.Hand.Clear();
            var zap = new RocketCard(8620, RocketCardType.ChichDien);
            var cancelShockReflect = new RocketCard(8621, RocketCardType.ChanDon, 2);
            var reflectP1 = new RocketCard(8622, RocketCardType.PhanDon, 2);
            p0.Hand.Add(zap);
            p0.Hand.Add(cancelShockReflect);
            p1.Hand.Add(reflectP1);

            Assert.IsTrue(engine.PlayCard(0, zap.Id, -1, out _, skipReactionWindow: true));
            Assert.AreEqual(1, engine.ShockTargetId);
            Assert.IsTrue(engine.PlayCard(1, reflectP1.Id, -1, out _));
            Assert.AreEqual(RocketInteractionKind.ReactionWindow, engine.ActiveInteraction, "P0 must get a window to cancel P1's shock-reflect Counter!");
            Assert.IsTrue(engine.PlayCard(0, cancelShockReflect.Id, -1, out _));
            Assert.AreEqual(RocketInteractionKind.None, engine.ActiveInteraction);
            Assert.AreEqual(1, engine.ShockTargetId, "Cancelled shock-reflect means P1 stays shocked!");
        }

        [Test]
        public void AutoUpdater_SemVerComparison_And_GitHubReleaseJsonParsing_WorkAccurately()
        {
            Assert.Greater(RocketUpdateLogic.CompareSemVer("v2.2.0", "2.1.0"), 0);
            Assert.Greater(RocketUpdateLogic.CompareSemVer("v2.10.0", "v2.9.5"), 0);
            Assert.AreEqual(0, RocketUpdateLogic.CompareSemVer("v2.1.0", "2.1.0"));
            Assert.Less(RocketUpdateLogic.CompareSemVer("2.0.9", "2.1.0"), 0);

            const string sampleJson = @"{
                ""tag_name"": ""v2.3.0"",
                ""name"": ""Ghế Tên Lửa v2.3.0"",
                ""body"": ""## Cập nhật mới\n- Tự cập nhật siêu mượt"",
                ""html_url"": ""https://github.com/Botcut/ghe-ten-lua-12-con-giap/releases/tag/v2.3.0"",
                ""draft"": false,
                ""assets"": [
                    { ""name"": ""GheTenLua_Share_Online.zip"", ""browser_download_url"": ""https://example.com/win.zip"", ""size"": 77400000 },
                    { ""name"": ""GheTenLua_Mobile.apk"", ""browser_download_url"": ""https://example.com/app.apk"", ""size"": 64500000 }
                ]
            }";

            RocketReleaseInfo winInfo = RocketUpdateLogic.ParseGitHubReleaseJson(sampleJson, "2.1.0", isAndroid: false);
            Assert.IsNotNull(winInfo);
            Assert.IsTrue(winInfo.IsNewer);
            Assert.AreEqual("2.3.0", winInfo.NormalizedVersion);
            Assert.AreEqual("GheTenLua_Share_Online.zip", winInfo.AssetName);
            Assert.AreEqual("https://example.com/win.zip", winInfo.DownloadUrl);

            RocketReleaseInfo androidInfo = RocketUpdateLogic.ParseGitHubReleaseJson(sampleJson, "2.1.0", isAndroid: true);
            Assert.IsNotNull(androidInfo);
            Assert.IsTrue(androidInfo.IsNewer);
            Assert.AreEqual("GheTenLua_Mobile.apk", androidInfo.AssetName);
            Assert.AreEqual("https://example.com/app.apk", androidInfo.DownloadUrl);

            RocketReleaseInfo upToDate = RocketUpdateLogic.ParseGitHubReleaseJson(sampleJson, "2.3.0", isAndroid: false);
            Assert.IsFalse(upToDate.IsNewer, "Same version must NOT prompt for update.");
        }

        [Test]
        public void CancelCard_CannotBlockTargetedAttackStealOrCounter_OnBehalfOfAnotherPlayer()
        {
            var engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("P0", 0, botCount: 2, deterministicSeed: 91);
            var p0 = engine.Players[0];
            var p1 = engine.Players[1];
            var p2 = engine.Players[2];
            p1.IsBot = false;
            p2.IsBot = false;
            p0.Hand.Clear(); p1.Hand.Clear(); p2.Hand.Clear();
            for (int i = 0; i < 8; i++) engine.DrawPile.Insert(0, new RocketCard(9100 + i, RocketCardType.AiBietGiDau));

            // 1. P0 shoots P1, ONLY bystander P2 holds ChanDon -> window must NOT open & P1 gets 2 cards immediately!
            var sniper = new RocketCard(9201, RocketCardType.PhatSungBatNgo);
            var bystanderCancel = new RocketCard(9202, RocketCardType.ChanDon, 0);
            p0.Hand.Add(sniper);
            p2.Hand.Add(bystanderCancel);

            Assert.IsTrue(engine.PlayCard(0, sniper.Id, p1.Id, out _));
            Assert.AreEqual(RocketInteractionKind.None, engine.ActiveInteraction, "Bystander P2 must NOT trigger ReactionWindow for an attack aimed at P1!");
            Assert.AreEqual(2, p1.Hand.Count);

            // 2. P1 plays MuonTho targeting P0; BOTH P0 (target) and P2 (bystander) hold ChanDon -> ONLY P0 can cancel, P2 is rejected!
            var gauntlet = new RocketCard(9203, RocketCardType.MuonTho);
            var targetCancel = new RocketCard(9204, RocketCardType.ChanDon, 3);
            p1.Hand.Add(gauntlet);
            p0.Hand.Add(targetCancel);

            Assert.IsTrue(engine.PlayCard(1, gauntlet.Id, p0.Id, out _));
            Assert.AreEqual(RocketInteractionKind.ReactionWindow, engine.ActiveInteraction);
            Assert.IsTrue(engine.CanPlayerReactCancel(0), "Target P0 must be able to cancel MuonTho aimed at P0.");
            Assert.IsFalse(engine.CanPlayerReactCancel(2), "Bystander P2 must NOT be able to cancel MuonTho aimed at P0!");
            Assert.IsFalse(engine.PlayCard(2, bystanderCancel.Id, -1, out _), "Bystander cancel play must be rejected!");
            Assert.IsTrue(engine.PlayCard(0, targetCancel.Id, -1, out _));
            Assert.AreEqual(RocketInteractionKind.None, engine.ActiveInteraction);

            // 3. P1 attacks P0 with NiemVuiNhanDoi -> P0 Counters back onto P1 -> ONLY bystander P2 holds ChanDon -> P2 CANNOT cancel P0's Counter for P1!
            var gift = new RocketCard(9205, RocketCardType.NiemVuiNhanDoi);
            var counterP0 = new RocketCard(9206, RocketCardType.PhanDon, 0);
            p1.Hand.Add(gift);
            p0.Hand.Add(counterP0);

            // Force P1 to attack P0 specifically via PhatSungBatNgo (since NiemVui goes to next seat P2 in 3p!)
            p1.Hand.Remove(gift);
            var sniper2 = new RocketCard(9207, RocketCardType.PhatSungBatNgo);
            p1.Hand.Add(sniper2);
            Assert.IsTrue(engine.PlayCard(1, sniper2.Id, p0.Id, out _));
            Assert.AreEqual(RocketInteractionKind.ReactionWindow, engine.ActiveInteraction);
            Assert.IsTrue(engine.PlayCard(0, counterP0.Id, -1, out _));
            Assert.AreEqual(RocketInteractionKind.None, engine.ActiveInteraction, "Bystander P2 must NOT be able to cancel P0's Counter on behalf of P1!");

            // 4. QuatGio: P0 is burning, P2 is safe with ChanDon -> P2 cannot cancel for P0!
            engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("P0", 0, botCount: 2, deterministicSeed: 92);
            p0 = engine.Players[0]; p1 = engine.Players[1]; p2 = engine.Players[2];
            p1.IsBot = false; p2.IsBot = false;
            p0.Hand.Clear(); p1.Hand.Clear(); p2.Hand.Clear();
            p1.FuseTurns = 2; // Burning
            p2.FuseTurns = 0; // Safe bystander
            var fan = new RocketCard(9210, RocketCardType.QuatGio);
            var safeCancel = new RocketCard(9211, RocketCardType.ChanDon, 1);
            p0.Hand.Add(fan);
            p2.Hand.Add(safeCancel);

            Assert.IsTrue(engine.PlayCard(0, fan.Id, -1, out _));
            Assert.AreEqual(RocketInteractionKind.None, engine.ActiveInteraction, "Safe bystander P2 must NOT cancel QuatGio for burning P1!");
            Assert.AreEqual(1, p1.FuseTurns, "QuatGio should reduce burning P1's fuse immediately.");

            // 5. Global card (DaoChieu) CAN still be cancelled by any rival P2!
            var rev = new RocketCard(9212, RocketCardType.DaoChieu);
            p0.Hand.Add(rev);
            Assert.IsTrue(engine.PlayCard(0, rev.Id, -1, out _));
            Assert.AreEqual(RocketInteractionKind.ReactionWindow, engine.ActiveInteraction);
            Assert.IsTrue(engine.CanPlayerReactCancel(2), "Any rival P2 may still cancel global non-targeted cards like DaoChieu.");
        }

        [Test]
        public void VoiceCodec_ImaAdpcm_Compresses8To1_AndPreservesSpeechWaveform()
        {
            float[] src = new float[RocketVoiceCodec.FrameSamples];
            for (int i = 0; i < src.Length; i++)
            {
                // Multi-tone speech-band waveform (320Hz + 740Hz)
                float t = i / (float)RocketVoiceCodec.SampleRate;
                src[i] = 0.45f * UnityEngine.Mathf.Sin(2f * UnityEngine.Mathf.PI * 320f * t)
                       + 0.25f * UnityEngine.Mathf.Sin(2f * UnityEngine.Mathf.PI * 740f * t);
            }

            float srcRms = RocketVoiceCodec.ComputeRms(src, 0, src.Length);
            Assert.Greater(srcRms, 0.30f);

            byte[] encoded = RocketVoiceCodec.Encode(src, 0, src.Length);
            Assert.Less(encoded.Length, 400, "60ms ADPCM voice frame must stay well under 400 bytes for single-UDP delivery!");

            float[] decoded = RocketVoiceCodec.Decode(encoded);
            Assert.AreEqual(src.Length, decoded.Length);

            double errSq = 0.0;
            for (int i = 0; i < src.Length; i++)
            {
                double d = src[i] - decoded[i];
                errSq += d * d;
            }
            float rmse = (float)System.Math.Sqrt(errSq / src.Length);
            Assert.Less(rmse, 0.06f, "Decoded IMA ADPCM speech waveform should closely match original audio!");
        }
    }
}
