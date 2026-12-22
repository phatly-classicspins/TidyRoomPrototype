using System;
using System.Collections.Generic;
using ClassicSpins.PrototypeFramework.Application;
using ClassicSpins.PrototypeFramework.Domain;
using Game.Domain;

namespace Game.Application
{
    /// <summary>What happened when a level was started.</summary>
    public readonly struct LevelStartInfo
    {
        public readonly int Level, AttemptNo;
        public LevelStartInfo(int level, int attemptNo) { Level = level; AttemptNo = attemptNo; }
    }

    /// <summary>The outcome of a win, already persisted when returned (G19). <see cref="Reward"/> coins are
    /// already in the wallet.</summary>
    public readonly struct WinInfo
    {
        public readonly bool Saved;
        public readonly int Level, NextLevel, Reward;
        public readonly bool Replay, Final;
        public WinInfo(bool saved, int level, int nextLevel, int reward, bool replay, bool final)
        {
            Saved = saved; Level = level; NextLevel = nextLevel; Reward = reward; Replay = replay; Final = final;
        }
    }

    /// <summary>
    /// Level progression and coins (features/level-progression.md, GDD v2.0 §5, §7; CR-012 C1). Every change is
    /// one transaction: mutate in memory (and the wallet), persist, and on a storage failure restore the previous
    /// state so nothing is shown that was not saved (G18, G19). Coins move only through <see cref="IWalletService"/>.
    /// </summary>
    public sealed class LevelProgressService
    {
        private readonly IProgressStore _store;
        private readonly IWalletService _wallet;
        private readonly EconomyTuning _tuning;
        private readonly IProgressFacts _facts;
        private int _sessionWinStreak;

        /// <summary>Consecutive wins in this app session; never persisted with the player's save.</summary>
        public int SessionWinStreak => _sessionWinStreak;
        /// <summary>Heading/voice for the latest win: Good, Great, Awesome, then Fantastic (capped).</summary>
        public int WinCelebrationTier => Math.Max(0, Math.Min(_sessionWinStreak - 1, 3));

        public LevelProgressService(IProgressStore store, IWalletService wallet, EconomyTuning tuning, IProgressFacts facts)
        {
            _store = store; _wallet = wallet; _tuning = tuning; _facts = facts;
        }

        public int CurrentLevel => _store.Progress.CurrentLevel;
        public int HomeLevel(int catalogCount) => _tuning.CanLoopLevels(catalogCount) ? CurrentLevel : Math.Min(CurrentLevel, catalogCount);
        /// <summary>The shipped content behind the Home button's displayed level, including configured loops.</summary>
        public int HomeContentLevel(int catalogCount) => _tuning.ContentLevel(HomeLevel(catalogCount), catalogCount);
        public bool LevelsLoop(int catalogCount) => _tuning.CanLoopLevels(catalogCount);
        public int HighestCleared => _store.Progress.HighestCleared;
        public long Coins => _wallet.Balance(TidyRoomResources.Coin);

        /// <summary>Grant the starting coins once per install. False if saving failed (rolled back).</summary>
        public bool EnsureStartCoins()
        {
            if (_store.Progress.StartCoinsGranted) return true;
            if (!Transact(p => p.StartCoinsGranted = true, _tuning.StartCoins)) return false;
            _facts.Earned(TrackingNames.Coins, _tuning.StartCoins, TrackingNames.InstallGame);
            return true;
        }

        /// <summary>Count the attempt.</summary>
        public LevelStartInfo BeginLevel(int level)
        {
            Transact(p => p.Attempts++, 0);
            return new LevelStartInfo(level, _store.Progress.Attempts);
        }

        /// <summary>Advance and pay the win reward; persisted before returning (the dialog shows saved values).
        /// <paramref name="levelCount"/> is the shipped catalog's count when the caller knows it (0 = the tuning's fallback),
        /// so Next never points past the last level that exists. Replaying an old level never moves the saved
        /// current level back.</summary>
        public WinInfo CompleteLevel(int level, int levelCount = 0, LevelDifficulty difficulty = LevelDifficulty.Normal) =>
            Complete(level, levelCount, difficulty, skippedAt: null);

