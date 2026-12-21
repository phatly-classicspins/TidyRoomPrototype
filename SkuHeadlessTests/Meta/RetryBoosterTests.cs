using System;
using System.Linq;
using Game.Application;
using NUnit.Framework;

namespace TidyRoom.SkuHeadlessTests.Meta
{
    /// <summary>Retry with Booster (designer GDD 7.4): restarting a level with no Extra Basket offers one free for a rewarded ad, once
    /// the Extra Basket is unlocked and not on the first 3 levels, 3 a day. The gift belongs to the next attempt only: not in the
    /// inventory, lost if unused.</summary>
    public class RetryBoosterTests
    {
        TestStore store; TestWallet wallet; TestFacts facts; EconomyTuning tuning; LevelProgressService progress;
        static readonly DateTimeOffset Now = new DateTimeOffset(2026, 11, 2, 8, 0, 0, TimeSpan.Zero);

        [SetUp]
        public void SetUp()
        {
            store = new TestStore(); wallet = new TestWallet(); facts = new TestFacts(); tuning = new EconomyTuning();
            progress = new LevelProgressService(store, wallet, tuning, facts);
        }

        // the Extra Basket unlocked and its gift used up
        void NoExtraBasketLeft()
        {
            progress.UnlockBoostersFor(tuning.ExtraBasketUnlockLevel);
            store.Progress.BoosterExtraBasket = 0;
        }

        [Test]
        public void The_defaults_are_the_GDD_numbers()
        {
            Assert.That((tuning.RetryBoosterMaxPerDay, tuning.RetryBoosterFromLevel), Is.EqualTo((3, 4)));
        }

        [Test]
        public void It_is_offered_only_with_the_extra_basket_unlocked_and_none_owned()
        {
            Assert.That(progress.CanOfferRetryBooster(12, Now), Is.False, "not unlocked yet");
            progress.UnlockBoostersFor(tuning.ExtraBasketUnlockLevel);
            Assert.That(progress.CanOfferRetryBooster(12, Now), Is.False, "the unlock gift is still there");
            store.Progress.BoosterExtraBasket = 0;
            Assert.That(progress.CanOfferRetryBooster(12, Now), Is.True);
            Assert.That(progress.CanOfferRetryBooster(3, Now), Is.False, "not on the first 3 levels");
        }

        [Test]
        public void The_ad_gives_the_next_attempt_a_free_extra_basket_outside_the_inventory()
        {
            NoExtraBasketLeft();
            Assert.That(progress.GrantRetryBooster(12, Now), Is.True);
            Assert.That((progress.HasFreeExtraBasket(12), progress.HasFreeExtraBasket(13)), Is.EqualTo((true, false)));
            Assert.That(progress.Boosters(Booster.ExtraBasket), Is.EqualTo(0));
            Assert.That(progress.RetryBoostersLeft(Now), Is.EqualTo(2));
            Assert.That(facts.Log.Last(), Is.EqualTo("earn booster_extra_basket 1 ep_retry_booster"));
        }

        [Test]
        public void Three_a_day_then_none_until_the_next_day()
        {
            NoExtraBasketLeft();
            for (int i = 0; i < 3; i++) Assert.That(progress.GrantRetryBooster(12, Now.AddMinutes(i)), Is.True);
            Assert.That(progress.CanOfferRetryBooster(12, Now.AddMinutes(5)), Is.False);
            Assert.That(progress.CanOfferRetryBooster(12, Now.AddDays(1)), Is.True);
            Assert.That(progress.RetryBoostersLeft(Now.AddDays(1)), Is.EqualTo(3));
        }

        [Test]
        public void The_gift_is_used_once_and_lost_when_the_attempt_ends()
        {
            NoExtraBasketLeft();
            progress.GrantRetryBooster(12, Now);
            Assert.That(progress.UseFreeExtraBasket(12), Is.True);
            Assert.That(progress.UseFreeExtraBasket(12), Is.False, "used up");

            progress.GrantRetryBooster(12, Now);
            progress.DropFreeExtraBasket();   // restart or Home
            Assert.That(progress.HasFreeExtraBasket(12), Is.False);

            progress.GrantRetryBooster(12, Now);
            progress.CompleteLevel(12);       // won without using it
            Assert.That(progress.HasFreeExtraBasket(12), Is.False);
        }
    }
}
