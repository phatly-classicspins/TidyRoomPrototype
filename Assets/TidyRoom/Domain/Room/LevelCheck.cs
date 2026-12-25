using System.Collections.Generic;

namespace Game.Domain
{
    /// <summary>Everything a level file must satisfy before it ships.</summary>
    public static class LevelCheck
    {
        public static List<string> Problems(LevelData d)
        {
            var problems = new List<string>();
            var n = d.items.Length;
            var perType = new int[d.types.Length];
            foreach (var item in d.items) perType[item.type]++;
            foreach (var box in d.boxes) perType[box.type] -= box.count;
            for (var t = 0; t < perType.Length; t++)
                if (perType[t] != 0) problems.Add($"{d.types[t].name}: items minus box places = {perType[t]}");

            if (d.openBoxes != 0 && (d.openBoxes < LevelData.BaseOpenBoxes || d.openBoxes > LevelData.MaxOpenBoxes))
                problems.Add($"{d.openBoxes} boxes open at the start: it takes {LevelData.BaseOpenBoxes} or {LevelData.MaxOpenBoxes}");
            if (d.lockedSlots.Length >= LevelState.BaseTraySlots) problems.Add("every tray place is locked");
            for (var k = 0; k < d.lockedSlots.Length; k++)
                if (d.lockedSlots[k] < 1 || d.lockedSlots[k] >= d.boxes.Length || k > 0 && d.lockedSlots[k] < d.lockedSlots[k - 1])
                    problems.Add($"locked slot {k + 1} asks for {d.lockedSlots[k]} boxes: each needs 1 to {d.boxes.Length - 1}, smallest first");

            var end = 0;   // cabinets lie in item order and share no item
            foreach (var drawer in d.drawers)
            {
                if (drawer.count < DrawerLayout.MinItems || drawer.count > DrawerLayout.MaxItems)
                    problems.Add($"a drawer holds {drawer.count} items, not {DrawerLayout.MinItems} to {DrawerLayout.MaxItems}");
                if (drawer.first < end || drawer.first + drawer.count > n) problems.Add("a drawer names items it cannot hold");
                end = drawer.first + drawer.count;
            }

            if (d.coverStart.Length != n + 1 || d.coverStart[n] != d.covers.Length)
            {
                problems.Add("cover table has the wrong size");
                return problems;
            }

            for (var i = 0; i < n; i++)
                for (var k = d.coverStart[i]; k < d.coverStart[i + 1]; k++)
                    if (d.covers[k] <= i) problems.Add($"item {i} is covered by {d.covers[k]}, which lies below it");

            foreach (var item in d.items)
                if (System.Math.Abs(item.x) > d.roomWidth / 2 || System.Math.Abs(item.y) > d.roomHeight / 2)
                    problems.Add($"a {d.types[item.type].name} lies outside the room");

            var tied = new HashSet<int>();
            foreach (var pair in d.pairs)
            {
                if (pair.a < 0 || pair.b < 0 || pair.a >= n || pair.b >= n || !tied.Add(pair.a) || !tied.Add(pair.b))
                {
                    problems.Add($"tied pair {pair.a}-{pair.b} names an item that is missing or tied already");
                    continue;
                }

                foreach (var drawer in d.drawers)
                    if (pair.a >= drawer.first && pair.a < drawer.first + drawer.count || pair.b >= drawer.first && pair.b < drawer.first + drawer.count)
                        problems.Add($"tied pair {pair.a}-{pair.b} has an item inside a drawer");
                int low = System.Math.Min(pair.a, pair.b), high = System.Math.Max(pair.a, pair.b);
                for (var k = d.coverStart[low]; k < d.coverStart[low + 1]; k++)
                    if (d.covers[k] == high) problems.Add($"tied pair {pair.a}-{pair.b} can never be picked: one lies on the other");
            }

            if (problems.Count > 0) return problems;
            var report = AutoPlayer.Replay(d, d.solution);
            if (!report.Won) problems.Add("the stored solution does not win");
            return problems;
        }
    }
}
