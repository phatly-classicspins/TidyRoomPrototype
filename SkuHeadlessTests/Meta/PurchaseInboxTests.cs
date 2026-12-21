using System;
using System.Collections.Generic;
using System.Linq;
using ClassicSpins.PrototypeFramework.Application;
using ClassicSpins.PrototypeFramework.Domain;
using Game.Application;
using NUnit.Framework;

namespace TidyRoom.SkuHeadlessTests.Meta
{
    /// <summary>QA IAP-01: a paid pack's boosters, unlimited lives and one-time record come from the store's pack item, claimed
    /// once whichever way the order arrived (the Shop waiting, Ask-to-Buy approved later, redelivered at launch).</summary>
    public class PurchaseInboxTests
    {
        static readonly DateTimeOffset Now = new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);
        TestStore store; TestFacts facts; LevelProgressService svc; FakeInventory inventory; PurchaseInbox inbox;

        [SetUp]
        public void SetUp()
        {
            store = new TestStore(); facts = new TestFacts();
            svc = new LevelProgressService(store, new TestWallet(), new EconomyTuning(), facts);
            inventory = new FakeInventory(InMemoryConfig.Create(new Dictionary<string, object>()));
            inbox = new PurchaseInbox(inventory, svc, new FakeClock(Now), new NullLog());
        }

        void Paid(string packId) =>
            Assert.That(inventory.TryAdd(new ItemKey(ShopCatalog.Find(packId).PackItem), 1, GrantSource.Iap, out _), Is.True);

        [Test]
        public void A_paid_pack_item_grants_the_pack_once_and_leaves()
        {
            Paid("starter_pack");

            var granted = inbox.Claim(TrackingNames.StarterPopup);

            Assert.That(granted.Select(p => p.Id), Is.EqualTo(new[] { "starter_pack" }));
            var p = store.Progress;
            Assert.That(svc.UnlimitedLivesLeft(Now), Is.EqualTo(TimeSpan.FromHours(2)));
            Assert.That(p.PacksBought, Does.Contain("starter_pack"), "a one-time pack is not sold again");
            Assert.That(inventory.All(), Is.Empty);
            Assert.That(p.PackItemsClaimed, Is.Empty, "the key goes with the item");
            Assert.That(inbox.Claim(TrackingNames.IapRedelivered), Is.Empty, "nothing left to claim");
            Assert.That(svc.UnlimitedLivesLeft(Now), Is.EqualTo(TimeSpan.FromHours(2)));
        }

        [Test]
        public void An_order_that_arrived_late_is_claimed_later_and_two_orders_grant_twice()
        {
            Paid("pack_small");
            Paid("pack_small");

            Assert.That(inbox.Claim(TrackingNames.IapRedelivered).Count, Is.EqualTo(2));
            Assert.That(svc.UnlimitedLivesLeft(Now), Is.EqualTo(TimeSpan.FromHours(2)));
        }

        [Test]
        public void A_failed_save_grants_nothing_and_keeps_the_item_for_the_next_claim()
        {
            Paid("pack_medium");
            store.Fail = true;

            Assert.That(inbox.Claim(TrackingNames.HomeShop), Is.Empty);
            Assert.That(svc.UnlimitedLivesLeft(Now), Is.EqualTo(TimeSpan.Zero));
            Assert.That(inventory.All().Count, Is.EqualTo(1));

            store.Fail = false;
            Assert.That(inbox.Claim(TrackingNames.IapRedelivered).Select(p => p.Id), Is.EqualTo(new[] { "pack_medium" }));
            Assert.That(svc.UnlimitedLivesLeft(Now), Is.EqualTo(TimeSpan.FromHours(2)));
        }

        [Test]
        public void A_claim_key_already_saved_is_not_granted_again()
        {
            // the pack was granted but the item outlived its claim (it could not be taken out): never granted twice
            Paid("pack_ultra");
            string key = inventory.All()[0].InstanceId + "#0";
            Assert.That(svc.ClaimPackItem(ShopCatalog.Find("pack_ultra"), key, Now, TrackingNames.HomeShop), Is.True);

            Assert.That(inbox.Claim(TrackingNames.IapRedelivered), Is.Empty);
            Assert.That(svc.UnlimitedLivesLeft(Now), Is.EqualTo(TimeSpan.FromHours(6)));
            Assert.That(inventory.All(), Is.Empty);
        }

        [Test]
        public void Other_items_are_left_alone()
        {
            Assert.That(inventory.TryAdd(new ItemKey("pack.coins_1k"), 1, GrantSource.Iap, out _), Is.True);   // coins only: no pack item
            Assert.That(inventory.TryAdd(new ItemKey("sword"), 1, GrantSource.Reward, out _), Is.True);

            Assert.That(inbox.Claim(TrackingNames.IapRedelivered), Is.Empty);
            Assert.That(inventory.All().Count, Is.EqualTo(2));
        }
    }
}