        // a win, or a skip (D-064: it counts as done and still pays the win coins, and uses one of today's skips)
        private WinInfo Complete(int level, int levelCount, LevelDifficulty difficulty, DateTimeOffset? skippedAt)
        {
            int last = levelCount > 0 ? levelCount : _tuning.LevelCount;
            bool replay = level <= _store.Progress.HighestCleared;
            bool loops = _tuning.CanLoopLevels(last);
            int next = loops ? Math.Min(level, int.MaxValue - 1) + 1 : Math.Min(level + 1, last);
            int reward = _tuning.WinRewardFor(difficulty);
            bool ok = Transact(m =>
            {
                m.HighestCleared = Math.Max(m.HighestCleared, level);
                m.CurrentLevel = loops ? Math.Max(m.CurrentLevel, next) : Math.Min(Math.Max(m.CurrentLevel, next), last);
                m.Attempts = 0;
                m.WinsSinceInterstitial++;
                ForgetRoom(m);         // the attempt is over
                m.SkipFailCount = 0;   // D-064: a win or a skip ends the losing streak
                if (skippedAt is DateTimeOffset at)
                {
                    int day = Day(at);
                    m.SkipsToday = (m.SkipDay == day ? m.SkipsToday : 0) + 1;
                    m.SkipDay = day;
                }
            }, reward);
            if (ok && skippedAt == null) _sessionWinStreak = Math.Min(_sessionWinStreak + 1, 4);
            if (ok && !replay) _facts.FirstClear(level);   // D-057: only once saved, and never for a replay
            if (ok) _facts.Earned(TrackingNames.Coins, reward, TrackingNames.LevelUpPlacement);
            return new WinInfo(ok, level, ok ? next : level, ok ? reward : 0, replay, !loops && level >= last);
        }

        // ── Skip Level (D-064, features/skip-level.md) ────────────────────────────────────────────────

        /// <summary>An attempt at <paramref name="level"/> ended lost (Retry or Home from the lose dialog): one more in the streak. A loss
        /// on another level starts a new streak. Best effort — a failed save only loses the count.</summary>
        public void RecordLoss(int level) => Transact(p =>
        {
            if (p.SkipFailLevel == level) p.SkipFailCount++;
            else { p.SkipFailLevel = level; p.SkipFailCount = 1; }
        }, 0);

        /// <summary>Skips still allowed today (<c>skip_level_max_per_day</c>, local date).</summary>
        public int SkipsLeft(DateTimeOffset now)
        {
            var p = _store.Progress;
            int used = p.SkipDay == Day(now) ? p.SkipsToday : 0;
            return Math.Max(0, _tuning.SkipLevelMaxPerDay - used);
        }

        /// <summary>Whether the lose dialog now ending an attempt at <paramref name="level"/> offers Skip: this loss is at least the
        /// <c>skip_level_fail_count</c>-th in a row there, the level is unlocked for it, it is not a tutorial level, and a skip is
        /// left today.</summary>
        public bool CanOfferSkip(int level, bool tutorialLevel, DateTimeOffset now)
        {
            if (tutorialLevel || level < _tuning.SkipLevelUnlockLevel || SkipsLeft(now) <= 0) return false;
            var p = _store.Progress;
            int before = p.SkipFailLevel == level ? p.SkipFailCount : 0;
            return before + 1 >= _tuning.SkipLevelFailCount;
        }

        /// <summary>Skip on a fresh retry, after the loss has already been recorded.</summary>
        public bool CanOfferSkipAfterRestart(int level, bool tutorialLevel, DateTimeOffset now) =>
            CanOfferSkip(level, tutorialLevel, now) && _store.Progress.SkipFailLevel == level &&
            _store.Progress.SkipFailCount >= _tuning.SkipLevelFailCount;

        public int SkipLevelCoinCost => _tuning.SkipLevelCoinCost;
        public bool CanAffordSkip => Coins >= _tuning.SkipLevelCoinCost;

