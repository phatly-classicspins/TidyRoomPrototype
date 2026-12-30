using System;
using System.Collections.Generic;

namespace Game.Application
{
    /// <summary>Store sections, top to bottom (features/shop.md §2).</summary>
    public enum ShopSection { RemoveAds, Limited, Special, Gold }

    /// <summary>The corner tag on a pack card (GDD 6.1).</summary>
    public enum ShopTag { None, Hot, Off, BestValue }

    /// <summary>
    /// One IAP pack (features/shop.md §1). <see cref="Id"/> is the store product id without the <c>bunny.tidy.</c> prefix and is
    /// also the framework catalog id (<c>Resources/Config/products.json</c>). QA IAP-01: every reward rides the store's grants, which
    /// the IAP module applies for every paid order (also a late one): the coins as a coin grant, <c>remove_ads</c> as an entitlement,
    /// and unlimited lives / the one-time record as one <see cref="PackItem"/> that <see cref="PurchaseInbox"/> turns
    /// into the pack (<see cref="LevelProgressService.ClaimPackItem"/>).
    /// </summary>
    public sealed record ShopPack(string Id, ShopSection Section, long Coins, int UnlimitedLivesHours,
        bool RemoveAds, bool OneTime, decimal PriceUsd, ShopTag Tag, int Boosters = 0)
    {
        /// <summary>The inventory item the store grants for this pack ("pack.&lt;id&gt;"), or null when the coins (and entitlement)
        /// are all of it.</summary>
        public string PackItem => UnlimitedLivesHours > 0 || OneTime ? ShopCatalog.PackItemPrefix + Id : null;
        /// <summary>The platform store product id; Android uses lowercase, iOS preserves the shipped spelling.</summary>
        public string StoreId => PlatformProductCatalog.StoreId(ShopCatalog.StorePrefix + Id, ShopCatalog.AndroidStore);
    }

    /// <summary>The catalog of GDD 6.1 in Store order (features/shop.md §1). Data, not UI: the Store lists what
    /// <see cref="LevelProgressService.ShopPacks"/> says is on sale now.</summary>
    public static class ShopCatalog
    {
        public const string StorePrefix = "bunny.tidy.";
        public const string PackItemPrefix = "pack.";
#if UNITY_ANDROID
        public const bool AndroidStore = true;
#else
        public const bool AndroidStore = false;
#endif
        public const string RemoveAdsId = "remove_ads", StarterId = "starter_pack";

        public static readonly IReadOnlyList<ShopPack> All = new[]
        {
            // designer GDD 6.1: Boosters is how many of each booster (Hint, Magnet, Extra Basket) the pack gives
            new ShopPack(RemoveAdsId,    ShopSection.RemoveAds, 1500, 0, true,  true,  5.99m,  ShopTag.Hot,  Boosters: 1),
            new ShopPack(StarterId,      ShopSection.Limited, 2500, 2, false, true,  1.99m,  ShopTag.Off,  Boosters: 2),
            new ShopPack("pack_small",   ShopSection.Special, 2500, 1, false, false, 4.99m,  ShopTag.None, Boosters: 2),
            new ShopPack("pack_medium",  ShopSection.Special, 10000, 2, false, false, 9.99m,  ShopTag.None, Boosters: 5),
            new ShopPack("pack_ultra",   ShopSection.Special, 25000, 6, false, false, 24.99m, ShopTag.None, Boosters: 10),
            new ShopPack("coins_1k",     ShopSection.Gold, 1000, 0, false, false, 1.99m,  ShopTag.None),
            new ShopPack("coins_5k",     ShopSection.Gold, 5000, 0, false, false, 4.99m,  ShopTag.None),
            new ShopPack("coins_10k",    ShopSection.Gold, 10000, 0, false, false, 8.99m,  ShopTag.None),
            new ShopPack("coins_25k",    ShopSection.Gold, 25000, 0, false, false, 19.99m, ShopTag.None),
            new ShopPack("coins_50k",    ShopSection.Gold, 50000, 0, false, false, 34.99m, ShopTag.None),
            new ShopPack("coins_100k",   ShopSection.Gold, 100000, 0, false, false, 69.99m, ShopTag.BestValue),
        };

        /// <summary>The pack a store item stands for ("pack.&lt;id&gt;"), or null.</summary>
        public static ShopPack FromPackItem(string item)
        {
            if (item == null || !item.StartsWith(PackItemPrefix, StringComparison.Ordinal)) return null;
            var pack = Find(item.Substring(PackItemPrefix.Length));
            return pack != null && pack.PackItem == item ? pack : null;
        }

        public static ShopPack Find(string id)
        {
            foreach (var p in All) if (p.Id == id) return p;
            return null;
        }

        /// <summary>The fallback price label until the store reports a localized one ("$5.99").</summary>
        public static string FallbackPrice(ShopPack pack) => "$" + pack.PriceUsd.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
    }
}
