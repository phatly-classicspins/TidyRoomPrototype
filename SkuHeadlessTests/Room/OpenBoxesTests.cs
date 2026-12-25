using System.Collections.Generic;
using System.Linq;
using Game.Domain;
using NUnit.Framework;

namespace TidyRoom.SkuHeadlessTests.Room
{
    /// <summary>A level may start with three boxes open instead of two (the art board's "Số giỏ mở sẵn").</summary>
    public sealed class OpenBoxesTests
    {
        private static LevelState Three(string items, string boxes)
        {
            var data = LevelStateTests.Level(items, boxes).Data;
            data.openBoxes = 3;
            return new LevelState(data);
        }

        private static int[] Open(LevelState s) => Enumerable.Range(0, LevelState.SlotCount).Select(s.OpenBox).ToArray();

        [TestCase(0, 2)]
        [TestCase(2, 2)]
        [TestCase(3, 3)]
        [TestCase(9, 3)]
        public void ZeroMeansTheUsualTwo(int stored, int open) => Assert.That(new LevelData { openBoxes = stored }.OpenBoxes, Is.EqualTo(open));

        [Test]
        public void ThreeAreOpenThenTheLockedPlaceThenTheExtraBasket()
        {
            var facts = new List<Fact>();
            var state = Three("ABCDEF", "A1 B1 C1 D1 E1 F1");
            Assert.That(Open(state), Is.EqualTo(new[] { 0, 1, 2, -1, -1 }));
            Assert.That((state.LockedSlot, state.ExtraSlot, state.LockedSlotVisible), Is.EqualTo((3, 4, true)));
            Assert.That(state.Apply(LevelAction.UnlockSlot, facts), Is.True);
            Assert.That(state.Apply(LevelAction.ExtraBasket, facts), Is.True);
            Assert.That(Open(state), Is.EqualTo(new[] { 0, 1, 2, 3, 4 }));
            Assert.That(facts.First(f => f.Kind == FactKind.SlotUnlocked).Slot, Is.EqualTo(3));
            Assert.That(facts.First(f => f.Kind == FactKind.ExtraSlotOpened).Slot, Is.EqualTo(4));

            Assert.That(state.Apply(LevelAction.Fill(4), facts), Is.True, "the fifth place can be filled too");
            Assert.That(state.InRoom(4), Is.False);
            foreach (var item in new[] { 0, 1, 2, 3, 5 }) state.Apply(item, facts);
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Won));
        }

        [Test]
        public void WithThreeBoxesInAllNoLockIsOffered()
        {
            var state = Three("ABC", "A1 B1 C1");
            Assert.That(Open(state), Is.EqualTo(new[] { 0, 1, 2, -1, -1 }));
            Assert.That(state.LockedSlotVisible, Is.False);
        }

        [Test]
        public void TheBoardsNumberGoesIntoTheLevelAndBackOut()
        {
            var data = LevelStateTests.Level("ABCD", "A1 B1 C1 D1").Data;
            data.roomWidth = data.roomHeight = 1000;
            foreach (var t in data.types) t.shape = "carton";
            var three = RoomLayout.Build(data, null, _ => null, new RoomBackdropFile { openBoxes = 3 });
            Assert.That(three.OpenBoxes, Is.EqualTo(3));
            Assert.That(LevelCheck.Problems(three), Is.Empty);
            Assert.That(RoomLayout.Build(three, null, _ => null).OpenBoxes, Is.EqualTo(3), "no board file: kept");
            Assert.That(RoomLayout.Build(three, null, _ => null, new RoomBackdropFile()).OpenBoxes, Is.EqualTo(2));
            three.openBoxes = 4;
            Assert.That(LevelCheck.Problems(three), Has.Some.Contains("boxes open at the start"));
        }
    }
}