        /// <summary>Skip after a completed rewarded ad (G19): the level counts as won.</summary>
        public WinInfo SkipLevel(int level, int levelCount, DateTimeOffset now, LevelDifficulty difficulty = LevelDifficulty.Normal) =>
            Complete(level, levelCount, difficulty, now);

        /// <summary>Skip for <c>skip_level_coin_cost</c> coins: pay, then count the level as won — false, and nothing spent or saved, when
        /// short or when saving failed (G18).</summary>
        public bool TrySkipWithCoins(int level, int levelCount, DateTimeOffset now, out WinInfo win,
            LevelDifficulty difficulty = LevelDifficulty.Normal)
        {
            win = default;
            long price = _tuning.SkipLevelCoinCost;
            if (!_wallet.TrySpend(TidyRoomResources.Coin, price, GrantSource.Reward)) return false;
            win = Complete(level, levelCount, difficulty, now);
            if (!win.Saved)
            {
                _wallet.Grant(TidyRoomResources.Coin, price, GrantSource.Compensation);
                return false;
            }
            _facts.Spent(TrackingNames.Coins, price, TrackingNames.SkipLevelPlacement);
            return true;
        }

        // ── Retry with Booster (designer GDD 7.4) ───────────────────────────────────────────────────────

        /// <summary>Ads still allowed today for Retry with Booster (<c>retry_booster_max_per_day</c>, local date).</summary>
        public int RetryBoostersLeft(DateTimeOffset now)
        {
            var p = _store.Progress;
            int used = p.RetryBoosterDay == Day(now) ? p.RetryBoostersToday : 0;
            return Math.Max(0, _tuning.RetryBoosterMaxPerDay - used);
        }

        /// <summary>Whether restarting <paramref name="level"/> offers a free Extra Basket for an ad: the Extra Basket is unlocked, none
        /// is owned, it is not one of the first levels and today's ads are not used up.</summary>
        public bool CanOfferRetryBooster(int level, DateTimeOffset now) =>
            level >= _tuning.RetryBoosterFromLevel && IsUnlocked(Booster.ExtraBasket) && Boosters(Booster.ExtraBasket) <= 0
            && RetryBoostersLeft(now) > 0;

        /// <summary>The ad was watched: the next attempt at <paramref name="level"/> holds one free Extra Basket (not in the inventory,
        /// lost if unused) and today's count goes up. False — nothing given — if saving failed.</summary>
        public bool GrantRetryBooster(int level, DateTimeOffset now)
        {
            int day = Day(now);
            if (!Transact(p =>
                {
                    p.RetryBoostersToday = (p.RetryBoosterDay == day ? p.RetryBoostersToday : 0) + 1;
                    p.RetryBoosterDay = day;
                    p.FreeExtraBasketLevel = level;
                }, 0)) return false;
            _facts.Earned(TrackingNames.Booster(Booster.ExtraBasket), 1, TrackingNames.RetryBooster);
            return true;
        }

        /// <summary>The current attempt at <paramref name="level"/> still holds its free Extra Basket.</summary>
        public bool HasFreeExtraBasket(int level) => level > 0 && _store.Progress.FreeExtraBasketLevel == level;

        /// <summary>Use the free Extra Basket instead of one from the inventory. False if there is none or saving failed.</summary>
        public bool UseFreeExtraBasket(int level) =>
            HasFreeExtraBasket(level) && Transact(p => p.FreeExtraBasketLevel = 0, 0);

        /// <summary>The attempt was left (restart or Home): an unused free Extra Basket is lost.</summary>
        public void DropFreeExtraBasket()
        {
            if (_store.Progress.FreeExtraBasketLevel != 0) Transact(p => p.FreeExtraBasketLevel = 0, 0);
        }

        // the player's calendar day (a new day gives the daily skips back)
        private static int Day(DateTimeOffset now)
        {
            var local = now.ToLocalTime();
            return local.Year * 10000 + local.Month * 100 + local.Day;
        }

