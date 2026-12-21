using System;
using System.Collections.Generic;
using ClassicSpins.PrototypeFramework.Application;
using ClassicSpins.PrototypeFramework.Domain;

namespace Game.Application
{
    /// <summary>
    /// The Adjust events of the tracking plan (tech doc "P12 Tracking Events" ▸ Adjust, Nhu 2026-12-14). pf-analytics-adjust sends
    /// an event only when <c>analytics.adjust.token.&lt;wire name&gt;</c> holds its token; <see cref="AdUnitConfig.With"/> bundles them.
    /// </summary>
    public static class AdjustEvents
    {
        public const string PurchaseCompletedName = "purchase_completed";

        /// <summary>Levels whose first reach is an Adjust <c>level_up_N</c> event, once per user.</summary>
        public static readonly int[] LevelUpLevels = { 3, 5, 10, 15, 20, 25, 30, 35, 40 };

        /// <summary>Wire name → Adjust event token (empty until TidyRoom has its own Adjust app: an event without a token is not sent).</summary>
        public static readonly IReadOnlyDictionary<string, string> Tokens = new Dictionary<string, string>
        {
            ["level_up_3"] = "",
            ["level_up_5"] = "",
            ["level_up_10"] = "",
            ["level_up_15"] = "",
            ["level_up_20"] = "",
            ["level_up_25"] = "",
            ["level_up_30"] = "",
            ["level_up_35"] = "",
            ["level_up_40"] = "",
            [PurchaseCompletedName] = "",
        };

        public static string TokenKey(string wireName) => "analytics.adjust.token." + wireName;

        public static bool IsLevelUpLevel(int level) => Array.IndexOf(LevelUpLevels, level) >= 0;
    }

    /// <summary>Analytics fact: the player reached <paramref name="Level"/> for the first time (won level <c>Level - 1</c>, not a
    /// replay). On the wire it is the Adjust <c>level_up_N</c> event; only <see cref="AdjustEvents.LevelUpLevels"/> are sent.</summary>
    public sealed record LevelReached(int Level) : GameEvent
    {
        public override string WireName() => "level_up_" + Level;

        public override void WriteParams(IEventParamWriter w) => w.Write("level", Level);
    }

    /// <summary>Analytics fact: an IAP purchase completed (the Adjust <c>purchase_completed</c> event).</summary>
    public sealed record PurchaseCompleted(string ProductId, double PriceUsd, bool IsTest) : GameEvent
    {
        public override string WireName() => AdjustEvents.PurchaseCompletedName;

        public override void WriteParams(IEventParamWriter w)
        {
            w.Write("product_id", ProductId ?? string.Empty);
            w.Write("price_usd", PriceUsd);
            w.Write("is_test", IsTest);
        }
    }
}
