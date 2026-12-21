using System;
using System.Collections.Generic;
using ClassicSpins.PrototypeFramework.Application;
using ClassicSpins.PrototypeFramework.Domain;

namespace Game.Application
{
    /// <summary>
    /// QA IAP-01: where a paid pack's boosters, unlimited lives and one-time record arrive. The IAP module applies a product's
    /// grants for every paid order — the one the Shop is waiting for, and also one that comes late (Ask-to-Buy approved later, a
    /// pending payment, the app killed after the store charged, redelivered at the next launch). For a pack with more than
    /// coins that grant is one inventory item <c>pack.&lt;id&gt;</c> (<see cref="ShopPack.PackItem"/>); <see cref="Claim"/>
    /// turns each such item into its pack (<see cref="LevelProgressService.ClaimPackItem"/>, saved with its claim key) and then
    /// takes the item out, so an order is granted exactly once whichever way it came. Claimed after a purchase, on Home and when
    /// the app comes back. Engine-free; Root scope.
    /// </summary>
    public sealed class PurchaseInbox : IAppPhaseHandler
    {
        private readonly IInventoryService _inventory;
        private readonly LevelProgressService _progress;
        private readonly IClock _clock;
        private readonly ILog _log;

        public PurchaseInbox(IInventoryService inventory, LevelProgressService progress, IClock clock, ILog log)
        {
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _progress = progress ?? throw new ArgumentNullException(nameof(progress));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _log = log ?? throw new ArgumentNullException(nameof(log));
        }

        /// <summary>Grant every pack item waiting in the inventory; returns the packs granted by this call (an item claimed
        /// before but left behind is only taken out). <paramref name="placement"/> is the analytics placement of the grant.</summary>
        public IReadOnlyList<ShopPack> Claim(string placement)
        {
            var granted = new List<ShopPack>();
            foreach (ItemView item in new List<ItemView>(_inventory.All()))   // a copy: claiming takes items out
            {
                ShopPack pack = ShopCatalog.FromPackItem(item.Item.Value);
                if (pack == null) continue;   // not a pack item (or a pack no longer sold): left alone
                var keys = new List<string>();
                for (int unit = 0; unit < Math.Max(1, item.Count); unit++)
                {
                    string key = item.InstanceId + "#" + unit;
                    keys.Add(key);
                    bool fresh = !_progress.PackItemClaimed(key);
                    if (!_progress.ClaimPackItem(pack, key, _clock.UtcNow, placement))
                    {
                        _log.Error($"[PurchaseInbox] {pack.Id} paid but the save failed — kept for the next claim.");
                        return granted;
                    }
                    if (fresh) granted.Add(pack);
                }
                if (!_inventory.TryRemove(item.InstanceId, item.Count, GrantSource.Iap))
                {
                    _log.Warn($"[PurchaseInbox] {pack.Id} granted but its item {item.InstanceId} stayed; its claim key keeps it from granting again.");
                    continue;
                }
                foreach (string key in keys) _progress.ForgetPackClaim(key);   // item and keys share one save envelope
                _log.Info($"[PurchaseInbox] {pack.Id} granted ({placement}).");
            }
            return granted;
        }

        public AppLifecyclePhase Phase => AppLifecyclePhase.PresentationFlush;

        public void OnPause(bool paused)
        {
            if (!paused) SafeClaim();   // an order approved or paid while the app was away
        }

        public void OnFocus(bool focused) { }

        public void OnQuit() { }

        private void SafeClaim()
        {
            try { Claim(TrackingNames.IapRedelivered); }
            catch (Exception e) { _log.Warn("[PurchaseInbox] claim failed: " + e.Message); }
        }
    }
}
