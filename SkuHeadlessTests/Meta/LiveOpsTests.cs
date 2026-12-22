using System;
using System.Linq;
using Game.Application;
using NUnit.Framework;

namespace TidyRoom.SkuHeadlessTests.Meta
{
    /// <summary>The Collection Event (designer GDD 7.5) and the Leaderboard (7.6).</summary>
    public class LiveOpsTests
    {
        TestStore store; TestWallet wallet; EconomyTuning tuning; LevelProgressService progress; CollectionEvents events; Leaderboard board;
        static readonly DateTimeOffset T0 = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        static readonly int[] Ten = { 10, 10, 10, 10 };

        [SetUp]
        public void SetUp()
        {
            store = new TestStore(); wallet = new TestWallet(); tuning = new EconomyTuning();
            progress = new LevelProgressService(store, wallet, tuning, new TestFacts());
            events = new CollectionEvents(store, progress, tuning);
            board = new Leaderboard(store, progress, tuning);
        }

        void StartEvent() { store.Progress.HighestCleared = 18; Assert.That(events.StartIfDue(T0, false), Is.True); }
        void StartRound() { store.Progress.HighestCleared = 10; Assert.That(board.StartIfDue(T0), Is.True); }

        // ── Collection Event ──

        [Test]
        public void The_three_sets_add_up_to_the_GDD_totals()
        {
            var sets = new[] { CollectionRewards.Easy, CollectionRewards.Medium, CollectionRewards.Hard };
            Assert.That(sets.Select(s => s.Sum(r => r.Coins)), Is.EqualTo(new[] { 2480, 4850, 9100 }));
            Assert.That(sets.Select(s => (s.Sum(r => r.Hint), s.Sum(r => r.Magnet), s.Sum(r => r.ExtraBasket))),
                Is.EqualTo(new[] { (5, 4, 3), (10, 8, 7), (16, 14, 10) }));
            Assert.That(sets.Select(s => s.Sum(r => r.LifeMinutes)), Is.EqualTo(new[] { 105, 210, 360 }));
            Assert.That(new[] { tuning.EventMilestonesEasy, tuning.EventMilestonesMedium, tuning.EventMilestonesHard }.Select(s => ConfigLists.Numbers(s).Sum()),
                Is.EqualTo(new[] { 675d, 1150d, 1820d }));
        }

        [Test]
        public void The_first_event_starts_with_the_easy_set_once_level_18_is_done()
        {
            store.Progress.HighestCleared = 17;
            Assert.That((events.Phase(T0), events.StartIfDue(T0, true)), Is.EqualTo((CollectionPhase.Locked, false)));
            StartEvent();
            Assert.That((events.Phase(T0), events.Milestones[0].Need, events.ActiveColor(T0)), Is.EqualTo((CollectionPhase.Live, 5, (ItemColor?)ItemColor.Yellow)));
            Assert.That(events.TimeLeft(T0), Is.EqualTo(TimeSpan.FromHours(72)));
        }

        [Test]
        public void Wins_in_a_row_multiply_the_items_up_to_five_and_a_loss_goes_back_to_one()
        {
            StartEvent();
            store.Progress.Collection.Filled = 19;   // needs 60 purple
            var one = new[] { 0, 0, 0, 1 };
            Assert.That(Enumerable.Range(0, 6).Select(_ => events.LevelWon(one, T0).Multiplier), Is.EqualTo(new[] { 1, 2, 3, 4, 5, 5 }));
            Assert.That(events.Progress, Is.EqualTo(20));
            events.BreakStreak();
            Assert.That(events.LevelWon(one, T0).Multiplier, Is.EqualTo(1));
        }

        [Test]
        public void A_full_milestone_moves_on_at_once_and_loses_what_is_over()
        {
            StartEvent();
            var gain = events.LevelWon(Ten, T0);
            Assert.That((gain.MilestoneFilled, gain.To, events.Filled, events.Progress), Is.EqualTo((true, 5, 1, 0)));
            Assert.That(events.ActiveColor(T0), Is.EqualTo(ItemColor.Red));
        }

