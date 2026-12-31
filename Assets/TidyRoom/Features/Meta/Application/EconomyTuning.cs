using System;
using Game.Domain;

namespace Game.Application
{
    /// <summary>Squad Sort GDD §2.2: the level end by level — the "Excellent!" beat alone, then the Level Complete popup with
    /// Next Level only, or with Next Level and the rewarded Bonus.</summary>
    public enum WinScreen { ExcellentOnly, NextOnly, NextAndBonus }

    /// <summary>The three boosters, in the bar's order on screen (designer GDD 1.5): Hint circles where to look, Magnet pulls up
    /// to three items into one open box, Extra Basket opens a fourth box place for the rest of the level.</summary>
    public enum Booster { Hint, Magnet, ExtraBasket }

    /// <summary>
    /// The tunables of the Tidy Room GDD §7: coins (start grant, win reward by level label, revive price), lives, offers and
    /// interstitial pacing. The composition point may fill these from <c>IGameConfig</c>, so a balance change is a config
    /// change, never a code change (G20).
    /// </summary>
    public sealed class EconomyTuning
    {
        public int StartCoins = 100;            // GDD v2.0 §7, D-031
        public int WinReward = 20, WinRewardHard = 60, WinRewardSuperHard = 100;   // GDD §7.2, by the level's label
        public int WinAdMultiplier = 2;         // the bonus multiplier when no needle decides it (the win bonus is the needle's, D-076)
        // D-076 (CR-013 H4, Money Sort level complete bonus wheel): the needle's segments left to right, its swing, and the pause
        // between stopping it and the rewarded ad
        public string WinBonusMultipliers = "2,3,5,3,2";   // level_win_ad_multipliers; read through WinBonusSegments()
        public double WinBonusArcDegrees = 84;
        public double WinBonusSwingsPerSecond = 0.8;
        public double WinBonusAdDelaySeconds = 1;
        public int WinBonusMaxAdsPerDay = 10;   // level_win_ad_max_per_day — Squad Sort GDD §1.3: past it the gauge and Bonus button hide
        // Squad Sort GDD §2.2 "FTUE Level win logic": below WinScreenFromLevel only the "Excellent!" beat (the coins land quietly);
        // from it the Level Complete popup with Next Level; from WinBonusFromLevel also the ×WinAdMultiplier Bonus reward
        public int WinScreenFromLevel = 6, WinBonusFromLevel = 6;
        // Revive (designer GDD 1.3): 900 coins each time (cost growth ×1.00, so no step), or one rewarded ad per attempt; it clears
        // two types of items from the tray (LevelState.ReviveTypes)
        public int RevivePrice = 900;           // revive_base_cost: the first revive of an attempt …
        public int RevivePriceStep = 0;         // … this much more after each revive, an ad one too …
        public int RevivePriceMaxSteps = 2;     // … and no further after this many steps
        public int ReviveMaxAdsPerAttempt = 1;  // revive_max_ads_per_attempt: then the ad button hides
        public double HintIdleSeconds = 10;     // unused since the Hint booster (2026-12-21): no hint comes by itself any more
        // boosters (designer GDD 1.5, 2.5, 5): the level each unlocks at and the gift then; 3 for coins or 1 for a rewarded ad
        public int HintUnlockLevel = 3, MagnetUnlockLevel = 6, ExtraBasketUnlockLevel = 9;
        public int BoosterUnlockGift = 3;
        public int HintCoinPrice = 900, MagnetCoinPrice = 1200, ExtraBasketCoinPrice = 1500;
        public int BoosterCoinAmount = 3, BoosterAdAmount = 1;
        public double HintBoosterSeconds = 30;   // the circle stays this long unless an item inside it is taken
        public int LevelLoopLastLevel = 40, LevelLoopStartLevel = 21;   // past the last level the second half comes round again
        // E lives (GDD v2.0 §4.3, §7 lives.max / lives.refill_minutes)
        public int LivesMax = 5;
        public int LivesRefillMinutes = 20;
        // D-062 (CR-013 H2, GDD "Refill lives"): Out of Lives refills with coins or with an ad
        public int LivesRefillCoinCost = 900;
        public int LivesRefillCoinAmount = 5;
        public int LivesRefillAdAmount = 1;
        // D-063 (Online game, Money Sort): offline players without Remove Ads are held by the No Internet popup; checked this often
        public bool RequireInternet = true;
        public int InternetCheckSeconds = 3;
        // D-064 Skip Level (CR-013 #17): offered from the 3rd loss in a row on a level; unlock level and coin price are placeholders (GDD TBD)
        public int SkipLevelUnlockLevel = 5;
        public int SkipLevelFailCount = 3;
        public int SkipLevelMaxPerDay = 3;
        // Retry with Booster (designer GDD 7.4): restarting with no Extra Basket offers one free for a rewarded ad, 3 a day, not on
        // the first 3 levels (and only once the Extra Basket is unlocked)
        public int RetryBoosterMaxPerDay = 3;   // retry_booster_max_per_day
        public int RetryBoosterFromLevel = 4;   // retry_booster_from_level
        public int SkipLevelCoinCost = 900;
        // designer GDD 7.5 Collection Event and 7.6 Leaderboard (lists: ConfigLists; a malformed one falls back to these)
        public int EventUnlockLevel = 18;   // collection_event_unlock_level
        public int EventDurationHours = 72;   // collection_event_duration_hours
        public int EventCooldownHours = 24;   // collection_event_cooldown_hours
        public string EventFirstSet = "easy";   // collection_event_first_set
        public int EventSetThreshold = 50;   // collection_event_set_threshold
        public int EventStreakMax = 5;   // collection_event_streak_max
        public string EventColorsEasy = "Y,R,B,P,B,R,Y,B,R,P,R,B,Y,P,R,Y,B,P,Y,P";   // collection_event_colors_easy
        public string EventColorsMedium = "R,Y,P,R,P,B,P,Y,P,Y,B,R,P,B,Y,B,Y,R,B,R";   // collection_event_colors_medium
        public string EventColorsHard = "B,P,Y,B,R,Y,B,R,B,R,Y,P,R,Y,P,R,P,Y,P,B";   // collection_event_colors_hard
        public string EventMilestonesEasy = "5,10,10,15,20,20,25,25,30,30,35,40,40,45,45,50,55,55,60,60";   // collection_event_milestones_easy
        public string EventMilestonesMedium = "10,15,20,25,30,40,45,50,50,55,65,70,70,75,80,85,90,90,90,95";   // collection_event_milestones_medium
        public string EventMilestonesHard = "15,25,30,40,50,60,70,75,80,85,100,105,110,115,120,140,145,150,150,155";   // collection_event_milestones_hard
        public int BoardUnlockLevel = 10;   // leaderboard_unlock_level
        public int BoardRoundDays = 7;   // leaderboard_round_days
        public int BoardStreakMax = 5;   // leaderboard_streak_max
        public string BoardBotGroups = "3,7,10,15,10,4";   // leaderboard_bot_groups
        public string BoardBotDailyPoints = "8000-12000,4000-8000,1500-4000,400-1500,50-200,0";   // leaderboard_bot_daily_points
        public int BoardBotUpdatesPerDay = 6;   // leaderboard_bot_updates_per_day
        public string BoardBotUpdateShare = "0.5-1.5";   // leaderboard_bot_update_share
        public string BoardBotHourWeights = "1,0.5,0.3,0.3,0.3,0.5,1,2,2.5,2,1.5,1.5,2.5,2,1.5,1.5,1.5,2,2.5,3,3.5,3.5,3,2";   // leaderboard_bot_hour_weights
        public string BoardRewardCoins = "1500,1000,600,300,150,50";   // leaderboard_reward_coins
        public string BoardRewardBoosters = "5,3,1";   // leaderboard_reward_boosters
        // D-067 Shop (features/shop.md §8): the Starter Pack window and the Remove Ads popup unlock
        public int StarterPackUnlockLevel = 12;
        public int StarterPackDurationHours = 72;
        public int RemoveAdsUnlockLevel = 15;
        // Limited Time Reward / Gold Brick Package! (designer GDD 7.3): 200 coins + 1 booster (an Extra Basket, chosen 2026-12-21)
        // for a rewarded ad, from level 10, claimable for 10 minutes once shown, then a 4-hour cooldown
        public int GoldBrickUnlockLevel = 10;
        public int GoldBrickCoins = 200;
        public int GoldBrickExtraBaskets = 1;
        public int GoldBrickActiveMinutes = 10;
        public int GoldBrickCooldownHours = 4;
        // F legal links (features/ftue.md v2, D-042): placeholders — replace before release
        public string TermsUrl = "https://brainbucks.com/terms";
        public string PrivacyUrl = "https://brainbucks.com/privacy";
        // D-115 (P9 tech doc, Inter_level / Inter_break_time): an interstitial after each level-complete screen from level 12,
        // at least 180 s after the previous interstitial (rewarded ads do not restart the wait)
        public int InterstitialFirstLevel = 12;
        public int InterstitialEveryNWins = 1;
        public double InterstitialMinIntervalSeconds = 180;
        // D-061 / D-115 (Banner_level): the bottom banner shows during play from this level on; 0 = never (GameplayBanner).
        public int BannerFirstLevel = 3;
        // D-056 rating prompt (Money Sort flow, com.classicspins.rating): after a win of this level or later, once; 0 = off.
        // Store ids are empty until the store pages exist: then every rating ends on the thank-you without leaving the game.
        public int RatingPromptLevel = 15;
        public int RatingStoreMinStars = 4;
        public string RatingIosAppId = "";   // App Store id of Tidy Room: empty until the game has one
        public string RatingAndroidPackage = "";   // empty = the build's own application identifier
        public string RatingFeedbackUrl = "https://brainbucks.com/contact";   // 1..(StoreMinStars-1) stars open this page
        public int LevelCount = 40;             // fallback only: the shipped catalog's count wins when the caller knows it

