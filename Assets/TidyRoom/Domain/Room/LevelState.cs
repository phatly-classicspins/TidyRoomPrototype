using System;
using System.Collections.Generic;

namespace Game.Domain
{
    public enum LevelStatus { Playing, Lost, Won }

    public enum FactKind
    {
        ItemBoxed,
        ItemTrayed,
        ItemBinned,
        BoxCompleted,
        BoxOpened,
        SlotUnlocked,
        SlotClosed,
        ExtraSlotOpened,
        TraySlotAdded,
        /// <summary>A locked tray place opened: enough boxes were cleared. Slot is its index in LevelData.lockedSlots.</summary>
        LockedSlotOpened,
        TrayFilled,
        /// <summary>A cabinet's drawer was pulled out; Slot is the cabinet's index.</summary>
        DrawerOpened,
        /// <summary>A tied pair was picked: Item is the tapped one, Slot the pair's index. Both items' own facts follow.</summary>
        PairCut,
        LevelWon
    }

    /// <summary>Something that happened. Item / Slot / Box are -1 when they do not apply.</summary>
    public readonly struct Fact
    {
        public readonly FactKind Kind;
        public readonly int Item;
        public readonly int Slot;
        public readonly int Box;
        /// <summary><see cref="FactKind.ItemBoxed"/>: the n-th item a newly opened box pulled from the tray (designer GDD 1.2
        /// combo, scoring 10 × n); 0 for an item that came any other way.</summary>
        public readonly int Combo;

        public Fact(FactKind kind, int item = -1, int slot = -1, int box = -1, int combo = 0)
        {
            Kind = kind;
            Item = item;
            Slot = slot;
            Box = box;
            Combo = combo;
        }

        public override string ToString() => Combo > 0 ? $"{Kind} item={Item} slot={Slot} box={Box} combo={Combo}" : $"{Kind} item={Item} slot={Slot} box={Box}";
    }

    /// <summary>
    /// Player actions as single numbers: a number >= 0 is a tap on that item. The same list, replayed,
    /// always gives the same state, so a half-finished level is saved as its action list.
    /// </summary>
    public static class LevelAction
    {
        public const int UnlockSlot = -1;
        public const int AddTraySlot = -2;
        public const int PlayOnWithCoins = -3;
        public const int PlayOnWithAd = -4;
        /// <summary>Booster: up to <see cref="LevelState.MagnetItems"/> items of one open box fly into it, buried ones too.</summary>
        public const int Magnet = -5;
        /// <summary>Booster: one more box place opens with the next box of the queue, for the rest of the level.</summary>
        public const int ExtraBasket = -6;
        private const int FillBase = -10;
        private const int DrawerBase = -20;

        /// <summary>Pull out a cabinet's drawer: free, costs no move. A tap on its top item does it too.</summary>
        public static int OpenDrawer(int drawer) => DrawerBase - drawer;
        public static bool IsOpenDrawer(int action) => action <= DrawerBase;
        public static int Drawer(int action) => DrawerBase - action;

        public static int Fill(int slot) => FillBase - slot;
        public static bool IsFill(int action) => action <= FillBase && action > FillBase - LevelState.SlotCount;
        public static int FillSlot(int action) => FillBase - action;
    }

    /// <summary>All the rules of one level (GDD section 2). No Unity types.</summary>
    public sealed class LevelState
    {
        /// <summary>The most box places a level can show: those open at the start, the locked one and the Extra Basket's.</summary>
        public const int SlotCount = LevelData.MaxOpenBoxes + 2;
        /// <summary>The locked place, right after the boxes open at the start.</summary>
        public int LockedSlot => Data.OpenBoxes;
        /// <summary>The place the Extra Basket booster opens; empty until then.</summary>
        public int ExtraSlot => Data.OpenBoxes + 1;
        public const int MagnetItems = 3;
        /// <summary>How many different types a revive clears from the tray.</summary>
        public const int ReviveTypes = 2;
        /// <summary>Tray places at the start of every attempt (designer GDD 1.2); a rewarded ad opens one more, up to 9.</summary>
        public const int BaseTraySlots = 7;
        public const int ExtraTraySlots = 2;
        /// <summary>Designer GDD 1.2: an item put in its box scores this; the n-th one a new box pulls from the tray scores n times it.</summary>
        public const int ItemPoints = 10;

