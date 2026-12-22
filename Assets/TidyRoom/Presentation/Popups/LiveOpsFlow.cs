using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using ClassicSpins.PrototypeFramework.Application;
using ClassicSpins.PrototypeFramework.Domain;
using Cysharp.Threading.Tasks;
using Game.Application;
using Game.Gen;
using Game.Views;

namespace Game.Presentation
{
    /// <summary>
    /// The Collection Event and the Leaderboard on screen (designer GDD 7.5, 7.6; the flow follows Phat's reference videos, 22-12-2026).
    /// After a win: the Leaderboard page, then the event's bar — its popup the first time, else a banner under the Level Complete
    /// card. At Home: the Ranking tab, the event icon, and what waits on coming Home — the Leaderboard's reward, the event's end, a new
    /// event. Root: Home and Gameplay use it.
    /// </summary>
    public sealed class LiveOpsFlow
    {
        private const string HowToDone = "liveops.event_howto.done", BoardHowToDone = "liveops.board_howto.done";

        private readonly PopupUi _popups;
        private readonly CollectionEvents _events;
        private readonly Leaderboard _board;
        private readonly LevelProgressService _progress;
        private readonly GameFeedback _feedback;
        private readonly EconomyTuning _tuning;
        private readonly IClock _clock;
        private readonly ILocalizationService _loc;
        private readonly IGameTracking _tracking;

        public LiveOpsFlow(PopupUi popups, CollectionEvents events, Leaderboard board, LevelProgressService progress, GameFeedback feedback,
            EconomyTuning tuning, IClock clock, ILocalizationService loc, IGameTracking tracking)
        {
            _popups = popups; _events = events; _board = board; _progress = progress; _feedback = feedback; _tuning = tuning;
            _clock = clock; _loc = loc; _tracking = tracking;
        }

        // ── the level ──────────────────────────────────────────────────────────────

        /// <summary>A level was won and saved: the gains to show (null: nothing to show). A skip adds nothing but may unlock.</summary>
        public (BoardGain Board, CollectionGain Event) LevelWon(int sortedItems, int[] itemsByColor, bool skipped)
        {
            var now = _clock.UtcNow;
            _events.StartIfDue(now, atHome: false);      // first: the level that unlocks the event already counts for it
            var board = skipped ? null : _board.LevelWon(sortedItems, now);
            var gain = skipped ? null : _events.LevelWon(itemsByColor, now);
            _board.StartIfDue(now);                      // after: the level that unlocks it does not count
            return (board, gain);
        }

        /// <summary>The attempt was lost or left.</summary>
        public void AttemptLost()
        {
            _board.BreakStreak();
            _events.BreakStreak();
        }

        /// <summary>The round ended while the player was in a level: they go Home to its reward screen.</summary>
        public bool MustGoHome => _board.RewardWaiting(_clock.UtcNow);

        public ItemColor? ActiveColor => _events.ActiveColor(_clock.UtcNow);

        /// <summary>After "Excellent!": the board, the points flying into the player's row, the climb, "Tap to continue".</summary>
        public UniTask ShowBoardGainAsync(TextFace face, BoardGain gain, CancellationToken ct) =>
            _popups.ShowBuiltAsync<LeaderboardView, bool>(parent => NewBoard(parent, face, 110f), () => true, (view, h) =>
            {
                view.InfoPressed += () => BoardHowTo(face, ct).Forget();
                view.ContinuePressed += () => h.Close(true);
                view.SetStreak(Steps(_tuning.BoardStreakMax), gain.Multiplier - 1);
                BoardTimer(view, h.Token, null);
                view.PlayWin(Visuals(gain.Before), Visuals(gain.After), _loc.Get(LocKeys.BoardContinue));
            }, ct);

        /// <summary>The event's popup was never seen (its first win): it plays the gain itself. True when it did, so no banner then.</summary>
        public async UniTask<bool> ShowFirstEventGainAsync(TextFace face, CollectionGain gain, CancellationToken ct)
        {
            if (_events.StartSeen) return false;
            StartSeen();
            await ShowEventAsync(face, ct, gain);
            return true;
        }

        /// <summary>The Collection banner under the Level Complete card.</summary>
        public void ShowEventBanner(UnityEngine.Transform parent, TextFace face, CollectionGain gain) =>
            WinBannerView.Create(parent, face, _loc.Get(LocKeys.EventBanner)).Play(BarBefore(gain), gain.To, BarNow(), () => Paid(gain));