        /// <summary>The win's coins by the level's label (GDD §7.2).</summary>
        public int WinRewardFor(LevelDifficulty difficulty) =>
            difficulty == LevelDifficulty.SuperHard ? WinRewardSuperHard : difficulty == LevelDifficulty.Hard ? WinRewardHard : WinReward;

        /// <summary>D-076: the needle's multipliers, left to right, from <see cref="WinBonusMultipliers"/> ("2,3,5,3,2"). A value that is not
        /// a whole number ≥ 1 is skipped; nothing usable left ⇒ the one segment <see cref="WinAdMultiplier"/> (a bad remote value never
        /// takes the bonus away).</summary>
        public int[] WinBonusSegments()
        {
            var list = new System.Collections.Generic.List<int>();
            string s = WinBonusMultipliers ?? string.Empty;
            int start = 0;
            for (int i = 0; i <= s.Length; i++)
            {
                if (i < s.Length && s[i] != ',') continue;
                if (int.TryParse(s.Substring(start, i - start).Trim(), System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture, out int m) && m >= 1)
                    list.Add(m);
                start = i + 1;
            }
            return list.Count > 0 ? list.ToArray() : new[] { Math.Max(1, WinAdMultiplier) };
        }

        public bool CanLoopLevels(int catalogCount) => catalogCount >= LevelLoopLastLevel
            && LevelLoopStartLevel >= 1 && LevelLoopStartLevel <= LevelLoopLastLevel;