        private readonly bool[] _inRoom;
        private readonly int[] _openBox = new int[SlotCount];
        private readonly int[] _filled = new int[SlotCount];
        private readonly int[] _combo = new int[SlotCount];   // tray items pulled by the box now in each place
        private readonly bool[] _drawerOpen;
        private readonly int[] _partner;   // the item tied to each, -1 for none
        private readonly List<int> _tray = new List<int>();
        private readonly List<int> _bin = new List<int>();
        private readonly List<int> _actions = new List<int>();
        private int _nextBox;

        public LevelState(LevelData data)
        {
            Data = data ?? throw new ArgumentNullException(nameof(data));
            _inRoom = new bool[data.items.Length];
            for (var i = 0; i < _inRoom.Length; i++) _inRoom[i] = true;
            _partner = new int[data.items.Length];
            for (var i = 0; i < _partner.Length; i++) _partner[i] = -1;
            foreach (var pair in data.pairs ?? Array.Empty<PairData>())
            {
                _partner[pair.a] = pair.b;
                _partner[pair.b] = pair.a;
            }

            _drawerOpen = new bool[data.drawers?.Length ?? 0];
            InRoomCount = _inRoom.Length;
            TraySlots = BaseTraySlots - (data.lockedSlots?.Length ?? 0);
            for (var s = 0; s < SlotCount; s++) _openBox[s] = -1;
            for (var s = 0; s < LockedSlot && _nextBox < data.boxes.Length; s++) _openBox[s] = _nextBox++;   // the locked and the extra place start empty
            LockedSlotVisible = _nextBox < data.boxes.Length;
        }

        public LevelData Data { get; }
        public LevelStatus Status { get; private set; }
        public int InRoomCount { get; private set; }
        /// <summary>Open tray places: what the lose limit counts. A locked one is not open.</summary>
        public int TraySlots { get; private set; }
        /// <summary>Places opened with an ad in this attempt.</summary>
        public int AdTraySlots { get; private set; }
        public int BoxesCleared { get; private set; }

        /// <summary>Boxes still to clear for each tray place that is locked now, the next to open first.</summary>
        public int[] LockedSlots()
        {
            var left = new List<int>();
            foreach (var n in Data.lockedSlots ?? Array.Empty<int>())
                if (n > BoxesCleared) left.Add(n - BoxesCleared);
            return left.ToArray();
        }

        public int Revives { get; private set; }
        /// <summary>The attempt's score so far (designer GDD 1.2): <see cref="ItemPoints"/> per item put in its box, n times that for
        /// the n-th item a new box pulls from the tray. Stars and the Leaderboard are not built.</summary>
        public int Score { get; private set; }

        /// <summary>Revives paid with a rewarded ad in this attempt (designer GDD 1.3 allows one).</summary>
        public int AdRevives { get; private set; }
        public bool SlotUnlocked { get; private set; }
        public bool ExtraBasketUsed { get; private set; }

        /// <summary>The locked box place is offered only while boxes are still waiting.</summary>
        public bool LockedSlotVisible { get; private set; }

        public IReadOnlyList<int> Tray => _tray;
        public IReadOnlyList<int> Bin => _bin;
        public IReadOnlyList<int> Actions => _actions;
        public float CleanRatio => 1f - (float)InRoomCount / Data.items.Length;

        public int OpenBox(int slot) => _openBox[slot];
        public int Filled(int slot) => _filled[slot];
        public bool InRoom(int item) => _inRoom[item];

        public int DrawerCount => _drawerOpen.Length;
        public bool IsDrawerOpen(int drawer) => _drawerOpen[drawer];

