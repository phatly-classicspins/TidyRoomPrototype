using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Application
{
    /// <summary>The Collection Event as saved: nested in <see cref="ProgressModel"/>; an older save has the defaults.</summary>
    public sealed class CollectionEventState
    {
        /// <summary>Events started so far (0: none yet), the milestone set of this one, and when it started (Unix seconds UTC).</summary>
        public int Number, Set;
        public long StartUtc;
        /// <summary>Milestones filled, the coloured items toward the active one, and the wins in a row.</summary>
        public int Filled, Progress, Streak;
        public List<int> Claimed = new List<int>();
        /// <summary>Its start popup was seen; its end popup was closed (the left rewards given).</summary>
        public bool StartSeen, EndClosed;

        public CollectionEventState Clone() => new CollectionEventState
        {
            Number = Number, Set = Set, StartUtc = StartUtc, Filled = Filled, Progress = Progress, Streak = Streak,
            Claimed = new List<int>(Claimed), StartSeen = StartSeen, EndClosed = EndClosed,
        };
    }

    public enum CollectionPhase { Locked, Live, Done, Ended, Cooldown, Ready }

    public readonly struct Milestone
    {
        public readonly ItemColor Color;
        public readonly int Need;
        public readonly RewardBundle Reward;
        public Milestone(ItemColor color, int need, RewardBundle reward) { Color = color; Need = need; Reward = reward; }
    }

    /// <summary>What a won level added: <see cref="Items"/> of the colour × <see cref="Multiplier"/>, the bar from → to.</summary>
    public sealed class CollectionGain
    {
        public ItemColor Color;
        public int Items, Multiplier, From, To, Need;
        public bool MilestoneFilled;
        public RewardBundle Reward;
    }

    /// <summary>
    /// Designer GDD 7.5 Collection Event: a 72-hour event of each player's own, first on completing level 18. 20 milestones, one at a
    /// time, each asking for items of one colour; a won level adds its items of that colour × the wins in a row (up to ×5), and a full
    /// milestone pays its reward by itself (Phat's reference video, 22-12-2026). When the timer ends a 24-hour cooldown runs from there, and the next event starts at Home with a
    /// set picked by how far the last one went.
    /// </summary>
    public sealed class CollectionEvents
    {
        public const int MilestoneCount = 20;
        private const long Hour = 3600;

        private readonly IProgressStore _store;
        private readonly LevelProgressService _progress;
        private readonly EconomyTuning _tuning;
        private readonly Milestone[][] _sets;

        public CollectionEvents(IProgressStore store, LevelProgressService progress, EconomyTuning tuning)
        {
            _store = store; _progress = progress; _tuning = tuning;
            var usual = new EconomyTuning();
            _sets = new[]
            {
                Build(tuning.EventColorsEasy, usual.EventColorsEasy, tuning.EventMilestonesEasy, usual.EventMilestonesEasy, CollectionRewards.Easy),
                Build(tuning.EventColorsMedium, usual.EventColorsMedium, tuning.EventMilestonesMedium, usual.EventMilestonesMedium, CollectionRewards.Medium),
                Build(tuning.EventColorsHard, usual.EventColorsHard, tuning.EventMilestonesHard, usual.EventMilestonesHard, CollectionRewards.Hard),
            };
        }

        private CollectionEventState S => _store.Progress.Collection;
        private long EndUtc => S.StartUtc + _tuning.EventDurationHours * Hour;
        private long NextUtc => EndUtc + _tuning.EventCooldownHours * Hour;

        public CollectionPhase Phase(DateTimeOffset now)
        {
            if (S.Number == 0) return _progress.HighestCleared >= _tuning.EventUnlockLevel ? CollectionPhase.Ready : CollectionPhase.Locked;
            long t = now.ToUnixTimeSeconds();
            if (t < EndUtc) return S.Filled >= MilestoneCount ? CollectionPhase.Done : CollectionPhase.Live;
            if (!S.EndClosed) return CollectionPhase.Ended;
            return t < NextUtc ? CollectionPhase.Cooldown : CollectionPhase.Ready;
        }

        /// <summary>To the end of the event, or in the cooldown to the next one.</summary>
        public TimeSpan TimeLeft(DateTimeOffset now)
        {
            long to = Phase(now) == CollectionPhase.Cooldown ? NextUtc : EndUtc;
            return TimeSpan.FromSeconds(Math.Max(0, Math.Min(to - now.ToUnixTimeSeconds(), _tuning.EventDurationHours * Hour)));
        }

        public IReadOnlyList<Milestone> Milestones => _sets[S.Set];
        public int Filled => S.Filled;
        public int Progress => S.Progress;
        public bool IsClaimed(int milestone) => S.Claimed.Contains(milestone);
        public bool CanClaim(int milestone) => milestone >= 0 && milestone < S.Filled && !IsClaimed(milestone);
        public int Claimable => Enumerable.Range(0, S.Filled).Count(CanClaim);
        public bool StartSeen => S.StartSeen;
        /// <summary>What the next win multiplies by.</summary>
        public int NextMultiplier => Math.Min(S.Streak + 1, _tuning.EventStreakMax);

        /// <summary>The colour the level in play collects; null when no event is live.</summary>
        public ItemColor? ActiveColor(DateTimeOffset now) => Phase(now) == CollectionPhase.Live ? Milestones[S.Filled].Color : (ItemColor?)null;

        /// <summary>Start the event that is due: the first one as soon as its level is done, the later ones only at Home.</summary>
        public bool StartIfDue(DateTimeOffset now, bool atHome)
        {
            if (Phase(now) != CollectionPhase.Ready || S.Number > 0 && !atHome) return false;
            int set = PickSet(now.ToUnixTimeSeconds());
            return _store.TryChange(p => p.Collection = new CollectionEventState
            {
                Number = p.Collection.Number + 1, Set = set, StartUtc = now.ToUnixTimeSeconds(),
            });
        }

        // GDD 7.5: the first is Easy; then under 50% of the last one Easy or Medium, else Medium or Hard, equal chance
        private int PickSet(long t)
        {
            if (S.Number == 0) return SetIndex(_tuning.EventFirstSet);
            int low = S.Filled * 100 >= _tuning.EventSetThreshold * MilestoneCount ? 1 : 0;
            return low + SeedRoll.Below(2, t, S.Number);
        }

        private static int SetIndex(string name) =>
            string.Equals(name, "hard", StringComparison.OrdinalIgnoreCase) ? 2 : string.Equals(name, "medium", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

        /// <summary>A level was won (never a skip) with these items of each colour. Null when no event is live, or saving failed.</summary>
        public CollectionGain LevelWon(int[] itemsByColor, DateTimeOffset now)
        {
            if (Phase(now) != CollectionPhase.Live) return null;
            var m = Milestones[S.Filled];
            int multiplier = NextMultiplier, items = itemsByColor[(int)m.Color];
            var gain = new CollectionGain
            {
                Color = m.Color, Items = items, Multiplier = multiplier, From = S.Progress, Need = m.Need,
                To = Math.Min(m.Need, S.Progress + items * multiplier), Reward = m.Reward,
            };
            gain.MilestoneFilled = gain.To >= m.Need;
            int milestone = S.Filled;
            void Mark(ProgressModel p)
            {
                p.Collection.Streak = multiplier;
                p.Collection.Progress = gain.MilestoneFilled ? 0 : gain.To;   // what is over the count is lost
                if (!gain.MilestoneFilled) return;
                p.Collection.Filled++;
                p.Collection.Claimed.Add(milestone);
            }

            // a full milestone pays at once, in the same save
            bool ok = gain.MilestoneFilled ? _progress.GrantReward(m.Reward, now, TrackingNames.CollectionEvent, Mark) : _store.TryChange(Mark);
            return ok ? gain : null;
        }

        /// <summary>The level was lost or left: back to ×1. A revive never comes here.</summary>
        public void BreakStreak()
        {
            if (S.Streak > 0) _store.TryChange(p => p.Collection.Streak = 0);
        }

        public bool MarkStartSeen() => S.StartSeen || _store.TryChange(p => p.Collection.StartSeen = true);

        public bool Claim(int milestone, DateTimeOffset now) =>
            CanClaim(milestone) && _progress.GrantReward(Milestones[milestone].Reward, now, TrackingNames.CollectionEvent,
                p => p.Collection.Claimed.Add(milestone));

        /// <summary>All the filled milestones' rewards not claimed yet.</summary>
        public RewardBundle Unclaimed()
        {
            var sum = new RewardBundle();
            for (int i = 0; i < S.Filled; i++) if (CanClaim(i)) sum += Milestones[i].Reward;
            return sum;
        }

        /// <summary>The end popup is closed: the unclaimed rewards are given, once.</summary>
        public bool CloseEnd(DateTimeOffset now) =>
            Phase(now) == CollectionPhase.Ended && _progress.GrantReward(Unclaimed(), now, TrackingNames.CollectionEvent, p =>
            {
                for (int i = 0; i < p.Collection.Filled; i++) if (!p.Collection.Claimed.Contains(i)) p.Collection.Claimed.Add(i);
                p.Collection.EndClosed = true;
            });

        private static Milestone[] Build(string colors, string usualColors, string needs, string usualNeeds, RewardBundle[] rewards)
        {
            var c = Colors(colors) ?? Colors(usualColors);
            var n = ConfigLists.NumbersOr(needs, MilestoneCount, usualNeeds);
            var list = new Milestone[MilestoneCount];
            for (int i = 0; i < list.Length; i++) list[i] = new Milestone(c[i], Math.Max(1, (int)n[i]), rewards[i]);
            return list;
        }

        private static ItemColor[] Colors(string text)
        {
            var parts = ConfigLists.Parts(text);
            if (parts.Count != MilestoneCount) return null;
            var list = new ItemColor[MilestoneCount];
            for (int i = 0; i < list.Length; i++)
            {
                int at = parts[i].Length == 1 ? "YRBP".IndexOf(char.ToUpperInvariant(parts[i][0])) : -1;
                if (at < 0) return null;
                list[i] = (ItemColor)at;
            }

            return list;
        }
    }

    /// <summary>The rewards of designer GDD 7.5 "Milestones &amp; rewards", milestone 1 to 20 of each set.</summary>
    public static class CollectionRewards
    {
        private static RewardBundle R(int coins = 0, int hint = 0, int magnet = 0, int basket = 0, int lives = 0) =>
            new RewardBundle(coins, hint, magnet, basket, lives);

        public static readonly RewardBundle[] Easy =
        {
            R(30), R(hint: 1), R(50), R(75), R(100, lives: 15),
            R(75), R(magnet: 1), R(100), R(hint: 1), R(150, basket: 1),
            R(150), R(hint: 1), R(lives: 30), R(magnet: 1), R(250, basket: 1),
            R(200), R(hint: 1, magnet: 1), R(lives: 60), R(300), R(1000, 1, 1, 1),
        };

        public static readonly RewardBundle[] Medium =
        {
            R(50), R(hint: 1), R(100), R(magnet: 1), R(200, lives: 30),
            R(150), R(hint: 1), R(basket: 1), R(250), R(300, 1, 1, 1),
            R(300), R(hint: 2), R(lives: 60), R(magnet: 2), R(500, basket: 2),
            R(400), R(hint: 2, magnet: 1), R(lives: 120), R(600), R(2000, 3, 3, 3),
        };

        public static readonly RewardBundle[] Hard =
        {
            R(100), R(hint: 1), R(magnet: 1), R(200), R(400, lives: 60),
            R(300), R(hint: 2), R(basket: 1), R(400), R(500, 2, 2, 2),
            R(500), R(magnet: 2), R(lives: 120), R(basket: 2), R(1000, 3, 2),
            R(700), R(hint: 3, magnet: 2), R(lives: 180), R(1000), R(4000, 5, 5, 5),
        };
    }
}
