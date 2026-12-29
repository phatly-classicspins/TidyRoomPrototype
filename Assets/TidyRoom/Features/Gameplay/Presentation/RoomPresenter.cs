using System;
using System.Collections.Generic;
using ClassicSpins.PrototypeFramework.Application;
using Game.Application;
using Game.Domain;
using Game.Gen;
using Game.Views;
using UnityEngine;

namespace Game.Presentation
{
    /// <summary>Draws one attempt on <see cref="RoomBoardView"/> and plays back what the rules report. It decides nothing about
    /// the game: every tap goes to the screen.</summary>
    internal sealed class RoomPresenter : IDisposable
    {
        private static readonly int[] CleanSteps = { 25, 50, 75, 90 };   // percent (GDD §5)
        private const float PairGap = 0.15f;    // designer GDD 1.4: the tied item leaves this long after the tapped one
        private const float ComboGap = 0.12f;   // designer GDD 3.2: the tray's items fly into a new box one by one
        private const int MaxGroupPictures = 30;   // how far a box looks for its group's first picture

        private readonly RoomBoardView _view;
        private readonly ILocalizationService _loc;
        private readonly IRoomBackdrops _backdrops;
        private readonly IItemArt _art;
        private readonly Func<int, string> _binLabel;
        private RoomSession _session;
        private RoomShapes _shapes;
        private int _cleanStep, _heldPartner = -1;
        private bool[] _tied;                       // pairs whose ribbon is drawn whole
        private (bool Open, int Left)[] _drawers;   // as last drawn

        public RoomPresenter(RoomBoardView view, ILocalizationService loc, IRoomBackdrops backdrops, IItemArt art)
        {
            _view = view;
            _loc = loc;
            _backdrops = backdrops;
            _art = art;
            _binLabel = count => _loc.Get(LocKeys.RoomBinCount, count);
        }

        private LevelState State => _session.State;

        /// <summary>Everything has landed and every box has finished changing.</summary>
        public bool IsIdle => _view.IsIdle;

        public void Show(RoomSession session)
        {
            _session = session;
            var old = _shapes;
            var data = State.Data;
            _shapes = new RoomShapes(data);

            var items = new RoomItemVisual[data.items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                var item = data.items[i];
                var painted = _art.For(ItemArt.Key(data, item));
                items[i] = new RoomItemVisual
                {
                    Name = data.types[item.type].name, Sprite = painted != null ? painted : _shapes.Get(item.type, item.variant, item.flip),
                    X = item.x, Y = item.y, Angle = item.rot, Scale = item.Scale, InRoom = State.InRoom(i),
                    Painted = painted != null, Mirror = item.flip,
                };
            }

            var drawers = new DrawerVisual[State.DrawerCount];
            for (int d = 0; d < drawers.Length; d++)
            {
                var drawer = data.drawers[d];
                drawers[d] = new DrawerVisual
                {
                    Closed = _art.For("drawer_closed"), Open = _art.For("drawer_open"), Inner = _art.For("drawer_inner"),
                    Front = _art.For("drawer_front"), Mask = _art.For("drawer_mask"),
                    X = drawer.x, Y = drawer.y, Scale = drawer.Scale, Flip = drawer.flip, First = drawer.first, Count = drawer.count,
                };
            }

            var pairs = new (int A, int B)[data.pairs.Length];
            for (int p = 0; p < pairs.Length; p++) pairs[p] = (data.pairs[p].a, data.pairs[p].b);

            var ui = _backdrops.Ui;   // before the room, which is fitted between the tray and the boosters
            _view.SetLayout(new BoardLayoutVisual
            {
                BoxScale = ui.BasketScale, BoxLift = ui.BasketLift, TrayScale = ui.TrayScale, TrayLift = ui.TrayLift,
                BoosterScale = ui.BoosterScale, BoosterLift = ui.BoosterLift,
            });
            _view.BuildRoom(new RoomVisual
            {
                Width = data.roomWidth, Height = data.roomHeight, Hue = Mathf.Repeat(data.level * 0.137f + 0.08f, 1f),
                Backdrop = _backdrops.For(data.level), MaxZoom = _backdrops.MaxZoom(data.level), Safe = _backdrops.SafeArea(data.level), SafeOver = _backdrops.SafeOver(data.level), Items = items, Drawers = drawers, Pairs = pairs,
            });
            _tied = new bool[pairs.Length];
            for (int p = 0; p < pairs.Length; p++) _tied[p] = true;
            CutRibbons(animate: false);
            _drawers = new (bool, int)[drawers.Length];
            for (int d = 0; d < drawers.Length; d++) DrawDrawer(d, animate: false);
            old?.Dispose();

            _view.SetLabels(_loc.Get(LocKeys.RoomFill), _loc.Get(LocKeys.RoomUnlock));
            for (int slot = 0; slot < LevelState.SlotCount; slot++)
            {
                bool locked = slot == State.LockedSlot && !State.SlotUnlocked && State.LockedSlotVisible;
                int box = State.OpenBox(slot);
                _view.BeginBox(slot, box < 0 ? null : Box(box, State.Filled(slot)), locked);
            }

            _view.LayoutBoxes();
            _view.BeginTray(State.AdTraySlots, State.LockedSlots(), _binLabel);
            foreach (int item in State.Tray) _view.PlaceInTray(item);
            foreach (int item in State.Bin) _view.PlaceInBin(item);

            RefreshAvailability();
            _cleanStep = 0;
            PassedCleanStep();
        }

