using System.Collections.Generic;
using ClassicSpins.PrototypeFramework.Application;
using Game.Gen;

namespace Game.Application
{
    /// <summary>
    /// GDD v2.0 §7, D-043: the balance numbers as remote config. <see cref="EconomyTuning"/>'s field initializers are the
    /// bundled defaults (one source of truth); <see cref="Read"/> fills a tuning from <see cref="IGameConfig"/>, so a
    /// remote override changes the game with no code change (G20). <c>LevelCount</c> stays code — it is the number of
    /// shipped level files, not a balance value.
    /// </summary>
    public static class EconomyConfig
    {
        /// <summary>The single bundled <see cref="ConfigDefaults"/> the SKU registers — every key, typed by its value.</summary>
        public static ConfigDefaults Defaults()
        {
            var t = new EconomyTuning();
            return new ConfigDefaults(new Dictionary<string, object>
            {
                [GameConfigKeys.StartCoins.Value] = t.StartCoins,
                [GameConfigKeys.WinReward.Value] = t.WinReward,
                [GameConfigKeys.WinRewardHard.Value] = t.WinRewardHard,
                [GameConfigKeys.WinRewardSuperHard.Value] = t.WinRewardSuperHard,
                [GameConfigKeys.WinAdMultiplier.Value] = t.WinAdMultiplier,
                [GameConfigKeys.WinBonusMultipliers.Value] = t.WinBonusMultipliers,
                [GameConfigKeys.WinBonusArcDegrees.Value] = t.WinBonusArcDegrees,
                [GameConfigKeys.WinBonusSwingsPerSecond.Value] = t.WinBonusSwingsPerSecond,
                [GameConfigKeys.WinBonusAdDelaySeconds.Value] = t.WinBonusAdDelaySeconds,
                [GameConfigKeys.WinBonusMaxAdsPerDay.Value] = t.WinBonusMaxAdsPerDay,
                [GameConfigKeys.WinScreenFromLevel.Value] = t.WinScreenFromLevel,
                [GameConfigKeys.WinBonusFromLevel.Value] = t.WinBonusFromLevel,
                [GameConfigKeys.HintUnlockLevel.Value] = t.HintUnlockLevel,
                [GameConfigKeys.MagnetUnlockLevel.Value] = t.MagnetUnlockLevel,
                [GameConfigKeys.ExtraBasketUnlockLevel.Value] = t.ExtraBasketUnlockLevel,
                [GameConfigKeys.BoosterUnlockGift.Value] = t.BoosterUnlockGift,
                [GameConfigKeys.HintCoinPrice.Value] = t.HintCoinPrice,
                [GameConfigKeys.MagnetCoinPrice.Value] = t.MagnetCoinPrice,
                [GameConfigKeys.ExtraBasketCoinPrice.Value] = t.ExtraBasketCoinPrice,
                [GameConfigKeys.BoosterCoinAmount.Value] = t.BoosterCoinAmount,
                [GameConfigKeys.BoosterAdAmount.Value] = t.BoosterAdAmount,
                [GameConfigKeys.HintBoosterSeconds.Value] = t.HintBoosterSeconds,
                [GameConfigKeys.RevivePrice.Value] = t.RevivePrice,
                [GameConfigKeys.RevivePriceStep.Value] = t.RevivePriceStep,
                [GameConfigKeys.RevivePriceMaxSteps.Value] = t.RevivePriceMaxSteps,
                [GameConfigKeys.HintIdleSeconds.Value] = t.HintIdleSeconds,
                [GameConfigKeys.LevelLoopLastLevel.Value] = t.LevelLoopLastLevel,
                [GameConfigKeys.LevelLoopStartLevel.Value] = t.LevelLoopStartLevel,
                [GameConfigKeys.LivesMax.Value] = t.LivesMax,
                [GameConfigKeys.LivesRefillMinutes.Value] = t.LivesRefillMinutes,
                [GameConfigKeys.LivesRefillCoinCost.Value] = t.LivesRefillCoinCost,
                [GameConfigKeys.LivesRefillCoinAmount.Value] = t.LivesRefillCoinAmount,
                [GameConfigKeys.LivesRefillAdAmount.Value] = t.LivesRefillAdAmount,
                [GameConfigKeys.RequireInternet.Value] = t.RequireInternet,
                [GameConfigKeys.InternetCheckSeconds.Value] = t.InternetCheckSeconds,
                [GameConfigKeys.SkipLevelUnlockLevel.Value] = t.SkipLevelUnlockLevel,
                [GameConfigKeys.SkipLevelFailCount.Value] = t.SkipLevelFailCount,
                [GameConfigKeys.SkipLevelMaxPerDay.Value] = t.SkipLevelMaxPerDay,
                [GameConfigKeys.SkipLevelCoinCost.Value] = t.SkipLevelCoinCost,
                [GameConfigKeys.StarterPackUnlockLevel.Value] = t.StarterPackUnlockLevel,
                [GameConfigKeys.StarterPackDurationHours.Value] = t.StarterPackDurationHours,
                [GameConfigKeys.RemoveAdsUnlockLevel.Value] = t.RemoveAdsUnlockLevel,
                [GameConfigKeys.GoldBrickUnlockLevel.Value] = t.GoldBrickUnlockLevel,
                [GameConfigKeys.GoldBrickCoins.Value] = t.GoldBrickCoins,
                [GameConfigKeys.GoldBrickActiveMinutes.Value] = t.GoldBrickActiveMinutes,
                [GameConfigKeys.GoldBrickCooldownHours.Value] = t.GoldBrickCooldownHours,
                [GameConfigKeys.TermsUrl.Value] = t.TermsUrl,
                [GameConfigKeys.PrivacyUrl.Value] = t.PrivacyUrl,
                [GameConfigKeys.InterstitialFirstLevel.Value] = t.InterstitialFirstLevel,
                [GameConfigKeys.InterstitialEveryNWins.Value] = t.InterstitialEveryNWins,
                [GameConfigKeys.InterstitialMinIntervalSeconds.Value] = t.InterstitialMinIntervalSeconds,
                [GameConfigKeys.BannerFirstLevel.Value] = t.BannerFirstLevel,
                [GameConfigKeys.RatingPromptLevel.Value] = t.RatingPromptLevel,
                [GameConfigKeys.RatingStoreMinStars.Value] = t.RatingStoreMinStars,
                [GameConfigKeys.RatingIosAppId.Value] = t.RatingIosAppId,
                [GameConfigKeys.RatingAndroidPackage.Value] = t.RatingAndroidPackage,
                [GameConfigKeys.RatingFeedbackUrl.Value] = t.RatingFeedbackUrl,
            });
        }