        /// <summary>The cabinet an item started in, or -1.</summary>
        public int DrawerOf(int item)
        {
            for (var d = 0; d < _drawerOpen.Length; d++)
                if (item >= Data.drawers[d].first && item < Data.drawers[d].first + Data.drawers[d].count) return d;
            return -1;
        }

        /// <summary>The cabinet's top item, or -1 once it is empty.</summary>
        public int DrawerTop(int drawer)
        {
            var data = Data.drawers[drawer];
            for (var i = data.first + data.count - 1; i >= data.first; i--)
                if (_inRoom[i]) return i;
            return -1;
        }

        /// <summary>How many items are still inside.</summary>
        public int DrawerLeft(int drawer)
        {
            var n = 0;
            for (var i = 0; i < Data.drawers[drawer].count; i++)
                if (_inRoom[Data.drawers[drawer].first + i]) n++;
            return n;
        }

        /// <summary>The items in the room still lying on <paramref name="item"/> (designer GDD 1.2: they flash when it is tapped).</summary>
        public List<int> CoveredBy(int item)
        {
            var on = new List<int>();
            for (var k = Data.coverStart[item]; k < Data.coverStart[item + 1]; k++)
                if (_inRoom[Data.covers[k]]) on.Add(Data.covers[k]);
            return on;
        }

        public bool IsCovered(int item)
        {
            for (var k = Data.coverStart[item]; k < Data.coverStart[item + 1]; k++)
                if (_inRoom[Data.covers[k]]) return true;
            return false;
        }

        /// <summary>The item still tied to this one, or -1: a pair holds while both are in the room.</summary>
        public int Partner(int item) => _partner[item] >= 0 && _inRoom[item] && _inRoom[_partner[item]] ? _partner[item] : -1;

        /// <summary>Something lies on it, or on the item tied to it.</summary>
        public bool IsBlocked(int item) => IsCovered(item) || Partner(item) >= 0 && IsCovered(Partner(item));

        /// <summary>Tray places a tap on this item uses (with a tied one, both items'): 0, 1 or 2.</summary>
        public int TrayNeed(int item)
        {
            var type = Data.items[item].type;
            var slot = SlotFor(type);
            var need = slot < 0 ? 1 : 0;
            var partner = Partner(item);
            if (partner < 0) return need;
            var other = Data.items[partner].type;
            // two of a type for a box with one place left: the second does not fit it any more
            if (SlotFor(other) < 0 || other == type && Room(type) < 2) need++;
            return need;
        }

        // free places for a type in the open boxes
        private int Room(int type)
        {
            var n = 0;
            for (var s = 0; s < SlotCount; s++)
                if (_openBox[s] >= 0 && Data.boxes[_openBox[s]].type == type) n += Data.boxes[_openBox[s]].count - _filled[s];
            return n;
        }

        /// <summary>A tap on it works now: free, its tied item too, and the tray has the places they need.</summary>
        public bool CanTake(int item) => _inRoom[item] && !IsBlocked(item) && TrayNeed(item) <= Math.Max(0, TraySlots - _tray.Count);

        /// <summary>Slot of an open box that takes this type, or -1.</summary>
        public int SlotFor(int type)
        {
            for (var s = 0; s < SlotCount; s++)
                if (_openBox[s] >= 0 && Data.boxes[_openBox[s]].type == type) return s;
            return -1;
        }

