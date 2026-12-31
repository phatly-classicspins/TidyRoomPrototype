using System.Collections.Generic;

namespace Game.Domain
{
    public readonly struct PlayReport
    {
        public readonly bool Won;
        public readonly int TrayPicks;
        public readonly int TrayPeak;

        public PlayReport(bool won, int trayPicks, int trayPeak)
        {
            Won = won;
            TrayPicks = trayPicks;
            TrayPeak = trayPeak;
        }
    }

    /// <summary>
    /// Plays like a careful person who cannot see the next boxes: takes what fits an open box, otherwise
    /// digs where the fewest items would go to the tray. Used to measure levels and to give hints.
    /// </summary>
    public static class AutoPlayer
    {
        /// <summary>A free item that fits an open box, or -1. The topmost one wins.</summary>
        public static int FindMatch(LevelState state)
        {
            var costly = -1;   // it fits, but the item tied to it takes a tray place
            for (var i = state.Data.items.Length - 1; i >= 0; i--)
            {
                if (!state.InRoom(i) || state.SlotFor(state.Data.items[i].type) < 0 || !state.CanTake(i)) continue;
                if (state.TrayNeed(i) == 0) return i;
                if (costly < 0) costly = i;
            }

            return costly;
        }

        /// <summary>The topmost free item for the box now in <paramref name="slot"/> that takes no tray place, or -1.</summary>
        public static int FindMatchFor(LevelState state, int slot)
        {
            for (var i = state.Data.items.Length - 1; i >= 0; i--)
                if (state.InRoom(i) && state.SlotFor(state.Data.items[i].type) == slot && state.CanTake(i) && state.TrayNeed(i) == 0) return i;
            return -1;
        }

        /// <summary>
        /// The place of the open box a new player is guided to fill: <see cref="FindMatchFor"/> alone fills it, no other item has
        /// to go first. The one with the fewest items to go wins, the first on a tie; -1 when there is none.
        /// </summary>
        public static int FindGuideBox(LevelState state)
        {
            int best = -1, fewest = int.MaxValue;
            for (var slot = 0; slot < LevelState.SlotCount; slot++)
            {
                var box = state.OpenBox(slot);
                if (box < 0) continue;
                var left = state.Data.boxes[box].count - state.Filled(slot);
                if (left >= fewest || !FillsAlone(state, slot, box)) continue;
                best = slot;
                fewest = left;
            }

            return best;
        }

        // tried on a copy of the attempt
        private static bool FillsAlone(LevelState state, int slot, int box)
        {
            var trial = new LevelState(state.Data);
            var facts = new List<Fact>();
            foreach (var action in state.Actions) trial.Apply(action, facts);
            while (trial.OpenBox(slot) == box)
            {
                var item = FindMatchFor(trial, slot);
                if (item < 0 || !trial.Apply(item, facts)) return false;
            }

            return true;
        }

        /// <summary>
        /// What the Hint booster circles (GDD Boosters): a free item for an open box, for the box closest to full (the topmost
        /// on a tie); else a buried item for an open box, the least buried (where to dig); -1 when no open box waits for one.
        /// </summary>
        public static int FindHint(LevelState state)
        {
            var data = state.Data;
            int best = -1, bestCovers = int.MaxValue;
            var bestRatio = -1f;
            for (var i = data.items.Length - 1; i >= 0; i--)
            {
                if (!state.InRoom(i)) continue;
                var slot = state.SlotFor(data.items[i].type);
                if (slot < 0) continue;
                var covers = state.CoverCount(i) + (state.Partner(i) >= 0 ? state.CoverCount(state.Partner(i)) : 0);
                var ratio = (float)state.Filled(slot) / data.boxes[state.OpenBox(slot)].count;
                bool better = covers == 0
                    ? bestCovers > 0 || ratio > bestRatio
                    : bestCovers > 0 && covers < bestCovers;
                if (!better) continue;
                best = i;
                bestCovers = covers;
                bestRatio = ratio;
            }

            return best;
        }