        private BoxVisual Box(int box, int filled)
        {
            var data = State.Data.boxes[box];
            return new BoxVisual(box, State.Data.types[data.type].name, TypeIcon(data.type), filled, data.count,
                landed => _loc.Get(LocKeys.GameplayCount, landed, data.count));
        }

        // the box's picture: picture 1 of its type's group on the art board, whichever pictures the level uses; the lowest number
        // left if the board took 1 away, else the type's first item as the room draws it (never mirrored)
        private Sprite TypeIcon(int type)
        {
            var data = State.Data;
            var group = ItemArt.Group(data, type);
            for (int n = 1; n <= MaxGroupPictures; n++)
            {
                var picture = _art.For($"{group}-{n}");
                if (picture != null) return picture;
            }

            foreach (var item in data.items)
            {
                if (item.type != type) continue;
                var painted = _art.For(ItemArt.Key(data, item));   // no ?? on a Unity object: a destroyed one is not null
                return painted != null ? painted : _shapes.Get(item.type, item.variant);
            }
            return null;
        }

        /// <summary>Show what an action did.</summary>
        public void Play(IReadOnlyList<Fact> facts)
        {
            int late = -1;   // the item that was tied to the tapped one
            foreach (var fact in facts)
                switch (fact.Kind)
                {
                    case FactKind.PairCut:
                        var pair = State.Data.pairs[fact.Slot];
                        late = pair.a == fact.Item ? pair.b : pair.a;
                        break;
                    case FactKind.ItemBoxed:
                        if (fact.Combo <= 0) _view.SendToBox(fact.Item, fact.Slot, fact.Box, fact.Item == late ? PairGap : 0f);
                        else _view.SendToBox(fact.Item, fact.Slot, fact.Box, (fact.Combo - 1) * ComboGap,
                            _loc.Get(LocKeys.RoomPoints, LevelState.ItemPoints * fact.Combo),
                            fact.Combo >= 2 ? _loc.Get(LocKeys.RoomCombo, fact.Combo) : null);
                        break;
                    case FactKind.ItemTrayed: _view.SendToTray(fact.Item, fact.Item == late ? PairGap : 0f); break;
                    case FactKind.ItemBinned: _view.SendToBin(fact.Item); break;
                    case FactKind.BoxOpened: _view.ShowNextBox(fact.Slot, Box(fact.Box, 0)); break;
                    case FactKind.SlotClosed: _view.CloseBox(fact.Slot); break;
                    case FactKind.TraySlotAdded: _view.SetTrayAds(State.AdTraySlots); break;
                }

            CutRibbons(animate: true);
            for (int d = 0; d < _drawers.Length; d++)
                if (_drawers[d] != (State.IsDrawerOpen(d), State.DrawerLeft(d))) DrawDrawer(d, animate: true);

            RefreshAvailability();
            int clean = PassedCleanStep();
            if (clean > 0 && State.Status != LevelStatus.Won) _view.ShowClean(_loc.Get(LocKeys.RoomClean, clean));
        }

        // The rules own eligibility, including covers, tied partners and tray capacity.
        private void RefreshAvailability()
        {
            for (int i = 0; i < State.Data.items.Length; i++)
                if (State.InRoom(i)) _view.SetItemAvailable(i, State.CanTake(i));
        }