        /// <summary>The win bonus after a completed rewarded ad: the extra (N − 1) × reward, N = the multiplier the needle stopped on
        /// (D-076), or <see cref="EconomyTuning.WinAdMultiplier"/> when none is given. False if saving failed.</summary>
        public bool GrantWinBonus(int reward, int multiplier = 0, DateTimeOffset now = default)
        {
            int n = multiplier >= 1 ? multiplier : _tuning.WinAdMultiplier;
            long extra = (long)Math.Max(0, reward) * Math.Max(0, n - 1);
            int day = Day(now);
            if (!Transact(p =>
            {
                p.WinBonusesToday = (p.WinBonusDay == day ? p.WinBonusesToday : 0) + 1;
                p.WinBonusDay = day;
            }, extra)) return false;
            _facts.Earned(TrackingNames.Coins, extra, TrackingNames.FreeCoins);
            return true;
        }

        /// <summary>Win bonus ads still allowed today (<c>level_win_ad_max_per_day</c>, local date, Squad Sort GDD §1.3). At 0 the
        /// win screen hides the gauge and the Bonus button.</summary>
        public int WinBonusesLeft(DateTimeOffset now)
        {
            var p = _store.Progress;
            int used = p.WinBonusDay == Day(now) ? p.WinBonusesToday : 0;
            return Math.Max(0, _tuning.WinBonusMaxAdsPerDay - used);
        }

        /// <summary>Spend coins on <paramref name="placement"/> (D-061, e.g. <see cref="TrackingNames.Revive"/>). False — and
        /// nothing spent — if the balance is short or saving failed.</summary>
        public bool TrySpendCoins(long amount, string placement)
        {
            if (amount <= 0) return true;
            if (!_wallet.TrySpend(TidyRoomResources.Coin, amount, GrantSource.Reward)) return false;
            try { _store.Save(); _facts.Spent(TrackingNames.Coins, amount, placement); return true; }
            catch (Exception)
            {
                _wallet.Grant(TidyRoomResources.Coin, amount, GrantSource.Compensation);
                return false;
            }
        }


        // ── lives (CR-012 E, features/lives.md) ───────────────────────────────────────────────────────
        // GDD §1.3 / Money Sort (Phat, 04-11-2026): a life goes only when the player confirms leaving an attempt — restart after a
        // loss, restart by hand, or Home. Starting, winning, reviving, skipping and a killed app cost nothing. `now` comes from the
        // caller's IClock.

        /// <summary>Lives right now, after any refill since the last look (persisted when it changed). D-067: the maximum while
        /// unlimited lives run, so nothing asks for one.</summary>
        public int Lives(DateTimeOffset now)
        {
            RefreshLives(now);
            return UnlimitedLivesLeft(now) > TimeSpan.Zero ? Math.Max(_tuning.LivesMax, _store.Progress.Lives) : _store.Progress.Lives;
        }

        /// <summary>D-067 (features/shop.md §5): time left on unlimited lives from IAP packs; zero when none.</summary>
        public TimeSpan UnlimitedLivesLeft(DateTimeOffset now) =>
            TimeSpan.FromSeconds(Math.Max(0, _store.Progress.UnlimitedLivesUntilUtc - now.ToUnixTimeSeconds()));

        /// <summary>Time until the next life; zero when full.</summary>
        public TimeSpan NextLifeIn(DateTimeOffset now)
        {
            RefreshLives(now);
            var p = _store.Progress;
            if (p.Lives >= _tuning.LivesMax || p.LivesRefillFromUtc == 0) return TimeSpan.Zero;
            long left = p.LivesRefillFromUtc + RefillSeconds - now.ToUnixTimeSeconds();
            return TimeSpan.FromSeconds(Math.Max(0, left));
        }