        [Test]
        public void A_full_milestone_pays_by_itself_once()
        {
            StartEvent();
            long coins = progress.Coins;
            events.LevelWon(Ten, T0);
            Assert.That((progress.Coins - coins, events.IsClaimed(0), events.Claim(0, T0), events.Claimable), Is.EqualTo((30L, true, false, 0)));
            Assert.That(progress.Coins - coins, Is.EqualTo(30));
        }

        [Test]
        public void At_the_end_the_unclaimed_rewards_are_given_then_a_day_of_cooldown()
        {
            StartEvent();
            store.Progress.Collection.Filled = 5;
            store.Progress.Collection.Claimed.Add(0);
            var end = T0.AddHours(72);
            Assert.That((events.Phase(end), events.LevelWon(Ten, end)), Is.EqualTo((CollectionPhase.Ended, (CollectionGain)null)));
            long coins = progress.Coins;
            Assert.That(events.CloseEnd(end), Is.True);
            Assert.That((progress.Coins - coins, store.Progress.BoosterHint, progress.UnlimitedLivesLeft(end)), Is.EqualTo((225L, 1, TimeSpan.FromMinutes(15))));
            Assert.That((events.Phase(end), events.TimeLeft(end)), Is.EqualTo((CollectionPhase.Cooldown, TimeSpan.FromHours(24))));
            Assert.That(events.StartIfDue(end.AddHours(24), atHome: false), Is.False, "later events start at Home");
            Assert.That(events.StartIfDue(end.AddHours(24), atHome: true), Is.True);
            Assert.That((events.Filled, events.NextMultiplier), Is.EqualTo((0, 1)));
        }

        [TestCase(9, new[] { 0, 1 })]
        [TestCase(10, new[] { 1, 2 })]
        public void The_next_set_follows_the_last_progress(int filled, int[] sets)
        {
            var seen = Enumerable.Range(0, 40).Select(i =>
            {
                store.Progress.Collection = new CollectionEventState { Number = 1, StartUtc = T0.ToUnixTimeSeconds(), Filled = filled, EndClosed = true };
                Assert.That(events.StartIfDue(T0.AddDays(5).AddMinutes(i), true), Is.True);
                return store.Progress.Collection.Set;
            }).Distinct().OrderBy(s => s);
            Assert.That(seen, Is.EqualTo(sets));
        }

        [Test]
        public void After_the_last_milestone_the_event_is_done_until_its_timer_ends()
        {
            StartEvent();
            store.Progress.Collection.Filled = 20;
            Assert.That((events.Phase(T0), events.ActiveColor(T0), events.LevelWon(Ten, T0)), Is.EqualTo((CollectionPhase.Done, (ItemColor?)null, (CollectionGain)null)));
        }

        [Test]
        public void A_failed_save_changes_nothing()
        {
            StartEvent();
            store.Fail = true;
            Assert.That(events.LevelWon(Ten, T0), Is.Null);
            Assert.That((events.Filled, events.NextMultiplier), Is.EqualTo((0, 1)));
        }

        [Test]
        public void A_malformed_list_falls_back_to_the_GDD_one()
        {
            var bad = new CollectionEvents(store, progress, new EconomyTuning { EventColorsEasy = "Y,Q", EventMilestonesEasy = "1,2,3" });
            StartEvent();
            Assert.That((bad.Milestones.Count, bad.Milestones[1].Color, bad.Milestones[1].Need), Is.EqualTo((20, ItemColor.Red, 10)));
        }

        // ── Leaderboard ──

        [Test]
        public void It_unlocks_with_level_10_with_50_rows_and_the_player_last()
        {
            Assert.That((board.StartIfDue(T0), board.LevelWon(100, T0)), Is.EqualTo((false, (BoardGain)null)));
            StartRound();
            var rows = board.Rows(T0);
            Assert.That((rows.Count, rows[49].IsPlayer, rows.Select(r => r.Name).Distinct().Count()), Is.EqualTo((50, true, 50)));
            Assert.That(rows.All(r => r.Name.Length == 6), Is.True);
        }

        [Test]
        public void A_win_adds_its_items_times_the_streak()
        {
            StartRound();
            Assert.That(Enumerable.Range(0, 6).Sum(_ => board.LevelWon(100, T0).Points), Is.EqualTo(100 * (1 + 2 + 3 + 4 + 5 + 5)));
            Assert.That(board.Score, Is.EqualTo(2000));
            board.BreakStreak();
            Assert.That(board.LevelWon(120, T0).Points, Is.EqualTo(120));
        }

