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
            for (var i = state.Data.items.Length - 1; i >= 0; i--)
                if (state.InRoom(i) && state.SlotFor(state.Data.items[i].type) >= 0 && !state.IsCovered(i)) return i;
            return -1;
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
                var covers = state.CoverCount(i);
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
                while (stack.Count > 0)
                {
                    var at = stack.Pop();
                    var covered = false;
                    for (var k = data.coverStart[at]; k < data.coverStart[at + 1]; k++)
                    {
                        var above = data.covers[k];
                        if (!state.InRoom(above)) continue;
                        covered = true;
                        if (seen[above] == i + 1) continue;
                        seen[above] = i + 1;
                        if (state.SlotFor(data.items[above].type) < 0) cost++;
                        stack.Push(above);
                    }

                    if (!covered) free = at;
                }

                if (cost >= bestCost) continue;
                bestCost = cost;
                best = free;
            }

            return best;
        }

        public static PlayReport Play(LevelData data)
        {
            var state = new LevelState(data);
            var facts = new List<Fact>();
            while (state.Status == LevelStatus.Playing)
            {
                var tap = NextTap(state);
                if (tap < 0) break;
                state.Apply(tap, facts);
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