        /// <summary>Take the life that leaving an attempt costs. False — nothing taken — when there is none or saving failed.
        /// D-067: free while unlimited lives run.</summary>
        public bool TrySpendLife(DateTimeOffset now)
        {
            if (UnlimitedLivesLeft(now) > TimeSpan.Zero) return true;
            if (Lives(now) <= 0) return false;
            long t = now.ToUnixTimeSeconds();
            bool spent = Transact(p =>
            {
                p.Lives--;
                if (p.LivesRefillFromUtc == 0) p.LivesRefillFromUtc = t;   // was full: the next one starts counting now
            }, 0);
            if (spent) _sessionWinStreak = 0;
            return spent;
        }

        /// <summary>The rewarded ad on Out of Lives (G19: only after the ad reported completion): <see cref="EconomyTuning.LivesRefillAdAmount"/>.</summary>
        public bool GrantLifeFromAd(DateTimeOffset now)
        {
            int before = Lives(now);
            if (!GainLife(now, _tuning.LivesRefillAdAmount)) return false;
            _facts.Earned(TrackingNames.Lives, _store.Progress.Lives - before, TrackingNames.OutOfLivesRv);   // what the save received (capped)
            return true;
        }

        /// <summary>D-062: the coin refill on Out of Lives — <see cref="EconomyTuning.LivesRefillCoinCost"/> coins for
        /// <see cref="EconomyTuning.LivesRefillCoinAmount"/> lives (never above the maximum), as one transaction: false — no coins
        /// spent, no life given — if the balance is short or saving failed (G18).</summary>
        public bool TryRefillLivesWithCoins(DateTimeOffset now)
        {
            int before = Lives(now);
            long price = _tuning.LivesRefillCoinCost;
            if (!_wallet.TrySpend(TidyRoomResources.Coin, price, GrantSource.Reward)) return false;
            var snapshot = _store.Progress.Clone();
            try
            {
                AddLives(_store.Progress, _tuning.LivesRefillCoinAmount);
                _store.Save();
            }
            catch (Exception)
            {
                _store.Progress.CopyFrom(snapshot);
                _wallet.Grant(TidyRoomResources.Coin, price, GrantSource.Compensation);
                return false;
            }
            _facts.Spent(TrackingNames.Coins, price, TrackingNames.OutOfLivesRefill);
            _facts.Earned(TrackingNames.Lives, _store.Progress.Lives - before, TrackingNames.OutOfLivesCoins);
            return true;
        }

        /// <summary>D-062: what the coin refill costs, and whether the wallet covers it now.</summary>
        public int LivesRefillCoinCost => _tuning.LivesRefillCoinCost;
        public bool CanAffordLivesRefill => Coins >= _tuning.LivesRefillCoinCost;

        private bool GainLife(DateTimeOffset now, int amount = 1)
        {
            RefreshLives(now);
            return Transact(p => AddLives(p, amount), 0);
        }

        private void AddLives(ProgressModel p, int amount)
        {
            p.Lives = Math.Min(_tuning.LivesMax, p.Lives + Math.Max(0, amount));
            if (p.Lives >= _tuning.LivesMax) p.LivesRefillFromUtc = 0;   // full: the clock stops
        }

        private long RefillSeconds => Math.Max(1, _tuning.LivesRefillMinutes) * 60L;

        // whole periods since the mark become lives; the mark moves by what was counted. A clock that went back before the
        // mark restarts it at now without adding anything (GDD v2.0 §10).
        private void RefreshLives(DateTimeOffset now)
        {
            var p = _store.Progress;
            int lives = p.Lives; long mark = p.LivesRefillFromUtc, t = now.ToUnixTimeSeconds();
            if (lives >= _tuning.LivesMax) { lives = _tuning.LivesMax; mark = 0; }
            else if (mark == 0 || t < mark) mark = t;
            else
            {
                long gained = (t - mark) / RefillSeconds;
                if (gained > 0)
                {
                    lives = (int)Math.Min(_tuning.LivesMax, lives + gained);
                    mark = lives >= _tuning.LivesMax ? 0 : mark + gained * RefillSeconds;
                }
            }
            if (lives != p.Lives || mark != p.LivesRefillFromUtc)
                Transact(m => { m.Lives = lives; m.LivesRefillFromUtc = mark; }, 0);   // a failed save keeps the old values; next look tries again
        }


