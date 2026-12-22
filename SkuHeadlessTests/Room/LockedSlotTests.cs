using System.Collections.Generic;
using System.Linq;
using Game.Domain;
using NUnit.Framework;

namespace TidyRoom.SkuHeadlessTests.Room
{
    /// <summary>The Locked slot element (designer GDD 1.4).</summary>
    public sealed class LockedSlotTests
    {
        private readonly List<Fact> _facts = new List<Fact>();

        [SetUp]
        public void SetUp() => _facts.Clear();

        private static LevelState Level(string items, string boxes, params int[] locks)
        {
            var data = LevelStateTests.Level(items, boxes).Data;
            data.lockedSlots = locks;
            return new LevelState(data);
        }

        [Test]
        public void A_locked_place_is_not_counted_and_opens_after_its_boxes()
        {
            var state = Level("ABCD", "A1 B1 C1 D1", 1, 2);
            Assert.That((state.TraySlots, state.LockedSlots()), Is.EqualTo((5, new[] { 1, 2 })).Using<(int, int[])>((x, y) => x.Item1 == y.Item1 && x.Item2.SequenceEqual(y.Item2)));
            state.Apply(0, _facts);
            Assert.That(state.TraySlots, Is.EqualTo(6));
            Assert.That(state.LockedSlots(), Is.EqualTo(new[] { 1 }));
            Assert.That(_facts.Where(f => f.Kind == FactKind.LockedSlotOpened).Select(f => f.Slot), Is.EqualTo(new[] { 0 }));
            state.Apply(1, _facts);
            Assert.That(state.TraySlots, Is.EqualTo(7));
            Assert.That(state.LockedSlots(), Is.Empty);
        }

        [Test]
        public void The_lose_limit_counts_only_open_places()
        {
            var state = Level("CCCCCCAB", "A2 B2 C6", 1);   // nothing left for A and B once they are taken
            state.Apply(6, _facts);
            state.Apply(7, _facts);
            for (var i = 0; i < 5; i++) state.Apply(i, _facts);
            Assert.That(state.Status, Is.EqualTo(LevelStatus.Playing));
            state.Apply(5, _facts);
            Assert.That((state.Status, state.Tray.Count), Is.EqualTo((LevelStatus.Lost, 6)));
        }

        [Test]
        public void Every_box_of_a_chain_and_of_a_booster_counts()
        {
            var state = Level("CABD", "A1 B1 C1 D1", 2, 3);
            state.Apply(0, _facts);                        // C waits in the tray
            state.Apply(LevelAction.Fill(0), _facts);      // A is filled, then C jumps into its own box
            Assert.That((state.BoxesCleared, state.TraySlots), Is.EqualTo((2, 6)));
        }

        [Test]
        public void An_ad_opens_its_own_two_places_and_never_a_locked_one()
        {
            var state = Level("ABCD", "A1 B1 C1 D1", 3);
            Assert.That(state.Apply(LevelAction.AddTraySlot, _facts) && state.Apply(LevelAction.AddTraySlot, _facts), Is.True);
            Assert.That(state.CanApply(LevelAction.AddTraySlot), Is.False);
            Assert.That((state.TraySlots, state.AdTraySlots, state.LockedSlots().Length), Is.EqualTo((8, 2, 1)));
        }

        [Test]
        public void A_level_with_a_lock_that_cannot_open_is_refused()
        {
            var data = Level("ABCD", "A1 B1 C1 D1", 4).Data;
            Assert.That(LevelCheck.Problems(data), Has.Some.Contains("locked slot"));
        }

        [Test]
        public void Level_17_starts_with_two()
        {
            var state = new LevelState(LevelFileTests.Load(17));
            Assert.That(state.LockedSlots(), Is.EqualTo(new[] { 4, 10 }));
            Assert.That(state.TraySlots, Is.EqualTo(5));
        }
    }
}