        [Test]
        public void A_win_keeps_the_board_as_it_was_and_as_it_is()
        {
            StartRound();
            var gain = board.LevelWon(100, T0);
            Assert.That((gain.Before.Count, gain.After.Count), Is.EqualTo((50, 50)));
            Assert.That((gain.Before.Single(r => r.IsPlayer).Score, gain.After.Single(r => r.IsPlayer).Score), Is.EqualTo((0, 100)));
            Assert.That(gain.RankAfter, Is.LessThanOrEqualTo(gain.RankBefore));
        }

        [Test]
        public void Bots_only_grow_are_the_same_every_time_and_end_inside_their_ranges()
        {
            StartRound();
            var again = new Leaderboard(store, progress, tuning);
            var last = board.Rows(T0).ToDictionary(r => r.Name, r => r.Score);
            for (int h = 6; h <= 168; h += 6)
            {
                var now = T0.AddHours(h);
                Assert.That(again.Rows(now).Select(r => (r.Name, r.Score)), Is.EqualTo(board.Rows(now).Select(r => (r.Name, r.Score))));
                foreach (var r in board.Rows(now)) { Assert.That(r.Score, Is.GreaterThanOrEqualTo(last[r.Name])); last[r.Name] = r.Score; }
            }

            var end = board.Rows(T0.AddDays(7)).Where(r => !r.IsPlayer).Select(r => r.Score).ToList();
            Assert.That(end.Take(3), Is.All.InRange(56000, 84000));
            Assert.That(end.Skip(3).Take(7), Is.All.InRange(28000, 56000));
            Assert.That(end.Skip(45), Is.All.EqualTo(0));
            Assert.That(board.Rows(T0.AddDays(9)).Where(r => !r.IsPlayer).Select(r => r.Score), Is.EqualTo(end), "final once the round is over");
        }

        [Test]
        public void The_round_ends_with_the_rank_reward_and_a_new_round()
        {
            StartRound();
            store.Progress.Board.Score = 100000;
            var end = T0.AddDays(7);
            string name = store.Progress.Board.Name;
            Assert.That((board.RewardWaiting(end), board.LevelWon(100, end), board.PlayerRank(end)), Is.EqualTo((true, (BoardGain)null, 1)));
            long coins = progress.Coins;
            Assert.That((board.ClaimAndRestart(end), board.ClaimAndRestart(end)), Is.EqualTo((true, false)));
            Assert.That((progress.Coins - coins, store.Progress.BoosterMagnet, board.Score, board.TimeLeft(end)), Is.EqualTo((1500L, 5, 0, TimeSpan.FromDays(7))));
            Assert.That(store.Progress.Board.Name, Is.EqualTo(name));
        }

        [Test]
        public void With_no_points_there_is_no_reward_and_a_new_round_just_starts()
        {
            StartRound();
            var end = T0.AddDays(8);
            Assert.That((board.RewardWaiting(end), board.StartIfDue(end), store.Progress.Board.Round), Is.EqualTo((false, true, 2)));
        }

        [TestCase(1, 1500, 5)]
        [TestCase(3, 600, 1)]
        [TestCase(10, 300, 0)]
        [TestCase(20, 150, 0)]
        [TestCase(21, 50, 0)]
        public void Rewards_by_rank(int rank, int coins, int each)
        {
            var r = board.RewardOf(rank);
            Assert.That((r.Coins, r.Hint, r.Magnet, r.ExtraBasket), Is.EqualTo((coins, each, each, each)));
        }

        [Test]
        public void Both_survive_a_copy_of_the_save()
        {
            StartEvent();
            board.StartIfDue(T0);
            events.LevelWon(Ten, T0);
            var copy = new ProgressModel();
            copy.CopyFrom(store.Progress);
            events.LevelWon(Ten, T0);
            Assert.That((copy.Collection.Filled, copy.Board.Seed, copy.Board.Name), Is.EqualTo((1, store.Progress.Board.Seed, store.Progress.Board.Name)));
        }
    }
}