        // ── shop (D-067, features/shop.md) ────────────────────────────────────────────────────────────

        /// <summary>The packs on sale now, in Store order: a one-time pack goes once bought; the Starter Pack shows only inside
        /// its window (§3). <paramref name="removeAdsOwned"/> comes from the entitlement (a restore can set it without a save).</summary>
        public IReadOnlyList<ShopPack> ShopPacks(DateTimeOffset now, bool removeAdsOwned)
        {
            var list = new List<ShopPack>();
            foreach (var pack in ShopCatalog.All)
            {
                if (pack.OneTime && _store.Progress.PacksBought.Contains(pack.Id)) continue;
                if (pack.RemoveAds && removeAdsOwned) continue;
                if (pack.Id == ShopCatalog.StarterId && StarterOfferLeft(now) <= TimeSpan.Zero) continue;
                list.Add(pack);
            }
            return list;
        }

        /// <summary>Time left in the Starter Pack window; zero when not open, over, or bought.</summary>
        public TimeSpan StarterOfferLeft(DateTimeOffset now)
        {
            var p = _store.Progress;
            if (p.StarterOfferFromUtc == 0 || p.PacksBought.Contains(ShopCatalog.StarterId)) return TimeSpan.Zero;
            long end = p.StarterOfferFromUtc + _tuning.StarterPackDurationHours * 3600L;
            return TimeSpan.FromSeconds(Math.Max(0, end - now.ToUnixTimeSeconds()));
        }

        /// <summary>Grant a bought pack (§2 "Mua thành công"): unlimited lives (added to any time left, §5), its boosters (designer
        /// GDD 6.1; a one-time pack's only the first time), and record a one-time pack — as one transaction, saved before the Rewards! popup shows. False — nothing granted — if
        /// saving failed. QA IAP-01: the pack's <b>coins</b> (and the <c>remove_ads</c> entitlement) are the store's grant in
        /// products.json, applied by the IAP module for every order — also one that arrives late (Ask-to-Buy, a pending
        /// payment, the app killed after paying) — so they are not granted here; <c>earn_virtual_currency</c> still reports
        /// them with the Shop placement.</summary>
        public bool GrantPurchase(ShopPack pack, DateTimeOffset now, string placement) => GrantPack(pack, now, placement, null);

        /// <summary>Grant the pack one paid order's pack item stands for (<see cref="PurchaseInbox"/>), at most once per
        /// <paramref name="claimKey"/>: the key is saved in the same transaction, so a claim the item could not be removed after
        /// is never granted twice. True when the pack is granted (now or by an earlier claim) — the item may go; false if saving
        /// failed (nothing granted, the item stays for the next claim).</summary>
        public bool ClaimPackItem(ShopPack pack, string claimKey, DateTimeOffset now, string placement)
        {
            if (string.IsNullOrEmpty(claimKey)) throw new ArgumentException("a claim needs a key", nameof(claimKey));
            return GrantPack(pack, now, placement, claimKey);
        }

        /// <summary>Whether <paramref name="claimKey"/> was already claimed (its pack granted).</summary>
        public bool PackItemClaimed(string claimKey) => _store.Progress.PackItemsClaimed.Contains(claimKey);

        /// <summary>The claimed item is gone from the inventory (the same save envelope): its key is no longer needed.</summary>
        public void ForgetPackClaim(string claimKey)
        {
            if (_store.Progress.PackItemsClaimed.Contains(claimKey)) Transact(p => p.PackItemsClaimed.Remove(claimKey), 0);
        }

