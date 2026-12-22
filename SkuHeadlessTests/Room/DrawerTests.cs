using System;
using System.Collections.Generic;
using System.Linq;
using Game.Domain;
using NUnit.Framework;

namespace TidyRoom.SkuHeadlessTests.Room
{
    /// <summary>The Drawer element (designer GDD 1.4), which a press opens.</summary>
    public sealed class DrawerTests
    {
        private readonly List<Fact> _facts = new List<Fact>();

        [SetUp]
        public void SetUp() => _facts.Clear();

        // items 0..2 are inside, 2 on top; item 3 is in the room, on the cabinet when asked
        private static LevelState Level(string boxes = "A1 B1 C1 D1", bool covered = false)
        {
            var covers = new List<(int, int)> { (0, 1), (0, 2), (1, 2) };
            if (covered) covers.AddRange(new[] { (0, 3), (1, 3), (2, 3) });
            var data = LevelStateTests.Level("CBAD", boxes, covers.ToArray()).Data;
            data.drawers = new[] { new DrawerData { first = 0, count = 3 } };
            return new LevelState(data);
        }

        [Test]
        public void A_press_opens_it_once_and_takes_nothing()
        {
            var state = Level();
            Assert.That(state.Apply(LevelAction.OpenDrawer(0), _facts), Is.True);
            Assert.That(state.IsDrawerOpen(0), Is.True);
            Assert.That(_facts.Select(f => (f.Kind, f.Slot)), Is.EqualTo(new[] { (FactKind.DrawerOpened, 0) }));
            Assert.That((state.InRoomCount, state.Tray.Count, state.DrawerTop(0), state.DrawerLeft(0)), Is.EqualTo((4, 0, 2, 3)));
            Assert.That(state.Apply(LevelAction.OpenDrawer(0), _facts), Is.False);
            Assert.That(state.CanApply(LevelAction.OpenDrawer(1)), Is.False);
        }

        [Test]
        public void Only_the_top_item_can_be_taken_and_the_next_one_follows()
        {
            var state = Level();
            state.Apply(LevelAction.OpenDrawer(0), _facts);
            Assert.That(state.CanApply(1), Is.False);
            Assert.That(state.Apply(2, _facts), Is.True);
            Assert.That((state.DrawerTop(0), state.DrawerLeft(0), state.CanApply(1), state.CanApply(0)), Is.EqualTo((1, 2, true, false)));
            state.Apply(1, _facts);
            state.Apply(0, _facts);
            Assert.That((state.DrawerTop(0), state.DrawerLeft(0)), Is.EqualTo((-1, 0)));
        }

        [Test]
        public void It_does_not_open_while_something_lies_on_it()
        {
            var state = Level(covered: true);
            Assert.That(state.CanApply(LevelAction.OpenDrawer(0)), Is.False);
            Assert.That(state.CanApply(2), Is.False);
            state.Apply(3, _facts);
            Assert.That(state.CanApply(LevelAction.OpenDrawer(0)), Is.True);
        }

        [Test]
        public void The_magnet_reaches_into_a_closed_one_and_the_stack_moves_up()
        {
            var state = Level("C1 B1 A1 D1");   // C is at the bottom
            state.Apply(LevelAction.Magnet, _facts);
            Assert.That((state.InRoom(0), state.IsDrawerOpen(0), state.DrawerTop(0), state.DrawerLeft(0)), Is.EqualTo((false, false, 2, 2)));
        }

        [Test]
        public void The_bot_and_a_replay_play_through_it()
        {
            var state = Level();
            Assert.That(AutoPlayer.Play(state.Data).Won, Is.True);
            var actions = new[] { LevelAction.OpenDrawer(0), 2, 1, 0, 3 };
            Assert.That(AutoPlayer.Replay(state.Data, actions).Won, Is.True);
        }

        [Test]
        public void Laying_out_makes_the_cabinet_one_thing_in_the_pile()
        {
            var data = LevelStateTests.Level("ABCDD", "A1 B1 C1 D2").Data;
            data.roomWidth = data.roomHeight = 1000f;
            data.items[0].x = data.items[0].y = 0f;   // under the cabinet
            data.items[4].x = 60f;                    // on it
            data.items[4].y = -40f;
            data.drawers = new[] { new DrawerData { first = 1, count = 3 } };
            RoomLayout.Cover(data, _ => new Shape(100f, 100f, (x, y) => Math.Max(Math.Abs(x), Math.Abs(y)) - 50f));
            var state = new LevelState(data);
            Assert.That(state.CoveredBy(0), Is.EqualTo(new[] { 1, 2, 3, 4 }));
            Assert.That(state.CoveredBy(1), Is.EqualTo(new[] { 2, 3, 4 }));
            Assert.That(state.CoveredBy(3), Is.EqualTo(new[] { 4 }));
        }

        [Test]
        public void Level_12_has_one_that_is_free_at_the_start()
        {
            var state = new LevelState(LevelFileTests.Load(12));
            Assert.That((state.DrawerCount, state.DrawerLeft(0)), Is.EqualTo((1, 4)));
            Assert.That(state.CanApply(LevelAction.OpenDrawer(0)), Is.True);
        }
    }
}
