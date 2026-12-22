using System.Collections.Generic;
using System.Linq;
using Game.Domain;
using NUnit.Framework;

namespace TidyRoom.SkuHeadlessTests.Room
{
    /// <summary>The Tied pair element (designer GDD 1.4).</summary>
    public sealed class TiedPairTests
    {
        private readonly List<Fact> _facts = new List<Fact>();

        [SetUp]
        public void SetUp() => _facts.Clear();

        private static LevelState Level(string items, string boxes, (int A, int B) pair, params (int, int)[] covers)
        {
            var data = LevelStateTests.Level(items, boxes, covers).Data;
            data.pairs = new[] { new PairData { a = pair.A, b = pair.B } };
            return new LevelState(data);
        }

        [Test]
        public void A_tap_on_either_takes_both_the_tapped_one_first()
        {
            var state = Level("ACB", "A1 B1 C1", (0, 1));
            Assert.That(state.Apply(1, _facts), Is.True);
            Assert.That(_facts.Take(3).Select(f => (f.Kind, f.Item)), Is.EqualTo(new[] { (FactKind.PairCut, 1), (FactKind.ItemTrayed, 1), (FactKind.ItemBoxed, 0) }));
            Assert.That(state.InRoomCount, Is.EqualTo(1));
        }

        [Test]
        public void A_covered_item_holds_both()
        {
            var state = Level("ABA", "A2 B1", (0, 1), (1, 2));
            Assert.That((state.IsCovered(0), state.IsBlocked(0), state.CanApply(0), state.CanApply(1)), Is.EqualTo((false, true, false, false)));
            state.Apply(2, _facts);
            Assert.That(state.CanApply(0), Is.True);
        }

        [Test]
        public void It_needs_a_tray_place_for_each_item_without_a_box()
        {
            var state = Level("CDCCCCCDAB", "A1 B1 C6 D2", (0, 1));
            for (var i = 2; i < 7; i++) state.Apply(i, _facts);
            Assert.That((state.Tray.Count, state.TrayNeed(0), state.CanApply(0)), Is.EqualTo((5, 2, true)));
            state.Apply(7, _facts);
            Assert.That((state.Tray.Count, state.CanApply(0), state.CanApply(8), state.Status), Is.EqualTo((6, false, true, LevelStatus.Playing)));
        }

        [Test]
        public void With_only_a_pair_left_that_does_not_fit_the_level_is_lost_with_a_place_free()
        {
            var state = Level("CDCCCCCD", "A1 B1 C6 D2", (0, 1));
            for (var i = 2; i < 8; i++) state.Apply(i, _facts);
            Assert.That((state.Tray.Count, state.TrayFull, state.Status), Is.EqualTo((6, false, LevelStatus.Lost)));
        }

        [Test]
        public void Two_of_a_type_for_one_box_place_need_a_tray_place()
        {
            var state = Level("AAAB", "A2 B1 A1", (0, 1));
            Assert.That(state.TrayNeed(0), Is.EqualTo(0));
            state.Apply(2, _facts);
            Assert.That(state.TrayNeed(0), Is.EqualTo(1));
        }

        [Test]
        public void The_magnet_takes_one_and_the_other_is_a_normal_item()
        {
            var state = Level("ACB", "A1 B1 C1", (0, 1));
            state.Apply(LevelAction.Magnet, _facts);
            Assert.That((state.InRoom(0), state.InRoom(1), state.Partner(1), state.CanApply(1)), Is.EqualTo((false, true, -1, true)));
        }

        [Test]
        public void A_pair_lying_on_itself_is_refused()
        {
            var data = Level("AB", "A1 B1", (0, 1), (0, 1)).Data;
            Assert.That(LevelCheck.Problems(data), Has.Some.Contains("never be picked"));
        }

        [Test]
        public void Level_22_has_three_and_the_first_can_be_taken_at_once()
        {
            var state = new LevelState(LevelFileTests.Load(22));
            Assert.That(state.Data.pairs.Length, Is.EqualTo(3));
            Assert.That(state.CanApply(state.Data.pairs[0].a), Is.True);
        }
    }
}