        private bool GrantPack(ShopPack pack, DateTimeOffset now, string placement, string claimKey)
        {
            if (claimKey != null && _store.Progress.PackItemsClaimed.Contains(claimKey)) return true;   // granted before
            long t = now.ToUnixTimeSeconds();
            int boosters = pack.Boosters > 0 && !(pack.OneTime && _store.Progress.PacksBought.Contains(pack.Id)) ? pack.Boosters : 0;
            bool ok = Transact(p =>
            {
                if (claimKey != null) p.PackItemsClaimed.Add(claimKey);
                if (pack.UnlimitedLivesHours > 0)
                    p.UnlimitedLivesUntilUtc = Math.Max(p.UnlimitedLivesUntilUtc, t) + pack.UnlimitedLivesHours * 3600L;
                foreach (Booster id in Enum.GetValues(typeof(Booster))) Add(p, id, boosters);
                if (pack.OneTime && !p.PacksBought.Contains(pack.Id)) p.PacksBought.Add(pack.Id);
            }, 0);
            if (!ok) return false;
            if (pack.Coins > 0) _facts.Earned(TrackingNames.Coins, pack.Coins, placement);
            if (boosters > 0)
                foreach (Booster id in Enum.GetValues(typeof(Booster))) _facts.Earned(TrackingNames.Booster(id), boosters, placement);
            return true;
        }

        /// <summary>Limited Time Reward / Gold Brick Package!: the gift after its rewarded ad (G19, designer GDD 7.3): coins and
        /// Extra Baskets, in one save. False if saving failed.</summary>
        public bool GrantGift(long coins, int extraBaskets = 0)
        {
            if (!Transact(p => Add(p, Booster.ExtraBasket, Math.Max(0, extraBaskets)), coins)) return false;
            if (coins > 0) _facts.Earned(TrackingNames.Coins, coins, TrackingNames.GoldBrickReward);
            if (extraBaskets > 0) _facts.Earned(TrackingNames.Booster(Booster.ExtraBasket), extraBaskets, TrackingNames.GoldBrickReward);
            return true;
        }

        /// <summary>A Collection Event or Leaderboard reward, in one save with <paramref name="mark"/> (what records it as given). False
        /// if saving failed: nothing is given then.</summary>
        public bool GrantReward(RewardBundle reward, DateTimeOffset now, string placement, Action<ProgressModel> mark)
        {
            long t = now.ToUnixTimeSeconds();
            if (!Transact(p =>
                {
                    mark(p);
                    foreach (Booster id in Enum.GetValues(typeof(Booster))) Add(p, id, reward.Of(id));
                    if (reward.LifeMinutes > 0) p.UnlimitedLivesUntilUtc = Math.Max(p.UnlimitedLivesUntilUtc, t) + reward.LifeMinutes * 60L;
                }, reward.Coins)) return false;
            if (reward.Coins > 0) _facts.Earned(TrackingNames.Coins, reward.Coins, placement);
            foreach (Booster id in Enum.GetValues(typeof(Booster)))
                if (reward.Of(id) > 0) _facts.Earned(TrackingNames.Booster(id), reward.Of(id), placement);
            return true;
        }

        public bool MarkFtueDone(string step)
        {
            if (_store.Progress.FtueCompleted.Contains(step)) return true;
            return Transact(p => p.FtueCompleted.Add(step), 0);
        }

        public bool IsFtueDone(string step) => _store.Progress.FtueCompleted.Contains(step);

        /// <summary>D-056: the rating prompt was offered already.</summary>
        public bool RatingPromptShown => _store.Progress.RatingPromptShown;

        /// <summary>Record the offer before the prompt shows; false — not recorded, so the prompt is skipped — if saving failed (G18).</summary>
        public bool MarkRatingPromptShown() => RatingPromptShown || Transact(p => p.RatingPromptShown = true, 0);

        /// <summary>Drop the saved attempt: the level starts over next time.</summary>
        // ── boosters (designer GDD 1.5, 2.5) ──────────────────────────────────────────────────────────

        public int Boosters(Booster id) => Count(_store.Progress, id);
        public bool IsUnlocked(Booster id) => _store.Progress.BoostersUnlocked.Contains(TrackingNames.Booster(id));