        private void Paid(CollectionGain gain) { if (gain.Reward.Coins > 0) _feedback.Coins(); }

        // ── Home ───────────────────────────────────────────────────────────────────

        public LiveOpsIconsVisual HomeIcons()
        {
            var now = _clock.UtcNow;
            var icons = new LiveOpsIconsVisual();
            var phase = _events.Phase(now);
            if (phase != CollectionPhase.Locked && phase != CollectionPhase.Ready)
            {
                icons.EventTimer = Time(_events.TimeLeft(now));
                icons.EventDone = phase == CollectionPhase.Done;
                icons.EventWaiting = phase == CollectionPhase.Cooldown;
                icons.EventBadge = phase == CollectionPhase.Ended;
                if (phase == CollectionPhase.Live)
                {
                    var m = _events.Milestones[_events.Filled];
                    icons.EventColor = (int)m.Color;
                    icons.EventProgress = _loc.Get(LocKeys.EventCount, _events.Progress, m.Need);
                    icons.EventMultiplier = _loc.Get(LocKeys.EventMultiplier, _events.NextMultiplier);
                }
            }

            return icons;
        }

        /// <summary>Everything that waits on coming Home, in order. True when something was shown.</summary>
        public async UniTask<bool> ShowPendingAsync(TextFace face, CancellationToken ct)
        {
            bool shown = false;
            _board.StartIfDue(_clock.UtcNow);
            if (_board.RewardWaiting(_clock.UtcNow)) { await BoardReward(face, ct); shown = true; }
            if (_events.Phase(_clock.UtcNow) == CollectionPhase.Ended) { await EventEnd(face, ct); shown = true; }
            _events.StartIfDue(_clock.UtcNow, atHome: true);
            var phase = _events.Phase(_clock.UtcNow);
            if ((phase == CollectionPhase.Live || phase == CollectionPhase.Done) && !_events.StartSeen)
            {
                StartSeen();
                await ShowEventAsync(face, ct);
                shown = true;
            }

            return shown;
        }

        private void StartSeen()
        {
            _events.MarkStartSeen();
            _tracking.MetaStarted(TrackingNames.CollectionEvent, TrackingNames.CollectionEvent);
        }

        /// <param name="gain">A won level's items to play first (null: opened from Home).</param>
        public async UniTask ShowEventAsync(TextFace face, CancellationToken ct, CollectionGain gain = null)
        {
            if (gain == null && _events.Phase(_clock.UtcNow) == CollectionPhase.Ended) { await ShowPendingAsync(face, ct); return; }
            if (gain == null && _events.Phase(_clock.UtcNow) == CollectionPhase.Cooldown)
            {
                await News(face, _loc.Get(LocKeys.EventTitle), _loc.Get(LocKeys.EventNext, Time(_events.TimeLeft(_clock.UtcNow))), null,
                    _loc.Get(LocKeys.EventOk), podium: false, ct);
                return;
            }

            if (!_progress.IsFtueDone(HowToDone))
            {
                _progress.MarkFtueDone(HowToDone);
                await EventHowTo(face, ct);
            }

            await _popups.ShowBuiltAsync<CollectionEventView, bool>(
                parent => CollectionEventView.Create(parent, face, _loc.Get(LocKeys.EventTitle), _loc.Get(LocKeys.EventInfo)), () => false, (view, h) =>
                {
                    view.ClosePressed += () => h.Close(true);
                    view.InfoPressed += () => EventHowTo(face, ct).Forget();
                    if (gain == null)
                    {
                        view.Bar.Set(BarNow());
                        view.SetMilestones(Road(_events.Filled), Math.Min(_events.Filled, CollectionEvents.MilestoneCount - 1));
                    }
                    else
                    {
                        int before = gain.MilestoneFilled ? _events.Filled - 1 : _events.Filled;
                        view.SetMilestones(Road(before), before);
                        view.StartCoroutine(view.Bar.Play(BarBefore(gain), gain.To, BarNow(), 0.6f, () =>
                        {
                            Paid(gain);
                            view.SetMilestones(Road(_events.Filled), -1);
                        }));
                    }

                    void Timer()
                    {
                        var phase = _events.Phase(_clock.UtcNow);
                        if (phase != CollectionPhase.Live && phase != CollectionPhase.Done) { h.Close(true); return; }   // over: its end popup comes on Home
                        view.SetTimer(Time(_events.TimeLeft(_clock.UtcNow)));
                    }
                    Timer();
                    PopupUi.EverySecond(h.Token, Timer).Forget();
                }, ct);
        }