        public bool CanApply(int action)
        {
            if (action >= 0)
                return Status == LevelStatus.Playing && action < _inRoom.Length && CanTake(action);   // a full tray takes nothing more
            if (LevelAction.IsOpenDrawer(action))
            {
                var drawer = LevelAction.Drawer(action);
                if (Status != LevelStatus.Playing || drawer >= _drawerOpen.Length || _drawerOpen[drawer]) return false;
                var top = DrawerTop(drawer);
                return top >= 0 && !IsCovered(top);
            }

            if (LevelAction.IsFill(action))
                return Status == LevelStatus.Playing && _openBox[LevelAction.FillSlot(action)] >= 0;
            switch (action)
            {
                case LevelAction.UnlockSlot:
                    return Status == LevelStatus.Playing && !SlotUnlocked && LockedSlotVisible;
                case LevelAction.AddTraySlot:
                    return Status == LevelStatus.Playing && AdTraySlots < ExtraTraySlots;
                case LevelAction.Magnet:
                    return Status == LevelStatus.Playing && MagnetSlot() >= 0;
                case LevelAction.ExtraBasket:
                    return Status == LevelStatus.Playing && !ExtraBasketUsed && _nextBox < Data.boxes.Length;
                case LevelAction.PlayOnWithCoins:
                case LevelAction.PlayOnWithAd:
                    return Status == LevelStatus.Lost;
                default:
                    return false;
            }
        }

        /// <summary>Runs one action and appends what happened, in order. False when it is not allowed now.</summary>
        public bool Apply(int action, List<Fact> facts)
        {
            if (!CanApply(action)) return false;
            _actions.Add(action);
            if (action >= 0) Tap(action, facts);
            else if (LevelAction.IsOpenDrawer(action)) PullOut(LevelAction.Drawer(action), facts);
            else if (LevelAction.IsFill(action)) Fill(LevelAction.FillSlot(action), facts);
            else if (action == LevelAction.UnlockSlot) Unlock(facts);
            else if (action == LevelAction.Magnet) Magnet(MagnetSlot(), facts);
            else if (action == LevelAction.ExtraBasket) OpenExtra(facts);
            else if (action == LevelAction.AddTraySlot)
            {
                TraySlots++;
                AdTraySlots++;
                facts.Add(new Fact(FactKind.TraySlotAdded, slot: TraySlots - 1));
            }
            else PlayOn(action == LevelAction.PlayOnWithAd, facts);
            LoseIfFull(facts);
            return true;
        }

        /// <summary>Every open place of the tray holds an item: the level is lost.</summary>
        public bool TrayFull => _tray.Count >= TraySlots;

        /// <summary>Some item in the room can be taken.</summary>
        public bool HasMove()
        {
            for (var i = 0; i < _inRoom.Length; i++)
                if (CanTake(i)) return true;
            return false;
        }

        // The level is lost as soon as the tray is full, even if a free item still fits an open box (team decision 2026-12-31;
        // from 2026-12-21 until then such a tray played on). It is looked at once the whole action is done: a box that opens and
        // empties the tray saves the level. A tied pair may need two places, so with only such pairs left it is lost one place earlier.
        private void LoseIfFull(List<Fact> facts)
        {
            if (Status != LevelStatus.Playing || !TrayFull && HasMove()) return;
            Status = LevelStatus.Lost;
            facts.Add(new Fact(FactKind.TrayFilled));
        }

        private void PullOut(int drawer, List<Fact> facts)
        {
            _drawerOpen[drawer] = true;
            facts.Add(new Fact(FactKind.DrawerOpened, slot: drawer));
        }

        private void Tap(int item, List<Fact> facts)
        {
            var drawer = DrawerOf(item);
            if (drawer >= 0 && !_drawerOpen[drawer]) PullOut(drawer, facts);
            var partner = Partner(item);
            if (partner >= 0) facts.Add(new Fact(FactKind.PairCut, item, Array.FindIndex(Data.pairs, p => p.a == item || p.b == item)));
            TakeFromRoom(item);
            if (partner >= 0) TakeFromRoom(partner);
            Place(item, facts);
            if (partner >= 0) Place(partner, facts);
        }

        private void Place(int item, List<Fact> facts)
        {
            var slot = SlotFor(Data.items[item].type);
            if (slot >= 0)
            {
                PutInBox(item, slot, facts);
                Drain(facts);
                return;
            }

            _tray.Add(item);
            facts.Add(new Fact(FactKind.ItemTrayed, item, _tray.Count - 1));
        }

