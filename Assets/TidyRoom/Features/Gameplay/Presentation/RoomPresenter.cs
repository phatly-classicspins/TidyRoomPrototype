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

        private readonly RoomBoardView _view;
        private readonly ILocalizationService _loc;
        private readonly IRoomBackdrops _backdrops;
        private readonly IItemArt _art;
        private readonly Func<int, string> _binLabel;
        private RoomSession _session;
        private RoomShapes _shapes;
        private int _cleanStep;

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

            _view.BuildRoom(new RoomVisual
            {
                Width = data.roomWidth, Height = data.roomHeight, Hue = Mathf.Repeat(data.level * 0.137f + 0.08f, 1f),
                Backdrop = _backdrops.For(data.level), MaxZoom = _backdrops.MaxZoom(data.level), Safe = _backdrops.SafeArea(data.level), Items = items,
            });
            old?.Dispose();

            _view.SetLabels(_loc.Get(LocKeys.RoomFill), _loc.Get(LocKeys.RoomUnlock));
            for (int slot = 0; slot < LevelState.SlotCount; slot++)
            {
                bool locked = slot == LevelState.LockedSlot && !State.SlotUnlocked && State.LockedSlotVisible;
                int box = State.OpenBox(slot);
                _view.BeginBox(slot, box < 0 ? null : Box(box, State.Filled(slot)), locked);
            }

            _view.LayoutBoxes();
            _view.BeginTray(State.TraySlots, _binLabel);
            foreach (int item in State.Tray) _view.PlaceInTray(item);
            foreach (int item in State.Bin) _view.PlaceInBin(item);

            _cleanStep = 0;
            PassedCleanStep();
        }

        private BoxVisual Box(int box, int filled)
        {
            var data = State.Data.boxes[box];
            return new BoxVisual(box, State.Data.types[data.type].name, TypeIcon(data.type), filled, data.count,
                landed => _loc.Get(LocKeys.GameplayCount, landed, data.count));
        }

        // the box's picture: the first item of its type as the room draws it (painted art, else its stand-in), never mirrored
        private Sprite TypeIcon(int type)
        {
            var data = State.Data;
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
            foreach (var fact in facts)
                switch (fact.Kind)
                {
                    case FactKind.ItemBoxed: _view.SendToBox(fact.Item, fact.Slot, fact.Box); break;
                    case FactKind.ItemTrayed: _view.SendToTray(fact.Item); break;
                    case FactKind.ItemBinned: _view.SendToBin(fact.Item); break;
                    case FactKind.BoxOpened: _view.ShowNextBox(fact.Slot, Box(fact.Box, 0)); break;
                    case FactKind.SlotClosed: _view.CloseBox(fact.Slot); break;
                    case FactKind.TraySlotAdded: _view.SetTrayOpen(State.TraySlots); break;
                }

            int clean = PassedCleanStep();
            if (clean > 0 && State.Status != LevelStatus.Won) _view.ShowClean(_loc.Get(LocKeys.RoomClean, clean));
        }

        // the highest step reached since the last call, or 0
        private int PassedCleanStep()
        {
            int passed = 0;
            while (_cleanStep < CleanSteps.Length && State.CleanRatio * 100f >= CleanSteps[_cleanStep]) passed = CleanSteps[_cleanStep++];
            return passed;
        }

        public void ShowCovered(int item)
        {
            _view.ShakeItem(item);
            _view.ShowToast(_loc.Get(LocKeys.RoomCovered));
        }

        public void Dispose() => _shapes?.Dispose();
    }
}
