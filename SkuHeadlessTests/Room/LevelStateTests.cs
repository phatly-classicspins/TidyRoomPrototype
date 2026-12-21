using System.Collections.Generic;
using System.Linq;
using Game.Domain;
using NUnit.Framework;

namespace TidyRoom.SkuHeadlessTests.Room
{
    /// <summary>The rules of GDD sections 2.3, 2.4 and 3, on small hand-made levels.</summary>
    public sealed class LevelStateTests
    {
        private readonly List<Fact> _facts = new List<Fact>();

        [SetUp]
        public void SetUp() => _facts.Clear();

        /// <summary>items: type letters, bottom first. boxes: "A2" = two items of type A. covers: (lower, upper).</summary>
        internal static LevelState Level(string items, string boxes, params (int Lower, int Upper)[] covers)
        {
            var start = new int[items.Length + 1];
            var list = new List<int>();
            for (var i = 0; i < items.Length; i++)
            {
                start[i] = list.Count;
                list.AddRange(covers.Where(c => c.Lower == i).Select(c => c.Upper));
            }

            start[items.Length] = list.Count;
            return new LevelState(new LevelData
            {
                types = "ABCDEFGH".Select(c => new TypeData { name = c.ToString() }).ToArray(),
                items = items.Select(c => new ItemData { type = c - 'A' }).ToArray(),
                boxes = boxes.Split(' ').Select(b => new BoxData { type = b[0] - 'A', count = b[1] - '0' }).ToArray(),
                coverStart = start,
                covers = list.ToArray()
            });
        }

        private bool Do(LevelState state, params int[] actions) => actions.All(a => state.Apply(a, _facts));
        private int Count(FactKind kind) => _facts.Count(f => f.Kind == kind);

        [Test]
        public void TwoBoxesAreOpenAndTheThirdIsLocked()
        {
            var state = Level("ABC", "A1 B1 C1");
            Assert.That(new[] { state.OpenBox(0), state.OpenBox(1), state.OpenBox(2) }, Is.EqualTo(new[] { 0, 1, -1 }));
            Assert.That(state.TraySlots, Is.EqualTo(7));
        }

        [Test]
        public void MatchingItemGoesToItsBoxAndOtherItemGoesToTheTray()
        {
            var state = Level("AABC", "A2 B1 C1");
            Do(state, 0, 3);
            Assert.That(state.Filled(0), Is.EqualTo(1));
            Assert.That(state.Tray, Is.EqualTo(new[] { 3 }));
        }