        private UniTask<bool> EventHowTo(TextFace face, CancellationToken ct) =>
            HowTo(face, _loc.Get(LocKeys.EventTitle), _loc.Get(LocKeys.EventHowto, _tuning.EventStreakMax), false, ct);

        private UniTask<bool> BoardHowTo(TextFace face, CancellationToken ct) =>
            HowTo(face, _loc.Get(LocKeys.BoardTitle), _loc.Get(LocKeys.BoardHowto, _tuning.BoardStreakMax), true, ct);

        private UniTask<bool> HowTo(TextFace face, string title, string text, bool podium, CancellationToken ct) =>
            _popups.ShowBuiltAsync<HowToView, bool>(parent => HowToView.Create(parent, face, title, text, _loc.Get(LocKeys.EventOk), podium),
                () => true, (view, h) => view.OkPressed += () => h.Close(true), ct);

        // the bar as it was when the level was won …
        private EventBarVisual BarBefore(CollectionGain gain) => new EventBarVisual
        {
            Color = (int)gain.Color, Value = gain.From, Need = gain.Need, Count = v => _loc.Get(LocKeys.EventCount, v, gain.Need),
            Reward = Parts(gain.Reward), Steps = Steps(_tuning.EventStreakMax), Step = gain.Multiplier - 1,
        };

        // … and as it is saved
        private EventBarVisual BarNow()
        {
            var list = _events.Milestones;
            bool done = _events.Filled >= list.Count;
            var m = list[Math.Min(_events.Filled, list.Count - 1)];
            return new EventBarVisual
            {
                Color = (int)m.Color, Value = done ? m.Need : _events.Progress, Need = m.Need,
                Count = v => done ? _loc.Get(LocKeys.EventDone) : _loc.Get(LocKeys.EventCount, v, m.Need),
                Reward = done ? null : Parts(m.Reward), Steps = Steps(_tuning.EventStreakMax), Step = _events.NextMultiplier - 1,
            };
        }

        private string[] Steps(int most) => Enumerable.Range(1, most).Select(n => _loc.Get(LocKeys.EventMultiplier, n)).ToArray();

        private List<MilestoneVisual> Road(int filled) => _events.Milestones.Select((m, i) => new MilestoneVisual
        {
            Number = _loc.Get(LocKeys.EventNumber, i + 1), Reward = Parts(m.Reward),
            Look = i < filled ? MilestoneLook.Done : i == filled ? MilestoneLook.Active : MilestoneLook.Locked,
        }).ToList();

        private async UniTask EventEnd(TextFace face, CancellationToken ct)
        {
            var left = _events.Unclaimed();
            await News(face, _loc.Get(LocKeys.EventEndTitle), _loc.Get(LocKeys.EventEndBody, _events.Filled, CollectionEvents.MilestoneCount),
                left.IsEmpty ? null : Parts(left), _loc.Get(left.IsEmpty ? LocKeys.EventOk : LocKeys.EventClaim), podium: false, ct);
            _tracking.MetaCompleted(TrackingNames.CollectionEvent, TrackingNames.CollectionEvent);
            if (_events.CloseEnd(_clock.UtcNow) && !left.IsEmpty) _feedback.Coins();
        }

        private async UniTask BoardReward(TextFace face, CancellationToken ct)
        {
            int rank = _board.PlayerRank(_clock.UtcNow);
            await News(face, _loc.Get(LocKeys.BoardTitle), _loc.Get(LocKeys.BoardResult, rank), Parts(_board.RewardOf(rank)),
                _loc.Get(LocKeys.EventClaim), podium: true, ct);
            if (_board.ClaimAndRestart(_clock.UtcNow)) _feedback.Coins();
        }

        private UniTask<bool> News(TextFace face, string title, string body, IReadOnlyList<RewardPart> reward, string action, bool podium, CancellationToken ct) =>
            _popups.ShowBuiltAsync<RewardPopupView, bool>(parent => RewardPopupView.Create(parent, face, title, body, reward, action, podium),
                () => true, (view, h) => view.ActionPressed += () => h.Close(true), ct);

