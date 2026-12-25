using System;
using System.Linq;
using Game.Application;
using Game.Domain;
using NUnit.Framework;
using TidyRoom.SkuHeadlessTests.Meta;

namespace TidyRoom.SkuHeadlessTests.Room
{
    /// <summary>A closed app goes on where it stopped; a left attempt starts over (GDD §5).</summary>
    public sealed class RoomSessionTests
    {
        private sealed class Levels : ILevelCatalog
        {
            public string Version = "a";
            public int Count => 40;
            /// <summary>Stands in for every level file when set, so a test does not hang on what a shipped level holds.</summary>
            public LevelData? Own;
            public LevelData GetLevel(int number) => Own ?? LevelFileTests.Load(number);
            public string Stamp(int number) => number + Version;
        }

        private TestStore _store = null!;
        private Levels _levels = null!;
        private RoomSessions _rooms = null!;

        [SetUp]
        public void SetUp()
        {
            _store = new TestStore();
            _levels = new Levels();
            _rooms = new RoomSessions(_levels, _store, new EconomyTuning());
        }

        private static void Play(RoomSession session, int taps)
        {
            for (int i = 0; i < taps; i++) Assert.That(session.Do(AutoPlayer.NextTap(session.State)), Is.Not.Empty);
        }

        [Test]
        public void A_new_attempt_saves_nothing_until_the_first_action()
        {
            var session = _rooms.Open(3);
            Assert.That((session.Resumed, _store.Progress.RoomLevel, _store.Saves), Is.EqualTo((false, 0, 0)));
            Play(session, 1);
            Assert.That((_store.Progress.RoomLevel, _store.Progress.RoomActions.Count), Is.EqualTo((3, 1)));
        }

        [Test]
        public void Opening_the_level_again_goes_on_where_it_stopped()
        {
            var first = _rooms.Open(3);
            Play(first, 12);
            first.Do(LevelAction.UnlockSlot);
            first.Do(LevelAction.Fill(0));
            var again = _rooms.Open(3);
            Assert.That(again.Resumed, Is.True);
            Assert.That(again.State.Actions, Is.EqualTo(first.State.Actions));
            Assert.That(again.State.Tray, Is.EqualTo(first.State.Tray));
            Assert.That(again.State.InRoomCount, Is.EqualTo(first.State.InRoomCount));
            Assert.That(Enumerable.Range(0, 3).Select(again.State.OpenBox), Is.EqualTo(Enumerable.Range(0, 3).Select(first.State.OpenBox)));
        }

        [Test]
        public void A_lost_attempt_comes_back_lost_so_play_on_is_offered_again()
        {
            // seven Cs fill the tray while the last C still lies on the A and the B the open boxes want
            _levels.Own = LevelStateTests.Level("ABCCCCCCCC", "A1 B1 C8", (0, 9), (1, 9)).Data;
            var session = _rooms.Open(5);
            while (session.State.Status == LevelStatus.Playing)
            {
                int tap = AutoPlayer.NextLosingTap(session.State);
                Assert.That(tap, Is.GreaterThanOrEqualTo(0), "the level ran out of items before it was lost");
                session.Do(tap);
            }
            Assert.That(session.State.Status, Is.EqualTo(LevelStatus.Lost));
            var again = _rooms.Open(5);
            Assert.That((again.Resumed, again.State.Status), Is.EqualTo((true, LevelStatus.Lost)));
        }

        [Test]
        public void Another_level_a_changed_file_or_a_forgotten_room_start_over()
        {
            Play(_rooms.Open(3), 5);
            Assert.That(_rooms.Open(4).Resumed, Is.False);
            _levels.Version = "b";
            Assert.That(_rooms.Open(3).Resumed, Is.False);
            _levels.Version = "a";
            _rooms.Forget();
            Assert.That(_rooms.Open(3).Resumed, Is.False);
        }

        [Test]
        public void A_save_that_does_not_replay_starts_over()
        {
            Play(_rooms.Open(3), 5);
            _store.Progress.RoomActions.Add(LevelAction.PlayOnWithCoins);
            Assert.That(_rooms.Open(3).Resumed, Is.False);
        }

        [Test]
        public void A_win_clears_the_room_and_the_winning_action_is_never_saved_alone()
        {
            var session = _rooms.Open(1);
            while (session.State.Status == LevelStatus.Playing) session.Do(AutoPlayer.NextTap(session.State));
            Assert.That(session.State.Status, Is.EqualTo(LevelStatus.Won));
            Assert.That(_store.Progress.RoomActions.Count, Is.EqualTo(session.State.Actions.Count - 1));
            new LevelProgressService(_store, new TestWallet(), new EconomyTuning(), new TestFacts()).CompleteLevel(1, 20);
            Assert.That((_store.Progress.RoomLevel, _store.Progress.RoomActions.Count), Is.EqualTo((0, 0)));
        }

        [Test]
        public void An_action_that_is_not_allowed_changes_nothing()
        {
            var session = _rooms.Open(3);
            int covered = Enumerable.Range(0, session.State.Data.items.Length).First(session.State.IsCovered);
            Assert.That(session.Do(covered), Is.Empty);
            Assert.That(_store.Saves, Is.EqualTo(0));
        }

        [Test]
        public void A_failed_save_does_not_stop_the_game()
        {
            var session = _rooms.Open(3);
            _store.Fail = true;
            Play(session, 3);
            Assert.That(session.State.Actions.Count, Is.EqualTo(3));
        }

        [Test]
        public void Past_the_last_file_the_number_goes_on_and_the_second_half_comes_round()
        {
            var session = _rooms.Open(41);
            Assert.That((session.Level, session.State.Data.level), Is.EqualTo((41, 21)));
            Play(session, 2);
            Assert.That(_rooms.Open(41).Resumed, Is.True);
        }
    }
}