        [Test]
        public void CoveredItemCannotBeTakenUntilEverythingOnItIsGone()
        {
            var state = Level("AAB", "A2 B1", (0, 1), (0, 2));
            Assert.That(Do(state, 0), Is.False);
            Do(state, 1);
            Assert.That(state.IsCovered(0), Is.True);
            Do(state, 2);
            Assert.That(Do(state, 0), Is.True);
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Won));
        }

        [Test]
        public void CoveredByListsTheItemsStillLyingOnIt()
        {
            var state = Level("AAB", "A2 B1", (0, 1), (0, 2));
            Assert.That(state.CoveredBy(0), Is.EqualTo(new[] { 1, 2 }));
            Do(state, 1);
            Assert.That(state.CoveredBy(0), Is.EqualTo(new[] { 2 }));
            Assert.That(state.CoveredBy(2), Is.Empty);
        }

        [Test]
        public void ANewBoxPullingFromTheTrayCountsACombo()
        {
            // designer GDD 1.2: the n-th item a new box pulls from the tray scores 10 × n; a tap straight into a box scores 10
            var state = Level("ABCCC", "A1 B1 C3");
            Do(state, 2, 3, 0, 4);
            var boxed = _facts.Where(f => f.Kind == FactKind.ItemBoxed).Select(f => (f.Item, f.Combo)).ToArray();
            Assert.That(boxed, Is.EqualTo(new[] { (0, 0), (2, 1), (3, 2), (4, 0) }));
            Assert.That(state.Score, Is.EqualTo(10 + 10 + 20 + 10));
            Do(state, 1);
            Assert.That((state.Status, state.Score), Is.EqualTo((LevelStatus.Won, 60)));
        }

        [Test]
        public void TheComboStartsAgainWithEachBox()
        {
            // C C D D wait; A opens C, which pulls C C and opens D in the same place, which pulls D D
            var state = Level("ABCCDD", "A1 B1 C2 D2");
            Do(state, 2, 3, 4, 5, 0);
            var combos = _facts.Where(f => f.Kind == FactKind.ItemBoxed && f.Combo > 0).Select(f => f.Combo).ToArray();
            Assert.That(combos, Is.EqualTo(new[] { 1, 2, 1, 2 }));
            Assert.That(state.Tray, Is.Empty);
        }

        [Test]
        public void TrayEmptiesItselfWhenAMatchingBoxOpens()
        {
            var state = Level("ABCC", "A1 B1 C2");
            Do(state, 2, 0);
            Assert.That(state.Tray, Is.Empty);
            Assert.That(state.OpenBox(0), Is.EqualTo(2));
            Assert.That(state.Filled(0), Is.EqualTo(1));
        }

        [Test]
        public void TrayItemsCanCompleteABoxAndOpenTheNextOneInOneGo()
        {
            var state = Level("ABCCD", "A1 B1 C2 D1");
            Do(state, 2, 3, 4, 0);
            Assert.That(state.Tray, Is.Empty);
            Assert.That(Count(FactKind.BoxCompleted), Is.EqualTo(3));
            Assert.That(state.OpenBox(0), Is.EqualTo(-1));
            Do(state, 1);
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Won));
        }

        [Test]
        public void AFullTrayStillTakesItemsStraightIntoTheirBoxes()
        {
            // 2026-12-21: a full tray is not lost while a free item fits an open box; only such taps are allowed then
            var state = Level("ABCCDDEEFG", "A1 B1 C2 D2 E2 F1 G1");
            Do(state, 2, 3, 4, 5, 6, 7, 8);
            Assert.That((state.Status, state.TrayFull, state.HasBoxMove()), Is.EqualTo((LevelStatus.Playing, true, true)));
            Assert.That(Do(state, 9), Is.False, "G fits no open box and the tray has no place left");
            Assert.That(state.InRoom(9), Is.True);
            Do(state, 0);   // A's box closes, C opens and empties the tray, and so on
            Assert.That(state.Tray, Is.Empty);
            Do(state, 9, 1);
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Won));
        }

        [Test]
        public void AFullTrayIsLostOnceNoFreeItemFitsABox()
        {
            // G lies on the A and the B: with C C D D E E F waiting, only the free A fits a box
            var state = Level("ABCCDDEEFGA", "A2 B1 C2 D2 E2 F1 G1", (0, 9), (1, 9));
            Do(state, 2, 3, 4, 5, 6, 7, 8);
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Playing), "the free A still fits");
            Do(state, 10);
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Lost), "the A box is not full and nothing free fits");
            Assert.That(Count(FactKind.TrayFilled), Is.EqualTo(1));
            Assert.That(Do(state, 9), Is.False, "no more taps after losing");
        }

        [Test]
        public void TheTrayFillingWithNothingFreeForABoxLosesAtOnce()
        {
            var state = Level("ABCCDDEEFG", "A1 B1 C2 D2 E2 F1 G1", (0, 9), (1, 9));
            Do(state, 2, 3, 4, 5, 6, 7);
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Playing));
            Do(state, 8);
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Lost));
        }

        [Test]
        public void ExtraTraySlotsDelayTheLoss()
        {
            var state = Level("ABCCDDEEF", "A1 B1 C2 D2 E2 F1");
            Do(state, LevelAction.AddTraySlot, LevelAction.AddTraySlot);
            Assert.That(Do(state, LevelAction.AddTraySlot), Is.False, "two extra slots at most");
            Assert.That(state.TraySlots, Is.EqualTo(9));
            Do(state, 2, 3, 4, 5, 6, 7, 8);
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Playing));
        }

        [Test]
        public void ReviveKeepsTheTrayAndUsesAFreeExtraBasketThenAFreeMagnet()
        {
            // tray: C C D D E E F. The Extra Basket opens C (C C jump in, then D: D D), the Magnet brings the last D from the
            // room, and every box after it fills from the tray
            var state = Level("ABCCDDEEFD", "A1 B1 C2 D3 E2 F1", (0, 9), (1, 9));   // the last D lies on the A and the B
            Do(state, 2, 3, 4, 5, 6, 7, 8);
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Lost));
            Assert.That(Do(state, LevelAction.PlayOnWithCoins), Is.True);
            Assert.That((state.Status, state.Revives, state.AdRevives, state.ExtraBasketUsed), Is.EqualTo((LevelStatus.Playing, 1, 0, true)));
            Assert.That(state.InRoom(9), Is.False, "the Magnet took the D left in the room");
            Assert.That(state.Tray, Is.Empty);
            Assert.That(Count(FactKind.ExtraSlotOpened), Is.EqualTo(1));
            Do(state, 0, 1);
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Won));
        }

        [Test]
        public void ReviveSkipsAnExtraBasketAlreadyUsedAndStillUsesTheMagnet()
        {
            var state = Level("ABCDDEEFFGH", "A1 B1 C1 D2 E2 F2 G1 H1", (0, 10), (1, 10), (2, 10));   // H lies on A, B and C
            Do(state, LevelAction.ExtraBasket, 3, 4, 5, 6, 7, 8, 9);
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Lost));
            Do(state, LevelAction.PlayOnWithAd);
            Assert.That((state.Status, state.Revives, state.AdRevives), Is.EqualTo((LevelStatus.Playing, 1, 1)));
            Assert.That(state.OpenBox(LevelState.ExtraSlot), Is.EqualTo(2), "the extra place still holds C");
            Assert.That(state.InRoom(0), Is.False, "the Magnet filled the A box, so D, E, F and G took the tray");
            Assert.That(state.Tray, Is.Empty);
        }

        [Test]
        public void UnlockOpensTheNextBoxInTheThirdSlot()
        {
            var state = Level("ABCCD", "A1 B1 C2 D1");
            Do(state, 2, LevelAction.UnlockSlot);
            Assert.That(state.OpenBox(2), Is.EqualTo(2));
            Assert.That(state.Filled(2), Is.EqualTo(1), "the waiting item moves in");
            Assert.That(Do(state, LevelAction.UnlockSlot), Is.False);
        }

        [Test]
        public void FillTakesCoveredItemsAndCompletesTheBox()
        {
            var state = Level("AABB", "A2 B2", (0, 2), (1, 3));
            Do(state, LevelAction.Fill(0));
            Assert.That(state.InRoom(0) || state.InRoom(1), Is.False);
            Assert.That(Count(FactKind.BoxCompleted), Is.EqualTo(1));
            Assert.That(state.InRoomCount, Is.EqualTo(2));
        }

        [Test]
        public void LockedSlotDisappearsWhenNoBoxIsWaiting()
        {
            var state = Level("ABC", "A1 B1 C1");
            Do(state, 0);
            Assert.That(state.LockedSlotVisible, Is.False);
            Assert.That(Do(state, LevelAction.UnlockSlot), Is.False);
            Do(state, 1, 2);
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Won));
            Assert.That(state.CleanRatio, Is.EqualTo(1f));
        }

        // ── boosters (GDD Boosters) ──────────────────────────────────────────────────────────────────

        [Test]
        public void MagnetTakesThreeFreeItemsBeforeBuriedOnes()
        {
            var state = Level("AAAAB", "A4 B1", (0, 4));
            Assert.That(state.MagnetSlot(), Is.EqualTo(0), "both boxes empty: the leftmost");
            Do(state, LevelAction.Magnet);
            Assert.That(state.Filled(0), Is.EqualTo(3), "three items, not more");
            Assert.That(state.InRoom(0), Is.True, "the buried A stays while free ones are left");
            Assert.That(Count(FactKind.ItemBoxed), Is.EqualTo(3));
        }

        [Test]
        public void MagnetDigsOutBuriedItems()
        {
            var state = Level("AAB", "A2 B1", (0, 2), (1, 2));
            Do(state, LevelAction.Magnet);
            Assert.That(state.InRoom(0) || state.InRoom(1), Is.False);
            Assert.That(state.InRoom(2), Is.True, "what lay on them stays in the room");
            Assert.That(Count(FactKind.BoxCompleted), Is.EqualTo(1));
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Playing));
        }

        [Test]
        public void MagnetPullsForTheBoxClosestToFull()
        {
            var state = Level("AABB", "A2 B2");
            Do(state, 2);                         // B is half full
            Assert.That(state.MagnetSlot(), Is.EqualTo(1));
            Do(state, LevelAction.Magnet);
            Assert.That(state.InRoom(3), Is.False);
            Assert.That(state.InRoom(0) && state.InRoom(1), Is.True);
        }

        [Test]
        public void MagnetStopsAtAFullBoxAndTheNextBoxTakesWhatWaits()
        {
            var state = Level("ABBC", "A1 C1 B2");
            Do(state, 1);                         // B waits in the tray
            Do(state, LevelAction.Magnet);        // A (leftmost) needs one: it fills, B opens there and takes the tray B
            Assert.That(state.Tray, Is.Empty);
            Assert.That(state.OpenBox(0), Is.EqualTo(2));
            Assert.That(state.Filled(0), Is.EqualTo(1));
            Assert.That(state.InRoom(2), Is.True, "the Magnet's pull ended with the box it was for");
            Assert.That(Count(FactKind.ItemBoxed), Is.EqualTo(2));
        }

        [Test]
        public void ExtraBasketOpensAFourthPlaceOncePerLevel()
        {
            var state = Level("ABCDE", "A1 B1 C1 D1 E1");
            Do(state, 3);                         // D waits in the tray
            Do(state, LevelAction.ExtraBasket);
            Assert.That(state.OpenBox(LevelState.ExtraSlot), Is.EqualTo(2), "the next box of the queue: C");
            Assert.That(state.ExtraBasketUsed, Is.True);
            Assert.That(Do(state, LevelAction.ExtraBasket), Is.False, "once per level");
            Do(state, 2);                         // C fills the extra place; D opens there and takes the tray D
            Assert.That(state.OpenBox(LevelState.ExtraSlot), Is.EqualTo(4), "E, after D filled at once");
            Assert.That(state.Tray, Is.Empty);
            Do(state, 0, 1, 4);
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Won));
        }

        [Test]
        public void ExtraBasketIsRefusedWhenNoBoxWaits()
        {
            var state = Level("AB", "A1 B1");
            Assert.That(Do(state, LevelAction.ExtraBasket), Is.False);
        }

        [Test]
        public void HintPointsAtAFreeItemForTheFullestBoxElseWhereToDig()
        {
            var state = Level("AABB", "A2 B2", (0, 2), (1, 3));
            Assert.That(AutoPlayer.FindHint(state), Is.EqualTo(3), "nothing for the open boxes is free: the least buried, top first");
            Do(state, 3);
            Assert.That(AutoPlayer.FindHint(state), Is.EqualTo(2), "a free B, for the box that is half full");
            state = Level("ABCC", "A1 B1 C2");
            Assert.That(AutoPlayer.FindHint(state), Is.EqualTo(1), "both free and empty: the topmost");
        }

        [Test]
        public void BoostersReplayFromTheSavedActionList()
        {
            var first = Level("ABCDDE", "A1 B1 C1 D2 E1");
            Do(first, 3, LevelAction.ExtraBasket, LevelAction.Magnet, 0);
            var second = new LevelState(first.Data);
            Do(second, first.Actions.ToArray());
            Assert.That(second.ExtraBasketUsed, Is.True);
            Assert.That(second.InRoomCount, Is.EqualTo(first.InRoomCount));
            for (var s = 0; s < LevelState.SlotCount; s++) Assert.That(second.OpenBox(s), Is.EqualTo(first.OpenBox(s)));
        }

        [Test]
        public void ReplayingTheActionListGivesTheSameState()
        {
            var first = Level("ABCCDDE", "A1 B1 C2 D2 E1");
            Do(first, 2, LevelAction.UnlockSlot, 4, LevelAction.Fill(0), 6);
            var second = new LevelState(first.Data);
            Do(second, first.Actions.ToArray());
            Assert.That(second.Tray, Is.EqualTo(first.Tray));
            Assert.That(second.InRoomCount, Is.EqualTo(first.InRoomCount));
            for (var s = 0; s < LevelState.SlotCount; s++)
            {
                Assert.That(second.OpenBox(s), Is.EqualTo(first.OpenBox(s)));
                Assert.That(second.Filled(s), Is.EqualTo(first.Filled(s)));
            }
        }
    }
}
