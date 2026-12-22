using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Application
{
    /// <summary>The Leaderboard as saved: nested in <see cref="ProgressModel"/>; an older save has the defaults.</summary>
    public sealed class LeaderboardState
    {
        /// <summary>Rounds started so far (0: locked), when this one started (Unix seconds UTC), the seed its bots grow from, and the
        /// player's UTC offset then (bots play by local hours).</summary>
        public int Round, OffsetMinutes;
        public long StartUtc, Seed;
        public int Score, Streak;
        /// <summary>When the player reached the score: ties go to whoever was first.</summary>
        public long ScoreUtc;
        /// <summary>The board was opened in this round (the Home badge goes).</summary>
        public bool Opened;
        /// <summary>The player's default name (designer GDD 1.3), made once.</summary>
        public string Name = "";

        public LeaderboardState Clone() => (LeaderboardState)MemberwiseClone();
    }

    public sealed class BoardRow
    {
        public int Rank, Avatar, Score;
        public string Name;
        public bool Online, IsPlayer;
        public RewardBundle Reward;
        internal long ReachedUtc;
        internal int Order;
    }

    /// <summary>What a won level added to the score, and the board around it.</summary>
    public sealed class BoardGain
    {
        public int Items, Multiplier, Points;
        /// <summary>The whole board just before and just after.</summary>
        public IReadOnlyList<BoardRow> Before, After;
        public int RankBefore => Before.First(r => r.IsPlayer).Rank;
        public int RankAfter => After.First(r => r.IsPlayer).Rank;
    }

    /// <summary>
    /// Designer GDD 7.6 Leaderboard: 7-day rounds against 49 bots, unlocked by completing level 10. A won level adds its sorted
    /// items × the wins in a row (up to ×5). Bots roll a day total in their group's range and add it in 6 updates at local hours; all of it
    /// is worked out from the round's seed, so nothing about them is saved.
    /// </summary>
    public sealed class Leaderboard
    {
        public const int AvatarCount = 6;
        private const long Day = 86400;
        private const double OnlineShare = 0.3;
        private const string NameLetters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";   // no 0/O, 1/I

        private readonly IProgressStore _store;
        private readonly LevelProgressService _progress;
        private readonly EconomyTuning _tuning;
        private readonly int[] _groupOf;                       // each bot place's group; the round's names are dealt to them
        private readonly (double Min, double Max)[] _points;
        private readonly (double Min, double Max) _share;
        private readonly double[] _hours, _coins, _boosters;

        public Leaderboard(IProgressStore store, LevelProgressService progress, EconomyTuning tuning)
        {
            _store = store; _progress = progress; _tuning = tuning;
            var usual = new EconomyTuning();
            var groups = ConfigLists.Numbers(tuning.BoardBotGroups);
            _points = ConfigLists.Ranges(tuning.BoardBotDailyPoints);
            if (groups.Length == 0 || groups.Length != _points.Length || groups.Sum() < 1 || groups.Sum() > 199)
            {
                groups = ConfigLists.Numbers(usual.BoardBotGroups);
                _points = ConfigLists.Ranges(usual.BoardBotDailyPoints);
            }

            _groupOf = groups.SelectMany((n, g) => Enumerable.Repeat(g, Math.Max(0, (int)n))).ToArray();
            _share = ConfigLists.Ranges(tuning.BoardBotUpdateShare).DefaultIfEmpty((0.5, 1.5)).First();
            _hours = ConfigLists.NumbersOr(tuning.BoardBotHourWeights, 24, usual.BoardBotHourWeights);
            if (_hours.Sum() <= 0) _hours = ConfigLists.Numbers(usual.BoardBotHourWeights);
            _coins = ConfigLists.NumbersOr(tuning.BoardRewardCoins, 6, usual.BoardRewardCoins);
            _boosters = ConfigLists.NumbersOr(tuning.BoardRewardBoosters, 3, usual.BoardRewardBoosters);
        }

        private LeaderboardState S => _store.Progress.Board;
        private long EndUtc => S.StartUtc + _tuning.BoardRoundDays * Day;

        public bool Unlocked => S.Round > 0;
        public bool RoundOver(DateTimeOffset now) => Unlocked && now.ToUnixTimeSeconds() >= EndUtc;
        /// <summary>A round is over and has a reward screen to show: with no points there is none.</summary>
        public bool RewardWaiting(DateTimeOffset now) => RoundOver(now) && S.Score > 0;
        public TimeSpan TimeLeft(DateTimeOffset now) =>
            TimeSpan.FromSeconds(Math.Max(0, Math.Min(EndUtc - now.ToUnixTimeSeconds(), _tuning.BoardRoundDays * Day)));
        public int Score => S.Score;
        public bool Opened => S.Opened;
        /// <summary>What the next win multiplies by.</summary>
        public int NextMultiplier => Math.Min(S.Streak + 1, _tuning.BoardStreakMax);

        /// <summary>The first round once its level is done; or a new one when the last ended with no points.</summary>
        public bool StartIfDue(DateTimeOffset now)
        {
            bool first = !Unlocked && _progress.HighestCleared >= _tuning.BoardUnlockLevel;
            return (first || RoundOver(now) && S.Score == 0) && _store.TryChange(p => NewRound(p, now));
        }

        private static void NewRound(ProgressModel p, DateTimeOffset now)
        {
            long t = now.ToUnixTimeSeconds();
            int round = p.Board.Round + 1;
            long seed = unchecked(now.UtcTicks * 31 + round);
            p.Board = new LeaderboardState
            {
                Round = round, StartUtc = t, Seed = seed, OffsetMinutes = (int)now.ToLocalTime().Offset.TotalMinutes,
                ScoreUtc = t, Name = string.IsNullOrEmpty(p.Board.Name) ? NameOf(seed, -1) : p.Board.Name,
            };
        }

        /// <summary>A level was won (never a skip). Null while locked, once the round is over (its ranking is final), or if saving failed.</summary>
        public BoardGain LevelWon(int sortedItems, DateTimeOffset now)
        {
            if (!Unlocked || RoundOver(now)) return null;
            int multiplier = NextMultiplier;
            var gain = new BoardGain { Items = sortedItems, Multiplier = multiplier, Points = sortedItems * multiplier, Before = Rows(now) };
            if (!_store.TryChange(p =>
                {
                    p.Board.Streak = multiplier;
                    p.Board.Score += gain.Points;
                    p.Board.ScoreUtc = now.ToUnixTimeSeconds();
                })) return null;
            gain.After = Rows(now);
            return gain;
        }

        public void BreakStreak()
        {
            if (S.Streak > 0) _store.TryChange(p => p.Board.Streak = 0);
        }

        public void MarkOpened()
        {
            if (!S.Opened) _store.TryChange(p => p.Board.Opened = true);
        }

        public int PlayerRank(DateTimeOffset now) => Rows(now).First(r => r.IsPlayer).Rank;

        /// <summary>The whole board at this moment (at the round's end once it is over), highest first.</summary>
        public IReadOnlyList<BoardRow> Rows(DateTimeOffset now)
        {
            long t = Math.Min(now.ToUnixTimeSeconds(), EndUtc);
            int n = _groupOf.Length;
            var places = Enumerable.Range(0, n).OrderBy(i => SeedRoll.Unit(S.Seed, 1, i)).ToArray();   // a name never means a strength
            var rows = new List<BoardRow>(n + 1);
            var names = new HashSet<string> { S.Name };
            for (int bot = 0; bot < n; bot++)
            {
                var (score, reached) = BotScore(bot, _groupOf[places[bot]], t);
                string name = NameOf(S.Seed, bot);
                for (int again = 1; !names.Add(name); again++) name = NameOf(S.Seed + again, bot);
                rows.Add(new BoardRow
                {
                    Name = name, Avatar = SeedRoll.Below(AvatarCount, S.Seed, 2, bot), Score = score, ReachedUtc = reached, Order = bot,
                    Online = SeedRoll.Unit(S.Seed, 3, bot, unchecked((int)now.ToUnixTimeSeconds())) < OnlineShare,
                });
            }

            rows.Add(new BoardRow { Name = S.Name, Score = S.Score, ReachedUtc = S.ScoreUtc, Order = n, Online = true, IsPlayer = true });
            rows = rows.OrderByDescending(r => r.Score).ThenBy(r => r.ReachedUtc).ThenBy(r => r.Order).ToList();
            for (int i = 0; i < rows.Count; i++) { rows[i].Rank = i + 1; rows[i].Reward = RewardOf(i + 1); }
            return rows;
        }

        // GDD 7.6 "Bot score logic": each 24 h from the round's start has its own total, added in N updates; the last adds what is left
        private (int Score, long ReachedUtc) BotScore(int bot, int group, long t)
        {
            int score = 0, updates = _tuning.BoardBotUpdatesPerDay;
            long reached = S.StartUtc;
            var times = new long[updates];
            for (int day = 0; day < _tuning.BoardRoundDays; day++)
            {
                long start = S.StartUtc + day * Day;
                if (start > t) break;
                int total = (int)Math.Round(Lerp(_points[group], SeedRoll.Unit(S.Seed, 4, bot, day))), left = total;
                for (int u = 0; u < updates; u++) times[u] = UpdateTime(start, bot, day * 100 + u);
                Array.Sort(times);
                for (int u = 0; u < updates && times[u] <= t; u++)
                {
                    int add = u == updates - 1 ? left
                        : Math.Min(left, (int)Math.Round(total / (double)updates * Lerp(_share, SeedRoll.Unit(S.Seed, 5, bot, day * 100 + u))));
                    if (add <= 0) continue;
                    left -= add;
                    score += add;
                    reached = times[u];
                }
            }

            return (score, reached);
        }

        // a weighted local hour and a random minute, inside the 24 h that begin at start
        private long UpdateTime(long start, int bot, int which)
        {
            double at = SeedRoll.Unit(S.Seed, 6, bot, which) * _hours.Sum();
            int hour = 0;
            while (hour < 23 && at >= _hours[hour]) at -= _hours[hour++];
            long local = start + S.OffsetMinutes * 60L, midnight = local - (local % Day + Day) % Day;
            long time = midnight + hour * 3600L + SeedRoll.Below(60, S.Seed, 7, bot, which) * 60L;
            if (time < local) time += Day;
            return time - S.OffsetMinutes * 60L;
        }

        private static double Lerp((double Min, double Max) range, double by) => range.Min + (range.Max - range.Min) * by;

        private static string NameOf(long seed, int who)
        {
            var name = new char[6];
            for (int i = 0; i < name.Length; i++) name[i] = NameLetters[SeedRoll.Below(NameLetters.Length, seed, 8, who, i)];
            return new string(name);
        }

        /// <summary>GDD 7.6 "Rewards by rank": coins for 1, 2, 3, 4–10, 11–20 and the rest; boosters of each type for the top 3.</summary>
        public RewardBundle RewardOf(int rank)
        {
            int coins = (int)_coins[rank <= 3 ? rank - 1 : rank <= 10 ? 3 : rank <= 20 ? 4 : 5];
            int each = rank <= 3 ? (int)_boosters[rank - 1] : 0;
            return new RewardBundle(coins, each, each, each);
        }

        /// <summary>The reward screen's Claim: the final rank's reward and the new round, in one save.</summary>
        public bool ClaimAndRestart(DateTimeOffset now) =>
            RewardWaiting(now) && _progress.GrantReward(RewardOf(PlayerRank(now)), now, TrackingNames.Leaderboard, p => NewRound(p, now));
    }
}