        /// <summary>Collects every missing item of one box, even covered ones. Free items go first.</summary>
        private void Fill(int slot, List<Fact> facts)
        {
            var box = _openBox[slot];
            var type = Data.boxes[box].type;
            while (_openBox[slot] == box)
            {
                var best = -1;
                var bestCovers = int.MaxValue;
                for (var i = _inRoom.Length - 1; i >= 0; i--)
                {
                    if (!_inRoom[i] || Data.items[i].type != type) continue;
                    var n = 0;
                    for (var k = Data.coverStart[i]; k < Data.coverStart[i + 1]; k++)
                        if (_inRoom[Data.covers[k]]) n++;
                    if (n >= bestCovers) continue;
                    best = i;
                    bestCovers = n;
                }

                if (best < 0) throw new InvalidOperationException($"Level {Data.level}: box {box} cannot be filled.");
                TakeFromRoom(best);
                PutInBox(best, slot, facts);
            }

            Drain(facts);
        }

        private void Unlock(List<Fact> facts)
        {
            SlotUnlocked = true;
            facts.Add(new Fact(FactKind.SlotUnlocked, slot: LockedSlot));
            OpenNext(LockedSlot, facts);
            Drain(facts);
        }

        /// <summary>
        /// The box the Magnet pulls for: the open box with the most of its items waiting in the tray (and the bin), then the one
        /// closest to full, then the leftmost. -1 when no box is open.
        /// </summary>
        public int MagnetSlot()
        {
            var best = -1;
            var bestWaiting = -1;
            var bestRatio = -1f;
            for (var s = 0; s < SlotCount; s++)
            {
                var box = _openBox[s];
                if (box < 0) continue;
                var type = Data.boxes[box].type;
                var waiting = 0;
                foreach (var item in _tray) if (Data.items[item].type == type) waiting++;
                foreach (var item in _bin) if (Data.items[item].type == type) waiting++;
                var ratio = (float)_filled[s] / Data.boxes[box].count;
                if (waiting < bestWaiting || waiting == bestWaiting && ratio <= bestRatio) continue;
                best = s;
                bestWaiting = waiting;
                bestRatio = ratio;
            }

            return best;
        }

        /// <summary>Items in the room still lying on this one.</summary>
        public int CoverCount(int item)
        {
            var n = 0;
            for (var k = Data.coverStart[item]; k < Data.coverStart[item + 1]; k++)
                if (_inRoom[Data.covers[k]]) n++;
            return n;
        }

        // GDD Boosters: tray items first, then free room items, then covered ones (the least buried first, the top one on a tie)
        private void Magnet(int slot, List<Fact> facts)
        {
            var box = _openBox[slot];
            var type = Data.boxes[box].type;
            var count = Math.Min(MagnetItems, Data.boxes[box].count - _filled[slot]);
            for (; count > 0 && _openBox[slot] == box; count--)
            {
                if (TakeWaiting(_tray, type, out var waiting) || TakeWaiting(_bin, type, out waiting))
                {
                    PutInBox(waiting, slot, facts);
                    continue;
                }

                var best = -1;
                var bestCovers = int.MaxValue;
                for (var i = _inRoom.Length - 1; i >= 0; i--)
                {
                    if (!_inRoom[i] || Data.items[i].type != type) continue;
                    var n = CoverCount(i);
                    if (n >= bestCovers) continue;
                    best = i;
                    bestCovers = n;
                }

                if (best < 0) break;
                TakeFromRoom(best);
                PutInBox(best, slot, facts);
            }

            Drain(facts);
        }

        private bool TakeWaiting(List<int> from, int type, out int item)
        {
            for (var i = 0; i < from.Count; i++)
            {
                if (Data.items[from[i]].type != type) continue;
                item = from[i];
                from.RemoveAt(i);
                return true;
            }

            item = -1;
            return false;
        }

