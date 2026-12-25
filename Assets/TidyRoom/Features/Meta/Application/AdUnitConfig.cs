using System.Collections.Generic;
using ClassicSpins.PrototypeFramework.Application;
using ClassicSpins.PrototypeFramework.Domain;
using Game.Gen;

namespace Game.Application
{
    /// <summary>
    /// D-115: what the pf-ads-max module reads — one MAX ad unit per format and platform
    /// (<c>ads.max.&lt;android|ios&gt;.&lt;rewarded|interstitial|banner&gt;.unitId</c>, the module's format defaults: every
    /// rewarded placement shares the RV unit, as Money Sort) and the rewarded flag (<c>ads.&lt;placement&gt;.rewarded</c> = 1;
    /// absent ⇒ interstitial). Bundled with the build, never remote: the module's build preflight counts a remote-only
    /// unit id as missing, so these keys stay out of <see cref="EconomyConfig"/> and the Firebase template.
    /// </summary>
    public static class AdUnitConfig
    {
        // Bunny Tidy's own MAX ad units (tech doc P16 ▸ Configuration ▸ MAX SDK) — never another game's units.
        private const string AndroidRewarded = "8088e1477135f907", AndroidInter = "7f8e1355d9da67c4", AndroidBanner = "24ba969b681eac7a";
        private const string IosRewarded = "30739e9c4fb9b469", IosInter = "fc611f519526d482", IosBanner = "c330c4eaa0bf6bdf";
        // 0 = pf-ads-max's build preflight fails on a missing unit id; 1 waives it (a warning only). Every unit id above is real.
        private const int AllowMissingUnitIds = 0;
        // Bunny Tidy's Adjust app token (tech doc P16). The doc has the iOS app only: Android stays empty until it has its own, so
        // Android installs never count in the iOS app.
#if UNITY_ANDROID
        private const string AdjustAppToken = "";
#else
        private const string AdjustAppToken = "1dsnlgfs0r5s";
#endif
        // Sandbox while the Adjust module is off and its event tokens are missing; set "production" for the release build.
        private const string AdjustEnvironment = "sandbox";
        // D-124 (Chipsaway feedback 5): MAX pauses Unity while a fullscreen ad is up (iOS UnityPause in didDisplayAd, Android
        // onPause), so the module's display signal is only delivered after the ad closes — by then its realtime display timeout
        // (default 10 s) has expired and a watched rewarded ad reads Failed ("No ads available", no reward). Until pf-ads-max
        // stops counting while the app is paused, the timeout must outlast any ad. A show that fails still ends at once on
        // MAX's DisplayFailed callback.
        private const int DisplayTimeoutSeconds = 600;
        // 0 = pf-ads-max opens no input-lock window while MAX initializes, not even on the first launch. With the placeholder
        // SDK key the init fails slowly and testers could not tap Home for seconds (P12 build 7). MAX's consent flow is native
        // and covers the screen itself. The real SDK key is in now (tech doc P12): consider 1 again once a device build confirms
        // MAX inits fast.
        private const int MaxInitWindow = 0;

        /// <summary>Every rewarded placement; the rest are interstitial or banner.</summary>
        public static readonly AdPlacement[] Rewarded =
        {
            AdPlacements.RewardedRevive, AdPlacements.RewardedUnlockBox, AdPlacements.RewardedWinDouble, AdPlacements.RewardedTraySlot, AdPlacements.RewardedFillBox, AdPlacements.RewardedBooster,
            AdPlacements.RewardedLife, AdPlacements.RewardedSkipLevel, AdPlacements.RewardedGoldBrick,
        };

        /// <summary>Format-default unit-id key → unit id, for both platforms.</summary>
        public static Dictionary<string, string> UnitIds() => new Dictionary<string, string>
        {
            ["ads.max.android.rewarded.unitId"] = AndroidRewarded,
            ["ads.max.android.interstitial.unitId"] = AndroidInter,
            ["ads.max.android.banner.unitId"] = AndroidBanner,
            ["ads.max.ios.rewarded.unitId"] = IosRewarded,
            ["ads.max.ios.interstitial.unitId"] = IosInter,
            ["ads.max.ios.banner.unitId"] = IosBanner,
        };

        /// <summary>The single bundled <see cref="ConfigDefaults"/>: the economy keys, the ad unit keys, the Adjust app token and event tokens.
        /// <paramref name="editorPlay"/> (play mode in the Editor) adds placeholder units behind the empty ones: MAX shows its own test
        /// ads there and takes any id, so every ad flow can be played before the MAX app exists. Builds and the build preflight never
        /// see them.</summary>
        public static ConfigDefaults With(ConfigDefaults economy, bool editorPlay = false)
        {
            var all = new Dictionary<string, object>();
            foreach (var kv in economy.Values) all[kv.Key] = kv.Value;
            foreach (var kv in UnitIds()) all[kv.Key] = kv.Value;
            if (editorPlay)
                foreach (var format in new[] { "rewarded", "interstitial", "banner" }) all["ads.max." + format + ".unitId"] = "editor-" + format;
            foreach (var p in Rewarded) all["ads." + p.Value + ".rewarded"] = 1;
            all["ads.max.allowMissingUnitIds"] = AllowMissingUnitIds;
            all["ads.max.displayTimeoutSeconds"] = DisplayTimeoutSeconds;
            all["ads.max.initWindow"] = MaxInitWindow;
            all["analytics.adjust.appToken"] = AdjustAppToken;
            all["analytics.adjust.environment"] = AdjustEnvironment;
            foreach (var kv in AdjustEvents.Tokens) all[AdjustEvents.TokenKey(kv.Key)] = kv.Value;
            return new ConfigDefaults(all);
        }
    }
}