        public static int NextTap(LevelState state)
        {
            var match = FindMatch(state);
            if (match >= 0) return match;

            var data = state.Data;
            var best = -1;
            var bestCost = int.MaxValue;
            var seen = new int[data.items.Length];
            var stack = new Stack<int>();
            for (var i = data.items.Length - 1; i >= 0; i--)
            {
                if (!state.InRoom(i) || state.SlotFor(data.items[i].type) < 0) continue;
                var cost = 0;
                var free = -1;
                stack.Push(i);
                seen[i] = i + 1;
                CountPartner(i);
                while (stack.Count > 0)
                {
                    var at = stack.Pop();
                    var covered = false;
                    var partner = state.Partner(at);   // what lies on the tied item has to go too
                    for (var one = at; one >= 0; one = one == at ? partner : -1)
                    for (var k = data.coverStart[one]; k < data.coverStart[one + 1]; k++)
                    {
                        var above = data.covers[k];
                        if (!state.InRoom(above)) continue;
                        covered = true;
                        if (seen[above] == i + 1) continue;
                        seen[above] = i + 1;
                        if (state.SlotFor(data.items[above].type) < 0) cost++;
                        CountPartner(above);
                        stack.Push(above);
                    }

                    if (!covered) free = at;
                }

                if (cost >= bestCost || free < 0 || !state.CanTake(free)) continue;
                bestCost = cost;
                best = free;

                // a tied item comes along: it costs a tray place too when no box takes it
                void CountPartner(int item)
                {
                    var other = state.Partner(item);
                    if (other < 0 || seen[other] == i + 1) return;
                    seen[other] = i + 1;
                    if (state.SlotFor(data.items[other].type) < 0) cost++;
                }
            }

            return best;
        }

        /// <summary>
        /// Plays to lose (the tester menu, tests). A full tray is lost, so it fills the tray with items no open box takes, and
        /// takes one that fits only when nothing else is free; each time it prefers a tap that lays bare no
        /// item an open box takes and finishes no box (a finished box opens the next one, which may empty the tray). Every tap it
        /// gives is allowed, and each takes an item from the room. -1 when nothing is left to tap.
        /// </summary>
        public static int NextLosingTap(LevelState state)
        {
            var data = state.Data;
            int best = -1, bestCost = int.MaxValue;
            for (var i = data.items.Length - 1; i >= 0; i--)
            {
                if (!state.CanTake(i)) continue;
                var slot = state.TrayNeed(i) > 0 ? -1 : state.SlotFor(data.items[i].type);
                // tray items first while there is room; then what keeps the boxes and the free fitting items fewest
                var cost = (slot < 0 ? 0 : 100)
                           + (slot >= 0 && state.Filled(slot) + 1 >= data.boxes[state.OpenBox(slot)].count ? 10 : 0)
                           + FittingItemsFreedBy(state, i);
                if (cost >= bestCost) continue;
                best = i;
                bestCost = cost;
            }

            return best;
        }

        // the items an open box takes that taking item would leave uncovered
        private static int FittingItemsFreedBy(LevelState state, int item)
        {
            var data = state.Data;
            var freed = 0;
            for (var j = 0; j < data.items.Length; j++)
            {
                if (!state.InRoom(j) || j == item || state.SlotFor(data.items[j].type) < 0) continue;
                var on = 0;
                var onlyItem = true;
                for (var k = data.coverStart[j]; k < data.coverStart[j + 1]; k++)
                {
                    if (!state.InRoom(data.covers[k])) continue;
                    on++;
                    if (data.covers[k] != item) onlyItem = false;
                }

                if (on > 0 && onlyItem) freed++;
            }

            return freed;
        }

        public static PlayReport Play(LevelData data)
        {
            var state = new LevelState(data);
            var facts = new List<Fact>();
            while (state.Status == LevelStatus.Playing)
            {
                var tap = NextTap(state);
                if (tap < 0 || !state.Apply(tap, facts)) break;
            }

            return Report(state, facts);
        }

        public static PlayReport Replay(LevelData data, IEnumerable<int> actions)
        {
            var state = new LevelState(data);
            var facts = new List<Fact>();
            foreach (var action in actions)
                if (!state.Apply(action, facts)) break;
            return Report(state, facts);
        }

        private static PlayReport Report(LevelState state, List<Fact> facts)
        {
            var picks = 0;
            var peak = 0;
            foreach (var fact in facts)
            {
                if (fact.Kind != FactKind.ItemTrayed) continue;
                picks++;
                if (fact.Slot + 1 > peak) peak = fact.Slot + 1;
            }

            return new PlayReport(state.Status == LevelStatus.Won, picks, peak);
        }
    }
}