        private void OpenExtra(List<Fact> facts)
        {
            ExtraBasketUsed = true;
            facts.Add(new Fact(FactKind.ExtraSlotOpened, slot: ExtraSlot));
            OpenNext(ExtraSlot, facts);
            Drain(facts);
        }

        /// <summary>Revive (team decision 2026-12-31, instead of the free Magnet and Extra Basket): every tray item of
        /// <see cref="ReviveTypes"/> types goes to the bin, where it waits for its box without using a place. The types with the
        /// most items in the tray go; on a tie, the one that came first. Items in the room stay.</summary>
        private void PlayOn(bool byAd, List<Fact> facts)
        {
            Revives++;
            if (byAd) AdRevives++;
            Status = LevelStatus.Playing;
            for (var n = 0; n < ReviveTypes && _tray.Count > 0; n++)
            {
                var type = MostInTray();
                for (var i = 0; i < _tray.Count;)
                {
                    var item = _tray[i];
                    if (Data.items[item].type != type) { i++; continue; }
                    _tray.RemoveAt(i);
                    _bin.Add(item);
                    facts.Add(new Fact(FactKind.ItemBinned, item));
                }
            }
        }

        // the type with the most items in the tray, the first to come on a tie
        private int MostInTray()
        {
            var best = -1;
            var bestCount = 0;
            foreach (var item in _tray)
            {
                var type = Data.items[item].type;
                var count = 0;
                foreach (var other in _tray) if (Data.items[other].type == type) count++;
                if (count <= bestCount) continue;
                best = type;
                bestCount = count;
            }

            return best;
        }

        private void TakeFromRoom(int item)
        {
            _inRoom[item] = false;
            InRoomCount--;
        }

        private void PutInBox(int item, int slot, List<Fact> facts, int combo = 0)
        {
            var box = _openBox[slot];
            _filled[slot]++;
            Score += ItemPoints * Math.Max(1, combo);
            facts.Add(new Fact(FactKind.ItemBoxed, item, slot, box, combo));
            if (_filled[slot] < Data.boxes[box].count) return;
            facts.Add(new Fact(FactKind.BoxCompleted, slot: slot, box: box));
            BoxesCleared++;
            for (var k = 0; k < (Data.lockedSlots?.Length ?? 0); k++)
            {
                if (Data.lockedSlots[k] != BoxesCleared) continue;
                TraySlots++;
                facts.Add(new Fact(FactKind.LockedSlotOpened, slot: k));
            }

            OpenNext(slot, facts);
        }

        private void OpenNext(int slot, List<Fact> facts)
        {
            _filled[slot] = 0;
            _combo[slot] = 0;   // the combo belongs to one box
            if (_nextBox < Data.boxes.Length)
            {
                _openBox[slot] = _nextBox++;
                facts.Add(new Fact(FactKind.BoxOpened, slot: slot, box: _openBox[slot]));
                if (_nextBox < Data.boxes.Length || !LockedSlotVisible) return;
                LockedSlotVisible = false;
                if (!SlotUnlocked) facts.Add(new Fact(FactKind.SlotClosed, slot: LockedSlot));
                return;
            }

            _openBox[slot] = -1;
            facts.Add(new Fact(FactKind.SlotClosed, slot: slot));
            for (var s = 0; s < SlotCount; s++)
                if (_openBox[s] >= 0) return;
            Status = LevelStatus.Won;
            facts.Add(new Fact(FactKind.LevelWon));
        }

        /// <summary>Waiting items fly into a matching box by themselves, tray before bin.</summary>
        private void Drain(List<Fact> facts)
        {
            while (DrainOne(_tray, facts) || DrainOne(_bin, facts)) { }
        }

        private bool DrainOne(List<int> from, List<Fact> facts)
        {
            for (var i = 0; i < from.Count; i++)
            {
                var item = from[i];
                var slot = SlotFor(Data.items[item].type);
                if (slot < 0) continue;
                from.RemoveAt(i);
                PutInBox(item, slot, facts, ++_combo[slot]);
                return true;
            }

            return false;
        }
    }
}