        /// <summary>Keep displayed progress increasing; select a shipped file for the repeated content.</summary>
        public int ContentLevel(int displayedLevel, int catalogCount)
        {
            int level = Math.Max(1, displayedLevel), count = Math.Max(1, catalogCount);
            // Newly shipped levels take precedence over old loop content.
            if (level <= count) return level;
            if (!CanLoopLevels(count)) return count;
            return LevelLoopStartLevel + (level - LevelLoopLastLevel - 1)
                % (LevelLoopLastLevel - LevelLoopStartLevel + 1);
        }

        /// <summary>Coins for the next revive after <paramref name="revives"/> of any kind this attempt (900, 1 900, 2 900, 2 900 …).
        /// Never below 1: a free paid revive is a bug.</summary>
        public long RevivePriceAfter(int revives) =>
            Math.Max(1L, RevivePrice + (long)RevivePriceStep * Math.Min(Math.Max(0, revives), RevivePriceMaxSteps));

        /// <summary>
        /// Pull every value into the range the game can run on, so a bad remote value (0, negative) degrades to the nearest
        /// safe one instead of making revives free or lives impossible (G20). Returns this tuning.
        /// </summary>
        public EconomyTuning Sanitize()
        {
            StartCoins = Math.Max(0, StartCoins);
            WinReward = Math.Max(0, WinReward);
            WinRewardHard = Math.Max(0, WinRewardHard);
            WinRewardSuperHard = Math.Max(0, WinRewardSuperHard);
            WinAdMultiplier = Math.Max(1, WinAdMultiplier);
            WinBonusArcDegrees = double.IsNaN(WinBonusArcDegrees) ? 84 : Math.Max(10, WinBonusArcDegrees);   // the needle caps it at 90
            WinBonusSwingsPerSecond = double.IsNaN(WinBonusSwingsPerSecond) ? 0.8 : Math.Max(0.05, WinBonusSwingsPerSecond);
            WinBonusAdDelaySeconds = double.IsNaN(WinBonusAdDelaySeconds) ? 1 : Math.Max(0, WinBonusAdDelaySeconds);
            RevivePrice = Math.Max(1, RevivePrice);
            RevivePriceStep = Math.Max(0, RevivePriceStep);
            RevivePriceMaxSteps = Math.Max(0, RevivePriceMaxSteps);
            ReviveMaxAdsPerAttempt = Math.Max(0, ReviveMaxAdsPerAttempt);
            HintIdleSeconds = double.IsNaN(HintIdleSeconds) ? 10 : Math.Max(0, HintIdleSeconds);
            WinBonusMaxAdsPerDay = Math.Max(0, WinBonusMaxAdsPerDay);
            LevelLoopLastLevel = Math.Max(1, LevelLoopLastLevel);
            LevelLoopStartLevel = Math.Max(1, LevelLoopStartLevel);
            LivesMax = Math.Max(1, LivesMax);
            LivesRefillMinutes = Math.Max(1, LivesRefillMinutes);
            LivesRefillCoinCost = Math.Max(1, LivesRefillCoinCost);
            LivesRefillCoinAmount = Math.Max(1, LivesRefillCoinAmount);
            LivesRefillAdAmount = Math.Max(1, LivesRefillAdAmount);
            InternetCheckSeconds = Math.Max(1, InternetCheckSeconds);
            SkipLevelUnlockLevel = Math.Max(1, SkipLevelUnlockLevel);
            SkipLevelFailCount = Math.Max(1, SkipLevelFailCount);
            SkipLevelMaxPerDay = Math.Max(0, SkipLevelMaxPerDay);
            RetryBoosterMaxPerDay = Math.Max(0, RetryBoosterMaxPerDay);
            RetryBoosterFromLevel = Math.Max(1, RetryBoosterFromLevel);
            SkipLevelCoinCost = Math.Max(1, SkipLevelCoinCost);
            EventUnlockLevel = Math.Max(1, EventUnlockLevel);
            EventDurationHours = Math.Max(1, EventDurationHours);
            EventCooldownHours = Math.Max(0, EventCooldownHours);
            EventSetThreshold = Math.Max(0, EventSetThreshold);
            EventStreakMax = Math.Max(1, EventStreakMax);
            BoardUnlockLevel = Math.Max(1, BoardUnlockLevel);
            BoardRoundDays = Math.Max(1, BoardRoundDays);
            BoardStreakMax = Math.Max(1, BoardStreakMax);
            BoardBotUpdatesPerDay = Math.Max(1, BoardBotUpdatesPerDay);
            StarterPackUnlockLevel = Math.Max(1, StarterPackUnlockLevel);
            StarterPackDurationHours = Math.Max(1, StarterPackDurationHours);
            RemoveAdsUnlockLevel = Math.Max(1, RemoveAdsUnlockLevel);
            GoldBrickUnlockLevel = Math.Max(1, GoldBrickUnlockLevel);
            GoldBrickCoins = Math.Max(0, GoldBrickCoins);
            GoldBrickExtraBaskets = Math.Max(0, GoldBrickExtraBaskets);
            GoldBrickActiveMinutes = Math.Max(1, GoldBrickActiveMinutes);
            GoldBrickCooldownHours = Math.Max(0, GoldBrickCooldownHours);
            InterstitialEveryNWins = Math.Max(1, InterstitialEveryNWins);
            InterstitialMinIntervalSeconds = Math.Max(0, InterstitialMinIntervalSeconds);
            BannerFirstLevel = Math.Max(0, BannerFirstLevel);
            LevelCount = Math.Max(1, LevelCount);
            HintUnlockLevel = Math.Max(1, HintUnlockLevel);
            MagnetUnlockLevel = Math.Max(1, MagnetUnlockLevel);
            ExtraBasketUnlockLevel = Math.Max(1, ExtraBasketUnlockLevel);
            BoosterUnlockGift = Math.Max(0, BoosterUnlockGift);
            HintCoinPrice = Math.Max(1, HintCoinPrice);
            MagnetCoinPrice = Math.Max(1, MagnetCoinPrice);
            ExtraBasketCoinPrice = Math.Max(1, ExtraBasketCoinPrice);
            BoosterCoinAmount = Math.Max(1, BoosterCoinAmount);
            BoosterAdAmount = Math.Max(1, BoosterAdAmount);
            HintBoosterSeconds = double.IsNaN(HintBoosterSeconds) ? 30 : Math.Max(1, HintBoosterSeconds);
            return this;
        }

        public int UnlockLevel(Booster id) => id == Booster.Hint ? HintUnlockLevel : id == Booster.Magnet ? MagnetUnlockLevel : ExtraBasketUnlockLevel;
        public int CoinPrice(Booster id) => id == Booster.Hint ? HintCoinPrice : id == Booster.Magnet ? MagnetCoinPrice : ExtraBasketCoinPrice;

        /// <summary>Squad Sort GDD §2.2: what the player sees after winning <paramref name="level"/> (the shown level).</summary>
        public WinScreen WinScreenAt(int level) =>
            level < WinScreenFromLevel ? WinScreen.ExcellentOnly : level < WinBonusFromLevel ? WinScreen.NextOnly : WinScreen.NextAndBonus;

    }
}
