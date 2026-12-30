using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using ClassicSpins.PrototypeFramework.Application;
using ClassicSpins.PrototypeFramework.Domain;
using ClassicSpins.PrototypeFramework.Presentation;
using ClassicSpins.Rating;
using Cysharp.Threading.Tasks;
using Game.Application;
using Game.Domain;
using Game.Gen;
using Game.Views;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Presentation
{
    /// <summary>The "Are you sure?" answer (CardSlot's RestartConfirmChoice, the part its flows use).</summary>
    public enum RestartConfirmChoice { Back, Confirm }

    /// <summary>What the level complete popup ended with (CardSlot's WinChoice / WinPick).</summary>
    public enum WinChoice { Bonus, Next, Home }

    public readonly struct WinPick
    {
        public readonly WinChoice Choice;
        public readonly int Multiplier;
        public WinPick(WinChoice choice, int multiplier = 0) { Choice = choice; Multiplier = multiplier; }
    }

    /// <summary>
    /// The Gameplay screen controller: Tidy Room's board (<see cref="RoomBoardView"/>) under SqadSort's HUD
    /// (<see cref="GameplayHudView"/>), and SqadSort's popups in the same order —
    /// <list type="bullet">
    /// <item>Intro: the Hard level banner, then the guide of levels 1 and 2.</item>
    /// <item>Win: the rating prompt, the level complete interstitial, Level Up (coin fly, bonus on a rewarded ad), one
    /// level complete offer (Starter Pack / Remove Ads / Gold Brick), then the next level in place.</item>
    /// <item>Lose (the tray is full): Play On for coins or an ad, as often as the player pays (GDD §7.2), then "Are you sure?" —
    /// Restart costs a life; after it the Skip Level offer.</item>
    /// <item>On the board: Fill, the third box and the two extra tray places, each for a rewarded ad (GDD §3).</item>
    /// <item>Boosters (designer GDD 1.5, 2.5): Hint, Magnet and Extra Basket under the room; each unlocks at its level with three
    /// free and a pointer at its tile; one with none left opens its purchase offer (coins, or a rewarded ad). No hint comes by
    /// itself any more: the Hint booster is the only one.</item>
    /// </list>
    /// The attempt is saved after every action, so a closed app goes on where it stopped; leaving it drops the save.
    /// Every flow runs through <see cref="Guard"/>: one at a time, an exception sends the player Home. A plain ctor-injected
    /// controller — never a MonoBehaviour.
    /// </summary>
    public sealed class GameplayScreen : ScreenBase, IGameplayCheatTarget
    {
        private readonly GameplayParam _param;
        private readonly ISceneService _scenes;
        private readonly LevelProgressService _progress;
        private readonly GameplayCheatHook _cheats;   // tester menu (inert without it)
        private readonly IAssetService _assets;
        private readonly IRenderLayerRegistry _layers;
        private readonly ILevelCatalog _levels;
        private readonly RoomSessions _rooms;
        private readonly ILocalizationService _loc;
        private readonly IClock _clock;
        private readonly EconomyTuning _tuning;
        private readonly SettingsPopup _settings;
        private readonly ShopPurchases _shop;
        private readonly IAdsService _ads;
        private readonly PopupUi _popups;
        private readonly AdPacing _adPacing;
        private readonly GameplayBanner _banner;
        private readonly GameFeedback _feedback;
        private readonly TidyRoomRating _rating;
        private readonly IGameTracking _tracking;
        private readonly OfferSchedule _offers;
        private readonly StarterPackPopup _starter;
        private readonly RemoveAdsPopup _removeAds;
        private readonly GoldBrickFlow _goldBrick;
        private readonly NoAdsPopup _noAds;
        private readonly ILog _log;
        private readonly LiveOpsFlow _liveOps;       // designer GDD 7.5, 7.6
        private ItemColor? _eventColor;              // what this level collects for the event, and how many are in their boxes
        private int _eventItems;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();

        private GameObject _boardPrefab, _boardInstance;
        private GameObject _hudPrefab, _hudInstance;
        private RoomBoardView _board;
        private GameplayHudView _hud;
        private readonly IRoomBackdrops _backdrops;
        private readonly IItemArt _art;
        private RoomPresenter _presenter;
        private int _level;
        private RoomSession _session;
        private bool _busy;
        private readonly HashSet<int> _coveredHelpTypes = new HashSet<int>();
        private float _hintUntil = -1f;          // the Hint booster's circle is up until then (unscaled time); -1 = none
        private int _boosterGuidedItem = -1;
        private Booster? _boosterGuide;          // the booster whose tile the unlock pointer is on

        // the guide of levels 1 and 2, until each is won once
        private const string FtueL1Done = "ftue.l1.done";
        private const string FtueL2Done = "ftue.l2.done";
        private const string FtueDrawerDone = "ftue.drawer.done";
        private const string FtueLockDone = "ftue.locked_slot.done";
        private const string FtuePairDone = "ftue.tied_pair.done";
        private const int FtueL1Taps = 2;            // guided taps before the goal bubble (CardSlot: two)
        private const float FtueSettleSeconds = 0.45f;
        private int _guidedItem = -1;                // the only item that takes a tap; -1 = every item
        private bool _guiding;                       // a guided step is coming or up
        private bool _guidedPair;                    // the guided item is one of a tied pair: either takes the tap
        private bool _guidedLock;                    // the guide points at a locked tray place
        private int _guidedDrawer = -1;              // the cabinet the guide points at, -1 = none
        private int _heldItem = -1;                  // the room item a finger rests on (designer GDD 1.2), -1 = none
        private bool _goalShown;                     // the bubble without a target: the next tap closes it

        private const float DialogBeat = 0.3f;   // the beat between the last item landing and a result popup (CardSlot)
        private const float SparkleSeconds = 3f;   // the clean room glitters this long before the win popup (Ethan 2026-12-29)
        private const float MinExcellentSeconds = 1.2f;   // the "Excellent!" beat lasts at least this long, confetti or not
        private const float EventFlyAfter = 0.35f;
        private const double AdRecheckSeconds = 0.5;
        private const float HintCheckSeconds = 0.25f;
        private const string Rv = "RV", Inter = "inter";   // the tracking plan's iaa_type values

        public GameplayScreen(GameplayParam param, ISceneService scenes, LevelProgressService progress, GameplayCheatHook cheats,
            IAssetService assets, IRenderLayerRegistry layers, ILevelCatalog levels, RoomSessions rooms, ILocalizationService loc,
            IClock clock, EconomyTuning tuning, SettingsPopup settings, ShopPurchases shop, PopupUi popups, IAdsService ads,
            AdPacing adPacing, GameplayBanner banner, GameFeedback feedback, TidyRoomRating rating, IGameTracking tracking,
            OfferSchedule offers, StarterPackPopup starter, RemoveAdsPopup removeAds, GoldBrickFlow goldBrick, NoAdsPopup noAds, LiveOpsFlow liveOps, IRoomBackdrops backdrops, IItemArt art, ILog log)
        {
            _param = param; _scenes = scenes; _progress = progress; _cheats = cheats; _assets = assets; _layers = layers;
            _levels = levels; _rooms = rooms; _loc = loc; _clock = clock; _tuning = tuning; _settings = settings; _shop = shop;
            _popups = popups; _ads = ads; _adPacing = adPacing; _banner = banner; _feedback = feedback; _rating = rating;
            _tracking = tracking; _offers = offers; _starter = starter; _removeAds = removeAds; _goldBrick = goldBrick;
            _noAds = noAds; _liveOps = liveOps; _backdrops = backdrops; _art = art; _log = log;
        }

        private LevelState State => _session.State;
        private LevelData Data => _session.State.Data;

        public override async UniTask OnLoadAsync(CancellationToken ct)
        {
            _boardPrefab = await _assets.LoadAsync(AssetKeys.Gameplay.RoomBoard, ct);
            _boardInstance = Object.Instantiate(_boardPrefab, _layers.GetHost(RenderLayers.Ui), false);
            _layers.Stamp(_boardInstance, RenderLayers.Ui);
            _board = _boardInstance.GetComponent<RoomBoardView>();
            _board.ItemTapped += OnItemTapped;
            _board.FillTapped += OnFillTapped;
            _board.UnlockTapped += OnUnlockTapped;
            _board.TraySlotTapped += OnTraySlotTapped;
            _board.BoosterTapped += OnBoosterTapped;
            _board.ItemHeld += OnItemHeld;
            _board.HoldEnded += OnHoldEnded;
            _board.DrawerTapped += OnDrawerTapped;
            _board.LockTapped += OnLockTapped;
            _board.LockOpened += _feedback.TraySlotUnlocked;
            _board.TrayItemTapped += OnTrayItemTapped;
            _board.BoxTapped += OnBoxTapped;
            _board.ItemBoxed += _feedback.ItemBoxed;
            _board.ItemTrayed += _feedback.ItemTrayed;
            _board.BoxCompleted += _feedback.BoxCompleted;
            _presenter = new RoomPresenter(_board, _loc, _backdrops, _art);

            // SqadSort's HUD: the Money Sort GameplayUI, above the board on the same layer
            _hudPrefab = await _assets.LoadAsync(AssetKeys.Gameplay.GameplayHud, ct);
            _hudInstance = Object.Instantiate(_hudPrefab, _layers.GetHost(RenderLayers.Ui), false);
            _layers.Stamp(_hudInstance, RenderLayers.Ui);
            _hud = _hudInstance.GetComponent<GameplayHudView>();
            _hud.SetShown(false);   // no prefab sample values before the first level is drawn
            _hud.RestartPressed += () => Guard(async () => await ConfirmRestart());
            _hud.PausePressed += () => Guard(Pause);
            _hud.ShopPressed += () => Guard(() => OpenShopForCoins(TrackingNames.ShopStore));
        }

        public override void OnEnter()
        {
            _feedback.Music(AudioKeys.MusicGameplay);
            _tracking.ScreenViewed(TrackingNames.ActionPhase);
            _log.Info($"[GameplayScreen] entered. levels={_levels.Count}.");
            _cheats.Attach(this);
            TickLives(_cts.Token).Forget();
            TickBoosterHint(_cts.Token).Forget();
            Guard(() => Restart(_param.Level));
        }

        public override void OnExit()
        {
            _cheats.Detach(this);
            _banner.Hide();
            _cts.Cancel();
            _log.Info("[GameplayScreen] exited.");
        }

        public override void OnBackRequested()
        {
            if (_shop.CloseUI()) return;
            if (_popups.CloseTop()) return;
            if (_popupBack != null) { _popupBack(); return; }
            if (_busy) return;
            Guard(Pause);
        }

        public override UniTask OnUnloadAsync(CancellationToken ct)
        {
            if (_hudInstance != null) Object.Destroy(_hudInstance);
            if (_hudPrefab != null) _assets.Release(_hudPrefab);
            if (_boardInstance != null) Object.Destroy(_boardInstance);
            _presenter?.Dispose();
            if (_boardPrefab != null) _assets.Release(_boardPrefab);
            _cts.Dispose();
            return UniTask.CompletedTask;
        }

        // ------------------------------------------------------------------ flow guard

        // one flow at a time (CardSlot's Guard): a second tap while a popup is up does nothing; a failure goes Home
        private void Guard(Func<UniTask> flow) => Run(flow).Forget();

        private async UniTaskVoid Run(Func<UniTask> flow)
        {
            if (_busy) return;
            _busy = true;
            try { await flow(); }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                _log.Warn($"[GameplayScreen] flow failed on level {_level}: {e.Message}");
                if (!_cts.IsCancellationRequested) GoHome();
            }
            finally { _busy = false; if (!_cts.IsCancellationRequested) Draw(); }

            // a level end the flow itself caused (a Fill that won) or found (a saved attempt that was lost) is handled now, if the
            // attempt still stands there (a restart or a new level in the meantime makes it stale)
            if (_pendingEnd is LevelStatus status)
            {
                _pendingEnd = null;
                if (!_cts.IsCancellationRequested && _session != null && State.Status == status) OnLevelEnded(status);
            }
        }

        private LevelStatus? _pendingEnd;   // a level end raised while _busy

        // ------------------------------------------------------------------ level start

        private void StartLevel(int level)
        {
            _level = level;
            _coveredHelpTypes.Clear();
            EndGuide();
            EndBoosterGuide();
            EndHint();
            _session = _rooms.Open(level);
            var start = _progress.BeginLevel(level);   // GDD §1.3: starting costs no life — leaving the attempt does (LeaveAttempt)
            int content = _tuning.ContentLevel(level, _levels.Count);
            _log.Info($"[GameplayScreen] level {level} (content {content}, {Data.Difficulty}), attempt {start.AttemptNo}"
                + (_session.Resumed ? $", resumed after {State.Actions.Count} actions." : "."));
            _tracking.LevelStarted(level, start.AttemptNo, content);
            ReserveBannerSpace(_banner.LevelStarted(level));   // respect level gating and Remove Ads
            _heldItem = -1;   // a hold from the room before belongs to items that are gone
            _board.HideTooltip();
            _presenter.Show(_session);
            Draw();
            StartEventCounter();
            _hud.SetShown(true);                               // the HUD now carries this level's values
        }

        // designer GDD 7.5: each cleared item of the event's colour flies to a counter; they count only once the level is won
        private void StartEventCounter()
        {
            _eventColor = _liveOps.ActiveColor;
            _eventItems = 0;
            if (_eventColor != null)
                for (int i = 0; i < Data.items.Length; i++)
                    if (!State.InRoom(i) && !State.Tray.Contains(i) && ItemColors.Of(Data, i) == _eventColor) _eventItems++;
            _hud.SetEventCounter(_eventColor is ItemColor c ? (int)c : -1, _loc.Get(LocKeys.EventNumber, _eventItems));
        }

        private void CountEventItems(IReadOnlyList<Fact> facts)
        {
            if (_eventColor == null) return;
            float wait = EventFlyAfter;   // the item lands in its box first
            foreach (var fact in facts)
            {
                if (fact.Kind != FactKind.ItemBoxed || ItemColors.Of(Data, fact.Item) != _eventColor) continue;
                _hud.FlyToEventCounter(_board.BoxRect(fact.Slot), wait, _loc.Get(LocKeys.EventNumber, ++_eventItems));
                wait += 0.12f;
            }
        }

        private void ReserveBannerSpace(bool bannerUp) => _board.SetBottomInset(_hud.ReserveBannerSpace(bannerUp));

        private async UniTask Restart(int level)
        {
            StartLevel(level);
            if (Data.Difficulty != LevelDifficulty.Normal) await ShowHardLevelIntro(_cts.Token);
            if (State.Status == LevelStatus.Lost) { _pendingEnd = LevelStatus.Lost; return; }   // closed on the lose popup: it comes back
            StartGuide();
            UnlockBoosters();
            StartDrawerGuide();
            StartLockGuide();
            StartPairGuide();
        }

        private async UniTask ShowHardLevelIntro(CancellationToken ct)
        {
            var prefab = _hud.HardLevelIntro;
            if (prefab == null) return;
            var intro = Object.Instantiate(prefab, _layers.GetHost(RenderLayers.Popup), false);
            try
            {
                _layers.Stamp(intro.gameObject, RenderLayers.Popup);
                _feedback.HardLevelShown();
                const float fadeIn = 0.25f, fadeOut = 0.35f;
                var border = intro.GetComponent<HardLevelBorderPulse>();
                float duration = border != null ? border.Duration : 1.25f;
                var start = Time.unscaledTime;
                float elapsed;
                do
                {
                    elapsed = Time.unscaledTime - start;
                    intro.alpha = Mathf.Clamp01(Mathf.Min(elapsed / fadeIn, (duration - elapsed) / fadeOut));
                    border?.SetTime(elapsed);
                    await UniTask.Yield(PlayerLoopTiming.Update, ct);
                } while (elapsed < duration);
            }
            finally
            {
                if (intro != null) Object.Destroy(intro.gameObject);
            }
        }

        // ------------------------------------------------------------------ the board

        private void OnItemTapped(int item)
        {
            if (_busy || _session == null || State.Status != LevelStatus.Playing) return;
            if (_guidedItem >= 0 ? item != _guidedItem && (!_guidedPair || State.Partner(item) != _guidedItem) : _guiding) return;   // the guide takes only the tap it points at
            if (_boosterGuide != null) return;                                // the unlock pointer waits for its tile
            if (_boosterGuidedItem >= 0 && item != _boosterGuidedItem) return;
            if (State.IsBlocked(item))
            {
                _feedback.ItemCovered();
                _presenter.ShowCovered(item);
                if (_coveredHelpTypes.Add(Data.items[item].type))
                    Guard(() => ShowCoveredElementHelp(item));
                return;
            }

            if (!State.CanTake(item))   // no tray place for it (a tied pair may need two): only a tap into a box is left
            {
                _feedback.ItemCovered();
                _presenter.ShowTrayFull(item);
                return;
            }

            if (_goalShown || _guidedPair) EndGuide();
            if (State.Partner(item) >= 0)
            {
                _progress.MarkFtueDone(FtuePairDone);
                _feedback.RibbonSnapped();
            }

            if (_boosterGuidedItem >= 0) EndBoosterGuide();
            bool inHint = _board.IsInHintArea(item);   // GDD 1.5: the circle goes once an item inside it is taken
            _feedback.ItemPicked();
            _tracking.Tapped();
            Act(item);
            if (inHint) EndHint();
            if (_guidedItem >= 0) NextGuideStep();
        }

        // Explain a covered item once per type in this attempt; no move, resource spend or ad is requested.
        private async UniTask ShowCoveredElementHelp(int item)
        {
            var data = Data;
            var typeName = data.types[data.items[item].type].name;
            await ShowOfferAsync(typeName, _loc.Get(LocKeys.RoomCovered), string.Empty,
                AdPlacements.RewardedBooster, false, false, _art.For(ItemArt.Key(data, data.items[item])),
                _cts.Token, adOffered: false, tutorialIntro: true, elementHelp: true);
        }

        // designer GDD 1.4, opened by a press (the user's rule): the drawer comes out and its top item stands in it
        private void OnDrawerTapped(int drawer)
        {
            if (_busy || _session == null || State.Status != LevelStatus.Playing || _boosterGuide != null) return;
            if (_guiding && drawer != _guidedDrawer) return;
            if (!State.CanApply(LevelAction.OpenDrawer(drawer)))
            {
                _feedback.ItemCovered();
                _presenter.ShowDrawerStuck(drawer);
                return;
            }

            if (_goalShown || _guidedDrawer >= 0) EndGuide();
            _progress.MarkFtueDone(FtueDrawerDone);
            _feedback.DrawerOpened();
            Act(LevelAction.OpenDrawer(drawer));
        }

        // designer GDD 1.4: a locked tray place only says how many boxes open it; no ad does
        private void OnLockTapped(int left)
        {
            if (_guidedLock)
            {
                EndGuide();
                _progress.MarkFtueDone(FtueLockDone);
            }

            if (!CanShowTip) return;
            _feedback.ItemCovered();
            _presenter.ShowLockTip(left);
        }

        // designer GDD 2.4: the first tied pair that can be taken is pointed at; a tap on either item goes on
        private void StartPairGuide()
        {
            if (_guiding || _boosterGuide != null || Data.pairs.Length == 0 || _progress.IsFtueDone(FtuePairDone)) return;
            int pair = Array.FindIndex(Data.pairs, p => State.Partner(p.a) >= 0 && State.CanTake(p.a));
            if (pair < 0) return;
            _guiding = true;
            _board.LockDrag(true);
            ShowPairGuide(_session, Data.pairs[pair].a, Data.pairs[pair].b).Forget();
        }

        private async UniTaskVoid ShowPairGuide(RoomSession session, int a, int b)
        {
            _board.ScrollTo(a);
            if (await UniTask.Delay(TimeSpan.FromSeconds(FtueSettleSeconds), DelayType.UnscaledDeltaTime, cancellationToken: _cts.Token)
                    .SuppressCancellationThrow()) return;
            if (await UniTask.WaitUntil(() => !_guiding || _session != session || !_board.IsScrolling, cancellationToken: _cts.Token)
                    .SuppressCancellationThrow()) return;
            if (!_guiding || _session != session) return;
            _guidedItem = a;
            _guidedPair = true;
            _hud.ShowTutorial(_board.ItemsRect(a, b), _loc.Get(LocKeys.FtueTiedPair));
        }

        // designer GDD 2.4: the first locked place the player meets is pointed at; a tap on it goes on
        private void StartLockGuide()
        {
            if (_guiding || _boosterGuide != null || State.LockedSlots().Length == 0 || _progress.IsFtueDone(FtueLockDone)) return;
            _guiding = true;
            _board.LockDrag(true);
            ShowLockGuide(_session).Forget();
        }

        private async UniTaskVoid ShowLockGuide(RoomSession session)
        {
            if (await UniTask.Delay(TimeSpan.FromSeconds(FtueSettleSeconds), DelayType.UnscaledDeltaTime, cancellationToken: _cts.Token)
                    .SuppressCancellationThrow()) return;
            if (!_guiding || _session != session) return;
            _guidedLock = true;
            _hud.ShowTutorial(_board.LockRect(), _loc.Get(LocKeys.FtueLockedSlot));
        }

        // designer GDD 2.4: the first cabinet the player meets is pointed at, with its line
        private void StartDrawerGuide()
        {
            if (_guiding || _boosterGuide != null || State.DrawerCount == 0 || _progress.IsFtueDone(FtueDrawerDone)) return;
            if (!State.CanApply(LevelAction.OpenDrawer(0))) return;
            _guiding = true;
            _board.LockDrag(true);
            ShowDrawerGuide(_session).Forget();
        }

        private async UniTaskVoid ShowDrawerGuide(RoomSession session)
        {
            _board.ScrollTo(State.DrawerTop(0));
            if (await UniTask.Delay(TimeSpan.FromSeconds(FtueSettleSeconds), DelayType.UnscaledDeltaTime, cancellationToken: _cts.Token)
                    .SuppressCancellationThrow()) return;
            if (await UniTask.WaitUntil(() => !_guiding || _session != session || !_board.IsScrolling, cancellationToken: _cts.Token)
                    .SuppressCancellationThrow()) return;
            if (!_guiding || _session != session) return;
            _guidedDrawer = 0;
            _hud.ShowTutorial(_board.DrawerRect(0), _loc.Get(LocKeys.FtueDrawer));
        }

        private void Act(int action)
        {
            int waiting = State.Tray.Count;
            var facts = _session.Do(action);
            _presenter.Play(facts);
            CountEventItems(facts);
            if (State.Status != LevelStatus.Playing) { OnLevelEnded(State.Status); return; }
            // designer GDD 1.2: the tray has just reached its last free place; or it is full, and only items for a box are left
            if (State.Tray.Count > waiting && State.Tray.Count == State.TraySlots - 1)
            {
                _presenter.ShowLastSlot();
                _feedback.TrayWarning();
            }
            else if (State.Tray.Count > waiting && State.TrayFull)
            {
                _presenter.ShowTrayFull(-1);
                _feedback.TrayWarning();
            }
        }

        // designer GDD 1.2 tooltips: they only show, so any moment of play allows them but a guided step
        private bool CanShowTip => !_busy && _session != null && State.Status == LevelStatus.Playing && !_guiding && _boosterGuide == null;

        private void OnItemHeld(int item)
        {
            if (!CanShowTip || !State.InRoom(item)) return;
            OnHoldEnded();
            _heldItem = item;
            _presenter.ShowHeld(item);
        }

        private void OnHoldEnded()
        {
            if (_heldItem < 0) return;
            _presenter.HideHeld(_heldItem);
            _heldItem = -1;
        }

        private void OnTrayItemTapped(int item)
        {
            if (CanShowTip) _presenter.ShowTrayTip(item);
        }

        private void OnBoxTapped(int slot)
        {
            if (CanShowTip) _presenter.ShowBoxTip(slot);
        }

        // Fill, the third box, one more tray place: each for a rewarded ad. An ad that fails or is closed early changes nothing
        private void OnFillTapped(int slot)
        {
            if (_board.IsBoxIdle(slot))   // a box on its way out or in is not the one the player means
                WatchAdThen(LevelAction.Fill(slot), AdPlacements.RewardedFillBox, TrackingNames.FillBox, "fill");
        }

        private void OnUnlockTapped() =>
            WatchAdThen(LevelAction.UnlockSlot, AdPlacements.RewardedUnlockBox, TrackingNames.UnlockBox, "box");

        private void OnTraySlotTapped() =>
            WatchAdThen(LevelAction.AddTraySlot, AdPlacements.RewardedTraySlot, TrackingNames.TraySlot, "tray_slot");

        private void WatchAdThen(int action, AdPlacement placement, string trackedAs, string reward)
        {
            if (_guiding || _boosterGuide != null || _session == null || !State.CanApply(action)) return;
            Guard(async () =>
            {
                if (!await Rewarded(placement, trackedAs, Reward(reward, 1))) return;
                _log.Info($"[GameplayScreen] {reward} on level {_level}.");
                Act(action);
            });
        }

        // ------------------------------------------------------------------ boosters (designer GDD 1.5, 2.5)

        private static readonly Booster[] BoosterBar = { Booster.Hint, Booster.Magnet, Booster.ExtraBasket };   // the tiles' order

        private void OnBoosterTapped(int index)
        {
            if (index < 0 || index >= BoosterBar.Length) return;
            var id = BoosterBar[index];
            if (_busy || _guiding || _boosterGuidedItem >= 0 || _session == null || State.Status != LevelStatus.Playing) return;
            if (_boosterGuide != null && _boosterGuide != id) return;   // the unlock pointer takes only its own tile
            if (!_progress.IsUnlocked(id))
            {
                _board.ShowToast(_loc.Get(LocKeys.BoosterLocked, _progress.BoosterUnlockLevel(id)));
                return;
            }

            bool guided = _boosterGuide == id;
            EndBoosterGuide();
            var refused = Refusal(id);
            if (refused != null)
            {
                if (refused.Length > 0) _board.ShowToast(refused);
                return;
            }

            // a Retry with Booster gift is used before the inventory (designer GDD 7.4)
            bool free = id == Booster.ExtraBasket && _progress.HasFreeExtraBasket(_level);
            if (!free && _progress.Boosters(id) <= 0) { Guard(() => BuyBooster(id)); return; }
            if (free ? !_progress.UseFreeExtraBasket(_level) : !_progress.TryUseBooster(id)) return;   // not saved: nothing used
            _log.Info($"[GameplayScreen] booster {id} on level {_level}.");
            switch (id)
            {
                case Booster.Hint: ShowHint(); break;
                case Booster.Magnet: _feedback.ItemPicked(); Act(LevelAction.Magnet); break;
                case Booster.ExtraBasket: _feedback.ItemPicked(); Act(LevelAction.ExtraBasket); break;
            }

            DrawBoosters();
            if (guided && id == Booster.Hint) ShowBoosterItemGuide().Forget();
        }

        // The Hint pans the room to its item: the spot waits for the pan, or it lights a stale place and its shades take every
        // tap. An item that cannot be taken, or is not in view after the pan, gets no spot: the player goes on unguided.
        private async UniTaskVoid ShowBoosterItemGuide()
        {
            int item = AutoPlayer.FindHint(State);
            if (item < 0 || State.IsBlocked(item) || !State.CanTake(item)) return;
            var session = _session;
            _boosterGuidedItem = item;
            _board.LockDrag(true);
            if (await UniTask.WaitUntil(() => _boosterGuidedItem != item || _session != session || !_board.IsScrolling,
                    cancellationToken: _cts.Token).SuppressCancellationThrow()) return;
            if (_boosterGuidedItem != item || _session != session) return;   // taken meanwhile, or another attempt started
            if (!_board.IsInView(item)) { EndBoosterGuide(); return; }
            _hud.ShowBoosterTutorial(_board.ItemRect(item), _loc.Get(LocKeys.BoosterGuideItem), false);
        }

        // why the booster cannot work now (shown as a toast; "" = say nothing), or null when it can
        private string Refusal(Booster id)
        {
            switch (id)
            {
                case Booster.Hint:
                    return _board.HintAreaShown || AutoPlayer.FindHint(State) < 0 ? string.Empty : null;
                case Booster.Magnet:
                    return State.CanApply(LevelAction.Magnet) ? null : _loc.Get(LocKeys.BoosterMagnetNone);
                default:
                    if (State.ExtraBasketUsed) return _loc.Get(LocKeys.BoosterExtraBasketUsed);
                    return State.CanApply(LevelAction.ExtraBasket) ? null : _loc.Get(LocKeys.BoosterExtraBasketNone);
            }
        }

        private void ShowHint()
        {
            int item = AutoPlayer.FindHint(State);
            if (item < 0) return;
            _board.ShowHintArea(item);
            _hintUntil = Time.unscaledTime + (float)_tuning.HintBoosterSeconds;
        }

        private void EndHint()
        {
            _hintUntil = -1f;
            if (_board == null) return;
            _board.HideHint();
            DrawBoosters();
        }

        // the Hint's circle lasts HintBoosterSeconds unless an item inside it is taken first
        private async UniTaskVoid TickBoosterHint(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                if (await UniTask.Delay(TimeSpan.FromSeconds(HintCheckSeconds), DelayType.UnscaledDeltaTime, cancellationToken: ct)
                        .SuppressCancellationThrow()) return;
                if (_hintUntil >= 0f && Time.unscaledTime >= _hintUntil) EndHint();
            }
        }

        private void DrawBoosters()
        {
            if (_board == null || _session == null) return;
            var tiles = new BoosterTileVisual[BoosterBar.Length];
            for (int i = 0; i < tiles.Length; i++)
            {
                var id = BoosterBar[i];
                int n = _progress.Boosters(id) + (id == Booster.ExtraBasket && _progress.HasFreeExtraBasket(_level) ? 1 : 0);
                bool open = _progress.IsUnlocked(id);
                tiles[i] = new BoosterTileVisual
                {
                    Locked = open ? null : _loc.Get(LocKeys.BoosterLevel, _progress.BoosterUnlockLevel(id)),
                    Badge = open && n > 0 ? _loc.Get(LocKeys.HudCoins, n) : null,
                    Active = id == Booster.Hint && _board.HintAreaShown,
                };
            }

            _board.SetBoosters(tiles);
        }

        // GDD 2.5: a booster unlocks on the first level at or past its level, three free; a pointer on its tile with its line
        private void UnlockBoosters()
        {
            var now = _progress.UnlockBoostersFor(_level);
            DrawBoosters();
            if (now.Length == 0 || _guiding) return;
            foreach (var id in now) _log.Info($"[GameplayScreen] booster {id} unlocked on level {_level}.");
            ShowBoosterGuide(now[0]).Forget();
        }

        private async UniTaskVoid ShowBoosterGuide(Booster id)
        {
            var session = _session;
            _boosterGuide = id;
            _board.LockDrag(true);
            if (await UniTask.Delay(TimeSpan.FromSeconds(FtueSettleSeconds), DelayType.UnscaledDeltaTime, cancellationToken: _cts.Token)
                    .SuppressCancellationThrow()) return;
            if (_boosterGuide != id || _session != session) return;
            try
            {
                var choice = await ShowOfferAsync(_loc.Get(BoosterName(id)).ToUpperInvariant(), _loc.Get(BoosterTip(id)),
                    string.Empty, AdPlacements.RewardedBooster, false, false,
                    _board.BoosterIcon(Array.IndexOf(BoosterBar, id)), _cts.Token, false, true);
                if (_session != session || _boosterGuide != id) return;
                if (choice != LoseChoice.ReviveCoins) { EndBoosterGuide(); return; }
                ShowBoosterPointer(id);
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                EndBoosterGuide();
                _log.Warn($"[GameplayScreen] booster introduction failed: {e.Message}");
            }
        }

        private void ShowBoosterPointer(Booster id)
        {
            // Extra Basket ends at its introduction; it has no guided use or item-selection step.
            if (id == Booster.ExtraBasket) { EndBoosterGuide(); return; }
            _boosterGuide = id;
            _board.LockDrag(true);
            _hud.ShowBoosterTutorial(_board.BoosterRect(Array.IndexOf(BoosterBar, id)),
                _loc.Get(LocKeys.BoosterGuideTap, _loc.Get(BoosterName(id)).ToUpperInvariant()), true);
        }

        private void EndBoosterGuide()
        {
            if (_boosterGuide == null && _boosterGuidedItem < 0) return;
            _boosterGuide = null;
            _boosterGuidedItem = -1;
            if (_board != null) _board.LockDrag(false);
            if (_hud != null) _hud.HideTutorial();
        }

        private static LocKey BoosterName(Booster id) =>
            id == Booster.Hint ? LocKeys.BoosterHintName : id == Booster.Magnet ? LocKeys.BoosterMagnetName : LocKeys.BoosterExtraBasketName;

        private static LocKey BoosterTip(Booster id) =>
            id == Booster.Hint ? LocKeys.BoosterHintTip : id == Booster.Magnet ? LocKeys.BoosterMagnetTip : LocKeys.BoosterExtraBasketTip;

        // none left: 3 for coins (short ⇒ the Store, then back here) or 1 for a rewarded ad; ✕ closes and nothing changes
        private async UniTask BuyBooster(Booster id)
        {
            while (true)
            {
                bool adReady = await AdReady(AdPlacements.RewardedBooster);
                long price = _progress.BoosterCoinPrice(id);
                string message = _loc.Get(BoosterTip(id));
                var choice = await ShowOfferAsync(_loc.Get(BoosterName(id)).ToUpperInvariant(), message, _loc.Get(LocKeys.LoseRevivePrice, price),
                    AdPlacements.RewardedBooster, adReady, false, _board.BoosterIcon(Array.IndexOf(BoosterBar, id)), _cts.Token);
                switch (choice)
                {
                    case LoseChoice.ReviveCoins:
                        if (_progress.Coins < price) { await OpenShopForCoins(TrackingNames.BoosterBuy); continue; }
                        if (!_progress.TryBuyBooster(id)) continue;
                        _feedback.Coins();
                        ShowBoosterPointer(id);
                        return;
                    case LoseChoice.ReviveAd:
                        if (!await Rewarded(AdPlacements.RewardedBooster, TrackingNames.BoosterBuy, Reward(TrackingNames.Booster(id), _tuning.BoosterAdAmount))) continue;
                        _progress.GrantBoosterFromAd(id);
                        ShowBoosterPointer(id);
                        return;
                    default:
                        return;
                }
            }
        }

        // ------------------------------------------------------------------ HUD (CardSlot's Draw / ShowLives)

        private void Draw()
        {
            if (_hud == null || _session == null) return;
            string level = _loc.Get(LocKeys.GameplayLevel, _level);
            _hud.SetHud(level, _loc.Get(LocKeys.HudCoins, _progress.Coins));
            _hud.SetHardLevel(Data.Difficulty != LevelDifficulty.Normal, level,
                _loc.Get(Data.Difficulty == LevelDifficulty.SuperHard ? LocKeys.GameplaySuperHard : LocKeys.GameplayHard));
            ShowLives();
            DrawBoosters();
        }

        private void ShowLives()
        {
            var now = _clock.UtcNow;
            var unlimited = _progress.UnlimitedLivesLeft(now);
            if (unlimited > TimeSpan.Zero) { _hud.SetLives(_loc.Get(LocKeys.LivesUnlimited), MainScreen.UnlimitedTimer(_loc, unlimited)); return; }
            var left = _progress.NextLifeIn(now);
            _hud.SetLives(_loc.Get(LocKeys.LivesCount, _progress.Lives(now)),
                left <= TimeSpan.Zero ? _loc.Get(LocKeys.LivesFull) : _loc.Get(LocKeys.LivesTimer, (int)left.TotalMinutes, left.Seconds));
        }

        private async UniTaskVoid TickLives(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                if (await UniTask.Delay(TimeSpan.FromSeconds(1), ignoreTimeScale: true, cancellationToken: ct).SuppressCancellationThrow()) return;
                if (_hud != null) ShowLives();
            }
        }

        // ------------------------------------------------------------------ level end

        private void OnLevelEnded(LevelStatus status)
        {
            if (_busy) { _pendingEnd = status; return; }   // Run picks it up when the running flow ends
            if (status == LevelStatus.Won) Guard(() => Won());
            else if (status == LevelStatus.Lost) Guard(Lost);
        }

        // let the last items land, then the beat before a result popup
        private async UniTask AnimationsDone()
        {
            await UniTask.WaitUntil(() => _presenter.IsIdle, cancellationToken: _cts.Token);
            await UniTask.Delay(TimeSpan.FromSeconds(DialogBeat), DelayType.UnscaledDeltaTime, cancellationToken: _cts.Token);
        }

        // the room is clean: it glitters, with its sound, before anything covers it
        private async UniTask RoomSparkle()
        {
            _feedback.RoomCleaned();
            _board.Sparkle(SparkleSeconds);
            await UniTask.Delay(TimeSpan.FromSeconds(SparkleSeconds), DelayType.UnscaledDeltaTime, cancellationToken: _cts.Token);
        }

        // ------------------------------------------------------------------ win (CardSlot)

        /// <param name="skipped">The level was skipped (an ad after a lose-restart) and already counted as won; null = a real win.</param>
        /// <param name="afterAd">The skip was paid with a rewarded ad: no interstitial at this level end (Money Sort).</param>
        private async UniTask Won(WinInfo? skipped = null, bool afterAd = false)
        {
            EndGuide();
            EndBoosterGuide();
            EndHint();
            if (skipped == null && _level == 1) _progress.MarkFtueDone(FtueL1Done);   // the level 1 guide does not come back
            if (skipped == null && _level == 2) _progress.MarkFtueDone(FtueL2Done);   // nor the level 2 one
            var win = skipped ?? _progress.CompleteLevel(_level, _levels.Count, Data.Difficulty);   // progress + the plain reward persisted first (G19)
            var gains = win.Saved ? _liveOps.LevelWon(Data.items.Length, ItemColors.CountIn(Data), skipped != null) : default;
            if (skipped != null) _tracking.LevelSkipped(_level, _level + 1);
            else _tracking.LevelCompleted(_level, _level + 1, win.Reward);
            await AnimationsDone();
            if (skipped == null) await RoomSparkle();   // a skipped room is not clean
            _tracking.ScreenViewed(TrackingNames.EndingPhase);
            _banner.Hide();   // no banner on the win screen (Ethan 2026-12-14); the next level's start shows it again
            Draw();
            // the rating prompt comes before the win popup and owns this level end's interstitial: closed without rating ⇒ the
            // interstitial now; rated ⇒ none
            var rating = await Rating();
            bool interstitial = rating == RatingResult.Closed && !afterAd && await Interstitial();
            if (rating == RatingResult.NotShown && !afterAd) interstitial = await MaybeInterstitial(_level);
            int destination = win.Saved ? win.NextLevel : _level;
            bool nextHard = _levels.GetLevel(_tuning.ContentLevel(destination, _levels.Count)).Difficulty != LevelDifficulty.Normal;
            // Squad Sort GDD §2.2: levels 1–5 only "Excellent!", 6–10 the popup with Next Level, 11+ also the Bonus reward
            var screen = _tuning.WinScreenAt(_level);
            const int bonusMultiplier = 2; // Rewarded win always doubles the normal reward.
            // Squad Sort GDD §7.4: a skip pays the level coins, never the bonus; §1.3: past today's ad limit the button hides
            bool bonus = screen == WinScreen.NextAndBonus && bonusMultiplier > 1 && win.Reward > 0 && skipped == null
                && _progress.WinBonusesLeft(_clock.UtcNow) > 0;
            bool adReady = bonus && await AdReady(AdPlacements.RewardedWinDouble);
            var next = win.Final ? _loc.Get(LocKeys.WinPlayAgain) : _loc.Get(LocKeys.GameplayLevel, destination);

            async UniTask<bool> PayBonus(int multiplier)
            {
                long extra = (long)win.Reward * Math.Max(0, multiplier - 1);
                if (!await Rewarded(AdPlacements.RewardedWinDouble, TrackingNames.FreeCoins, Reward(TrackingNames.Coins, extra))) return false;
                _progress.GrantWinBonus(win.Reward, multiplier, _clock.UtcNow);
                return true;
            }

            var result = await ShowLevelUp(win.Reward, next, screen != WinScreen.ExcellentOnly, bonus ? bonusMultiplier : 0, adReady,
                nextHard, PayBonus, gains.Board, gains.Event);
            if (result.Choice == WinChoice.Home || _liveOps.MustGoHome) { GoHome(); return; }
            Draw();
            await LevelCompleteOffer(interstitial);
            // a win costs nothing; only a stored 0 (unlimited lives ran out during the level) sends the player to Out of Lives on Home
            if (_progress.Lives(_clock.UtcNow) <= 0) { GoHome(TrackingNames.NextLevel); return; }
            await Restart(destination);
        }

        private async UniTask<bool> MaybeInterstitial(int levelJustWon)
        {
            if (!_adPacing.ShouldShowAfterWin(levelJustWon, _clock.UtcNow)) return false;
            return await Interstitial();
        }

        private UniTask<bool> Interstitial() => Interstitial(AdPlacements.InterstitialLevelEnd, TrackingNames.LevelComplete);

        // the revive offer was declined and Restart confirmed: the lose interstitial first, when the pacing allows it
        private async UniTask LoseInterstitial()
        {
            if (!_adPacing.ShouldShowAfterLose(_level, _clock.UtcNow)) return;
            try { await Interstitial(AdPlacements.InterstitialLevelFail, TrackingNames.LevelFail); }
            catch (Exception e) when (!(e is OperationCanceledException))
            {
                _log.Warn($"[GameplayScreen] lose interstitial failed on level {_level}: {e.Message}");   // never strand the player
            }
        }

        private async UniTask<bool> Interstitial(AdPlacement placement, string trackedAs)
        {
            if (_shop.RemoveAdsOwned) return false;          // Remove Ads owners never see an interstitial
            if (!await AdReady(placement)) return false;     // not ready: never block the player
            _tracking.AdStarted(Inter, trackedAs);
            var shown = await _ads.ShowAsync(placement, _cts.Token);
            if (shown == AdResult.Shown || shown == AdResult.Rewarded)
            {
                _adPacing.RecordInterstitialShown(_clock.UtcNow);
                _offers.InterstitialShown();   // counts toward the next Remove Ads popup
                _tracking.AdCompleted(Inter, trackedAs, null);
                return true;
            }

            _tracking.AdFailed(Inter, trackedAs);
            return false;
        }

        // at most one offer popup per level complete: the Starter Pack, else Remove Ads after an interstitial, else the Gold Brick
        private async UniTask LevelCompleteOffer(bool afterInterstitial)
        {
            if (_offers.TakeExpiredGoldBrick(_clock.UtcNow, out bool wasShown)) _tracking.RvPopupExpired(TrackingNames.GoldBrickRv, wasShown);
            switch (_offers.AtLevelComplete(_level, afterInterstitial, _shop.RemoveAdsOwned, _clock.UtcNow))
            {
                case Game.Application.LevelCompleteOffer.Starter:
                    await _starter.ShowAsync(_cts.Token);
                    break;
                case Game.Application.LevelCompleteOffer.RemoveAds:
                    await _removeAds.ShowAsync(_cts.Token);
                    break;
                case Game.Application.LevelCompleteOffer.GoldBrick:
                    await _goldBrick.ShowAsync(_cts.Token);
                    break;
            }

            Draw();   // a purchase changed the coins on the HUD
        }

        // the prompt is a courtesy: a failure inside it is logged and the level end goes on as if it never came
        private async UniTask<RatingResult> Rating()
        {
            try { return (await _rating.TryPromptAsync(_level, _cts.Token)).Result; }
            catch (Exception e) when (!(e is OperationCanceledException))
            {
                _log.Warn($"[GameplayScreen] rating prompt failed after level {_level}: {e.Message}");
                return RatingResult.NotShown;
            }
        }

        /// <param name="panel">False: the "Excellent!" beat alone, then the next level (GDD §2.2, levels 1–5).</param>
        /// <param name="bonusMultiplier">The Bonus reward's coin multiplier; 0 hides the Bonus button.</param>
        private async UniTask<WinPick> ShowLevelUp(int reward, string next, bool panel, int bonusMultiplier, bool adReady, bool nextHard,
            Func<int, UniTask<bool>> payBonus, BoardGain board, CollectionGain gain)
        {
            var ct = _cts.Token;
            var prefab = await _assets.LoadAsync(AssetKeys.UI.LevelUpUI, ct);
            GameObject instance = null;
            LevelUpUI ui = null;
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var token = lifetime.Token;
            var choice = new UniTaskCompletionSource<WinPick>();
            bool picked = false;
            bool offerBonus = panel && reward > 0 && bonusMultiplier > 1;   // GDD §1.3: Bonus = a rewarded ad for ×multiplier
            long walletShown = 0;   // what the popup's wallet shows; the coins count it up as they land
            Action back = () => Finish(WinChoice.Home);
            try
            {
                instance = Object.Instantiate(prefab, _layers.GetHost(RenderLayers.Popup), false);
                _layers.Stamp(instance, RenderLayers.Popup);
                ui = instance.GetComponent<LevelUpUI>();
                ui.Init(null);
                ui.SetCoinFlyTarget(_hud.CoinFlyTarget);
                ui.SetLabel("WinTitle", _loc.Get(LocKeys.WinTitle));
                ui.SetData(next, -1, null, (Action)(() => FlyThen(false, reward, WinChoice.Next, 0)), null,
                    new LevelUpRewardOffer(reward, null, null, reward <= 0));
                ui.SetHardContinue(false);
                ui.SetWinCelebration(_progress.WinCelebrationTier);
                ui.SetButtonLabel("_continueButton", _loc.Get(LocKeys.WinNext));
                ui.SetLabel("_coinRewardText", _loc.Get(LocKeys.HudCoins, reward));
                walletShown = Math.Max(0, _progress.Coins - Math.Max(0, reward));   // the reward is saved; it flies in on Next / Bonus
                ui.SetLabel("Wallet", _loc.Get(LocKeys.HudCoins, walletShown));
                ui.SetButtonLabel("_rewardedCoinButton", _loc.Get(LocKeys.WinBonus));
                var bonusButton = ui.Control("_rewardedCoinButton");
                bonusButton.gameObject.SetActive(offerBonus);
                // no needle wheel any more (GDD §1.3, Figma FTUE Win flow): a plain button paying a fixed multiplier
                ui.SetExternalBonus(null, offerBonus ? BonusTotal() : _loc.Get(LocKeys.WinBonus), adReady, () => PickBonus().Forget());
                ui.Show();
                // GDD §2.2: "Excellent!" with confetti first; the Level Complete popup opens when the confetti ends
                ui.SetCelebrating(true);
                _feedback.Won(_progress.WinCelebrationTier);
                if (await UniTask.Delay(TimeSpan.FromSeconds(Math.Max(MinExcellentSeconds, ui.CelebrationSeconds)),
                        DelayType.UnscaledDeltaTime, cancellationToken: token).SuppressCancellationThrow())
                    ct.ThrowIfCancellationRequested();
                if (panel)
                {
                    // designer GDD 7.6: the Leaderboard first, then the event (its popup the first time, else a banner under the card)
                    if (board != null) await _liveOps.ShowBoardGainAsync(ui.Face, board, ct);
                    bool eventShown = gain != null && await _liveOps.ShowFirstEventGainAsync(ui.Face, gain, ct);
                    ui.SetCelebrating(false);
                    if (gain != null && !eventShown) _liveOps.ShowEventBanner(ui.transform, ui.Face, gain);

                    _popupBack = back;
                    if (offerBonus) WatchAd().Forget();
                }
                else Finish(WinChoice.Next);   // levels 1–5: the coins were added quietly; the next level loads
                var result = await choice.Task.AttachExternalCancellation(ct);
                lifetime.Cancel();
                var hidden = new UniTaskCompletionSource();
                ui.HideWithCompletion(() => hidden.TrySetResult());
                await hidden.Task.AttachExternalCancellation(ct);
                return result;
            }
            finally
            {
                lifetime.Cancel();
                if (_popupBack == back) _popupBack = null;
                if (ui != null) ui.Animation?.Stop();
                if (instance != null) Object.Destroy(instance);
                _assets.Release(prefab);
            }

            void Finish(WinChoice result)
            {
                if (picked) return;
                picked = true;
                choice.TrySetResult(new WinPick(result));
            }

            // Money Sort's level complete coin fly: the coins leave the pressed button, the wallet counts up as they land
            void FlyThen(bool fromBonus, long amount, WinChoice result, int multiplier)
            {
                if (picked && !fromBonus) return;
                picked = true;
                if (amount <= 0 || ui == null) { choice.TrySetResult(new WinPick(result, multiplier)); return; }
                long from = walletShown, to = _progress.Coins;
                _feedback.Coins();
                ui.PlayCoinFly(fromBonus, (int)Math.Min(amount, int.MaxValue),
                    (landed, all) => ui.SetLabel("Wallet", _loc.Get(LocKeys.HudCoins, from + (to - from) * landed / Math.Max(1, all))),
                    () => { ui.SetLabel("Wallet", _loc.Get(LocKeys.HudCoins, to)); walletShown = to; choice.TrySetResult(new WinPick(result, multiplier)); });
            }

            string BonusTotal() => _loc.Get(LocKeys.HudCoins, (long)reward * bonusMultiplier);

            // the Bonus button follows the ad fill while the popup is up
            async UniTask WatchAd()
            {
                while (!token.IsCancellationRequested)
                {
                    if (await UniTask.Delay(TimeSpan.FromSeconds(AdRecheckSeconds), DelayType.UnscaledDeltaTime,
                            cancellationToken: token).SuppressCancellationThrow()) return;
                    if (picked) continue;
                    bool ready = await _ads.IsReadyAsync(AdPlacements.RewardedWinDouble);
                    if (token.IsCancellationRequested || picked || ready == adReady) continue;
                    adReady = ready;
                    ui.SetExternalBonusEnabled(ready);
                }
            }

            async UniTask PickBonus()
            {
                if (picked || !offerBonus || !adReady) return;
                picked = true;
                int multiplier = bonusMultiplier;
                ui.SetExternalBonusInteractable(false);
                if (await UniTask.Delay(TimeSpan.FromSeconds(_tuning.WinBonusAdDelaySeconds),
                    DelayType.UnscaledDeltaTime, cancellationToken: token).SuppressCancellationThrow()) return;
                if (!await payBonus(multiplier))
                {
                    // Squad Sort GDD §1.3: an ad closed early or failed pays the base reward only, and the level moves on
                    if (token.IsCancellationRequested) return;
                    FlyThen(true, reward, WinChoice.Next, 0);
                    return;
                }

                FlyThen(true, (long)reward * multiplier, WinChoice.Bonus, multiplier);
            }
        }

        // ------------------------------------------------------------------ lose (the tray is full)

        private async UniTask Lost()
        {
            EndGuide();
            EndBoosterGuide();
            EndHint();
            await AnimationsDone();
            _tracking.ScreenViewed(TrackingNames.EndingPhase);
            _feedback.Lost();
            bool intro = true;   // the "Oops!" banner drops in once, when the attempt is lost
            while (true)
            {
                // designer GDD 1.3: one revive by rewarded ad per attempt, then only coins; the picture is the free Magnet
                bool adOffered = State.AdRevives < _tuning.ReviveMaxAdsPerAttempt;
                bool adReady = adOffered && await AdReady(AdPlacements.RewardedRevive);
                long price = _tuning.RevivePriceAfter(State.Revives);
                var offer = await ShowOfferAsync(_loc.Get(LocKeys.LosePlayOn), _loc.Get(LocKeys.LosePlayOnMessage),
                    _loc.Get(LocKeys.LoseRevivePrice, price), AdPlacements.RewardedRevive, adReady, intro,
                    _board.BoosterIcon(Array.IndexOf(BoosterBar, Booster.Magnet)), _cts.Token, adOffered);
                intro = false;
                switch (offer)
                {
                    case LoseChoice.ReviveCoins:
                        if (_progress.Coins < price) { await OpenShopForCoins(TrackingNames.Revive); continue; }
                        if (!_progress.TrySpendCoins(price, TrackingNames.Revive)) continue;
                        PlayOn(LevelAction.PlayOnWithCoins);
                        return;
                    case LoseChoice.ReviveAd:
                        if (!adOffered) continue;
                        if (!await Rewarded(AdPlacements.RewardedRevive, TrackingNames.Revive, Reward("revive", 1))) continue;
                        PlayOn(LevelAction.PlayOnWithAd);
                        return;
                }

                // declined: "Are you sure?"
                var choice = await Confirm(home: false);
                if (choice == null) return;
                if (choice.Value != RestartConfirmChoice.Confirm) continue;   // ✕: back to the offer (Money Sort)
                _tracking.LevelFailed();
                _progress.RecordLoss(_level);
                SpendLeaveLife();   // before the ad: a player who quits during it must still lose the heart
                await LoseInterstitial();
                await LeaveAttempt(home: false, TrackingNames.LoseRestart, lifeSpent: true);
                return;
            }
        }

        // the revive's free Extra Basket and Magnet play like the boosters do
        private void PlayOn(int action)
        {
            _feedback.ItemPicked();
            Act(action);
        }

        // Money Sort's Out of Space card: Play On after a loss, and a booster's purchase offer (its picture over the tray preview)
        private async UniTask<LoseChoice> ShowOfferAsync(string title, string message, string price, AdPlacement placement, bool adReady,
            bool intro, Sprite picture, CancellationToken ct, bool adOffered = true, bool tutorialIntro = false, bool elementHelp = false)
        {
            var prefab = await _assets.LoadAsync(AssetKeys.UI.OutOfSpaceUI, ct);
            GameObject instance = null;
            using var watching = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var choice = new UniTaskCompletionSource<LoseChoice>();
            Action back = () => choice.TrySetResult(LoseChoice.Decline);
            try
            {
                instance = Object.Instantiate(prefab, _layers.GetHost(RenderLayers.Popup), false);
                _layers.Stamp(instance, RenderLayers.Popup);
                var ui = instance.GetComponent<OutOfSpaceUI>();
                _popupBack = back;
                ui.Init(null);
                ui.SetData(new OutOfSpaceOffer(0, 0, () => choice.TrySetResult(LoseChoice.ReviveCoins),
                    adOffered ? () => choice.TrySetResult(LoseChoice.ReviveAd) : (Action)null, back, intro));
                ui.SetLabel("coinPriceText", price);
                ui.SetLabel("@Card/Header/Title", title);
                ui.SetLabel("@Card/Message", message.Replace("\\n", "\n"));
                ui.SetButtonLabel("adButton", _loc.Get(LocKeys.LosePlayOnFree));
                if (elementHelp) ui.SetElementPresentation(picture);
                else if (picture != null)
                    ui.SetBoosterPresentation(picture, _loc.Get(LocKeys.BoosterBuyQuantity, _tuning.BoosterCoinAmount),
                        _loc.Get(LocKeys.BoosterBuyQuantity, _tuning.BoosterAdAmount));
                else ui.SetPicture(null);
                if (tutorialIntro) ui.SetTutorialIntro(() => choice.TrySetResult(LoseChoice.ReviveCoins), _loc.Get(LocKeys.EventOk));
                ui.SetAdAvailable(adOffered && adReady);
                if (adOffered) WatchAd(watching.Token).Forget();

                ui.Show();
                var result = await choice.Task.AttachExternalCancellation(ct);
                watching.Cancel();
                var hidden = new UniTaskCompletionSource();
                ui.HideWithCompletion(() => hidden.TrySetResult());
                await hidden.Task.AttachExternalCancellation(ct);
                return result;
            }
            finally
            {
                watching.Cancel();
                if (_popupBack == back) _popupBack = null;
                if (instance != null) Object.Destroy(instance);
                _assets.Release(prefab);
            }

            async UniTask WatchAd(CancellationToken token)
            {
                while (!token.IsCancellationRequested)
                {
                    if (await UniTask.Delay(TimeSpan.FromSeconds(AdRecheckSeconds), DelayType.UnscaledDeltaTime,
                            cancellationToken: token).SuppressCancellationThrow()) return;
                    bool ready = await _ads.IsReadyAsync(placement);
                    if (token.IsCancellationRequested || ready == adReady || instance == null) continue;
                    adReady = ready;
                    instance.GetComponent<OutOfSpaceUI>().SetAdAvailable(ready);
                }
            }
        }

        // ------------------------------------------------------------------ the guide of levels 1 and 2 (CardSlot features/ftue.md v2)

        // Level 1: up to FtueL1Taps guided taps on an item that fits an open box, then the goal. Level 2: one guided tap on an item
        // no open box takes, so it lands in the tray, then the warning about the tray. Only the lit item takes a tap. Nothing is
        // saved until the level is won, so playing it again starts the guide again; a resumed attempt goes on without it.
        private void StartGuide()
        {
            EndGuide();
            if (State.Actions.Count > 0) return;
            if (_level == 1 ? _progress.IsFtueDone(FtueL1Done) : _level != 2 || _progress.IsFtueDone(FtueL2Done)) return;
            _guiding = true;
            _board.LockDrag(true);
            ShowGuideStep().Forget();
        }

        private void NextGuideStep()
        {
            _guidedItem = -1;
            _hud.HideTutorial();
            ShowGuideStep().Forget();
        }

        private async UniTaskVoid ShowGuideStep()
        {
            var session = _session;
            int taps = State.Actions.Count;
            // the room settles and the item glides into view first, or the spot lights a stale place
            if (await Settled()) return;
            bool last = _level == 1 ? taps >= FtueL1Taps : taps >= 1;
            int item = last ? -1 : _level == 1 ? AutoPlayer.FindMatch(State) : FreeItemWithoutBox();
            if (item < 0)
            {
                _guiding = false;
                _board.LockDrag(false);
                if (taps == 0) return;   // a level that does not fit the guide: play on unguided
                _goalShown = true;
                _hud.ShowTutorial(default, _loc.Get(_level == 1 ? LocKeys.FtueL1Goal : LocKeys.FtueL2Goal));
                return;
            }

            _board.ScrollTo(item);
            if (await Settled()) return;
            _guidedItem = item;
            _hud.ShowTutorial(_board.ItemRect(item), _loc.Get(_level == 1 ? LocKeys.FtueL1Tap : LocKeys.FtueL2Tray));

            // true: the guide ended, or another attempt started meanwhile
            async UniTask<bool> Settled()
            {
                if (await UniTask.Delay(TimeSpan.FromSeconds(FtueSettleSeconds), DelayType.UnscaledDeltaTime, cancellationToken: _cts.Token)
                        .SuppressCancellationThrow()) return true;
                if (await UniTask.WaitUntil(() => !_guiding || _session != session || _presenter.IsIdle && !_board.IsScrolling,
                        cancellationToken: _cts.Token).SuppressCancellationThrow()) return true;
                return !_guiding || _session != session || State.Status != LevelStatus.Playing;
            }
        }

        private void EndGuide()
        {
            _guiding = _goalShown = _guidedLock = _guidedPair = false;
            _guidedItem = _guidedDrawer = -1;
            if (_board != null) _board.LockDrag(false);
            if (_hud != null) _hud.HideTutorial();
        }

        // the topmost item that can be taken but fits no open box: it goes to the tray
        private int FreeItemWithoutBox()
        {
            for (int i = Data.items.Length - 1; i >= 0; i--)
                if (State.InRoom(i) && !State.IsCovered(i) && State.SlotFor(Data.items[i].type) < 0) return i;
            return -1;
        }

        // ------------------------------------------------------------------ shop

        // the Store over the level: no banner on top of it (QA 2026-12-16); back after it closes, unless Remove Ads was bought
        private async UniTask OpenShopForCoins(string placement)
        {
            _banner.HideForOverlay();
            await _shop.OpenOverlayAsync(placement, _cts.Token);   // cancelled = leaving Gameplay: the banner stays down
            if (!_banner.RestoreAfterOverlay()) ReserveBannerSpace(false);
            HideBannerIfAdsRemoved();
            Draw();
        }

        // Remove Ads bought from a Store over the level takes the banner away now, not at the next level
        private void HideBannerIfAdsRemoved()
        {
            if (!_shop.RemoveAdsOwned) return;
            _banner.Hide();
            ReserveBannerSpace(false);
        }

        // ------------------------------------------------------------------ rewarded ads

        // reward only on completion (G19); IAA_completed goes out before the caller grants
        private async UniTask<bool> Rewarded(AdPlacement placement, string trackedAs, string reward)
        {
            _tracking.AdStarted(Rv, trackedAs);
            var shown = await _ads.ShowAsync(placement, _cts.Token);
            if (shown == AdResult.Rewarded || shown == AdResult.Skipped) _adPacing.RecordRewardedClosed(_clock.UtcNow);
            if (shown != AdResult.Rewarded)
            {
                _tracking.AdFailed(Rv, trackedAs);
                if (shown == AdResult.Failed) await _noAds.ShowAsync(_cts.Token);   // Money Sort's ErrorUI: no ad could play
                return false;
            }

            _tracking.AdCompleted(Rv, trackedAs, reward);
            return true;
        }

        // the plan's reward parameter: a one-entry JSON object, e.g. {"coins":40}
        private static string Reward(string what, long amount) =>
            "{\"" + what + "\":" + amount.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}";

        // IAdsService.IsReadyAsync takes no token: make sure the screen is still up when it answers
        private async UniTask<bool> AdReady(AdPlacement placement)
        {
            bool ready = await _ads.IsReadyAsync(placement);
            _cts.Token.ThrowIfCancellationRequested();
            return ready;
        }

        // ------------------------------------------------------------------ pause / restart (CardSlot)

        private Action _popupBack;   // Back on a hand-rolled popup (Level Up, Play On, the confirm, Skip Level)

        // Money Sort has no Pause panel: the pause button opens Settings, with Restart and Home under the toggles
        private async UniTask Pause()
        {
            while (true)
            {
                var choice = await _settings.ShowAsync(false, _cts.Token);
                if (choice == SettingsChoice.Close) return;
                bool left = choice == SettingsChoice.Restart ? await ConfirmRestart() : await ConfirmHome();
                if (left) return;   // ✕ on the confirm: back to Settings (Money Sort)
            }
        }

        // ↻ or Settings → Restart: "Are you sure?" then the restart, which costs the life. With no life left the button is Return Home.
        private async UniTask<bool> ConfirmRestart()
        {
            bool noLife = _progress.Lives(_clock.UtcNow) <= 0;
            if (await Confirm(home: noLife) != RestartConfirmChoice.Confirm) return false;
            await LeaveAttempt(home: noLife, noLife ? TrackingNames.ExitHome : TrackingNames.ManualRestart);
            return true;
        }

        // Settings → Home: "Are you sure?" with Return Home, which costs the life
        private async UniTask<bool> ConfirmHome()
        {
            if (await Confirm(home: true) != RestartConfirmChoice.Confirm) return false;
            await LeaveAttempt(home: true, TrackingNames.ExitHome);
            return true;
        }

        // Money Sort's LoseUI as the confirm; null when the screen went away under it
        private async UniTask<RestartConfirmChoice?> Confirm(bool home)
        {
            var prefab = await _assets.LoadAsync(AssetKeys.UI.LoseUI, _cts.Token);
            GameObject instance = null;
            LoseUI ui = null;
            IDisposable highlightedResources = null;
            var choice = new UniTaskCompletionSource<RestartConfirmChoice>();
            Action back = () => choice.TrySetResult(RestartConfirmChoice.Back);
            try
            {
                instance = Object.Instantiate(prefab, _layers.GetHost(RenderLayers.Popup), false);
                _layers.Stamp(instance, RenderLayers.Popup);
                ui = instance.GetComponent<LoseUI>();
                ui.Init(null);
                _popupBack = back;
                ui.SetData(new LosePresentation(_loc.Get(LocKeys.LoseConfirmTitle), _loc.Get(LocKeys.LoseConfirmBody),
                    _loc.Get(home ? LocKeys.LoseReturnHome : LocKeys.LoseRestart),
                    () => choice.TrySetResult(RestartConfirmChoice.Confirm), back, home ? LoseButtonStyle.ReturnHome : LoseButtonStyle.Restart));
                highlightedResources = _hud.HighlightResources(instance.transform);
                ui.Show();
                var result = await choice.Task.AttachExternalCancellation(_cts.Token);
                var hidden = new UniTaskCompletionSource();
                ui.HideWithCompletion(() => hidden.TrySetResult());
                await hidden.Task.AttachExternalCancellation(_cts.Token);
                return result;
            }
            catch (OperationCanceledException) { return null; }
            finally
            {
                highlightedResources?.Dispose();
                if (_popupBack == back) _popupBack = null;
                if (ui != null) ui.Animation?.Stop();
                if (instance != null) Object.Destroy(instance);
                _assets.Release(prefab);
            }
        }

        // confirming a restart or Home is what costs the life; the last one goes Home, to Out of Lives there
        private async UniTask LeaveAttempt(bool home, string trigger, bool lifeSpent = false)
        {
            if (!lifeSpent) SpendLeaveLife();
            if (_progress.Lives(_clock.UtcNow) <= 0) { GoHome(trigger); return; }
            if (home) { GoHome(); return; }
            // Skip Level is the bigger help: when it is coming, Retry with Booster stays away (one offer per restart)
            bool skipComing = trigger == TrackingNames.LoseRestart && _progress.CanOfferSkipAfterRestart(_level, false, _clock.UtcNow);
            if (!skipComing) await OfferRetryBooster();
            await Restart(_level);
            if (trigger == TrackingNames.LoseRestart) await OfferSkipAfterRestart();
        }

        // the one life an attempt costs when the player leaves it (restart or Home), with its saved room; saved at once
        private void SpendLeaveLife()
        {
            _rooms.Forget();
            _liveOps.AttemptLost();            // both win streaks end
            _progress.DropFreeExtraBasket();   // a Retry with Booster gift does not outlive its attempt
            var now = _clock.UtcNow;
            if (_progress.Lives(now) > 0 && !_progress.TrySpendLife(now))
                _log.Warn($"[GameplayScreen] the life for leaving level {_level} was not saved.");
        }

        // designer GDD 7.4 Retry with Booster: restarting with no Extra Basket offers one free for a rewarded ad, before the level
        // starts. It waits on the Extra Basket tile for this attempt; an ad that fails or is closed is a normal restart
        private async UniTask OfferRetryBooster()
        {
            if (!_progress.CanOfferRetryBooster(_level, _clock.UtcNow) || !await AdReady(AdPlacements.RewardedBooster)) return;
            bool watch = await ShowRetryUI(AssetKeys.UI.SkipLevelUI, _loc.Get(LocKeys.RetryTitle), _loc.Get(LocKeys.RetryBody),
                _loc.Get(LocKeys.RetryAction), boosterOffer: true);
            if (!watch || !await Rewarded(AdPlacements.RewardedBooster, TrackingNames.RetryBooster,
                    Reward(TrackingNames.Booster(Booster.ExtraBasket), 1))) return;
            if (!_progress.GrantRetryBooster(_level, _clock.UtcNow))
                _log.Warn($"[GameplayScreen] the Retry with Booster gift for level {_level} was not saved.");
        }

        // after a lose-restart: Skip Level for an ad
        private async UniTask OfferSkipAfterRestart()
        {
            if (!_progress.CanOfferSkipAfterRestart(_level, false, _clock.UtcNow) || !await AdReady(AdPlacements.RewardedSkipLevel)) return;
            bool watch = await ShowRetryUI(AssetKeys.UI.SkipLevelUI, _loc.Get(LocKeys.SkipTitle), _loc.Get(LocKeys.SkipBody), _loc.Get(LocKeys.SkipAction));
            if (watch && await Rewarded(AdPlacements.RewardedSkipLevel, TrackingNames.SkipLevelPlacement, Reward("skip_level", 1)))
                await Won(_progress.SkipLevel(_level, _levels.Count, _clock.UtcNow, Data.Difficulty), afterAd: true);
        }

        // the authored Money Sort prompt (Skip Level); its own root supplies the scrim and input surface
        private async UniTask<bool> ShowRetryUI(AssetKey<GameObject> key, string title, string body, string action, bool boosterOffer = false)
        {
            var prefab = await _assets.LoadAsync(key, _cts.Token);
            GameObject instance = null;
            RewardedAdPromptUI ui = null;
            IDisposable resources = null;
            var choice = new UniTaskCompletionSource<bool>();
            Action back = () => choice.TrySetResult(false);
            try
            {
                instance = Object.Instantiate(prefab, _layers.GetHost(RenderLayers.Popup), false);
                _layers.Stamp(instance, RenderLayers.Popup);
                ui = instance.GetComponent<RewardedAdPromptUI>();
                ui.Init(null);
                _popupBack = back;
                ui.SetData(new RewardedAdPromptOffer(() => choice.TrySetResult(true), back));
                if (boosterOffer) ui.SetBoosterOffer(_board.BoosterIcon(Array.IndexOf(BoosterBar, Booster.ExtraBasket)), _loc.Get(LocKeys.HudCoins, 1));
                resources = _hud.HighlightResources(instance.transform);
                ui.SetLabel("@PromptCard/Title", title);
                ui.SetLabel("@PromptCard/Description", body);
                ui.SetButtonLabel("_noThanksButton", _loc.Get(LocKeys.LoseNoThanks));
                ui.SetButtonLabel("_watchAdButton", action);
                ui.SetAd("_watchAdButton", true);
                ui.Show();
                bool watchAd = await choice.Task.AttachExternalCancellation(_cts.Token);
                var hidden = new UniTaskCompletionSource();
                ui.HideWithCompletion(() => hidden.TrySetResult());
                await hidden.Task.AttachExternalCancellation(_cts.Token);
                return watchAd;
            }
            finally
            {
                resources?.Dispose();
                if (_popupBack == back) _popupBack = null;
                if (ui != null) ui.Animation?.Stop();
                if (instance != null) Object.Destroy(instance);
                _assets.Release(prefab);
            }
        }

        private void GoHome(string outOfLives = null) =>
            _scenes.LoadAsync(SceneKeys.Main, new MainParam(ColdBoot: false, outOfLives), SceneTransition.Replace).Forget();

        // ------------------------------------------------------------------ tester menu

        public bool CheatWin()
        {
            if (_busy || _session == null || State.Status != LevelStatus.Playing) return false;
            _log.Info($"[GameplayScreen] cheat: level {_level} won.");
            Guard(() => Won());
            return true;
        }

        /// <summary>Plays the level to a real loss: the tray fills, then the items that fit a box are used up (a full tray is lost
        /// only when no free item fits an open box).</summary>
        public bool CheatLose()
        {
            if (_busy || _session == null || State.Status != LevelStatus.Playing) return false;
            _log.Info($"[GameplayScreen] cheat: level {_level} lost.");
            EndGuide();
            while (State.Status == LevelStatus.Playing)
            {
                int item = AutoPlayer.NextLosingTap(State);
                if (item < 0) return false;   // the room ran out first
                Act(item);
            }

            return State.Status == LevelStatus.Lost;
        }

        public bool CheatTap()
        {
            if (_busy || _session == null || State.Status != LevelStatus.Playing) return false;
            EndGuide();
            Act(AutoPlayer.NextTap(State));
            return true;
        }

        public void CheatRefresh() => Draw();

        public void CheatShowSafeArea(bool on) => _board?.ShowSafeArea(on);

        public void CheatZoom(float factor) => _board?.ZoomBy(factor);
    }
}