        // a ribbon goes once either item has left: both by a tap, or one by a Magnet or Fill
        private void CutRibbons(bool animate)
        {
            for (int p = 0; p < _tied.Length; p++)
            {
                if (!_tied[p] || State.Partner(State.Data.pairs[p].a) >= 0) continue;
                _tied[p] = false;
                _view.CutRibbon(p, animate);
            }
        }

        // the item shakes, and a tied one with it
        private void Shake(int item)
        {
            _view.ShakeItem(item);
            int partner = State.Partner(item);
            if (partner < 0) return;
            _view.ShakeItem(partner);
            _view.WobbleRibbon(Array.FindIndex(State.Data.pairs, p => p.a == item || p.b == item));
        }

        // closed: how many are inside. Open: the top item stands in the drawer, and the number counts those still under it
        private void DrawDrawer(int drawer, bool animate)
        {
            bool open = State.IsDrawerOpen(drawer);
            int left = State.DrawerLeft(drawer), inside = open ? left - 1 : left;
            _drawers[drawer] = (open, left);
            _view.SetDrawer(drawer, open, left == 0, open ? State.DrawerTop(drawer) : -1,
                inside > 0 ? _loc.Get(LocKeys.HudCoins, inside) : null, animate);
        }

        /// <summary>The pressed cabinet does not open: it wiggles, and what lies on it flashes.</summary>
        public void ShowDrawerStuck(int drawer)
        {
            _view.BumpDrawer(drawer);
            int top = State.DrawerTop(drawer);
            if (top >= 0) _view.FlashItems(State.CoveredBy(top));
        }

        // the highest step reached since the last call, or 0
        private int PassedCleanStep()
        {
            int passed = 0;
            while (_cleanStep < CleanSteps.Length && State.CleanRatio * 100f >= CleanSteps[_cleanStep]) passed = CleanSteps[_cleanStep++];
            return passed;
        }

        /// <summary>Designer GDD 1.2: the tapped item shakes and the items still lying on it flash.</summary>
        public void ShowCovered(int item)
        {
            Shake(item);
            var on = State.CoveredBy(item);
            if (State.Partner(item) >= 0) on.AddRange(State.CoveredBy(State.Partner(item)));
            _view.FlashItems(on);
            for (int d = 0; d < State.DrawerCount; d++)   // a cabinet lies on it: its items are out of sight, so the cabinet moves
                if (on.Contains(State.DrawerTop(d))) _view.BumpDrawer(d);
        }

        /// <summary>A held room item glows and names its box's type until let go.</summary>
        public void ShowHeld(int item)
        {
            _heldPartner = State.Partner(item);
            _view.SetHeld(item, true);
            if (_heldPartner >= 0) _view.SetHeld(_heldPartner, true);
            _view.ShowItemTip(item, _heldPartner >= 0 ? _loc.Get(LocKeys.RoomPair, TypeName(item), TypeName(_heldPartner)) : TypeName(item), stay: true);
        }

        public void HideHeld(int item)
        {
            _view.SetHeld(item, false);
            if (_heldPartner >= 0) _view.SetHeld(_heldPartner, false);
            _heldPartner = -1;
            _view.HideTooltip();
        }

        public void ShowTrayTip(int item) => _view.ShowTrayTip(item, TypeName(item));

        public void ShowBoxTip(int slot)
        {
            int box = State.OpenBox(slot);
            if (box >= 0) _view.ShowBoxTip(slot, State.Data.types[State.Data.boxes[box].type].name);
        }

        /// <summary>A locked tray place says what opens it (designer GDD 1.4).</summary>
        public void ShowLockTip(int left) =>
            _view.ShowLockTip(left, left == 1 ? _loc.Get(LocKeys.RoomLockedSlotOne) : _loc.Get(LocKeys.RoomLockedSlot, left));

        /// <summary>One tray place left (designer GDD 1.2); the tray itself turns red on its own.</summary>
        public void ShowLastSlot() => _view.ShowToast(_loc.Get(LocKeys.RoomLastSlot));

        /// <summary>The tray is full, so only an item for an open box can be taken; <paramref name="item"/> (when ≥ 0) was refused.</summary>
        public void ShowTrayFull(int item)
        {
            if (item >= 0) Shake(item);
            // a pair may need two places while one is still free
            _view.ShowToast(_loc.Get(State.TrayFull ? LocKeys.RoomTrayFull : LocKeys.RoomPairNoRoom));
        }

        private string TypeName(int item) => State.Data.types[State.Data.items[item].type].name;

        public void Dispose() => _shapes?.Dispose();
    }
}
