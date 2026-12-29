using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TikTokBattleChaos.Core;
using TikTokBattleChaos.Presentation;
using UnityEngine;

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
            Assert.AreEqual(132, total, "4-player balanced deck must total 132 cards (96 base + 12 4-color + 3 ChayLan + 3 CuongPhong + 3 MayManHayXuiXeo + 3 VanCuocHoangKim + 3 ThanBip + 3 DungThoiGian + 3 GuongNhanBan + 3 Ngu8TiengTrong1Tieng).");
            Assert.AreEqual(3, e1.DrawPile.Count(c => c.Type == RocketCardType.ChayLan));
            Assert.AreEqual(3, e1.DrawPile.Count(c => c.Type == RocketCardType.CuongPhong) + e1.Players.Sum(p => p.CountCards(RocketCardType.CuongPhong)));
            Assert.AreEqual(12, e1.DrawPile.Count(c => c.Type == RocketCardType.LaThuong) + e1.Players.Sum(p => p.CountCards(RocketCardType.LaThuong)));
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
        public void FireOilCombo_Case1_BurningThenDoDau_LaunchesWithoutDapLua_AndParachuteRescues()
        {
            // 1. Without Parachute: Burning + DoDau launches immediately even if holding DapLua!
            var engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 12);
            var p0 = engine.Players[0];
            p0.Hand.Clear();
            p0.Hand.Add(new RocketCard(801, RocketCardType.DapLua));
            p0.FuseTurns = 2;

            engine.DrawPile.Insert(0, new RocketCard(910, RocketCardType.DoDau));
            Assert.IsTrue(engine.DrawCard(0, out _));

            Assert.IsTrue(p0.IsEliminated, "Burning + DoDau without Parachute must launch immediately even with DapLua!");
            Assert.IsTrue(engine.EventLog.Any(e => (RocketAnimEventKind)e.Kind == RocketAnimEventKind.OilFireLaunch));

            // 2. With Parachute (DuCuuSinh): Burning + DoDau MUST trigger ParachuteRescue, save player, clear oil & reset chair!
            var e2 = new RocketChairGameEngine();
            e2.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 13);
            var q0 = e2.Players[0];
            q0.Hand.Clear();
            q0.Hand.Add(new RocketCard(802, RocketCardType.DuCuuSinh));
            q0.FuseTurns = 1;
            q0.MaxFuseMemory = 1;

            e2.DrawPile.Insert(0, new RocketCard(911, RocketCardType.DoDau));
            Assert.IsTrue(e2.DrawCard(0, out _));

            Assert.IsFalse(q0.IsEliminated, "DuCuuSinh MUST rescue player even on Oil+Fire launch!");
            Assert.AreEqual(0, q0.FuseTurns);
            Assert.IsFalse(q0.IsOiled);
            Assert.AreEqual(2, q0.MaxFuseMemory, "New chair from Parachute must reset MaxFuseMemory to 2!");
            Assert.AreEqual(0, q0.CountCards(RocketCardType.DuCuuSinh));
            Assert.IsTrue(e2.EventLog.Any(e => (RocketAnimEventKind)e.Kind == RocketAnimEventKind.ParachuteRescue));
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

            // Re-oil p0, give Parachute -> draw DotLua -> Parachute auto-activates and rescues from Oiled+DotLua!
            p0.IsOiled = true;
            p0.Hand.Add(new RocketCard(924, RocketCardType.DuCuuSinh));
            engine.DrawPile.Insert(0, new RocketCard(925, RocketCardType.DotLua));
            Assert.IsTrue(engine.DrawCard(0, out _));
            Assert.IsFalse(p0.IsEliminated, "DuCuuSinh MUST rescue player when Oiled + DotLua launches!");
            Assert.IsFalse(p0.IsOiled, "Rescued player receives a clean new chair with no oil!");
            Assert.IsTrue(engine.EventLog.Any(e => (RocketAnimEventKind)e.Kind == RocketAnimEventKind.ParachuteRescue));

            // Next turn back to p0: Re-oil p0 with ONLY DapLua (NO Parachute) -> draw DotLua -> BOTH rocket & person burn -> instant launch!
            engine.DrawPile.Insert(0, new RocketCard(926, RocketCardType.XaoTronTuongLai));
            Assert.IsTrue(engine.DrawCard(1, out _));
            p0.IsOiled = true;
            p0.Hand.Add(new RocketCard(923, RocketCardType.DapLua));
            engine.DrawPile.Insert(0, new RocketCard(927, RocketCardType.DotLua));
            Assert.IsTrue(engine.DrawCard(0, out _));

            Assert.IsTrue(p0.IsEliminated, "Oiled + DotLua without Parachute must launch immediately bypassing DapLua!");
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
            int safety = 14000;
            while (!engine.IsFinished && safety-- > 0)
                engine.ExecuteBotStep();

            Assert.IsTrue(engine.IsFinished, $"Full 10-bot match must conclude cleanly to 1 winner (alive={engine.AliveCount}, inter={engine.ActiveInteraction}, cur={engine.CurrentPlayerId}, msg={engine.LastMessage}).");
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

            // Live Lobby resize check: shrinking below current count clamps cleanly, expanding admits new players
            var eng2 = new RocketChairGameEngine { MaxRoomPlayers = 3 };
            eng2.AddLobbyPlayer("a", "A", 0, false);
            eng2.AddLobbyPlayer("b", "B", 1, false);
            eng2.AddLobbyPlayer("c", "C", 2, false);
            Assert.IsNull(eng2.AddLobbyPlayer("d", "D", 3, false), "4th player blocked at MaxRoomPlayers=3.");
            eng2.MaxRoomPlayers = 5;
            Assert.IsNotNull(eng2.AddLobbyPlayer("d", "D", 3, false), "Expanding MaxRoomPlayers live in Lobby must admit 4th player.");
        }

        [Test]
        public void All_22_CardTypes_StopVariant_And_CardBack_Have_Valid_ArtAssets()
        {
            foreach (RocketCardType cardType in System.Enum.GetValues(typeof(RocketCardType)))
            {
                if (cardType == RocketCardType.LaThuong)
                {
                    for (int v = 0; v < 4; v++)
                    {
                        UnityEngine.Texture2D ctex = UnityEngine.Resources.Load<UnityEngine.Texture2D>($"CardArt/LaThuong_{v}");
                        Assert.IsNotNull(ctex, $"Missing color card artwork texture Resources/CardArt/LaThuong_{v}.png");
                        Assert.GreaterOrEqual(ctex.width, 128, $"Color card artwork LaThuong_{v} should be crisp high-res.");
                    }
                    continue;
                }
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

        [Test]
        public void FuseCountdown_CountsOnlyByFullRounds_ResistsReverseBounceAndForcedDraw()
        {
            // 1. 4-player game: P0 ignites fuse (2 rounds) -> P1 reverses (DaoChieu) & draws -> turn returns to P0 after only 2 steps!
            //    P0's fuse MUST stay at 2 (not 1!) because a full 4-player round has NOT completed!
            var engine = new RocketChairGameEngine();
            engine.StartNewOfflineMatch("P0", 0, botCount: 3, deterministicSeed: 105);
            for (int i = 0; i < 4; i++) { engine.Players[i].IsBot = false; engine.Players[i].Hand.Clear(); }
            for (int i = 0; i < 12; i++) engine.DrawPile.Insert(0, new RocketCard(9300 + i, RocketCardType.AiBietGiDau));

            // P0 draws DotLua and endures burning fuse (2 rounds)
            engine.DrawPile.Insert(0, new RocketCard(9350, RocketCardType.DotLua));
            Assert.IsTrue(engine.DrawCard(0, out _));
            Assert.IsTrue(engine.ResolveDotLua(0, useDefuse: false, insertIndex: 0));
            Assert.AreEqual(2, engine.Players[0].FuseTurns);
            Assert.AreEqual(1, engine.CurrentPlayerId);

            // P1 plays DaoChieu and draws -> bounces right back to P0 after only 2/4 steps!
            var rev = new RocketCard(9351, RocketCardType.DaoChieu);
            engine.Players[1].Hand.Add(rev);
            Assert.IsTrue(engine.PlayCard(1, rev.Id, -1, out _, skipReactionWindow: true));
            Assert.IsTrue(engine.DrawCard(1, out _));
            Assert.AreEqual(0, engine.CurrentPlayerId);
            Assert.AreEqual(2, engine.Players[0].FuseTurns, "DaoChieu bounce after only 2 turns must NOT burn 1 round of P0's fuse!");

            // Now complete the remaining round back to P0 (0->3->2->1->0) -> NOW P0's fuse ticks 2 -> 1!
            Assert.IsTrue(engine.DrawCard(0, out _)); // -> P3
            Assert.IsTrue(engine.DrawCard(3, out _)); // -> P2
            Assert.IsTrue(engine.DrawCard(2, out _)); // -> P1
            Assert.IsTrue(engine.DrawCard(1, out _)); // -> P0 (full round completed!)
            Assert.AreEqual(0, engine.CurrentPlayerId);
            Assert.AreEqual(1, engine.Players[0].FuseTurns, "After completing a full round, P0's fuse must tick 2 -> 1!");

            // 2. Forced draw (PhatSungBatNgo) hits next player P1 who draws DotLua -> turn passes P0 -> P1 immediately:
            //    P1's newly lit fuse MUST NOT tick down on that immediate turn!
            var e2 = new RocketChairGameEngine();
            e2.StartNewOfflineMatch("P0", 0, botCount: 3, deterministicSeed: 106);
            for (int i = 0; i < 4; i++) { e2.Players[i].IsBot = false; e2.Players[i].Hand.Clear(); }
            e2.Players[1].MaxFuseMemory = 1; // Even with shortened 1-round memory, P1 must NOT explode immediately on forced draw!
            e2.DrawPile.Insert(0, new RocketCard(9361, RocketCardType.AiBietGiDau));
            e2.DrawPile.Insert(0, new RocketCard(9360, RocketCardType.DotLua));
            var sniper = new RocketCard(9362, RocketCardType.PhatSungBatNgo);
            e2.Players[0].Hand.Add(sniper);

            Assert.IsTrue(e2.PlayCard(0, sniper.Id, 1, out _, skipReactionWindow: true));
            Assert.AreEqual(RocketInteractionKind.FireDefusePrompt, e2.ActiveInteraction);
            Assert.IsTrue(e2.ResolveDotLua(1, useDefuse: false, insertIndex: 0));
            Assert.AreEqual(1, e2.CurrentPlayerId);
            Assert.IsFalse(e2.Players[1].IsEliminated, "P1 must NOT explode immediately after catching fire during P0's sniper shot!");
            Assert.AreEqual(1, e2.Players[1].FuseTurns, "P1's fuse must stay at 1 for a full round before launching!");
        }

        [Test]
        public void DrawnHazard_AlwaysEmitsCardDrawReveal_BeforeRocketLaunchOrIgnite()
        {
            // Case A: Oiled player draws DotLua -> CardDraw(DotLua, CountValue=1) MUST precede OilFireLaunch!
            var e1 = new RocketChairGameEngine();
            e1.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 120);
            var p0 = e1.Players[0];
            p0.Hand.Clear();
            p0.IsOiled = true;
            e1.DrawPile.Insert(0, new RocketCard(9401, RocketCardType.DotLua));
            Assert.IsTrue(e1.DrawCard(0, out _));

            int revealIdx = -1, launchIdx = -1;
            for (int i = 0; i < e1.EventLog.Count; i++)
            {
                var ev = e1.EventLog[i];
                if ((RocketAnimEventKind)ev.Kind == RocketAnimEventKind.CardDraw &&
                    (RocketCardType)ev.CardType == RocketCardType.DotLua && ev.CountValue == 1 && revealIdx < 0)
                    revealIdx = i;
                if ((RocketAnimEventKind)ev.Kind == RocketAnimEventKind.OilFireLaunch && launchIdx < 0)
                    launchIdx = i;
            }
            Assert.GreaterOrEqual(revealIdx, 0, "Must emit hazard CardDraw reveal event first!");
            Assert.Greater(launchIdx, revealIdx, "Rocket launch MUST occur strictly AFTER showing the drawn DotLua card!");

            // Case B: Burning player with Parachute draws DoDau -> CardDraw(DoDau, CountValue=1) MUST precede ParachuteRescue!
            var e2 = new RocketChairGameEngine();
            e2.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 121);
            var q0 = e2.Players[0];
            q0.Hand.Clear();
            q0.Hand.Add(new RocketCard(9402, RocketCardType.DuCuuSinh));
            q0.FuseTurns = 2;
            e2.DrawPile.Insert(0, new RocketCard(9403, RocketCardType.DoDau));
            Assert.IsTrue(e2.DrawCard(0, out _));

            int oilRevealIdx = -1, chuteIdx = -1;
            for (int i = 0; i < e2.EventLog.Count; i++)
            {
                var ev = e2.EventLog[i];
                if ((RocketAnimEventKind)ev.Kind == RocketAnimEventKind.CardDraw &&
                    (RocketCardType)ev.CardType == RocketCardType.DoDau && ev.CountValue == 1 && oilRevealIdx < 0)
                    oilRevealIdx = i;
                if ((RocketAnimEventKind)ev.Kind == RocketAnimEventKind.ParachuteRescue && chuteIdx < 0)
                    chuteIdx = i;
            }
            Assert.GreaterOrEqual(oilRevealIdx, 0, "Must emit DoDau CardDraw reveal event first!");
            Assert.Greater(chuteIdx, oilRevealIdx, "Parachute rescue launch MUST occur strictly AFTER showing the drawn DoDau card!");
        }

        [Test]
        public void CardDragReorderHelper_PreservesCustomHandOrderAndReordersButTop3()
        {
            var saved = new List<int>();
            var c1 = new RocketCard(10, RocketCardType.DapLua);
            var c2 = new RocketCard(20, RocketCardType.ChanDon);
            var c3 = new RocketCard(30, RocketCardType.DuCuuSinh);
            var c4 = new RocketCard(40, RocketCardType.ThienNhan);

            // Initial sync keeps snapshot order
            var synced = RocketCardOrderHelper.SyncHandOrder(saved, new[] { c1, c2, c3 });
            CollectionAssert.AreEqual(new[] { 10, 20, 30 }, synced.Select(c => c.Id).ToArray());

            // Drag last card (index 2 -> 0)
            Assert.IsTrue(RocketCardOrderHelper.MoveIndex(saved, 2, 0));
            CollectionAssert.AreEqual(new[] { 30, 10, 20 }, saved.ToArray());

            // Play card 10 and draw card 40 -> custom order (30, 20) stays intact, new card 40 appends at end!
            synced = RocketCardOrderHelper.SyncHandOrder(saved, new[] { c2, c3, c4 });
            CollectionAssert.AreEqual(new[] { 30, 20, 40 }, synced.Select(c => c.Id).ToArray());

            // Ông Bụt 3-card drag reorder: drag slot 2 -> slot 0, then slot 0 -> slot 1
            int[] but = RocketCardOrderHelper.MoveIndexArray(new[] { 101, 102, 103 }, 2, 0);
            CollectionAssert.AreEqual(new[] { 103, 101, 102 }, but);
            but = RocketCardOrderHelper.MoveIndexArray(but, 0, 1);
            CollectionAssert.AreEqual(new[] { 101, 103, 102 }, but);
            Assert.IsFalse(RocketCardOrderHelper.MoveIndex(saved, 1, 1), "Same-slot drop must report unchanged.");
        }

        [Test]
        public void CameraOrbitMath_ClampsFirstPersonAndSupportsFull360OrbitAboveFloor()
        {
            // 1. First-person ChestPov clamps yaw/pitch/FOV and keeps camera planted at seat
            Vector3 seatCam = new Vector3(0f, 1.92f, -4.3f);
            Vector3 look = new Vector3(0f, 1.04f, 0.45f);
            float yaw = 140f, pitch = -60f, zoom = -30f;
            RocketCameraOrbitMath.ApplyManualOrbit(seatCam, look, 64f, isFirstPerson: true,
                ref yaw, ref pitch, ref zoom, out Vector3 outPos, out _, out float outFov);

            Assert.AreEqual(seatCam, outPos, "ChestPov must keep camera anchored at the seat!");
            Assert.AreEqual(RocketCameraOrbitMath.ChestMaxYaw, yaw, 0.01f);
            Assert.AreEqual(RocketCameraOrbitMath.ChestMinPitch, pitch, 0.01f);
            Assert.GreaterOrEqual(outFov, 42f);

            // 2. Orbit mode rotates 360° freely around table center, zooms cleanly, and stays above floor!
            Vector3 orbitBase = new Vector3(0f, 6.75f, -9.3f);
            Vector3 tableCenter = new Vector3(0f, 0.65f, -0.10f);
            float oYaw = 180f, oPitch = -80f, oZoom = 0f;
            RocketCameraOrbitMath.ApplyManualOrbit(orbitBase, tableCenter, 54f, isFirstPerson: false,
                ref oYaw, ref oPitch, ref oZoom, out Vector3 flippedPos, out _, out float oFov);

            Assert.Greater(flippedPos.z, tableCenter.z + 4f, "180-degree orbit must swing camera cleanly to opposite side of table!");
            Assert.GreaterOrEqual(flippedPos.y, RocketCameraOrbitMath.MinFloorClearanceY, "Orbit camera must never dip below the floor!");
            Assert.AreEqual(54f, oFov, 0.01f);
        }

        [Test]
        public void PublicSnapshot_ExposesAttackStackChainState_ForStackPromptHints()
        {
            var e = new RocketChairGameEngine();
            e.StartNewOfflineMatch("Minh", 3, botCount: 2, deterministicSeed: 130);
            var gift1 = new RocketCard(9601, RocketCardType.NiemVuiNhanDoi);
            var gift2 = new RocketCard(9602, RocketCardType.NiemVuiNhanDoi);
            e.Players[0].Hand.Add(gift1);
            e.Players[1].Hand.Add(gift2);

            // Before attack: InNormalAttackChain is false
            var snap0 = e.CreatePublicSnapshot();
            Assert.IsFalse(snap0.Players[1].InNormalAttackChain);

            // P0 hits P1 with Niềm Vui Nhân Đôi -> P1 snapshot exposes InNormalAttackChain = true, TurnsRemaining = 2!
            Assert.IsTrue(e.PlayCard(0, gift1.Id, -1, out _, skipReactionWindow: true));
            var snap1 = e.CreatePublicSnapshot();
            Assert.IsTrue(snap1.Players[1].InNormalAttackChain);
            Assert.AreEqual(2, snap1.Players[1].TurnsRemaining);

            // P1 stacks Niềm Vui Nhân Đôi -> P1 clears chain, P2 gets InNormalAttackChain = true & TurnsRemaining = 4!
            Assert.IsTrue(e.PlayCard(1, gift2.Id, -1, out _, skipReactionWindow: true));
            var snap2 = e.CreatePublicSnapshot();
            Assert.IsFalse(snap2.Players[1].InNormalAttackChain);
            Assert.IsTrue(snap2.Players[2].InNormalAttackChain);
            Assert.AreEqual(4, snap2.Players[2].TurnsRemaining);
        }

        [Test]
        public void NormalColorCards_CannotPlaySolo_AndAllSixColorCombosWorkCorrectly()
        {
            var e = new RocketChairGameEngine();
            e.StartNewOfflineMatch("Minh", 3, botCount: 2, deterministicSeed: 140);
            var p0 = e.Players[0];
            var p1 = e.Players[1];
            var p2 = e.Players[2];

            // Solo normal color card cannot be played alone
            var r1 = new RocketCard(9701, RocketCardType.LaThuong, 0);
            p0.Hand.Add(r1);
            Assert.IsFalse(e.PlayCard(0, r1.Id, -1, out _), "Plain color card must NOT play alone!");

            // 1. 2 Same Color -> Peek & reorder top 3 (ButReorder3)
            var r2 = new RocketCard(9702, RocketCardType.LaThuong, 0);
            p0.Hand.Add(r2);
            Assert.IsTrue(e.PlayColorCombo(0, new[] { r1.Id, r2.Id }, -1, out _));
            Assert.AreEqual(RocketInteractionKind.ButReorder3, e.ActiveInteraction);
            Assert.IsTrue(e.ResolveButReorder(0, e.CreatePrivateSnapshot(0).PrivateRevealCards.Select(c => c.Id).ToArray()));

            // 2. 2 Different Colors -> BlindPickCard steal 1 from target
            var b1 = new RocketCard(9703, RocketCardType.LaThuong, 1);
            var g1 = new RocketCard(9704, RocketCardType.LaThuong, 2);
            p0.Hand.Add(b1); p0.Hand.Add(g1);
            Assert.IsTrue(e.PlayColorCombo(0, new[] { b1.Id, g1.Id }, 1, out _));
            Assert.AreEqual(RocketInteractionKind.BlindPickCard, e.ActiveInteraction);
            Assert.IsTrue(e.ResolveBlindPick(0, 0));

            // 3. 3 Same Color -> Steal 2 random cards directly from target
            int p1Before = p1.Hand.Count;
            var y1 = new RocketCard(9705, RocketCardType.LaThuong, 3);
            var y2 = new RocketCard(9706, RocketCardType.LaThuong, 3);
            var y3 = new RocketCard(9707, RocketCardType.LaThuong, 3);
            p0.Hand.Add(y1); p0.Hand.Add(y2); p0.Hand.Add(y3);
            Assert.IsTrue(e.PlayColorCombo(0, new[] { y1.Id, y2.Id, y3.Id }, 1, out _));
            Assert.AreEqual(p1Before - 2, p1.Hand.Count, "3 same color must steal 2 cards from target!");

            // 4. 3 Different Colors -> Wash oil + extinguish fuse + gain 1 ChanDon!
            p0.IsOiled = true;
            p0.FuseTurns = 2;
            int cancelsBefore = p0.CountCards(RocketCardType.ChanDon);
            var cR = new RocketCard(9708, RocketCardType.LaThuong, 0);
            var cB = new RocketCard(9709, RocketCardType.LaThuong, 1);
            var cG = new RocketCard(9710, RocketCardType.LaThuong, 2);
            p0.Hand.Add(cR); p0.Hand.Add(cB); p0.Hand.Add(cG);
            Assert.IsTrue(e.PlayColorCombo(0, new[] { cR.Id, cB.Id, cG.Id }, -1, out _));
            Assert.IsFalse(p0.IsOiled);
            Assert.AreEqual(0, p0.FuseTurns);
            Assert.AreEqual(cancelsBefore + 1, p0.CountCards(RocketCardType.ChanDon));

            // 5. 4 Same Color -> Gain 1 DuCuuSinh + open InfinityPickCard!
            int chutesBefore = p0.CountCards(RocketCardType.DuCuuSinh);
            var q1 = new RocketCard(9711, RocketCardType.LaThuong, 1);
            var q2 = new RocketCard(9712, RocketCardType.LaThuong, 1);
            var q3 = new RocketCard(9713, RocketCardType.LaThuong, 1);
            var q4 = new RocketCard(9714, RocketCardType.LaThuong, 1);
            p0.Hand.Add(q1); p0.Hand.Add(q2); p0.Hand.Add(q3); p0.Hand.Add(q4);
            Assert.IsTrue(e.PlayColorCombo(0, new[] { q1.Id, q2.Id, q3.Id, q4.Id }, 2, out _));
            Assert.AreEqual(chutesBefore + 1, p0.CountCards(RocketCardType.DuCuuSinh));
            Assert.AreEqual(RocketInteractionKind.InfinityPickCard, e.ActiveInteraction);
            Assert.IsTrue(e.ResolveInfinityPick(0, p2.Hand[0].Id));

            // 6. 4 All Distinct Colors -> Color Storm blows 1 random card from EVERY rival!
            int r1Before = p1.Hand.Count, r2Before = p2.Hand.Count;
            var s0 = new RocketCard(9715, RocketCardType.LaThuong, 0);
            var s1 = new RocketCard(9716, RocketCardType.LaThuong, 1);
            var s2 = new RocketCard(9717, RocketCardType.LaThuong, 2);
            var s3 = new RocketCard(9718, RocketCardType.LaThuong, 3);
            p0.Hand.Add(s0); p0.Hand.Add(s1); p0.Hand.Add(s2); p0.Hand.Add(s3);
            Assert.IsTrue(e.PlayColorCombo(0, new[] { s0.Id, s1.Id, s2.Id, s3.Id }, -1, out _));
            Assert.AreEqual(r1Before - 1, p1.Hand.Count);
            Assert.AreEqual(r2Before - 1, p2.Hand.Count);

            // Invalid mixed 3-card combo (2 Red + 1 Blue) must fail cleanly
            var m1 = new RocketCard(9719, RocketCardType.LaThuong, 0);
            var m2 = new RocketCard(9720, RocketCardType.LaThuong, 0);
            var m3 = new RocketCard(9721, RocketCardType.LaThuong, 1);
            p0.Hand.Add(m1); p0.Hand.Add(m2); p0.Hand.Add(m3);
            Assert.IsFalse(e.PlayColorCombo(0, new[] { m1.Id, m2.Id, m3.Id }, -1, out _));
        }

        [Test]
        public void ChayLan_IgnitesBothDrawerAndNextPlayer_AndHandlesOilComboAndRevealOrder()
        {
            // Case A: Clean P0 draws ChayLan -> P1 (next player) ignites immediately, P0 gets FireDefusePrompt -> chooses burn -> BOTH burning!
            var e1 = new RocketChairGameEngine();
            e1.StartNewOfflineMatch("Minh", 3, botCount: 2, deterministicSeed: 150);
            var p0 = e1.Players[0];
            var p1 = e1.Players[1];
            p0.Hand.Clear();
            e1.DrawPile.Insert(0, new RocketCard(9801, RocketCardType.ChayLan));
            Assert.IsTrue(e1.DrawCard(0, out _));

            // Verify CardDraw(ChayLan, CountValue=1) strictly precedes CardEffect(ChayLan)!
            int revealIdx = -1, spreadIdx = -1;
            for (int i = 0; i < e1.EventLog.Count; i++)
            {
                var ev = e1.EventLog[i];
                if ((RocketAnimEventKind)ev.Kind == RocketAnimEventKind.CardDraw &&
                    (RocketCardType)ev.CardType == RocketCardType.ChayLan && ev.CountValue == 1 && revealIdx < 0)
                    revealIdx = i;
                if ((RocketAnimEventKind)ev.Kind == RocketAnimEventKind.CardEffect &&
                    (RocketCardType)ev.CardType == RocketCardType.ChayLan && spreadIdx < 0)
                    spreadIdx = i;
            }
            Assert.GreaterOrEqual(revealIdx, 0, "ChayLan must emit CardDraw reveal first!");
            Assert.Greater(spreadIdx, revealIdx, "ChayLan spreading VFX must run after CardDraw reveal!");

            Assert.AreEqual(2, p1.FuseTurns, "Next player P1 must catch fire immediately from ChayLan!");
            Assert.AreEqual(RocketInteractionKind.FireDefusePrompt, e1.ActiveInteraction);
            Assert.IsTrue(e1.ResolveDotLua(0, useDefuse: false, insertIndex: 0));
            Assert.AreEqual(2, p0.FuseTurns, "Drawer P0 must also be burning after accepting ChayLan fuse!");

            // Case B: Oiled P0 draws ChayLan while P1 is also oiled -> P0 launches AND P1 launches (or rescues with Parachute)!
            var e2 = new RocketChairGameEngine();
            e2.StartNewOfflineMatch("Minh", 3, botCount: 2, deterministicSeed: 151);
            var q0 = e2.Players[0];
            var q1 = e2.Players[1];
            q0.Hand.Clear(); q1.Hand.Clear();
            q0.IsOiled = true;
            q1.IsOiled = true;
            q1.Hand.Add(new RocketCard(9802, RocketCardType.DuCuuSinh));
            e2.DrawPile.Insert(0, new RocketCard(9803, RocketCardType.ChayLan));
            Assert.IsTrue(e2.DrawCard(0, out _));

            Assert.IsTrue(q0.IsEliminated, "Oiled P0 without Parachute must launch on ChayLan!");
            Assert.IsFalse(q1.IsEliminated, "Oiled P1 WITH Parachute must rescue safely from spreading ChayLan!");
            Assert.IsFalse(q1.IsOiled, "Rescued P1 gets a fresh clean chair!");
        }

        [Test]
        public void CuongPhong_BlowsAwayOneRandomCard_AndSupportsCounterReflect()
        {
            // Case A: Normal targeted CuongPhong removes 1 random card from victim's hand -> DiscardPile!
            var e1 = new RocketChairGameEngine();
            e1.StartNewOfflineMatch("Minh", 3, botCount: 2, deterministicSeed: 160);
            var p0 = e1.Players[0];
            var p1 = e1.Players[1];
            var gale = new RocketCard(9901, RocketCardType.CuongPhong);
            p0.Hand.Add(gale);
            int p1Before = p1.Hand.Count;
            int discBefore = e1.DiscardPile.Count;

            Assert.IsTrue(e1.PlayCard(0, gale.Id, p1.Id, out _, skipReactionWindow: true));
            Assert.AreEqual(p1Before - 1, p1.Hand.Count, "CuongPhong must blow away 1 random card from target!");
            Assert.AreEqual(discBefore + 2, e1.DiscardPile.Count, "Both CuongPhong and blown card enter DiscardPile!");

            // Case B: Victim counters CuongPhong with PhanDon -> attacker loses 1 random card instead!
            var e2 = new RocketChairGameEngine();
            e2.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 161);
            var a0 = e2.Players[0];
            var a1 = e2.Players[1];
            a1.IsBot = false;
            a0.Hand.Clear();
            a1.Hand.Clear();
            var gale2 = new RocketCard(9902, RocketCardType.CuongPhong);
            var dummy = new RocketCard(9903, RocketCardType.AiBietGiDau);
            var counter = new RocketCard(9904, RocketCardType.PhanDon, 0);
            a0.Hand.Add(gale2);
            a0.Hand.Add(dummy);
            a1.Hand.Add(counter);

            Assert.IsTrue(e2.PlayCard(0, gale2.Id, a1.Id, out _));
            Assert.AreEqual(RocketInteractionKind.ReactionWindow, e2.ActiveInteraction);
            Assert.IsTrue(e2.PlayCard(1, counter.Id, -1, out _));
            e2.TickReactionTimer(RocketChairGameEngine.DefaultReactionWindowSeconds + 1f);
            Assert.AreEqual(0, a0.Hand.Count, "Reflected CuongPhong must blow away attacker's card instead!");
        }

        [Test]
        public void MayManHayXuiXeo_Unblockable_HeadsGrantsParachute_TailsIgnitesOrLaunchesOnOil()
        {
            Assert.IsFalse(RocketCardCatalog.IsCancellable(RocketCardType.MayManHayXuiXeo), "MayManHayXuiXeo MUST be unblockable!");

            bool sawHeads = false;
            bool sawTailsClean = false;
            bool sawTailsOiledLaunch = false;

            // 1. Verify unblockable even when rival holds ChanDon, and exercise both Heads (+1 DuCuuSinh) and Tails (ignites fuse)!
            for (int seed = 170; seed < 210 && (!sawHeads || !sawTailsClean); seed++)
            {
                var eng = new RocketChairGameEngine();
                eng.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: seed);
                var p0 = eng.Players[0];
                var p1 = eng.Players[1];
                p1.IsBot = false;
                p0.Hand.Clear();
                p1.Hand.Clear();
                var coinCard = new RocketCard(9950 + seed, RocketCardType.MayManHayXuiXeo);
                p0.Hand.Add(coinCard);
                p1.Hand.Add(new RocketCard(9990 + seed, RocketCardType.ChanDon, 3)); // Rival holds STOP!

                Assert.IsTrue(eng.PlayCard(0, coinCard.Id, -1, out _));
                Assert.AreEqual(RocketInteractionKind.None, eng.ActiveInteraction, "Rival's STOP must NEVER open ReactionWindow for MayManHayXuiXeo!");

                var lastEv = eng.EventLog.Last(e => (RocketCardType)e.CardType == RocketCardType.MayManHayXuiXeo);
                if (lastEv.RandomVariant == 0)
                {
                    sawHeads = true;
                    Assert.AreEqual(1, p0.CountCards(RocketCardType.DuCuuSinh), "Heads must grant 1 DuCuuSinh!");
                    Assert.AreEqual(0, p0.FuseTurns, "Heads must NOT ignite player!");
                }
                else
                {
                    sawTailsClean = true;
                    Assert.AreEqual(0, p0.CountCards(RocketCardType.DuCuuSinh), "Tails must NOT grant DuCuuSinh!");
                    Assert.AreEqual(2, p0.FuseTurns, "Tails on clean chair must ignite fuse (2 rounds)!");
                }
            }

            Assert.IsTrue(sawHeads, "Deterministic coin flips must produce Heads outcome.");
            Assert.IsTrue(sawTailsClean, "Deterministic coin flips must produce Tails outcome.");

            // 2. Verify Tails while Oiled triggers immediate Oil+Fire launch AFTER coin-toss event!
            for (int seed = 210; seed < 250 && !sawTailsOiledLaunch; seed++)
            {
                var eng = new RocketChairGameEngine();
                eng.StartNewOfflineMatch("Minh", 3, botCount: 2, deterministicSeed: seed);
                var p0 = eng.Players[0];
                p0.Hand.Clear();
                p0.IsOiled = true;
                var coinCard = new RocketCard(10100 + seed, RocketCardType.MayManHayXuiXeo);
                p0.Hand.Add(coinCard);

                Assert.IsTrue(eng.PlayCard(0, coinCard.Id, -1, out _));
                int coinIdx = -1, launchIdx = -1;
                for (int i = 0; i < eng.EventLog.Count; i++)
                {
                    var ev = eng.EventLog[i];
                    if ((RocketCardType)ev.CardType == RocketCardType.MayManHayXuiXeo && coinIdx < 0) coinIdx = i;
                    if ((RocketAnimEventKind)ev.Kind == RocketAnimEventKind.OilFireLaunch && launchIdx < 0) launchIdx = i;
                }
                if (coinIdx >= 0 && eng.EventLog[coinIdx].RandomVariant == 1)
                {
                    sawTailsOiledLaunch = true;
                    Assert.IsTrue(p0.IsEliminated, "Oiled player flipping Tails without Parachute must launch!");
                    Assert.Greater(launchIdx, coinIdx, "Coin toss Tails animation must precede OilFireLaunch!");
                }
            }
            Assert.IsTrue(sawTailsOiledLaunch, "Must verify oiled Tails launch path.");
        }

        [Test]
        public void VanCuocHoangKim_Unblockable_WagerGuessReveal_DoublesOnWin_LosesOnMiss_AndHidesDiceBeforeGuess()
        {
            Assert.IsFalse(RocketCardCatalog.IsCancellable(RocketCardType.VanCuocHoangKim), "VanCuocHoangKim MUST be unblockable!");

            // 1. Cannot play with 0 other cards in hand!
            var eEmpty = new RocketChairGameEngine();
            eEmpty.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 300);
            eEmpty.Players[0].Hand.Clear();
            var solo = new RocketCard(10200, RocketCardType.VanCuocHoangKim);
            eEmpty.Players[0].Hand.Add(solo);
            Assert.IsFalse(eEmpty.PlayCard(0, solo.Id, -1, out _), "Must require >=1 other card in hand to wager!");

            // 2. Full flow: Unblockable vs STOP -> Select >=1 cards -> Dice hidden during Guess -> Dice exposed on OpenBowl -> Win doubles & Loss discards!
            bool sawWin = false;
            bool sawLoss = false;
            for (int seed = 310; seed < 350 && (!sawWin || !sawLoss); seed++)
            {
                var eng = new RocketChairGameEngine();
                eng.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: seed);
                var p0 = eng.Players[0];
                var p1 = eng.Players[1];
                p1.IsBot = false;
                p0.Hand.Clear();
                p1.Hand.Clear();
                var wagerCard = new RocketCard(10300 + seed * 10, RocketCardType.VanCuocHoangKim);
                var betA = new RocketCard(10301 + seed * 10, RocketCardType.DuCuuSinh);
                var betB = new RocketCard(10302 + seed * 10, RocketCardType.MuonTho);
                p0.Hand.Add(wagerCard);
                p0.Hand.Add(betA);
                p0.Hand.Add(betB);
                p1.Hand.Add(new RocketCard(10303 + seed * 10, RocketCardType.ChanDon, 3)); // Rival holds STOP!

                Assert.IsTrue(eng.PlayCard(0, wagerCard.Id, -1, out _));
                Assert.AreEqual(RocketInteractionKind.GoldenWagerSelect, eng.ActiveInteraction, "Must skip ReactionWindow and go straight to wager select!");

                // Reject empty wager
                Assert.IsFalse(eng.ResolveGoldenWagerCards(0, System.Array.Empty<int>(), out _));

                // Wager BOTH cards (2 cards)
                Assert.IsTrue(eng.ResolveGoldenWagerCards(0, new[] { betA.Id, betB.Id }, out _));
                Assert.AreEqual(RocketInteractionKind.GoldenWagerGuess, eng.ActiveInteraction);
                var privDuringGuess = eng.CreatePrivateSnapshot(0);
                Assert.AreEqual(0, privDuringGuess.WagerDice.Length, "Dice MUST stay hidden from client before choosing Even/Odd!");
                Assert.AreEqual(2, privDuringGuess.WagerCardCount);

                // Guess EVEN (true)
                Assert.IsTrue(eng.ResolveGoldenWagerGuess(0, guessEven: true));
                Assert.AreEqual(RocketInteractionKind.GoldenWagerOpenBowl, eng.ActiveInteraction);
                var privOpen = eng.CreatePrivateSnapshot(0);
                Assert.AreEqual(3, privOpen.WagerDice.Length, "All 3 dice must be exposed during interactive OpenBowl peek!");
                foreach (int d in privOpen.WagerDice)
                {
                    Assert.GreaterOrEqual(d, 1);
                    Assert.LessOrEqual(d, 6);
                }
                int sum = privOpen.WagerDice[0] + privOpen.WagerDice[1] + privOpen.WagerDice[2];
                bool expectedWin = (sum % 2) == 0;

                // Reveal & payout!
                int discBefore = eng.DiscardPile.Count;
                Assert.IsTrue(eng.ResolveGoldenWagerReveal(0));
                Assert.AreEqual(RocketInteractionKind.None, eng.ActiveInteraction);

                if (expectedWin)
                {
                    sawWin = true;
                    Assert.AreEqual(4, p0.Hand.Count, "Winning 2 wagered cards must return them + 2 bonus copies (=4 total)!");
                    Assert.AreEqual(2, p0.CountCards(RocketCardType.DuCuuSinh));
                    Assert.AreEqual(2, p0.CountCards(RocketCardType.MuonTho));
                }
                else
                {
                    sawLoss = true;
                    Assert.AreEqual(0, p0.Hand.Count, "Losing 2 wagered cards must forfeit both!");
                    Assert.AreEqual(discBefore + 2, eng.DiscardPile.Count);
                }
            }
            Assert.IsTrue(sawWin, "Deterministic seeds must cover Winning wager outcome.");
            Assert.IsTrue(sawLoss, "Deterministic seeds must cover Losing wager outcome.");
        }

        [Test]
        public void ThanBip_SwapsChosenOwnCardWithBlindTargetCard_AndCanBeCancelledOnlyByTarget()
        {
            // 1. Cannot play with 0 other cards in hand!
            var eSolo = new RocketChairGameEngine();
            eSolo.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 400);
            eSolo.Players[0].Hand.Clear();
            var solo = new RocketCard(11000, RocketCardType.ThanBip);
            eSolo.Players[0].Hand.Add(solo);
            Assert.IsFalse(eSolo.PlayCard(0, solo.Id, 1, out _), "ThanBip must require >=1 other card in hand to swap!");

            // 2. Full 2-step swap: P0 picks own card -> picks blind index of P1 -> cards atomically swap!
            var eng = new RocketChairGameEngine();
            eng.StartNewOfflineMatch("Minh", 3, botCount: 2, deterministicSeed: 401);
            var p0 = eng.Players[0];
            var p1 = eng.Players[1];
            var p2 = eng.Players[2];
            p1.IsBot = false; p2.IsBot = false;
            p0.Hand.Clear(); p1.Hand.Clear(); p2.Hand.Clear();

            var tb = new RocketCard(11010, RocketCardType.ThanBip);
            var ownGive = new RocketCard(11011, RocketCardType.LaThuong, 0);
            var ownKeep = new RocketCard(11012, RocketCardType.DuCuuSinh);
            var tgtCard0 = new RocketCard(11013, RocketCardType.MuonTho);
            var tgtCard1 = new RocketCard(11014, RocketCardType.QuatGio);
            p0.Hand.Add(tb); p0.Hand.Add(ownGive); p0.Hand.Add(ownKeep);
            p1.Hand.Add(tgtCard0); p1.Hand.Add(tgtCard1);
            p2.Hand.Add(new RocketCard(11015, RocketCardType.ChanDon, 3)); // Bystander P2 holds STOP — must NOT block!

            Assert.IsTrue(eng.PlayCard(0, tb.Id, p1.Id, out _));
            Assert.AreEqual(RocketInteractionKind.TricksterPickOwn, eng.ActiveInteraction, "Bystander P2 cannot cancel ThanBip targeting P1!");

            Assert.IsTrue(eng.ResolveTricksterPickOwn(0, ownGive.Id));
            Assert.AreEqual(RocketInteractionKind.TricksterPickTarget, eng.ActiveInteraction);
            Assert.AreEqual(2, eng.CreatePublicSnapshot().PendingTargetHandCount, "Blind picker must see exact target hand count!");

            Assert.IsTrue(eng.ResolveTricksterPickTarget(0, 0));
            Assert.AreEqual(RocketInteractionKind.None, eng.ActiveInteraction);
            Assert.IsTrue(p0.Hand.Any(c => c.Id == tgtCard0.Id), "P0 must receive chosen blind card from P1!");
            Assert.IsFalse(p0.Hand.Any(c => c.Id == ownGive.Id), "P0's given card must leave P0's hand!");
            Assert.IsTrue(p1.Hand.Any(c => c.Id == ownGive.Id), "P1 must receive P0's chosen swapped card!");
            Assert.AreEqual(2, p0.Hand.Count);
            Assert.AreEqual(2, p1.Hand.Count);
        }

        [Test]
        public void DungThoiGian_PassiveHoldsMaxOneDotLuaWithoutBurning_IgnoresChayLan_AndProtectsEvenWhenOiled()
        {
            // 1. Passive cannot be played manually!
            var eng = new RocketChairGameEngine();
            eng.StartNewOfflineMatch("Minh", 3, botCount: 2, deterministicSeed: 450);
            var p0 = eng.Players[0];
            p0.Hand.Clear();
            var ts1 = new RocketCard(12001, RocketCardType.DungThoiGian);
            var ts2 = new RocketCard(12002, RocketCardType.DungThoiGian);
            p0.Hand.Add(ts1);
            p0.Hand.Add(ts2);
            p0.IsOiled = true; // Even while Oiled, Time Stop freezes DotLua before it can ignite oil!

            Assert.IsFalse(eng.PlayCard(0, ts1.Id, -1, out _), "DungThoiGian is passive and must NOT be manually playable!");

            // 2. Draw 1st DotLua -> DungThoiGian STAYS in hand freezing DotLua silently (NO fire, NO Oil launch,
            //    ONLY announces normal safe draw — zero hazard reveal or public DungThoiGian alert)!
            var fire1 = new RocketCard(12010, RocketCardType.DotLua);
            eng.DrawPile.Insert(0, fire1);
            Assert.IsTrue(eng.DrawCard(0, out _));
            Assert.IsFalse(p0.IsEliminated, "DungThoiGian must prevent Oil+Fire launch when drawing DotLua!");
            Assert.AreEqual(0, p0.FuseTurns, "DungThoiGian must prevent fuse ignition!");
            Assert.AreEqual(1, p0.CountCards(RocketCardType.DotLua), "Drawn DotLua must now be held safely in player's hand!");
            Assert.AreEqual(2, p0.CountCards(RocketCardType.DungThoiGian), "DungThoiGian stays in hand keeping DotLua frozen!");
            Assert.IsTrue(eng.LastMessage.Contains("rút 1 lá bài an toàn"), "Must announce ONLY safe draw to keep stealth surprise!");
            Assert.IsFalse(eng.LastMessage.Contains("Đốt Lửa") || eng.LastMessage.Contains("DỪNG THỜI GIAN"), "Must NEVER reveal DotLua or DungThoiGian publicly!");
            Assert.IsFalse(eng.EventLog.Any(ev => (RocketAnimEventKind)ev.Kind == RocketAnimEventKind.CardDraw && ev.CountValue == 1),
                "Must NOT emit public hazard reveal CardDraw(CountValue=1)!");
            Assert.IsFalse(eng.EventLog.Any(ev => (RocketAnimEventKind)ev.Kind == RocketAnimEventKind.CardEffect && (RocketCardType)ev.CardType == RocketCardType.DungThoiGian),
                "Must NOT broadcast public DungThoiGian animation when triggered stealthily!");

            // 3. Draw 2nd DotLua while ALREADY holding 1 DotLua -> MAX 1 rule! 2nd DotLua must trigger normal fire!
            var e2 = new RocketChairGameEngine();
            e2.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 451);
            var q0 = e2.Players[0];
            q0.Hand.Clear();
            q0.Hand.Add(new RocketCard(12020, RocketCardType.DotLua));       // Already holding 1 DotLua!
            q0.Hand.Add(new RocketCard(12021, RocketCardType.DungThoiGian)); // Has DungThoiGian!
            e2.DrawPile.Insert(0, new RocketCard(12022, RocketCardType.DotLua));
            Assert.IsTrue(e2.DrawCard(0, out _));
            Assert.AreEqual(RocketInteractionKind.FireDefusePrompt, e2.ActiveInteraction, "Max 1 held DotLua: 2nd DotLua must trigger normal fire prompt!");

            // 4. Draw ChayLan while holding DungThoiGian -> MUST NOT trigger (not allowed for ChayLan)!
            var e3 = new RocketChairGameEngine();
            e3.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 452);
            var r0 = e3.Players[0];
            r0.Hand.Clear();
            r0.Hand.Add(new RocketCard(12030, RocketCardType.DungThoiGian));
            e3.DrawPile.Insert(0, new RocketCard(12031, RocketCardType.ChayLan));
            Assert.IsTrue(e3.DrawCard(0, out _));
            Assert.AreEqual(RocketInteractionKind.FireDefusePrompt, e3.ActiveInteraction, "DungThoiGian MUST NOT stop ChayLan!");
            Assert.AreEqual(1, r0.CountCards(RocketCardType.DungThoiGian), "DungThoiGian stays in hand on ChayLan!");

            // 5. TRAP ON SWAP (ThanBip) & STEAL (NhamMatChonBua): passing/stealing frozen DotLua IMMEDIATELY ignites recipient!
            var e4 = new RocketChairGameEngine();
            e4.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 453);
            var s0 = e4.Players[0];
            var s1 = e4.Players[1];
            s1.IsBot = false;
            s0.Hand.Clear(); s1.Hand.Clear();
            var frozenFire = new RocketCard(12040, RocketCardType.DotLua);
            var tsHolder = new RocketCard(12041, RocketCardType.DungThoiGian);
            var swapCard = new RocketCard(12042, RocketCardType.ThanBip);
            var victimCard = new RocketCard(12043, RocketCardType.AiBietGiDau);
            s0.Hand.Add(frozenFire); s0.Hand.Add(tsHolder); s0.Hand.Add(swapCard);
            s1.Hand.Add(victimCard);

            Assert.IsTrue(e4.PlayCard(0, swapCard.Id, s1.Id, out _, skipReactionWindow: true));
            Assert.IsTrue(e4.ResolveTricksterPickOwn(0, frozenFire.Id));
            Assert.IsTrue(e4.ResolveTricksterPickTarget(0, 0));
            Assert.AreEqual(2, s1.FuseTurns, "Swapping frozen DotLua onto P1 via ThanBip must IMMEDIATELY ignite P1!");
            Assert.AreEqual(0, s1.CountCards(RocketCardType.DotLua), "Triggered frozen DotLua is discarded, not kept in P1's hand!");

            // 6. LOSING DUNGTHOIGIAN THAWS FROZEN FIRE IMMEDIATELY ON HOLDER!
            var e5 = new RocketChairGameEngine();
            e5.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 454);
            var t0 = e5.Players[0];
            var t1 = e5.Players[1];
            t1.IsBot = false;
            t0.Hand.Clear(); t1.Hand.Clear();
            var stealCard = new RocketCard(12050, RocketCardType.MuonTho);
            var t1Freeze = new RocketCard(12051, RocketCardType.DungThoiGian);
            var t1Fire = new RocketCard(12052, RocketCardType.DotLua);
            t0.Hand.Add(stealCard);
            t1.Hand.Add(t1Freeze); t1.Hand.Add(t1Fire);

            Assert.IsTrue(e5.PlayCard(0, stealCard.Id, t1.Id, out _, skipReactionWindow: true));
            Assert.IsTrue(e5.ResolveInfinityPick(0, t1Freeze.Id)); // P0 steals P1's only DungThoiGian!
            Assert.AreEqual(2, t1.FuseTurns, "Losing last DungThoiGian while holding frozen DotLua must IMMEDIATELY ignite P1!");
            Assert.AreEqual(0, t1.CountCards(RocketCardType.DotLua), "Thawed DotLua explodes & leaves P1's hand!");
        }

        [Test]
        public void GuongNhanBan_CopiesOpponentLastCard_AndClonedAttackCanBeCancelledOrCountered()
        {
            // 1. Cannot play if no opponent has played a copyable card yet, AND cannot copy passive/rescue cards!
            Assert.IsFalse(RocketCardCatalog.IsMirrorCopyable(RocketCardType.DapLua));
            Assert.IsFalse(RocketCardCatalog.IsMirrorCopyable(RocketCardType.TamXaPhong));
            Assert.IsFalse(RocketCardCatalog.IsMirrorCopyable(RocketCardType.DuCuuSinh));
            Assert.IsFalse(RocketCardCatalog.IsMirrorCopyable(RocketCardType.DungThoiGian));
            Assert.IsFalse(RocketCardCatalog.IsMirrorCopyable(RocketCardType.ChanDon));
            Assert.IsFalse(RocketCardCatalog.IsMirrorCopyable(RocketCardType.PhanDon));

            var e0 = new RocketChairGameEngine();
            e0.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 500);
            e0.Players[0].Hand.Clear();
            e0.Players[1].Hand.Clear();
            e0.Players[1].IsBot = false;
            e0.Players[0].IsOiled = true;
            e0.Players[0].FuseTurns = 2;
            var soap = new RocketCard(13002, RocketCardType.TamXaPhong);
            var water = new RocketCard(13003, RocketCardType.DapLua);
            var m0 = new RocketCard(13001, RocketCardType.GuongNhanBan);
            e0.Players[0].Hand.Add(soap);
            e0.Players[0].Hand.Add(water);
            e0.Players[1].Hand.Add(m0);
            for (int i = 0; i < 4; i++) e0.DrawPile.Insert(0, new RocketCard(13020 + i, RocketCardType.AiBietGiDau));

            // P0 plays TamXaPhong & DapLua (both rescue cards) then draws -> P1 still cannot mirror them!
            Assert.IsTrue(e0.PlayCard(0, soap.Id, -1, out _));
            Assert.IsTrue(e0.PlayCard(0, water.Id, -1, out _));
            Assert.IsTrue(e0.DrawCard(0, out _));
            Assert.AreEqual(1, e0.CurrentPlayerId);
            Assert.AreEqual(-1, e0.CreatePrivateSnapshot(1).MirrorCopyCardType, "Rescue cards DapLua/TamXaPhong must NEVER be mirrorable!");
            Assert.IsFalse(e0.PlayCard(1, m0.Id, -1, out _), "Cannot play GuongNhanBan when opponent only played rescue cards!");

            // 2. P0 plays PhatSungBatNgo on P1 -> P1's turn: P1 mirrors with GuongNhanBan back at P0!
            //    P0 holds PhanDon -> MUST open ReactionWindow & allow P0 to Counter the cloned attack back onto P1!
            var eng = new RocketChairGameEngine();
            eng.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 501);
            var p0 = eng.Players[0];
            var p1 = eng.Players[1];
            p1.IsBot = false;
            p0.Hand.Clear(); p1.Hand.Clear();
            for (int i = 0; i < 8; i++) eng.DrawPile.Insert(0, new RocketCard(13100 + i, RocketCardType.AiBietGiDau));

            var sniper = new RocketCard(13010, RocketCardType.PhatSungBatNgo);
            var counterP0 = new RocketCard(13011, RocketCardType.PhanDon, 0);
            var mirrorP1 = new RocketCard(13012, RocketCardType.GuongNhanBan);
            p0.Hand.Add(sniper);
            p0.Hand.Add(counterP0);
            p1.Hand.Add(mirrorP1);

            Assert.IsTrue(eng.PlayCard(0, sniper.Id, p1.Id, out _, skipReactionWindow: true));
            Assert.AreEqual(1, eng.CurrentPlayerId, "Turn advances to P1 after PhatSungBatNgo!");
            Assert.AreEqual((int)RocketCardType.PhatSungBatNgo, eng.CreatePrivateSnapshot(1).MirrorCopyCardType,
                "P1's snapshot must show PhatSungBatNgo as the opponent card to mirror!");

            int p1HandBeforeMirror = p1.Hand.Count;
            Assert.IsTrue(eng.PlayCard(1, mirrorP1.Id, p0.Id, out _));
            Assert.AreEqual(RocketInteractionKind.ReactionWindow, eng.ActiveInteraction,
                "Cloned attack from GuongNhanBan MUST open ReactionWindow for target P0!");
            Assert.IsTrue(eng.CanPlayerReactCounter(0), "Target P0 must be able to Counter cloned PhatSungBatNgo!");

            // P0 counters the cloned sniper back onto P1!
            Assert.IsTrue(eng.PlayCard(0, counterP0.Id, -1, out _));
            eng.TickReactionTimer(RocketChairGameEngine.DefaultReactionWindowSeconds + 1f);
            Assert.AreEqual(RocketInteractionKind.None, eng.ActiveInteraction);
            Assert.AreEqual(p1HandBeforeMirror - 1 + 2, p1.Hand.Count,
                "Countered cloned PhatSungBatNgo must deal 2 sniper cards back onto P1!");

            // 3. Also verify cloning a non-attack card (DaoChieu) mirrors its exact effect!
            var e2 = new RocketChairGameEngine();
            e2.StartNewOfflineMatch("Minh", 3, botCount: 2, deterministicSeed: 502);
            e2.Players[1].IsBot = false; e2.Players[2].IsBot = false;
            e2.Players[0].Hand.Clear(); e2.Players[1].Hand.Clear(); e2.Players[2].Hand.Clear();
            var rev = new RocketCard(13201, RocketCardType.DaoChieu);
            var mir = new RocketCard(13202, RocketCardType.GuongNhanBan);
            e2.Players[0].Hand.Add(rev);
            e2.Players[2].Hand.Add(mir);
            for (int i = 0; i < 4; i++) e2.DrawPile.Insert(0, new RocketCard(13210 + i, RocketCardType.AiBietGiDau));

            Assert.AreEqual(1, e2.PlayDirection);
            Assert.IsTrue(e2.PlayCard(0, rev.Id, -1, out _, skipReactionWindow: true));
            Assert.AreEqual(-1, e2.PlayDirection);
            Assert.IsTrue(e2.DrawCard(0, out _)); // moves backwards 0 -> 2
            Assert.AreEqual(2, e2.CurrentPlayerId);
            Assert.IsTrue(e2.PlayCard(2, mir.Id, -1, out _, skipReactionWindow: true));
            Assert.AreEqual(1, e2.PlayDirection, "GuongNhanBan copying DaoChieu must flip PlayDirection back to +1!");
        }

        [Test]
        public void Ngu8TiengTrong1Tieng_BlursVictim_BlocksDraw_WastesRescueOrPassive_ExecutesActive_AndSupportsCounter()
        {
            // 1. P0 hits P1 with Ngu8TiengTrong1Tieng -> P1 is blurred, cannot Draw while holding cards,
            //    playing passive DuCuuSinh wastes it with NO effect and restores clear vision!
            var e1 = new RocketChairGameEngine();
            e1.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 550);
            var p0 = e1.Players[0];
            var p1 = e1.Players[1];
            p1.IsBot = false;
            p0.Hand.Clear(); p1.Hand.Clear();
            for (int i = 0; i < 6; i++) e1.DrawPile.Insert(0, new RocketCard(14100 + i, RocketCardType.AiBietGiDau));

            var sleepAtk = new RocketCard(14001, RocketCardType.Ngu8TiengTrong1Tieng);
            var chuteP1 = new RocketCard(14002, RocketCardType.DuCuuSinh);
            var waterP1 = new RocketCard(14003, RocketCardType.DapLua);
            p0.Hand.Add(sleepAtk);
            p1.Hand.Add(chuteP1);
            p1.Hand.Add(waterP1);
            p1.FuseTurns = 2; // Even burning, blind-playing DapLua wastes it with NO effect!
            p1.FuseStepsRemaining = 2;

            Assert.IsTrue(e1.PlayCard(0, sleepAtk.Id, p1.Id, out _, skipReactionWindow: true));
            Assert.IsTrue(p1.IsVisionBlurred, "Victim P1 must become vision-blurred!");
            Assert.IsTrue(e1.DrawCard(0, out _));
            Assert.AreEqual(1, e1.CurrentPlayerId);

            // Cannot draw while blurred & holding cards
            Assert.IsFalse(e1.DrawCard(1, out _), "Blurred player with cards in hand MUST play 1 card before drawing!");

            // Blind-playing passive DuCuuSinh wastes it & immediately clears blur!
            int discBefore = e1.DiscardPile.Count;
            Assert.IsTrue(e1.PlayCard(1, chuteP1.Id, -1, out _));
            Assert.IsFalse(p1.IsVisionBlurred, "Vision must restore immediately after playing 1 blind card!");
            Assert.AreEqual(1, p1.Hand.Count, "Passive DuCuuSinh must be lost when played blind!");
            Assert.AreEqual(discBefore + 1, e1.DiscardPile.Count);

            // 2. Also verify blind-playing Rescue card (DapLua) while blurred wastes it without extinguishing fuse!
            p1.IsVisionBlurred = true;
            Assert.IsTrue(e1.PlayCard(1, waterP1.Id, -1, out _));
            Assert.IsFalse(p1.IsVisionBlurred);
            Assert.AreEqual(0, p1.Hand.Count, "Blind-played DapLua must be lost!");
            Assert.AreEqual(2, p1.FuseTurns, "Blind-played Rescue card must have NO effect (fuse stays 2)!");

            // 3. Blind-playing an ACTIVE card (DaoChieu) DOES trigger its normal effect AND restores vision!
            var rev = new RocketCard(14010, RocketCardType.DaoChieu);
            p1.Hand.Add(rev);
            p1.IsVisionBlurred = true;
            Assert.AreEqual(1, e1.PlayDirection);
            Assert.IsTrue(e1.PlayCard(1, rev.Id, -1, out _, skipReactionWindow: true));
            Assert.IsFalse(p1.IsVisionBlurred, "Vision restores after blind-playing active card!");
            Assert.AreEqual(-1, e1.PlayDirection, "Active card played blind must still execute its effect!");

            // 4. Victim with PhanDon can Counter Ngu8TiengTrong1Tieng back onto attacker!
            var e2 = new RocketChairGameEngine();
            e2.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 551);
            var a0 = e2.Players[0];
            var a1 = e2.Players[1];
            a1.IsBot = false;
            a0.Hand.Clear(); a1.Hand.Clear();
            var sleep2 = new RocketCard(14020, RocketCardType.Ngu8TiengTrong1Tieng);
            var cnt = new RocketCard(14021, RocketCardType.PhanDon, 0);
            a0.Hand.Add(sleep2);
            a1.Hand.Add(cnt);

            Assert.IsTrue(e2.PlayCard(0, sleep2.Id, a1.Id, out _));
            Assert.AreEqual(RocketInteractionKind.ReactionWindow, e2.ActiveInteraction);
            Assert.IsTrue(e2.CanPlayerReactCounter(1));
            Assert.IsTrue(e2.PlayCard(1, cnt.Id, -1, out _));
            e2.TickReactionTimer(RocketChairGameEngine.DefaultReactionWindowSeconds + 1f);
            Assert.IsTrue(a0.IsVisionBlurred, "Countered Ngu8TiengTrong1Tieng must blur the original attacker!");
            Assert.IsFalse(a1.IsVisionBlurred);
        }

        [Test]
        public void VisionBlurred_All31CardTypesPlayCleanly_AndGameViewOneTapUnblursWithNonBlockingOverlay()
        {
            // 1. Core exhaustive check: EVERY single one of the 31 RocketCardTypes must succeed when played blind
            //    while vision-blurred (even GuongNhanBan copying VanCuocHoangKim/ThanBip with only 1 card in hand!).
            foreach (RocketCardType cardType in System.Enum.GetValues(typeof(RocketCardType)))
            {
                var eng = new RocketChairGameEngine();
                eng.StartNewOfflineMatch("Minh", 3, botCount: 2, deterministicSeed: 700 + (int)cardType);
                var p0 = eng.Players[0];
                var p1 = eng.Players[1];
                p1.IsBot = false;
                eng.Players[2].IsBot = false;

                // Seed last opponent play as VanCuocHoangKim so GuongNhanBan with Hand.Count == 1 exercises the exact edge case!
                p1.Hand.Clear();
                p1.Hand.Add(new RocketCard(16000 + (int)cardType, RocketCardType.VanCuocHoangKim));
                p1.Hand.Add(new RocketCard(16100 + (int)cardType, RocketCardType.AiBietGiDau));
                p0.Hand.Clear();
                var testCard = new RocketCard(16200 + (int)cardType, cardType, 0);
                p0.Hand.Add(testCard);
                p0.IsVisionBlurred = true;

                Assert.IsTrue(eng.PlayCard(0, testCard.Id, -1, out string err, skipReactionWindow: true),
                    $"Blind-playing {cardType} while vision-blurred MUST succeed! Error: {err}");
                Assert.IsFalse(p0.IsVisionBlurred, $"Vision MUST clear after blind-playing {cardType}!");
            }

            // Also verify GuongNhanBan when opponent literally just played VanCuocHoangKim and blurred victim has ONLY GuongNhanBan in hand!
            var eMirror = new RocketChairGameEngine();
            eMirror.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 760);
            var m0 = eMirror.Players[0];
            var m1 = eMirror.Players[1];
            m1.IsBot = false;
            m0.Hand.Clear(); m1.Hand.Clear();
            var mWager = new RocketCard(16500, RocketCardType.VanCuocHoangKim);
            var mBet = new RocketCard(16501, RocketCardType.AiBietGiDau);
            var mMirror = new RocketCard(16502, RocketCardType.GuongNhanBan);
            m0.Hand.Add(mWager); m0.Hand.Add(mBet);
            m1.Hand.Add(mMirror);
            for (int i = 0; i < 4; i++) eMirror.DrawPile.Insert(0, new RocketCard(16510 + i, RocketCardType.AiBietGiDau));
            Assert.IsTrue(eMirror.PlayCard(0, mWager.Id, -1, out _));
            Assert.IsTrue(eMirror.ResolveGoldenWagerCards(0, new[] { mBet.Id }, out _));
            Assert.IsTrue(eMirror.ResolveGoldenWagerGuess(0, true));
            Assert.IsTrue(eMirror.ResolveGoldenWagerReveal(0));
            Assert.IsTrue(eMirror.DrawCard(0, out _)); // Advances to P1
            Assert.AreEqual(1, eMirror.CurrentPlayerId);
            m1.IsVisionBlurred = true;
            Assert.IsTrue(eMirror.PlayCard(1, mMirror.Id, -1, out string mErr),
                $"Blind-playing solo GuongNhanBan copying VanCuocHoangKim MUST succeed (waste cleanly) instead of rejecting! Error: {mErr}");
            Assert.IsFalse(m1.IsVisionBlurred, "Blurred player must recover vision after solo blind GuongNhanBan!");
            Assert.AreEqual(0, m1.Hand.Count);

            // 2. Live UI View verification: overlay must stay visible WITHOUT blocking raycasts, and 1-tap on any blurred card plays it!
            GameObject hostGo = new GameObject("TestBlurredViewHost");
            try
            {
                var view = hostGo.AddComponent<GheTenLuaGameView>();
                view.InitializeAll();
                view.StartOfflineMatch("Minh", 3, botCount: 2, seed: 777);

                var session = hostGo.GetComponent<RocketOnlineSession>();
                var engine = session.HostEngine;
                var p0 = engine.Players[0];
                p0.Hand.Clear();
                p0.Hand.Add(new RocketCard(16901, RocketCardType.DuCuuSinh));
                p0.Hand.Add(new RocketCard(16902, RocketCardType.DaoChieu));
                p0.IsVisionBlurred = true;
                session.BroadcastAll();

                Transform overlayTr = hostGo.transform.Find("GheTenLuaCanvas/SleepBlurVisionOverlay");
                Assert.IsNotNull(overlayTr, "SleepBlurVisionOverlay must exist in Canvas!");
                Assert.IsTrue(overlayTr.gameObject.activeSelf, "SleepBlurVisionOverlay MUST stay active in gameplay while blurred!");
                var overlayCg = overlayTr.GetComponent<CanvasGroup>();
                Assert.IsNotNull(overlayCg);
                Assert.IsFalse(overlayCg.blocksRaycasts, "SleepBlurVisionOverlay MUST NOT block clicks on hand cards!");

                var handContent = hostGo.GetComponentsInChildren<RectTransform>(true)
                    .First(rt => rt.name == "Content" && rt.parent != null && rt.parent.parent != null && rt.parent.parent.name == "HandScroll");
                var cardButtons = handContent.GetComponentsInChildren<UnityEngine.UI.Button>(false);
                Assert.AreEqual(2, cardButtons.Length, "Both blurred cards must be rendered in HandScroll!");
                Assert.IsTrue(cardButtons.All(b => b.interactable), "All blurred hand cards must be interactable on player's turn!");

                // Single tap on the first blurred card must IMMEDIATELY play it and clear vision blur!
                cardButtons[0].onClick.Invoke();
                Assert.IsFalse(p0.IsVisionBlurred, "Single tap on blurred hand card MUST play it and immediately clear IsVisionBlurred!");
                Assert.AreEqual(1, p0.Hand.Count, "Exactly 1 blind card must be spent from hand!");
                Assert.IsFalse(overlayTr.gameObject.activeSelf, "SleepBlurVisionOverlay must turn off right after waking up!");
            }
            finally
            {
                Object.DestroyImmediate(hostGo);
            }
        }

        [Test]
        public void DuCuuSinh_ActivatesAcrossAllLaunchPaths_NeverEvictedFromEventLog_AndNeverDiesHoldingParachute()
        {
            // 1. Fuse=0 full-round countdown with Parachute -> rescues & resets!
            var e1 = new RocketChairGameEngine();
            e1.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 801);
            var p0 = e1.Players[0];
            p0.Hand.Clear();
            p0.Hand.Add(new RocketCard(17001, RocketCardType.DuCuuSinh));
            p0.FuseTurns = 1;
            p0.FuseStepsRemaining = 1;
            for (int i = 0; i < 6; i++) e1.DrawPile.Insert(0, new RocketCard(17010 + i, RocketCardType.AiBietGiDau));
            Assert.IsTrue(e1.DrawCard(0, out _)); // P0 -> P1 (FuseStepsRemaining 1 -> 0)
            Assert.IsTrue(e1.DrawCard(1, out _)); // P1 -> P0 (FuseTurns 1 -> 0 -> TriggerRocketLaunch -> Parachute!)
            Assert.IsFalse(p0.IsEliminated, "Parachute must save P0 when fuse ticks to 0!");
            Assert.AreEqual(0, p0.FuseTurns);
            Assert.AreEqual(RocketChairGameEngine.DefaultFuseTurns, p0.MaxFuseMemory);
            Assert.AreEqual(0, p0.CountCards(RocketCardType.DuCuuSinh));
            Assert.IsTrue(e1.EventLog.Any(ev => (RocketAnimEventKind)ev.Kind == RocketAnimEventKind.ParachuteRescue));

            // 2. QuatGio dropping FuseTurns 1 -> 0 with Parachute -> rescues!
            var e2 = new RocketChairGameEngine();
            e2.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 802);
            e2.Players[1].IsBot = false;
            e2.Players[1].FuseTurns = 1;
            e2.Players[1].MaxFuseMemory = 1;
            e2.Players[1].Hand.Clear();
            e2.Players[1].Hand.Add(new RocketCard(17020, RocketCardType.DuCuuSinh));
            var fan = new RocketCard(17021, RocketCardType.QuatGio);
            e2.Players[0].Hand.Add(fan);
            Assert.IsTrue(e2.PlayCard(0, fan.Id, -1, out _, skipReactionWindow: true));
            Assert.IsFalse(e2.Players[1].IsEliminated, "Parachute must save P1 when QuatGio drops fuse to 0!");
            Assert.AreEqual(0, e2.Players[1].FuseTurns);
            Assert.AreEqual(RocketChairGameEngine.DefaultFuseTurns, e2.Players[1].MaxFuseMemory);

            // 3. Burning + DoDau AND Oiled + DotLua both activate Parachute & tag OilCombo on ParachuteRescue event!
            var e3 = new RocketChairGameEngine();
            e3.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 803);
            var b0 = e3.Players[0];
            b0.Hand.Clear();
            b0.Hand.Add(new RocketCard(17030, RocketCardType.DuCuuSinh));
            b0.Hand.Add(new RocketCard(17031, RocketCardType.DuCuuSinh));
            b0.IsOiled = true;
            e3.DrawPile.Insert(0, new RocketCard(17032, RocketCardType.DotLua));
            Assert.IsTrue(e3.DrawCard(0, out _));
            Assert.IsFalse(b0.IsEliminated, "Parachute #1 must save Oiled P0 drawing DotLua!");
            Assert.IsFalse(b0.IsOiled, "Chair reset must wash oil cleanly!");
            Assert.AreEqual(1, b0.CountCards(RocketCardType.DuCuuSinh));
            var oilChuteEv = e3.EventLog.Last(ev => (RocketAnimEventKind)ev.Kind == RocketAnimEventKind.ParachuteRescue);
            Assert.AreEqual(1, oilChuteEv.CountValue, "Oil-combo ParachuteRescue event must preserve oil-combo visual flag!");
            Assert.IsTrue(oilChuteEv.IsOilAndPersonFire);

            // 4. HoiChieuTroiMua 5 forced draws hitting multiple hazards -> ParachuteRescue is NEVER evicted from EventLog!
            var e4 = new RocketChairGameEngine();
            e4.StartNewOfflineMatch("Minh", 3, botCount: 1, deterministicSeed: 804);
            var r0 = e4.Players[0];
            var r1 = e4.Players[1];
            r0.Hand.Clear(); r1.Hand.Clear();
            r0.IsOiled = true; r1.IsOiled = true;
            r0.Hand.Add(new RocketCard(17040, RocketCardType.DuCuuSinh));
            r1.Hand.Add(new RocketCard(17041, RocketCardType.DuCuuSinh));
            var rain = new RocketCard(17042, RocketCardType.HoiChieuTroiMua);
            r0.Hand.Add(rain);
            e4.DrawPile.Insert(0, new RocketCard(17047, RocketCardType.AiBietGiDau));
            e4.DrawPile.Insert(0, new RocketCard(17046, RocketCardType.DotLua));
            e4.DrawPile.Insert(0, new RocketCard(17045, RocketCardType.DoDau));
            e4.DrawPile.Insert(0, new RocketCard(17044, RocketCardType.DoDau));
            e4.DrawPile.Insert(0, new RocketCard(17043, RocketCardType.DotLua)); // Draw #1 triggers Oil+Fire ParachuteRescue!
            Assert.IsTrue(e4.PlayCard(0, rain.Id, -1, out _));
            Assert.IsTrue(e4.EventLog.Any(ev => (RocketAnimEventKind)ev.Kind == RocketAnimEventKind.ParachuteRescue),
                "ParachuteRescue event MUST NOT be evicted from EventLog during 5-card HoiChieuTroiMua chains!");

            // 5. 25-match fuzz invariant: NO player may EVER become eliminated while holding DuCuuSinh!
            for (int seed = 820; seed < 845; seed++)
            {
                var ef = new RocketChairGameEngine();
                ef.StartNewOfflineMatch("AI0", 0, botCount: 3, deterministicSeed: seed);
                ef.Players[0].IsBot = true;
                for (int step = 0; step < 300 && !ef.IsFinished; step++)
                {
                    ef.ExecuteBotStep();
                    foreach (var pl in ef.Players)
                    {
                        if (pl.IsEliminated)
                        {
                            Assert.AreEqual(0, pl.CountCards(RocketCardType.DuCuuSinh),
                                $"Seed {seed} step {step}: {pl.Name} was eliminated while STILL holding DuCuuSinh!");
                        }
                    }
                }
            }
        }

        [Test]
        public void VoiceAmplifier_BoostsQuietMicWithSoftLimiter_AndPerPlayerVolumeControlsWorkInMixerUI()
        {
            // 1. Quiet microphone signal (0.04 amplitude) + DC offset -> amplified cleanly by ApplyMicAmplifier!
            float[] quiet = new float[RocketVoiceCodec.FrameSamples];
            for (int i = 0; i < quiet.Length; i++)
                quiet[i] = 0.25f + Mathf.Sin(i * 0.22f) * 0.04f; // +0.25 DC bias + soft voice

            float dc = 0.25f;
            float agc = 1.0f;
            float rms1x = RocketVoiceCodec.ApplyMicAmplifier((float[])quiet.Clone(), 0, quiet.Length, 1.0f, false, ref dc, ref agc);

            float dcBoost = 0.25f;
            float agcBoost = 1.0f;
            float[] boostedBuf = (float[])quiet.Clone();
            float rmsBoosted = RocketVoiceCodec.ApplyMicAmplifier(boostedBuf, 0, boostedBuf.Length, 3.5f, true, ref dcBoost, ref agcBoost);

            Assert.Greater(rmsBoosted, rms1x * 3.0f, "350% Mic Amplifier + AutoBoost must make quiet mic >3x louder!");
            Assert.IsTrue(boostedBuf.All(s => !float.IsNaN(s) && s >= -0.97f && s <= 0.97f),
                "Soft tanh limiter must prevent digital clipping/NaN!");

            // 2. Loud shout at 450% max gain stays smoothly bounded (no harsh >1.0 clipping)
            float[] shout = new float[RocketVoiceCodec.FrameSamples];
            for (int i = 0; i < shout.Length; i++) shout[i] = Mathf.Sin(i * 0.18f) * 0.92f;
            float dcS = 0f, agcS = 1f;
            RocketVoiceCodec.ApplyMicAmplifier(shout, 0, shout.Length, RocketVoiceCodec.MaxMicGain, true, ref dcS, ref agcS);
            Assert.IsTrue(shout.All(s => s >= -0.97f && s <= 0.97f), "Loud shout at 450% gain must stay smoothly soft-limited!");

            // 3. Per-player playback boost (200%) boosts quiet remote audio safely without clipping
            float[] remotePcm = new float[RocketVoiceCodec.FrameSamples];
            for (int i = 0; i < remotePcm.Length; i++) remotePcm[i] = Mathf.Sin(i * 0.25f) * 0.20f;
            float remoteBefore = RocketVoiceCodec.ComputeRms(remotePcm, 0, remotePcm.Length);
            RocketVoiceCodec.ApplyPlaybackGain(remotePcm, 2.0f);
            float remoteAfter = RocketVoiceCodec.ComputeRms(remotePcm, 0, remotePcm.Length);
            Assert.Greater(remoteAfter, remoteBefore * 1.65f, "200% per-player volume boost must significantly amplify quiet teammate!");
            Assert.IsTrue(remotePcm.All(s => s >= -0.99f && s <= 0.99f));

            // 4. Live GheTenLuaGameView Voice Mixer Modal + RocketOnlineSession per-player volume isolation
            GameObject hostGo = new GameObject("TestVoiceMixerHost");
            try
            {
                var view = hostGo.AddComponent<GheTenLuaGameView>();
                view.InitializeAll();
                view.StartOfflineMatch("Minh", 3, botCount: 2, seed: 901);

                var session = hostGo.GetComponent<RocketOnlineSession>();
                var engine = session.HostEngine;
                // Mark P1 & P2 as remote human teammates so they populate the Per-Player Volume Mixer!
                engine.Players[1].IsBot = false;
                engine.Players[1].Name = "Bạn A";
                engine.Players[2].IsBot = false;
                engine.Players[2].Name = "Bạn B";
                session.BroadcastAll();

                view.OpenVoiceMixerModal();
                Transform modalTr = hostGo.transform.Find("GheTenLuaCanvas/VoiceMixerModal");
                Assert.IsNotNull(modalTr, "VoiceMixerModal must be built in Canvas!");
                Assert.IsTrue(modalTr.gameObject.activeSelf, "VoiceMixerModal must open cleanly!");

                // Adjust Mic Gain via UI Slider -> updates session.MicGain!
                var micSlider = modalTr.GetComponentsInChildren<UnityEngine.UI.Slider>(true)
                    .First(s => s.name == "MicGainSlider");
                micSlider.value = 3.75f;
                Assert.AreEqual(3.75f, session.MicGain, 0.01f, "Mic Gain slider must update RocketOnlineSession.MicGain!");

                // Toggle Auto-Boost via UI Button
                var agcBtn = modalTr.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                    .First(b => b.name == "VmAgcBtn");
                Assert.IsTrue(session.AutoBoostEnabled);
                agcBtn.onClick.Invoke();
                Assert.IsFalse(session.AutoBoostEnabled, "AGC button must toggle AutoBoostEnabled off!");

                // Adjust P1 to 180% and Mute P2 independently via their individual UI controls!
                var p1Slider = modalTr.GetComponentsInChildren<UnityEngine.UI.Slider>(true)
                    .First(s => s.name == "VolSlider_1");
                var p2MuteBtn = modalTr.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                    .First(b => b.name == "MuteBtn_2");
                p1Slider.value = 1.80f;
                p2MuteBtn.onClick.Invoke();

                Assert.AreEqual(1.80f, session.GetPlayerVoiceVolume(1), 0.01f, "P1 volume must be boosted to 180%!");
                Assert.AreEqual(1.80f, session.GetEffectivePlayerVoiceVolume(1), 0.01f);
                Assert.IsTrue(session.IsPlayerVoiceMuted(2), "P2 must be muted independently!");
                Assert.AreEqual(0f, session.GetEffectivePlayerVoiceVolume(2), 0.001f);

                // Reset button restores defaults across Mic Gain, AGC, and all players!
                var resetBtn = modalTr.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                    .First(b => b.name == "VmResetBtn");
                resetBtn.onClick.Invoke();
                Assert.AreEqual(RocketVoiceCodec.DefaultMicGain, session.MicGain, 0.01f);
                Assert.IsTrue(session.AutoBoostEnabled);
                Assert.AreEqual(RocketVoiceCodec.DefaultPlayerVolume, session.GetEffectivePlayerVoiceVolume(1), 0.01f);
                Assert.IsFalse(session.IsPlayerVoiceMuted(2));
                Assert.AreEqual(RocketVoiceCodec.DefaultPlayerVolume, session.GetEffectivePlayerVoiceVolume(2), 0.01f);
            }
            finally
            {
                Object.DestroyImmediate(hostGo);
            }
        }

        [Test]
        public void TurnTimer_AutoDrawsAndAutoResolvesBlurredAndPendingPrompts()
        {
            var eng = new RocketChairGameEngine();
            eng.SetRoomRules(new RocketRoomRules { TurnTimerSeconds = 20f });
            eng.StartNewOfflineMatch("Minh", 0, botCount: 2, deterministicSeed: 404);

            Assert.AreEqual(20f, eng.RoomRules.TurnTimerSeconds, 0.01f);
            Assert.AreEqual(20f, eng.TurnSecondsLeft, 0.01f);
            Assert.AreEqual(0, eng.CurrentPlayer.Id);

            // Guarantee safe top draw so timeout auto-draws cleanly and passes turn to P1
            eng.DrawPile.Clear();
            eng.DrawPile.Add(new RocketCard(9901, RocketCardType.AiBietGiDau, 0));
            eng.DrawPile.Add(new RocketCard(9902, RocketCardType.AiBietGiDau, 0));

            Assert.IsFalse(eng.TickTurnTimer(10f));
            Assert.AreEqual(10f, eng.TurnSecondsLeft, 0.01f);
            Assert.IsTrue(eng.TickTurnTimer(10.5f), "Turn timer reaching 0 must auto-resolve!");
            Assert.AreEqual(1, eng.CurrentPlayer.Id, "Auto-draw on timeout must advance turn to next player!");
            Assert.AreEqual(20f, eng.TurnSecondsLeft, 0.01f, "Turn timer must reset for next player!");

            // Also test blurred player timeout: must auto-play 1 blind card and clear blur!
            var p1 = eng.Players[1];
            p1.Hand.Clear();
            p1.Hand.Add(new RocketCard(9910, RocketCardType.DapLua, 0));
            p1.Hand.Add(new RocketCard(9911, RocketCardType.DapLua, 0));
            p1.IsVisionBlurred = true;
            int handBefore = p1.Hand.Count;
            Assert.IsTrue(eng.TickTurnTimer(21f));
            Assert.IsFalse(p1.IsVisionBlurred, "Timeout while vision-blurred must auto-play blind card and restore vision!");
            Assert.AreEqual(handBefore - 1, p1.Hand.Count);

            // Also test interactive prompt timeout (FireDefusePrompt -> auto takes fuse so match never stalls!)
            p1.IsBot = false;
            eng.DrawPile.Clear();
            eng.DrawPile.Add(new RocketCard(9920, RocketCardType.DotLua, 0));
            Assert.IsTrue(eng.DrawCard(1, out _));
            Assert.AreEqual(RocketInteractionKind.FireDefusePrompt, eng.ActiveInteraction);
            Assert.IsTrue(eng.TickTurnTimer(21f));
            Assert.AreEqual(RocketInteractionKind.None, eng.ActiveInteraction, "Prompt timeout must auto-resolve FireDefusePrompt!");
        }

        [Test]
        public void OnlineReconnect_EnablesAiTakeoverAfterGrace_AndReclaimsHandOnRejoin()
        {
            var eng = new RocketChairGameEngine();
            eng.AddLobbyPlayer("host_0", "Chủ Phòng", 0, isBot: false);
            eng.AddLobbyPlayer("client_1", "Hùng", 2, isBot: false);
            eng.AddLobbyPlayer("bot_2", "AI 1", 4, isBot: true);
            Assert.IsTrue(eng.StartMatchFromLobby(deterministicSeed: 505));

            var hung = eng.GetPlayerByClientKey("client_1");
            Assert.IsNotNull(hung);
            int[] savedCardIds = hung.Hand.Select(c => c.Id).ToArray();

            // 1. Disconnect during live match -> seat kept alive, 15s grace timer starts!
            Assert.IsTrue(eng.MarkPlayerDisconnected("client_1"));
            Assert.IsTrue(hung.IsDisconnected);
            Assert.IsFalse(hung.AiTakeoverActive);
            Assert.IsTrue(eng.HasDisconnectedHumanSeat());

            // 2. After 15s grace -> Temporary AI Takeover activates and plays Hùng's turn!
            Assert.IsFalse(eng.TickReconnectGrace(5f));
            Assert.IsTrue(eng.TickReconnectGrace(11f));
            Assert.IsTrue(hung.AiTakeoverActive, "AI Takeover must activate after 15s grace period!");

            // 3. Reconnect with new client key & same display name -> reclaims seat & hand!
            var rejoined = eng.TryReconnectPlayer("client_99", "Hùng");
            Assert.IsNotNull(rejoined);
            Assert.AreEqual(hung.Id, rejoined.Id);
            Assert.AreEqual("client_99", rejoined.ClientKey);
            Assert.IsFalse(rejoined.IsDisconnected);
            Assert.IsFalse(rejoined.AiTakeoverActive);
            CollectionAssert.AreEquivalent(savedCardIds, rejoined.Hand.Select(c => c.Id).ToArray());
        }

        [Test]
        public void RoomRules_QuickMode_HellMode_AndSingleFuseApplyCleanly()
        {
            // Standard mode baseline
            var stdEng = new RocketChairGameEngine();
            stdEng.SetRoomRules(RocketRoomRules.Default());
            stdEng.StartNewOfflineMatch("Std", 0, botCount: 3, deterministicSeed: 606);
            int stdHazards = stdEng.DrawPile.Count(c => c.Type == RocketCardType.DotLua || c.Type == RocketCardType.DoDau);
            int stdHand = stdEng.Players[0].Hand.Count;

            // Quick + Hell mode
            var hellEng = new RocketChairGameEngine();
            hellEng.SetRoomRules(new RocketRoomRules
            {
                StartingFuseTurns = 1,
                HellHazardMode = true,
                QuickMode = true,
                TurnTimerSeconds = 20f
            });
            hellEng.StartNewOfflineMatch("Hell", 0, botCount: 3, deterministicSeed: 606);
            int hellHazards = hellEng.DrawPile.Count(c => c.Type == RocketCardType.DotLua || c.Type == RocketCardType.DoDau);
            int hellHand = hellEng.Players[0].Hand.Count;

            Assert.Less(hellHand, stdHand, "QuickMode must deal fewer starting cards (4 non-defuse + 1 defuse vs 5+1)!");
            Assert.Greater(hellHazards, stdHazards, "HellHazardMode must pack significantly more Fire/Oil hazards into deck!");

            // Drawing DotLua in Fuse=1 room sets FuseTurns=1 immediately (not 2!)
            hellEng.DrawPile.Clear();
            hellEng.DrawPile.Add(new RocketCard(8801, RocketCardType.DotLua, 0));
            hellEng.Players[0].Hand.RemoveAll(c => c.Type == RocketCardType.DungThoiGian);
            Assert.IsTrue(hellEng.DrawCard(0, out _));
            Assert.IsTrue(hellEng.ResolveDotLua(0, useDefuse: false, insertIndex: 0));
            Assert.AreEqual(1, hellEng.Players[0].FuseTurns, "StartingFuseTurns=1 must set burning fuse directly to 1 round!");

            var pub = hellEng.CreatePublicSnapshot("HELL");
            Assert.AreEqual(1, pub.RuleFuseTurns);
            Assert.IsTrue(pub.RuleHellMode);
            Assert.IsTrue(pub.RuleQuickMode);
            Assert.AreEqual(20f, pub.TurnTimerLimit, 0.01f);
        }

        [Test]
        public void ActionHistoryAndEndOfMatchAwards_TrackStatsAndPopulateWinnerBoard()
        {
            var eng = new RocketChairGameEngine();
            eng.StartNewOfflineMatch("Minh", 0, botCount: 2, deterministicSeed: 707);

            // Seed stats across players
            eng.Players[0].CardsPlayed = 7;
            eng.Players[0].ParachutesUsed = 2;
            eng.Players[1].TimesShocked = 3;
            eng.Players[2].AttacksDealt = 4;

            // Eliminate P1 & P2 -> match finishes & computes MatchAwards!
            eng.Players[1].IsEliminated = true;
            eng.Players[2].IsEliminated = true;
            // Trigger win check via a safe play/draw
            eng.DrawPile.Add(new RocketCard(7701, RocketCardType.AiBietGiDau, 0));
            Assert.IsTrue(eng.DrawCard(0, out _));

            var pub = eng.CreatePublicSnapshot("AWARD");
            Assert.AreEqual((int)RocketGamePhase.Finished, pub.Phase);
            Assert.IsNotNull(pub.ActionHistory);
            Assert.Greater(pub.ActionHistory.Length, 0, "ActionHistory must record match actions!");
            Assert.IsNotNull(pub.MatchAwards);
            Assert.GreaterOrEqual(pub.MatchAwards.Length, 3, "End-of-match awards must include MVP, Parachute, Shock & Attacker badges!");
            Assert.IsTrue(pub.MatchAwards.Any(a => a.BadgeTitle.Contains("VUA NHÂN PHẨM")));
            Assert.IsTrue(pub.MatchAwards.Any(a => a.BadgeTitle.Contains("NHẢY DÙ")));
            Assert.IsTrue(pub.MatchAwards.Any(a => a.BadgeTitle.Contains("CHÍCH ĐIỆN")));
        }

        [Test]
        public void VoiceLoopback_NoiseGate_3DSpeakingRing_RulesEncyclopedia_Emotes_Haptics_AndDynamicBgm_WorkEndToEnd()
        {
            // 1. Noise Gate silences steady low-RMS room hum while passing clear speech!
            float[] roomHum = new float[RocketVoiceCodec.FrameSamples];
            for (int i = 0; i < roomHum.Length; i++) roomHum[i] = Mathf.Sin(i * 0.17f) * 0.008f; // ~0.0056 RMS hum
            float dc = 0f, agc = 1f;
            float gatedRms = RocketVoiceCodec.ApplyMicAmplifier(roomHum, 0, roomHum.Length, 3.0f, true, ref dc, ref agc, noiseGate: 0.45f);
            Assert.AreEqual(0f, gatedRms, 0.0001f, "Noise Gate must cleanly silence low-level background fan/keyboard hum!");

            float[] speech = new float[RocketVoiceCodec.FrameSamples];
            for (int i = 0; i < speech.Length; i++) speech[i] = Mathf.Sin(i * 0.21f) * 0.12f; // clear speech
            float speechRms = RocketVoiceCodec.ApplyMicAmplifier(speech, 0, speech.Length, 2.5f, true, ref dc, ref agc, noiseGate: 0.45f);
            Assert.Greater(speechRms, 0.20f, "Noise Gate must pass real speech through at full amplified loudness!");

            // 2. Haptics enable/disable toggle tracks safely in EditMode without throwing
            RocketHaptics.ResetTriggerCountForTests();
            RocketHaptics.SetEnabled(true);
            RocketHaptics.CardPlay();
            RocketHaptics.ShockBuzz();
            Assert.AreEqual(2, RocketHaptics.TriggerCount);
            RocketHaptics.SetEnabled(false);
            RocketHaptics.LaunchExplosion();
            Assert.AreEqual(2, RocketHaptics.TriggerCount, "Disabled haptics must not fire!");
            RocketHaptics.SetEnabled(true);

            // 3. Full GameView integration check: 3D Voice Ring, Rules 31-Card Modal, Emotes, Audio BGM/SFX sliders, Loopback & Noise Gate
            GameObject hostGo = new GameObject("TestAll11Host");
            try
            {
                var view = hostGo.AddComponent<GheTenLuaGameView>();
                view.InitializeAll();
                view.StartOfflineMatch("Minh", 3, botCount: 3, seed: 808);

                var session = hostGo.GetComponent<RocketOnlineSession>();
                var audio = hostGo.GetComponent<RocketAudioManager>();

                // 3a. 3D Voice Speaking Ring on RocketChair3D
                var chair0 = view.GetChair(0);
                Assert.IsNotNull(chair0);
                chair0.SetVoiceSpeaking(true);
                Assert.IsTrue(chair0.IsVoiceSpeaking);
                Assert.IsTrue(chair0.transform.Find("ChairAssembly/VoiceSpeakingRing").gameObject.activeSelf);
                chair0.SetVoiceSpeaking(false);
                Assert.IsFalse(chair0.IsVoiceSpeaking);

                // 3b. Dynamic BGM Tension & Independent BGM / SFX Volume Sliders
                audio.SetBgmVolume(0.55f);
                audio.SetSfxVolume(0.75f);
                Assert.AreEqual(0.55f, audio.BgmVolume, 0.01f);
                Assert.AreEqual(0.75f, audio.SfxVolume, 0.01f);
                audio.SetBgmMode(true, 1.0f);
                Assert.AreEqual(1.0f, audio.CurrentBgmTension, 0.01f);

                // 3c. Voice Mixer Modal: Noise Gate slider + Mic Loopback + BGM/SFX sliders + auto-stop loopback on close!
                view.OpenVoiceMixerModal();
                Transform vm = hostGo.transform.Find("GheTenLuaCanvas/VoiceMixerModal");
                var gateSlider = vm.GetComponentsInChildren<UnityEngine.UI.Slider>(true).First(s => s.name == "NoiseGateSlider");
                gateSlider.value = 0.50f;
                Assert.AreEqual(0.50f, session.NoiseGate, 0.01f);

                var loopBtn = vm.GetComponentsInChildren<UnityEngine.UI.Button>(true).First(b => b.name == "VmLoopbackBtn");
                loopBtn.onClick.Invoke();
                Assert.IsTrue(session.MicTestLoopbackEnabled, "Loopback button must enable Mic Test Loopback!");
                view.CloseVoiceMixerModal();
                Assert.IsFalse(session.MicTestLoopbackEnabled, "Closing Voice Mixer must automatically disable Loopback!");

                // 3d. ? LUẬT 3-Tab Encyclopedia Modal contains ALL 31 card types (0..30)!
                view.OpenRulesGuideModal(2);
                Transform rulesTr = hostGo.transform.Find("GheTenLuaCanvas/RulesGuideModal");
                Assert.IsNotNull(rulesTr);
                Assert.IsTrue(rulesTr.gameObject.activeSelf);
                for (int ci = 0; ci <= 30; ci++)
                {
                    var cardEntry = rulesTr.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "EncCard_" + ci);
                    Assert.IsNotNull(cardEntry, $"Rules encyclopedia missing card #{ci} ({(RocketCardType)ci})!");
                }

                // 3e. Quick Emotes fire EmoteReceived cleanly!
                int receivedEmoteId = -1;
                session.EmoteReceived += m => receivedEmoteId = m.EmoteId;
                session.SendEmote(4);
                Assert.AreEqual(4, receivedEmoteId, "SendEmote must dispatch EmoteReceived with exact EmoteId!");
            }
            finally
            {
                Object.DestroyImmediate(hostGo);
            }
        }

        [Test]
        public void SmartDeltaPatcher_ReconstructsShiftedBinaryAndRejectsWrongBaseSha256()
        {
            string tmpDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gtl_rpatch_test_" + System.Guid.NewGuid().ToString("N").Substring(0, 8));
            System.IO.Directory.CreateDirectory(tmpDir);
            try
            {
                // Build a realistic 1.2 MB pseudo-APK binary where 95% of bytes are unchanged
                // but shifted by +3713 bytes when a code block in the middle grows!
                var rng = new System.Random(12345);
                byte[] baseData = new byte[1200 * 1024];
                rng.NextBytes(baseData);

                byte[] insertedCode = new byte[24 * 1024];
                rng.NextBytes(insertedCode);

                int splitPos = 400 * 1024;
                int replacedOldLen = 20 * 1024 + 287; // odd shift offset!
                var newBuf = new List<byte>(baseData.Length + 4096);
                newBuf.AddRange(baseData.Take(splitPos));
                newBuf.AddRange(insertedCode);
                newBuf.AddRange(baseData.Skip(splitPos + replacedOldLen));
                byte[] targetData = newBuf.ToArray();

                string oldPath = System.IO.Path.Combine(tmpDir, "old.apk");
                string newPath = System.IO.Path.Combine(tmpDir, "new.apk");
                string patchPath = System.IO.Path.Combine(tmpDir, "delta.rpatch");
                string outPath = System.IO.Path.Combine(tmpDir, "rebuilt.apk");
                string wrongBasePath = System.IO.Path.Combine(tmpDir, "wrong.apk");

                System.IO.File.WriteAllBytes(oldPath, baseData);
                System.IO.File.WriteAllBytes(newPath, targetData);

                long patchBytes = RocketDeltaPatcher.CreatePatch(oldPath, newPath, patchPath);
                Assert.IsTrue(RocketDeltaPatcher.IsValidPatchHeader(patchPath));
                Assert.Less(patchBytes, targetData.Length / 10,
                    $"Delta patch ({patchBytes} bytes) must be >90% smaller than full file ({targetData.Length} bytes) even with shifted offsets!");

                // Reconstruct target bit-for-bit and verify exact SHA-256!
                bool applied = RocketDeltaPatcher.ApplyPatch(oldPath, patchPath, outPath, out string err);
                Assert.IsTrue(applied, "ApplyPatch must succeed cleanly: " + err);
                Assert.AreEqual(
                    RocketDeltaPatcher.ComputeFileSha256Hex(newPath),
                    RocketDeltaPatcher.ComputeFileSha256Hex(outPath),
                    "Reconstructed APK must be 100% bit-for-bit identical (preserving APK signature)!");

                // Wrong base file must be cleanly rejected so updater automatically falls back to Full APK!
                byte[] corruptedBase = (byte[])baseData.Clone();
                corruptedBase[1024] ^= 0xFF;
                System.IO.File.WriteAllBytes(wrongBasePath, corruptedBase);
                bool wrongApplied = RocketDeltaPatcher.ApplyPatch(wrongBasePath, patchPath, outPath, out string wrongErr);
                Assert.IsFalse(wrongApplied, "Mismatched base SHA-256 must fail safely to trigger Full fallback!");
                Assert.IsFalse(string.IsNullOrEmpty(wrongErr));

                // Real-world benchmark if local v2.4.1 & v2.4.2 APKs exist in Builds/!
                string realOldApk = @"d:\tiktik\Builds\BaiNhanPham_Mobile_v2.4.1.apk";
                string realNewApk = @"d:\tiktik\Builds\BaiNhanPham_Mobile_v2.4.2.apk";
                if (System.IO.File.Exists(realOldApk) && System.IO.File.Exists(realNewApk))
                {
                    string realPatch = System.IO.Path.Combine(tmpDir, "real_v241_v242.rpatch");
                    string realRebuilt = System.IO.Path.Combine(tmpDir, "real_rebuilt.apk");
                    long fullApkBytes = new System.IO.FileInfo(realNewApk).Length;
                    long realPatchBytes = RocketDeltaPatcher.CreatePatch(realOldApk, realNewApk, realPatch);
                    Assert.Less(realPatchBytes, (long)(fullApkBytes * 0.45),
                        $"Real Android APK delta ({realPatchBytes / (1024 * 1024.0):F2} MB) must save >55% vs full APK ({fullApkBytes / (1024 * 1024.0):F2} MB)!");
                    Assert.IsTrue(RocketDeltaPatcher.ApplyPatch(realOldApk, realPatch, realRebuilt, out string realErr), realErr);
                    Assert.AreEqual(
                        RocketDeltaPatcher.ComputeFileSha256Hex(realNewApk),
                        RocketDeltaPatcher.ComputeFileSha256Hex(realRebuilt),
                        "Real reconstructed Android APK must be 100% bit-for-bit identical to signed APK!");
                    Debug.Log($"[RPATCH BENCHMARK] Real Android APK v2.4.1->v2.4.2: Full={fullApkBytes / (1024 * 1024.0):F2} MB -> Patch={realPatchBytes / (1024 * 1024.0):F2} MB (Saved {(1.0 - (double)realPatchBytes / fullApkBytes) * 100.0:F1}%)");
                }
            }
            finally
            {
                try { System.IO.Directory.Delete(tmpDir, true); } catch { }
            }
        }

        [Test]
        public void UpdateLogic_SelectsMatchingSmartPatchForBothWindowsAndAndroid_AndShowsSavingsInModal()
        {
            const string mockJson = @"{
                ""tag_name"": ""v2.5.0"",
                ""name"": ""Bài Nhân Phẩm v2.5.0"",
                ""body"": ""• Bản cập nhật lớn 11 tính năng mới!"",
                ""html_url"": ""https://github.com/Botcut/ghe-ten-lua-12-con-giap/releases/tag/v2.5.0"",
                ""draft"": false,
                ""prerelease"": false,
                ""assets"": [
                    { ""name"": ""BaiNhanPham_Windows_v2.5.0.zip"", ""browser_download_url"": ""https://example.com/win_full.zip"", ""size"": 81382069 },
                    { ""name"": ""BaiNhanPham_Windows_Patch_from_v2.4.2_to_v2.5.0.zip"", ""browser_download_url"": ""https://example.com/win_patch.zip"", ""size"": 620000 },
                    { ""name"": ""BaiNhanPham_Mobile_v2.5.0.apk"", ""browser_download_url"": ""https://example.com/and_full.apk"", ""size"": 62205986 },
                    { ""name"": ""BaiNhanPham_Mobile_Patch_from_v2.4.2_to_v2.5.0.rpatch"", ""browser_download_url"": ""https://example.com/and_patch.rpatch"", ""size"": 18800000 }
                ]
            }";

            // 1. Windows player on v2.4.2 -> selects 0.6 MB Windows Smart Patch (99% saved) while keeping Full fallback!
            var winInfo = RocketUpdateLogic.ParseGitHubReleaseJson(mockJson, "2.4.2", isAndroid: false);
            Assert.IsTrue(winInfo.IsNewer);
            Assert.IsTrue(winInfo.HasSmartPatch);
            Assert.AreEqual("https://example.com/win_patch.zip", winInfo.PatchDownloadUrl);
            Assert.AreEqual("https://example.com/win_full.zip", winInfo.DownloadUrl);
            Assert.GreaterOrEqual(winInfo.SavedPercent, 98);

            // 2. Android player on v2.4.2 -> selects 18.8 MB Android Binary Delta (.rpatch) (~70% saved) + keeps Full APK fallback!
            var andInfo = RocketUpdateLogic.ParseGitHubReleaseJson(mockJson, "2.4.2", isAndroid: true);
            Assert.IsTrue(andInfo.IsNewer);
            Assert.IsTrue(andInfo.HasSmartPatch);
            Assert.AreEqual("https://example.com/and_patch.rpatch", andInfo.PatchDownloadUrl);
            Assert.AreEqual("https://example.com/and_full.apk", andInfo.DownloadUrl);
            Assert.GreaterOrEqual(andInfo.SavedPercent, 65);

            // 3. Older player on v2.4.0 (no matching from_v2.4.0 patch) -> cleanly falls back to Full package!
            var oldAndInfo = RocketUpdateLogic.ParseGitHubReleaseJson(mockJson, "2.4.0", isAndroid: true);
            Assert.IsTrue(oldAndInfo.IsNewer);
            Assert.IsFalse(oldAndInfo.HasSmartPatch);
            Assert.AreEqual("https://example.com/and_full.apk", oldAndInfo.DownloadUrl);

            // 4. Update Modal displays Smart Patch fast-update button & savings!
            GameObject go = new GameObject("TestUpdateModalHost");
            try
            {
                var view = go.AddComponent<GheTenLuaGameView>();
                view.InitializeAll();
                view.OpenUpdateModal(andInfo);
                Transform modal = go.transform.Find("GheTenLuaCanvas/UpdateModalOverlay");
                var dlBtnTxt = modal.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                    .First(b => b.name == "UpdDownloadBtn").GetComponentInChildren<UnityEngine.UI.Text>().text;
                Assert.IsTrue(dlBtnTxt.Contains("VÁ NHANH"), "Update modal must display fast-patch button text: " + dlBtnTxt);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void MicPermission_ReRequestsWhenRevokedAfterBeingEnabled_AndOpensModalAndSettingsFallback()
        {
            GameObject go = new GameObject("TestMicPermHost");
            try
            {
                var view = go.AddComponent<GheTenLuaGameView>();
                view.InitializeAll();
                var session = go.GetComponent<RocketOnlineSession>();
                var voice = session.VoiceChat;
                Assert.IsNotNull(voice);

                bool osPermGranted = false;
                int requestCalls = 0;
                int openSettingsCalls = 0;
                bool simulateDontAskAgain = false;

                voice.TestPermissionCheckOverride = () => osPermGranted;
                voice.TestPermissionRequestOverride = cb =>
                {
                    requestCalls++;
                    cb(osPermGranted, simulateDontAskAgain);
                };
                voice.TestOpenSettingsOverride = () => openSettingsCalls++;

                // 1. User tries to turn on Mic when permission was previously revoked -> requests OS permission & opens MicPermModal!
                session.ToggleMic();
                Assert.AreEqual(1, requestCalls, "Turning on Mic without permission must immediately request OS mic permission!");
                Transform permModal = go.transform.Find("GheTenLuaCanvas/MicPermModal");
                Assert.IsNotNull(permModal);
                Assert.IsTrue(permModal.gameObject.activeSelf, "MicPermModal must appear when permission is denied/revoked!");

                // 2. Clicking [XIN LẠI QUYỀN MIC] re-triggers OS permission request!
                simulateDontAskAgain = true;
                var retryBtn = permModal.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                    .First(b => b.name == "MicPermRetryBtn");
                retryBtn.onClick.Invoke();
                Assert.AreEqual(2, requestCalls, "Retry button must request OS permission again!");
                Assert.IsTrue(permModal.gameObject.activeSelf, "Permanent denial / revoked in settings must keep modal visible with Settings prompt!");

                // 3. Clicking [MỞ CÀI ĐẶT MICRO] opens OS App/Privacy settings!
                var settingsBtn = permModal.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                    .First(b => b.name == "MicPermSettingsBtn");
                settingsBtn.onClick.Invoke();
                Assert.AreEqual(1, openSettingsCalls, "Settings button must jump to OS Microphone permission settings!");
                Assert.IsFalse(permModal.gameObject.activeSelf);

                // 4. User re-enables Mic in Settings and returns to app -> NotifyApplicationFocus detects granted permission!
                osPermGranted = true;
                int stateCallbacks = 0;
                voice.MicStateChanged += (_, _) => stateCallbacks++;
                voice.NotifyApplicationFocus(true);
                Assert.Greater(stateCallbacks, 0, "Returning from OS Settings with Mic permission enabled must automatically attempt to start Mic!");

                // 5. Simulate permission being revoked AGAIN later -> ToggleMic MUST request permission again!
                osPermGranted = false;
                simulateDontAskAgain = false;
                session.ToggleMic();
                Assert.AreEqual(3, requestCalls, "Even after previously being granted, revoking permission must trigger re-request on next Mic enable!");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void EchoCancellationAndHumanVoiceIsolation_BlocksSpeakerEchoAndNonSpeech_WhilePassingHumanVoice()
        {
            const int sr = RocketVoiceCodec.SampleRate;
            const int n = RocketVoiceCodec.FrameSamples;

            // 1. Human-Voice Band-Pass Filter (280 - 3400 Hz) keeps 650 Hz vocal formant & rejects 60 Hz rumble + 5200 Hz hiss!
            var voiceFilter = new RocketSpeechFilterState();
            float[] humanVoice = new float[n];
            for (int i = 0; i < n; i++)
                humanVoice[i] = Mathf.Sin(2f * Mathf.PI * 650f * i / sr) * 0.28f + Mathf.Sin(2f * Mathf.PI * 1300f * i / sr) * 0.14f;
            float voiceBefore = RocketVoiceCodec.ComputeRms(humanVoice, 0, n);
            bool voiceAccepted = RocketVoiceCodec.ApplyHumanVoiceIsolation(humanVoice, 0, n, voiceFilter, out float voiceRatio, out float voiceZcr);
            float voiceAfter = RocketVoiceCodec.ComputeRms(humanVoice, 0, n);
            Assert.IsTrue(voiceAccepted, $"Human speech formant must pass! ratio={voiceRatio:F2}, zcr={voiceZcr:F2}");
            Assert.Greater(voiceAfter, voiceBefore * 0.65f, "Human vocal band energy must remain strong!");

            // Sub-bass explosion / BGM kick rumble (55 Hz) must be rejected & strongly attenuated!
            var bassFilter = new RocketSpeechFilterState();
            float[] subBass = new float[n];
            for (int i = 0; i < n; i++)
                subBass[i] = Mathf.Sin(2f * Mathf.PI * 55f * i / sr) * 0.55f;
            float bassBefore = RocketVoiceCodec.ComputeRms(subBass, 0, n);
            bool bassAccepted = RocketVoiceCodec.ApplyHumanVoiceIsolation(subBass, 0, n, bassFilter, out float bassRatio, out _);
            float bassAfter = RocketVoiceCodec.ComputeRms(subBass, 0, n);
            Assert.IsFalse(bassAccepted, $"Sub-bass rumble (55 Hz) must be rejected as non-human! ratio={bassRatio:F2}");
            Assert.Less(bassAfter, bassBefore * 0.08f, "Sub-bass game rumble must be strongly attenuated!");

            // High-frequency hiss / static (5400 Hz) must be rejected & strongly attenuated!
            var hissFilter = new RocketSpeechFilterState();
            float[] highHiss = new float[n];
            for (int i = 0; i < n; i++)
                highHiss[i] = Mathf.Sin(2f * Mathf.PI * 5400f * i / sr) * 0.45f;
            float hissBefore = RocketVoiceCodec.ComputeRms(highHiss, 0, n);
            bool hissAccepted = RocketVoiceCodec.ApplyHumanVoiceIsolation(highHiss, 0, n, hissFilter, out _, out float hissZcr);
            float hissAfter = RocketVoiceCodec.ComputeRms(highHiss, 0, n);
            Assert.IsFalse(hissAccepted, $"High-frequency static/hiss must be rejected! zcr={hissZcr:F2}");
            Assert.Less(hissAfter, hissBefore * 0.12f, "High-frequency hiss must be strongly attenuated!");

            // 2. Acoustic Echo Canceller: blocks phone speaker playback echo while allowing local human double-talk!
            var aec = new RocketEchoCancellerState();
            float[] speakerWave = new float[n];
            for (int i = 0; i < n; i++)
                speakerWave[i] = Mathf.Sin(2f * Mathf.PI * 780f * i / sr) * 0.42f + Mathf.Sin(2f * Mathf.PI * 1560f * i / sr) * 0.22f;

            // Pump 4 frames of phone speaker audio + attenuated echo picked up by mic (45% acoustic bleed)
            float echoRms = 1f;
            for (int f = 0; f < 4; f++)
            {
                aec.PushSpeakerReference(speakerWave, 0, n);
                float[] micEchoOnly = new float[n];
                for (int i = 0; i < n; i++) micEchoOnly[i] = speakerWave[i] * 0.45f;
                aec.ProcessMicFrame(micEchoOnly, 0, n, hardwareAecActive: false);
                echoRms = RocketVoiceCodec.ComputeRms(micEchoOnly, 0, n);
            }
            Assert.IsTrue(aec.LastFrameWasEchoSuppressed, "Phone speaker echo leaking into mic MUST be detected & suppressed!");
            Assert.Less(echoRms, 0.015f, "Suppressed speaker echo RMS must drop near zero so teammates never hear phone audio!");

            // Double-talk: player speaks loudly right next to mic (0.75 amplitude) over phone speaker (0.20 amplitude)!
            var aecDoubleTalk = new RocketEchoCancellerState();
            float[] quietSpeaker = new float[n];
            float[] micDoubleTalk = new float[n];
            for (int i = 0; i < n; i++)
            {
                quietSpeaker[i] = Mathf.Sin(2f * Mathf.PI * 520f * i / sr) * 0.14f;
                float localHuman = Mathf.Sin(2f * Mathf.PI * 880f * i / sr) * 0.65f;
                micDoubleTalk[i] = localHuman + quietSpeaker[i] * 0.30f;
            }
            aecDoubleTalk.PushSpeakerReference(quietSpeaker, 0, n);
            aecDoubleTalk.ProcessMicFrame(micDoubleTalk, 0, n, hardwareAecActive: false);
            float dtRms = RocketVoiceCodec.ComputeRms(micDoubleTalk, 0, n);
            Assert.IsFalse(aecDoubleTalk.LastFrameWasEchoSuppressed, "Local human talking over phone speaker (double-talk) must NOT be muted!");
            Assert.Greater(dtRms, 0.28f, "Double-talk human speech must remain loud and clear!");

            // 3. Linear resampler cleanly converts 16kHz Android VOICE_COMMUNICATION capture -> 12kHz codec frames!
            float[] src16k = new float[960]; // 60ms @ 16kHz
            for (int i = 0; i < src16k.Length; i++) src16k[i] = Mathf.Sin(2f * Mathf.PI * 600f * i / 16000f);
            float[] dst12k = new float[n];
            int outLen = RocketVoiceCodec.ResampleMono(src16k, src16k.Length, 16000, dst12k, 0, n);
            Assert.AreEqual(n, outLen, "60ms @ 16kHz (960 samples) must resample to exact 720 samples @ 12kHz!");
            Assert.Greater(RocketVoiceCodec.ComputeRms(dst12k, 0, n), 0.60f);

            // 4. Smart Voice Ducking + LOA+ [CHỐNG VANG] UI Toggle & Reset
            GameObject hostGo = new GameObject("TestAecUiHost");
            try
            {
                var view = hostGo.AddComponent<GheTenLuaGameView>();
                view.InitializeAll();
                var session = hostGo.GetComponent<RocketOnlineSession>();
                var audio = hostGo.GetComponent<RocketAudioManager>();

                Assert.IsTrue(session.EchoCancellationEnabled, "Anti-Echo (AEC) must be ON by default!");
                audio.SetVoiceMicDucking(micActive: true, localSpeaking: true);
                Assert.Less(audio.CurrentVoiceDuckFactor, 0.40f, "BGM must duck while speaking with mic open!");
                audio.SetVoiceMicDucking(micActive: false, localSpeaking: false);
                Assert.AreEqual(1.0f, audio.CurrentVoiceDuckFactor, 0.01f);

                view.OpenVoiceMixerModal();
                Transform vm = hostGo.transform.Find("GheTenLuaCanvas/VoiceMixerModal");
                var aecBtn = vm.GetComponentsInChildren<UnityEngine.UI.Button>(true).First(b => b.name == "VmAecBtn");
                aecBtn.onClick.Invoke();
                Assert.IsFalse(session.EchoCancellationEnabled, "VmAecBtn must toggle EchoCancellation off!");
                aecBtn.onClick.Invoke();
                Assert.IsTrue(session.EchoCancellationEnabled, "VmAecBtn must toggle EchoCancellation back on!");
            }
            finally
            {
                Object.DestroyImmediate(hostGo);
            }
        }

        [Test]
        public void CounterSwapAttack_AlwaysTargetsOriginalAttackerInAllAttackAndShockReflectPaths()
        {
            // Every CounterSwapAttack event MUST obey the RocketCardVfx3D contract:
            //   ev.ActorId  == Original Attacker (the NEW VICTIM who eats the reflected attack!)
            //   ev.TargetId == Defender who played PhanDon ("Hoán đổi thân phận")
            // Verify ALL 5 counterable attacks + BOTH shock-reflect paths (immediate & reaction window)!
            var attacks = new[]
            {
                RocketCardType.NiemVuiNhanDoi,
                RocketCardType.PhatSungBatNgo,
                RocketCardType.ChichDien,
                RocketCardType.CuongPhong,
                RocketCardType.Ngu8TiengTrong1Tieng
            };

            foreach (RocketCardType atkType in attacks)
            {
                var eng = new RocketChairGameEngine();
                eng.StartNewOfflineMatch("Attacker", 0, botCount: 2, deterministicSeed: 515);
                // Make P1 human so bot AI doesn't randomly react or interfere
                eng.Players[1].IsBot = false;
                eng.Players[2].IsBot = false;
                eng.Players[0].Hand.Clear();
                eng.Players[1].Hand.Clear();
                eng.Players[2].Hand.Clear();

                var atkCard = new RocketCard(5001, atkType, 0);
                var counterCard = new RocketCard(5002, RocketCardType.PhanDon, 0);
                eng.Players[0].Hand.Add(atkCard);
                eng.Players[1].Hand.Add(counterCard);
                eng.Players[1].Hand.Add(new RocketCard(5003, RocketCardType.AiBietGiDau, 0));

                Assert.IsTrue(eng.PlayCard(0, atkCard.Id, 1, out string err), err);
                Assert.AreEqual(RocketInteractionKind.ReactionWindow, eng.ActiveInteraction, $"Attack {atkType} must open ReactionWindow for P1!");
                Assert.IsTrue(eng.PlayCard(1, counterCard.Id, -1, out err), err);
                eng.ForceResolveReactionWindow();

                var pub = eng.CreatePublicSnapshot("CS");
                var swapEv = pub.RecentEvents.LastOrDefault(e => (RocketAnimEventKind)e.Kind == RocketAnimEventKind.CounterSwapAttack);
                Assert.IsNotNull(swapEv, $"Counter-swapped {atkType} must emit CounterSwapAttack!");
                Assert.AreEqual(0, swapEv.ActorId, $"{atkType}: CounterSwapAttack.ActorId MUST be Original Attacker (0 = new victim)!");
                Assert.AreEqual(1, swapEv.TargetId, $"{atkType}: CounterSwapAttack.TargetId MUST be Counter Defender (1)!");
            }

            // Test BOTH Electric Shock Reflect paths (P1 already shocked by P0, then P1 plays PhanDon on their turn!):
            // Path A: Immediate (P0 has no ChanDon)
            {
                var eng = new RocketChairGameEngine();
                eng.StartNewOfflineMatch("Attacker", 0, botCount: 2, deterministicSeed: 516);
                eng.Players[1].IsBot = false;
                eng.Players[2].IsBot = false;
                eng.Players[0].Hand.Clear();
                eng.Players[1].Hand.Clear();
                eng.Players[2].Hand.Clear();

                var shockCard = new RocketCard(6001, RocketCardType.ChichDien, 0);
                eng.Players[0].Hand.Add(shockCard);
                Assert.IsTrue(eng.PlayCard(0, shockCard.Id, 1, out _, skipReactionWindow: true));
                Assert.AreEqual(1, eng.ShockTargetId);
                Assert.AreEqual(0, eng.ShockAttackerId);

                var reflectCard = new RocketCard(6002, RocketCardType.PhanDon, 0);
                eng.Players[1].Hand.Add(reflectCard);
                Assert.IsTrue(eng.PlayCard(1, reflectCard.Id, -1, out string err), err);
                Assert.AreEqual(0, eng.ShockTargetId, "P0 must now be the shocked victim!");

                var pub = eng.CreatePublicSnapshot("SR1");
                var swapEv = pub.RecentEvents.LastOrDefault(e => (RocketAnimEventKind)e.Kind == RocketAnimEventKind.CounterSwapAttack);
                Assert.IsNotNull(swapEv, "Immediate shock reflect must emit CounterSwapAttack!");
                Assert.AreEqual(0, swapEv.ActorId, "Immediate shock reflect: ActorId MUST be P0 (victim getting electrocuted)!");
                Assert.AreEqual(1, swapEv.TargetId, "Immediate shock reflect: TargetId MUST be P1 (reflector)!");
            }

            // Path B: Reaction window (P0 holds ChanDon, chooses to pass -> shock reflect resolves!)
            {
                var eng = new RocketChairGameEngine();
                eng.StartNewOfflineMatch("Attacker", 0, botCount: 2, deterministicSeed: 517);
                eng.Players[1].IsBot = false;
                eng.Players[2].IsBot = false;
                eng.Players[0].Hand.Clear();
                eng.Players[1].Hand.Clear();
                eng.Players[2].Hand.Clear();

                var shockCard = new RocketCard(7001, RocketCardType.ChichDien, 0);
                eng.Players[0].Hand.Add(shockCard);
                eng.Players[0].Hand.Add(new RocketCard(7002, RocketCardType.ChanDon, 0));
                Assert.IsTrue(eng.PlayCard(0, shockCard.Id, 1, out _, skipReactionWindow: true));

                var reflectCard = new RocketCard(7003, RocketCardType.PhanDon, 0);
                eng.Players[1].Hand.Add(reflectCard);
                Assert.IsTrue(eng.PlayCard(1, reflectCard.Id, -1, out string err), err);
                Assert.AreEqual(RocketInteractionKind.ReactionWindow, eng.ActiveInteraction);
                eng.ForceResolveReactionWindow();
                Assert.AreEqual(0, eng.ShockTargetId);

                var pub = eng.CreatePublicSnapshot("SR2");
                var swapEv = pub.RecentEvents.LastOrDefault(e => (RocketAnimEventKind)e.Kind == RocketAnimEventKind.CounterSwapAttack);
                Assert.IsNotNull(swapEv, "Reaction-resolved shock reflect must emit CounterSwapAttack!");
                Assert.AreEqual(0, swapEv.ActorId, "Reaction shock reflect: ActorId MUST be P0 (victim getting electrocuted)!");
                Assert.AreEqual(1, swapEv.TargetId, "Reaction shock reflect: TargetId MUST be P1 (reflector)!");
            }
        }

        [Test]
        public void Ngu8TiengTrong1Tieng_WastedEvent_SmartBlindTarget_NoCardLeaksInPopupsOrShock_AndNoDragSwallow()
        {
            // 1. Wasted blind card emits a clean CardEffect(Ngu8TiengTrong1Tieng, CountValue=2, RandomVariant=(int)wastedType)
            //    for VFX/SFX/discard art without triggering rescue effects!
            var eng = new RocketChairGameEngine();
            eng.StartNewOfflineMatch("Minh", 0, botCount: 2, deterministicSeed: 905);
            eng.Players[1].IsBot = false;
            eng.Players[2].IsBot = false;
            var p0 = eng.Players[0];
            var p1 = eng.Players[1];
            var p2 = eng.Players[2];
            p0.Hand.Clear(); p1.Hand.Clear(); p2.Hand.Clear();

            var dap = new RocketCard(19001, RocketCardType.DapLua);
            p0.Hand.Add(dap);
            p0.FuseTurns = 2;
            p0.FuseStepsRemaining = 3;
            p0.IsVisionBlurred = true;

            Assert.IsTrue(eng.PlayCard(0, dap.Id, -1, out string err), err);
            Assert.IsFalse(p0.IsVisionBlurred);
            Assert.AreEqual(2, p0.FuseTurns, "Blind-played DapLua must NOT extinguish fire!");
            var wasteEv = eng.EventLog.LastOrDefault(e =>
                (RocketAnimEventKind)e.Kind == RocketAnimEventKind.CardEffect &&
                (RocketCardType)e.CardType == RocketCardType.Ngu8TiengTrong1Tieng &&
                e.CountValue == 2);
            Assert.IsNotNull(wasteEv, "Wasted blind card MUST emit a dedicated CountValue=2 CardEffect event!");
            Assert.AreEqual((int)RocketCardType.DapLua, wasteEv.RandomVariant, "Wasted blind event must record actual discarded card type!");

            // 2. Blind-playing a steal card (NhamMatChonBua) prefers a rival WITH cards over an empty-handed rival!
            p1.Hand.Clear();
            p2.Hand.Add(new RocketCard(19010, RocketCardType.DaoChieu));
            var steal = new RocketCard(19011, RocketCardType.NhamMatChonBua);
            p0.Hand.Add(steal);
            p0.IsVisionBlurred = true;
            Assert.IsTrue(eng.PlayCard(0, steal.Id, -1, out err, skipReactionWindow: true), err);
            Assert.IsFalse(p0.IsVisionBlurred);
            Assert.AreEqual(RocketInteractionKind.BlindPickCard, eng.ActiveInteraction,
                "Blind-played steal card must prefer rival with cards (P2) instead of empty-handed rival (P1)!");
            Assert.IsTrue(eng.ResolveBlindPick(0, 0));

            // 3. Live UI checks: blurred hand has NO CardDragReorderItem (no swallowed taps!),
            //    AnMay (BegGivePopup) masks blurred cards, and blurred+shocked 1-tap escapes without leaking card names!
            GameObject hostGo = new GameObject("TestSleepBlurEdgeCasesHost");
            try
            {
                var view = hostGo.AddComponent<GheTenLuaGameView>();
                view.InitializeAll();
                view.StartOfflineMatch("Minh", 3, botCount: 2, seed: 912);

                var session = hostGo.GetComponent<RocketOnlineSession>();
                var e = session.HostEngine;
                var vp0 = e.Players[0];
                var vp1 = e.Players[1];
                vp1.IsBot = false;
                vp0.Hand.Clear();
                var cancelCard = new RocketCard(19101, RocketCardType.ChanDon, 3); // STOP card
                var extraCard = new RocketCard(19102, RocketCardType.DuCuuSinh, 0);
                vp0.Hand.Add(cancelCard);
                vp0.Hand.Add(extraCard);
                vp0.IsVisionBlurred = true;
                session.BroadcastAll();

                // 3a. Blurred hand cards must NOT attach CardDragReorderItem (prevents drag-swallowing blind taps)
                var handContent = hostGo.GetComponentsInChildren<RectTransform>(true)
                    .First(rt => rt.name == "Content" && rt.parent != null && rt.parent.parent != null && rt.parent.parent.name == "HandScroll");
                var dragItems = handContent.GetComponentsInChildren<CardDragReorderItem>(true);
                Assert.AreEqual(0, dragItems.Length, "Blurred hand cards must NOT attach CardDragReorderItem so 1-tap blind play never drops clicks!");

                // 3b. Blurred + Shocked: have P2 shock P0 cleanly via ChichDien, then tapping playable ChanDon escapes shock on 1-tap without leaking card name!
                vp0.IsVisionBlurred = false;
                e.DrawPile.Insert(0, new RocketCard(19150, RocketCardType.AiBietGiDau));
                e.DrawPile.Insert(0, new RocketCard(19151, RocketCardType.AiBietGiDau));
                Assert.IsTrue(e.DrawCard(0, out _)); // -> P1
                Assert.IsTrue(e.DrawCard(1, out _)); // -> P2
                Assert.AreEqual(2, e.CurrentPlayerId);
                var vp2 = e.Players[2];
                vp2.IsBot = false;
                vp2.Hand.Clear();
                var shockCard = new RocketCard(19152, RocketCardType.ChichDien);
                vp2.Hand.Add(shockCard);
                Assert.IsTrue(e.PlayCard(2, shockCard.Id, 0, out err, skipReactionWindow: true), err);
                Assert.AreEqual(0, e.ShockTargetId);
                vp0.IsVisionBlurred = true;
                session.BroadcastAll();
                var handBtns = handContent.GetComponentsInChildren<UnityEngine.UI.Button>(false);
                var playableShockBtn = handBtns.FirstOrDefault(b => b.interactable);
                Assert.IsNotNull(playableShockBtn, "ChanDon must still be interactable while blurred + shocked!");
                playableShockBtn.onClick.Invoke();
                Assert.AreEqual(-1, e.ShockTargetId, "1-tap on blurred+shocked ChanDon must immediately escape Electric Shock!");

                // 3c. AnMay (BegGive) targeting a blurred player must mask cards as "░░░ ??? ░░░" (zero card identity leak!)
                // Note: escaping shock via ChanDon already advanced turn to P1!
                Assert.AreEqual(1, e.CurrentPlayerId);
                vp0.Hand.Clear();
                vp0.Hand.Add(new RocketCard(19201, RocketCardType.DuCuuSinh));
                vp0.Hand.Add(new RocketCard(19202, RocketCardType.DaoChieu));
                vp0.IsVisionBlurred = true;
                vp1.Hand.Clear();
                var begCard = new RocketCard(19203, RocketCardType.AnMay);
                vp1.Hand.Add(begCard);
                Assert.IsTrue(e.PlayCard(1, begCard.Id, 0, out err, skipReactionWindow: true), err);
                Assert.AreEqual(RocketInteractionKind.BegGiveCard, e.ActiveInteraction);
                session.BroadcastAll();

                var choiceGrid = hostGo.GetComponentsInChildren<RectTransform>(true)
                    .First(rt => rt.name == "Content" && rt.parent != null && rt.parent.parent != null && rt.parent.parent.name == "ChoiceScroll");
                var choiceTexts = choiceGrid.GetComponentsInChildren<UnityEngine.UI.Text>(true).Select(t => t.text).ToArray();
                Assert.IsTrue(choiceTexts.Any(t => t.Contains("░░░ ??? ░░░")), "BegGive popup MUST mask blurred victim's cards!");
                Assert.IsFalse(choiceTexts.Any(t => t.Contains("Dù cứu sinh") || t.Contains("Đảo Chiều")),
                    "BegGive popup MUST NOT leak real card names while victim is vision-blurred!");

                var sleepBannerTr = hostGo.transform.Find("GheTenLuaCanvas/SleepBlurVisionOverlay/SleepBlurBanner");
                Assert.IsNotNull(sleepBannerTr);
                Assert.IsFalse(sleepBannerTr.gameObject.activeSelf, "SleepBlurBanner must auto-hide while center BegGive popup is open!");
            }
            finally
            {
                Object.DestroyImmediate(hostGo);
            }
        }
    }
}