        /// <summary>Unlock every booster whose level <paramref name="level"/> has reached and give its gift, once each. Returns the
        /// ones unlocked now (empty when none, or when saving failed).</summary>
        public Booster[] UnlockBoostersFor(int level)
        {
            var now = new List<Booster>();
            foreach (Booster id in Enum.GetValues(typeof(Booster)))
                if (!IsUnlocked(id) && level >= _tuning.UnlockLevel(id)) now.Add(id);
            if (now.Count == 0) return Array.Empty<Booster>();
            if (!Transact(p => { foreach (var id in now) { p.BoostersUnlocked.Add(TrackingNames.Booster(id)); Add(p, id, _tuning.BoosterUnlockGift); } }, 0))
                return Array.Empty<Booster>();
            foreach (var id in now) _facts.Earned(TrackingNames.Booster(id), _tuning.BoosterUnlockGift, TrackingNames.UnlockGift);
            return now.ToArray();
        }

        /// <summary>Spend one saved booster. False when there is none or saving failed (nothing spent).</summary>
        public bool TryUseBooster(Booster id)
        {
            if (Boosters(id) <= 0) return false;
            if (!Transact(p => Add(p, id, -1), 0)) return false;
            _facts.Spent(TrackingNames.Booster(id), 1, TrackingNames.ActionPhase);
            return true;
        }

        /// <summary>Buy <c>BoosterCoinAmount</c> of a booster for its coin price, in one transaction: nothing spent and nothing given
        /// if the balance is short or saving failed.</summary>
        public bool TryBuyBooster(Booster id)
        {
            long price = _tuning.CoinPrice(id);
            if (!_wallet.TrySpend(TidyRoomResources.Coin, price, GrantSource.Reward)) return false;
            if (!Transact(p => Add(p, id, _tuning.BoosterCoinAmount), 0))
            {
                _wallet.Grant(TidyRoomResources.Coin, price, GrantSource.Compensation);
                return false;
            }

            _facts.Spent(TrackingNames.Coins, price, TrackingNames.Booster(id));
            _facts.Earned(TrackingNames.Booster(id), _tuning.BoosterCoinAmount, TrackingNames.BoosterBuy);
            return true;
        }

        /// <summary>A rewarded ad for a booster completed: give <c>BoosterAdAmount</c>.</summary>
        public bool GrantBoosterFromAd(Booster id)
        {
            if (!Transact(p => Add(p, id, _tuning.BoosterAdAmount), 0)) return false;
            _facts.Earned(TrackingNames.Booster(id), _tuning.BoosterAdAmount, TrackingNames.BoosterBuy);
            return true;
        }

        public int BoosterCoinPrice(Booster id) => _tuning.CoinPrice(id);
        public int BoosterUnlockLevel(Booster id) => _tuning.UnlockLevel(id);

        internal static int Count(ProgressModel p, Booster id) =>
            id == Booster.Hint ? p.BoosterHint : id == Booster.Magnet ? p.BoosterMagnet : p.BoosterExtraBasket;

        internal static void Add(ProgressModel p, Booster id, int n)
        {
            if (id == Booster.Hint) p.BoosterHint = Math.Max(0, p.BoosterHint + n);
            else if (id == Booster.Magnet) p.BoosterMagnet = Math.Max(0, p.BoosterMagnet + n);
            else p.BoosterExtraBasket = Math.Max(0, p.BoosterExtraBasket + n);
        }

        internal static void ForgetRoom(ProgressModel p)
        {
            p.RoomLevel = 0; p.RoomStamp = ""; p.RoomActions = new List<int>();
            p.FreeExtraBasketLevel = 0;   // a Retry with Booster gift not used in its attempt is lost (designer GDD 7.4)
        }

        // mutate progress (+ optionally grant coins) and persist, or restore both
        private bool Transact(Action<ProgressModel> change, long coins)
        {
            var before = _store.Progress.Clone();
            bool granted = false;
            try
            {
                change(_store.Progress);
                if (coins > 0) { _wallet.Grant(TidyRoomResources.Coin, coins, GrantSource.Reward); granted = true; }
                _store.Save();
                return true;
            }
            catch (Exception)
            {
                _store.Progress.CopyFrom(before);
                if (granted) _wallet.TrySpend(TidyRoomResources.Coin, coins, GrantSource.Compensation);
                return false;
            }
        }
    }
}
