using System;
using Game.Application;
using NUnit.Framework;

namespace TidyRoom.SkuHeadlessTests.Meta
{
    public sealed class SessionWinStreakTests
    {
        private TestStore store;
        private TestWallet wallet;
        private LevelProgressService service;
        private readonly DateTimeOffset now = new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);

        [SetUp] public void SetUp()
        {
            store = new TestStore(); wallet = new TestWallet();
            service = new LevelProgressService(store, wallet, new EconomyTuning(), new TestFacts());
        }

        [Test] public void Wins_advance_good_great_awesome_fantastic_and_cap()
        {
            for (int win = 1; win <= 8; win++)
            {
                Assert.That(service.CompleteLevel(win, 100).Saved, Is.True);
                Assert.That(service.WinCelebrationTier, Is.EqualTo(Math.Min(win - 1, 3)));
            }
        }

        [Test] public void A_new_session_starts_at_good_even_with_existing_progress()
        {
            service.CompleteLevel(1, 100); service.CompleteLevel(2, 100);
            var fresh = new LevelProgressService(store, wallet, new EconomyTuning(), new TestFacts());
            Assert.That(fresh.SessionWinStreak, Is.Zero);
            fresh.CompleteLevel(3, 100);
            Assert.That(fresh.WinCelebrationTier, Is.Zero);
        }

        [Test] public void Losing_a_saved_life_resets_the_next_win_to_good()
        {
            service.CompleteLevel(1, 100); service.CompleteLevel(2, 100);
            Assert.That(service.TrySpendLife(now), Is.True);
            Assert.That(service.SessionWinStreak, Is.Zero);
            service.CompleteLevel(3, 100);
            Assert.That(service.WinCelebrationTier, Is.Zero);
        }

        [Test] public void Failed_life_save_does_not_reset_the_streak()
        {
            service.CompleteLevel(1, 100); service.CompleteLevel(2, 100);
            store.Fail = true;
            Assert.That(service.TrySpendLife(now), Is.False);
            Assert.That(service.SessionWinStreak, Is.EqualTo(2));
        }

        [Test] public void Revive_coins_and_level_start_preserve_the_streak()
        {
            service.CompleteLevel(1, 100); service.CompleteLevel(2, 100);
            Assert.That(service.TrySpendCoins(10, TrackingNames.Revive), Is.True);
            service.BeginLevel(3);
            Assert.That(service.SessionWinStreak, Is.EqualTo(2));
            service.CompleteLevel(3, 100);
            Assert.That(service.WinCelebrationTier, Is.EqualTo(2));
        }

        [Test] public void Unlimited_lives_do_not_reset_without_a_life_decrement()
        {
            service.CompleteLevel(1, 100); service.CompleteLevel(2, 100);
            store.Progress.UnlimitedLivesUntilUtc = now.AddHours(1).ToUnixTimeSeconds();
            Assert.That(service.TrySpendLife(now), Is.True);
            Assert.That(service.SessionWinStreak, Is.EqualTo(2));
        }

        [Test] public void Skip_preserves_but_does_not_advance_the_win_streak()
        {
            service.CompleteLevel(1, 100); service.CompleteLevel(2, 100);
            Assert.That(service.SkipLevel(3, 100, now).Saved, Is.True);
            Assert.That(service.SessionWinStreak, Is.EqualTo(2));
        }

        [Test] public void Failed_win_save_does_not_advance_the_streak()
        {
            service.CompleteLevel(1, 100); store.Fail = true;
            Assert.That(service.CompleteLevel(2, 100).Saved, Is.False);
            Assert.That(service.SessionWinStreak, Is.EqualTo(1));
        }
    }
}
