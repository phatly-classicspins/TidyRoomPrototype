using Game.Application;
using NUnit.Framework;

namespace TidyRoom.SkuHeadlessTests.Meta
{
    /// <summary>The booster inventory (designer GDD 1.5, 2.5, 5): Hint at level 3, Magnet at 6, Extra Basket at 9, 3 free each when
    /// it unlocks; 3 for coins (900 / 1,200 / 1,500) or 1 for a rewarded ad; one spent per use. Every change is saved or undone.</summary>
    public class BoosterInventoryTests
    {
        TestStore store; TestWallet wallet; TestFacts facts; EconomyTuning tuning; LevelProgressService svc;

        [SetUp]
        public void SetUp()
        {
            store = new TestStore(); wallet = new TestWallet(); facts = new TestFacts(); tuning = new EconomyTuning();
            svc = new LevelProgressService(store, wallet, tuning, facts);
        }

        [Test]
        public void Each_booster_unlocks_at_its_level_once_with_three_free()
        {
            Assert.That(svc.UnlockBoostersFor(2), Is.Empty);
            Assert.That(svc.UnlockBoostersFor(3), Is.EqualTo(new[] { Booster.Hint }));
            Assert.That(svc.UnlockBoostersFor(3), Is.Empty, "once");
            Assert.That(svc.Boosters(Booster.Hint), Is.EqualTo(3));
            Assert.That(svc.IsUnlocked(Booster.Magnet), Is.False);
            Assert.That(svc.UnlockBoostersFor(12), Is.EqualTo(new[] { Booster.Magnet, Booster.ExtraBasket }), "a player who skipped past both");
            Assert.That(svc.Boosters(Booster.ExtraBasket), Is.EqualTo(3));
        }

        [Test]
        public void Using_one_spends_one_and_none_cannot_be_used()
        {
            svc.UnlockBoostersFor(6);
            Assert.That(svc.TryUseBooster(Booster.Magnet), Is.True);
            Assert.That(svc.Boosters(Booster.Magnet), Is.EqualTo(2));
            Assert.That(svc.TryUseBooster(Booster.ExtraBasket), Is.False);
        }

        [Test]
        public void Coins_buy_three_and_an_ad_gives_one()
        {
            wallet.Grant(TidyRoomResources.Coin, 1300, ClassicSpins.PrototypeFramework.Domain.GrantSource.Reward);
            Assert.That(svc.TryBuyBooster(Booster.ExtraBasket), Is.False, "1,500 is more than 1,300");
            Assert.That(svc.TryBuyBooster(Booster.Magnet), Is.True);
            Assert.That(svc.Boosters(Booster.Magnet), Is.EqualTo(3));
            Assert.That(svc.Coins, Is.EqualTo(100));
            Assert.That(svc.GrantBoosterFromAd(Booster.Hint), Is.True);
            Assert.That(svc.Boosters(Booster.Hint), Is.EqualTo(1));
        }

        [Test]
        public void A_failed_save_changes_nothing()
        {
            wallet.Grant(TidyRoomResources.Coin, 2000, ClassicSpins.PrototypeFramework.Domain.GrantSource.Reward);
            store.Fail = true;
            Assert.That(svc.TryBuyBooster(Booster.Hint), Is.False);
            Assert.That(svc.Coins, Is.EqualTo(2000), "the coins come back");
            Assert.That(svc.UnlockBoostersFor(9), Is.Empty);
            Assert.That(svc.Boosters(Booster.Hint), Is.EqualTo(0));
            Assert.That(svc.IsUnlocked(Booster.Hint), Is.False);
        }
    }
}
