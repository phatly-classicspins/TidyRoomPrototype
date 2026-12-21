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
        public void LevelIsLostAsSoonAsTheTrayIsFull()
        {
            var state = Level("ABCCDDEEF", "A1 B1 C2 D2 E2 F1");
            Do(state, 2, 3, 4, 5, 6, 7);
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Playing));
            Do(state, 8);
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Lost));
            Assert.That(Do(state, 0), Is.False, "no more taps after losing");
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
        public void CoinPlayOnFreesThreeSlotsAndAdPlayOnFreesTheLastOne()
        {
            var state = Level("ABCCDDEEF", "A1 B1 C2 D2 E2 F1");
            Do(state, 2, 3, 4, 5, 6, 7, 8, LevelAction.PlayOnWithAd);
            Assert.That(state.Bin, Is.EqualTo(new[] { 8 }));
            Assert.That(state.Tray.Count, Is.EqualTo(6));

            state = Level("ABCCDDEEF", "A1 B1 C2 D2 E2 F1");
            Do(state, 2, 3, 4, 5, 6, 7, 8, LevelAction.PlayOnWithCoins);
            Assert.That(state.Bin.Count, Is.EqualTo(3));
            Assert.That(state.Tray.Count, Is.EqualTo(4));
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Playing));
        }

        [Test]
        public void BinnedItemsStillFlyToTheirBoxAndTheLevelCanBeWon()
        {
            var state = Level("ABCCDDEEF", "A1 B1 C2 D2 E2 F1");
            Do(state, 2, 3, 4, 5, 6, 7, 8, LevelAction.PlayOnWithCoins, 0, 1);
            Assert.That(state.Bin, Is.Empty);
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Won));
        }

        [Test]
        public void EveryReviveIsCountedWhoeverPaysForIt()
        {
            var state = Level("ABCCCCCCCCC", "A1 B1 C9");
            Do(state, 2, 3, 4, 5, 6, 7, 8, LevelAction.PlayOnWithAd, 9, LevelAction.PlayOnWithCoins);
            Assert.That(state.Revives, Is.EqualTo(2));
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