        /// <summary>A tuning holding the merged config values (bundled default → remote → local A/B), sanitized.</summary>
        public static EconomyTuning Read(IGameConfig config) => new EconomyTuning
        {
            StartCoins = config.Get(GameConfigKeys.StartCoins),
            WinReward = config.Get(GameConfigKeys.WinReward),
            WinRewardHard = config.Get(GameConfigKeys.WinRewardHard),
            WinRewardSuperHard = config.Get(GameConfigKeys.WinRewardSuperHard),
            WinAdMultiplier = config.Get(GameConfigKeys.WinAdMultiplier),
            WinBonusMultipliers = config.Get(GameConfigKeys.WinBonusMultipliers),
            WinBonusArcDegrees = config.Get(GameConfigKeys.WinBonusArcDegrees),
            WinBonusSwingsPerSecond = config.Get(GameConfigKeys.WinBonusSwingsPerSecond),
            WinBonusAdDelaySeconds = config.Get(GameConfigKeys.WinBonusAdDelaySeconds),
            WinBonusMaxAdsPerDay = config.Get(GameConfigKeys.WinBonusMaxAdsPerDay),
            WinScreenFromLevel = config.Get(GameConfigKeys.WinScreenFromLevel),
            WinBonusFromLevel = config.Get(GameConfigKeys.WinBonusFromLevel),
            HintUnlockLevel = config.Get(GameConfigKeys.HintUnlockLevel),
            MagnetUnlockLevel = config.Get(GameConfigKeys.MagnetUnlockLevel),
            ExtraBasketUnlockLevel = config.Get(GameConfigKeys.ExtraBasketUnlockLevel),
            BoosterUnlockGift = config.Get(GameConfigKeys.BoosterUnlockGift),
            HintCoinPrice = config.Get(GameConfigKeys.HintCoinPrice),
            MagnetCoinPrice = config.Get(GameConfigKeys.MagnetCoinPrice),
            ExtraBasketCoinPrice = config.Get(GameConfigKeys.ExtraBasketCoinPrice),
            BoosterCoinAmount = config.Get(GameConfigKeys.BoosterCoinAmount),
            BoosterAdAmount = config.Get(GameConfigKeys.BoosterAdAmount),
            HintBoosterSeconds = config.Get(GameConfigKeys.HintBoosterSeconds),
            RevivePrice = config.Get(GameConfigKeys.RevivePrice),
            RevivePriceStep = config.Get(GameConfigKeys.RevivePriceStep),
            RevivePriceMaxSteps = config.Get(GameConfigKeys.RevivePriceMaxSteps),
            HintIdleSeconds = config.Get(GameConfigKeys.HintIdleSeconds),
            LevelLoopLastLevel = config.Get(GameConfigKeys.LevelLoopLastLevel),
            LevelLoopStartLevel = config.Get(GameConfigKeys.LevelLoopStartLevel),
            LivesMax = config.Get(GameConfigKeys.LivesMax),
            LivesRefillMinutes = config.Get(GameConfigKeys.LivesRefillMinutes),
            LivesRefillCoinCost = config.Get(GameConfigKeys.LivesRefillCoinCost),
            LivesRefillCoinAmount = config.Get(GameConfigKeys.LivesRefillCoinAmount),
            LivesRefillAdAmount = config.Get(GameConfigKeys.LivesRefillAdAmount),
            RequireInternet = config.Get(GameConfigKeys.RequireInternet),
            InternetCheckSeconds = config.Get(GameConfigKeys.InternetCheckSeconds),
            SkipLevelUnlockLevel = config.Get(GameConfigKeys.SkipLevelUnlockLevel),
            SkipLevelFailCount = config.Get(GameConfigKeys.SkipLevelFailCount),
            SkipLevelMaxPerDay = config.Get(GameConfigKeys.SkipLevelMaxPerDay),
            SkipLevelCoinCost = config.Get(GameConfigKeys.SkipLevelCoinCost),
            StarterPackUnlockLevel = config.Get(GameConfigKeys.StarterPackUnlockLevel),
            StarterPackDurationHours = config.Get(GameConfigKeys.StarterPackDurationHours),
            RemoveAdsUnlockLevel = config.Get(GameConfigKeys.RemoveAdsUnlockLevel),
            GoldBrickUnlockLevel = config.Get(GameConfigKeys.GoldBrickUnlockLevel),
            GoldBrickCoins = config.Get(GameConfigKeys.GoldBrickCoins),
            GoldBrickActiveMinutes = config.Get(GameConfigKeys.GoldBrickActiveMinutes),
            GoldBrickCooldownHours = config.Get(GameConfigKeys.GoldBrickCooldownHours),
            TermsUrl = config.Get(GameConfigKeys.TermsUrl),
            PrivacyUrl = config.Get(GameConfigKeys.PrivacyUrl),
            InterstitialFirstLevel = config.Get(GameConfigKeys.InterstitialFirstLevel),
            InterstitialEveryNWins = config.Get(GameConfigKeys.InterstitialEveryNWins),
            InterstitialMinIntervalSeconds = config.Get(GameConfigKeys.InterstitialMinIntervalSeconds),
            BannerFirstLevel = config.Get(GameConfigKeys.BannerFirstLevel),
            RatingPromptLevel = config.Get(GameConfigKeys.RatingPromptLevel),
            RatingStoreMinStars = config.Get(GameConfigKeys.RatingStoreMinStars),
            RatingIosAppId = config.Get(GameConfigKeys.RatingIosAppId),
            RatingAndroidPackage = config.Get(GameConfigKeys.RatingAndroidPackage),
            RatingFeedbackUrl = config.Get(GameConfigKeys.RatingFeedbackUrl),
        }.Sanitize();
    }
}