        // ── the Ranking tab ────────────────────────────────────────────────────────

        public bool BoardUnlocked => _board.Unlocked;
        public bool BoardRoundOver => _board.RoundOver(_clock.UtcNow);
        /// <summary>The tab's red dot: not opened in this round yet, or a reward waits.</summary>
        public bool BoardBadge => !_board.Opened || _board.RewardWaiting(_clock.UtcNow);

        /// <summary>The board as a Home page over the footer; <paramref name="over"/>: its round ended while it was open.</summary>
        public LeaderboardView CreateBoardPage(UnityEngine.Transform parent, TextFace face, float footer, Action over, CancellationToken open)
        {
            _board.MarkOpened();
            var view = NewBoard(parent, face, footer);
            view.InfoPressed += () => BoardHowTo(face, open).SuppressCancellationThrow().Forget();
            view.SetStreak(Steps(_tuning.BoardStreakMax), _board.NextMultiplier - 1);
            BoardTimer(view, open, over);
            return view;
        }

        /// <summary>Once the page is in its place (the list scrolls to the player by the page's height).</summary>
        public void FillBoardPage(LeaderboardView view) => view.SetRows(Visuals(_board.Rows(_clock.UtcNow)));

        /// <summary>The how-to card, on the first visit only.</summary>
        public async UniTask BoardHowToOnceAsync(TextFace face, CancellationToken ct)
        {
            if (_progress.IsFtueDone(BoardHowToDone)) return;
            _progress.MarkFtueDone(BoardHowToDone);
            await BoardHowTo(face, ct);
        }

        private LeaderboardView NewBoard(UnityEngine.Transform parent, TextFace face, float foot) =>
            LeaderboardView.Create(parent, face, _loc.Get(LocKeys.BoardTitle), _loc.Get(LocKeys.EventInfo), foot, n => _loc.Get(LocKeys.HudCoins, n));

        private void BoardTimer(LeaderboardView view, CancellationToken open, Action over)
        {
            void Tick()
            {
                view.SetTimer(Time(_board.TimeLeft(_clock.UtcNow)));
                if (_board.RoundOver(_clock.UtcNow)) over?.Invoke();
            }
            Tick();
            PopupUi.EverySecond(open, Tick).Forget();
        }

        private List<BoardRowVisual> Visuals(IReadOnlyList<BoardRow> rows) => rows.Select(r => new BoardRowVisual
        {
            Rank = r.Rank, Name = r.Name, Avatar = r.Avatar, Points = r.Score, Online = r.Online, IsPlayer = r.IsPlayer, Reward = Parts(r.Reward),
            Status = _loc.Get(r.Online ? LocKeys.BoardOnline : LocKeys.BoardOffline),
        }).ToList();

        private string Time(TimeSpan left) => MainScreen.UnlimitedTimer(_loc, left);

        private List<RewardPart> Parts(RewardBundle r)
        {
            var list = new List<RewardPart>();
            if (r.LifeMinutes > 0)
                list.Add(new RewardPart(RewardIcon.Heart, r.LifeMinutes < 60 ? _loc.Get(LocKeys.EventMinutes, r.LifeMinutes)
                    : r.LifeMinutes % 60 == 0 ? _loc.Get(LocKeys.EventHours, r.LifeMinutes / 60)
                    : _loc.Get(LocKeys.LivesUnlimitedHours, r.LifeMinutes / 60, r.LifeMinutes % 60)));
            if (r.Coins > 0) list.Add(new RewardPart(RewardIcon.Coin, _loc.Get(LocKeys.HudCoins, r.Coins)));
            if (r.Hint > 0) list.Add(new RewardPart(RewardIcon.Hint, _loc.Get(LocKeys.EventAmount, r.Hint)));
            if (r.Magnet > 0) list.Add(new RewardPart(RewardIcon.Magnet, _loc.Get(LocKeys.EventAmount, r.Magnet)));
            if (r.ExtraBasket > 0) list.Add(new RewardPart(RewardIcon.ExtraBasket, _loc.Get(LocKeys.EventAmount, r.ExtraBasket)));
            return list;
        }
    }
}
