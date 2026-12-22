using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Domain
{
    /// <summary>Ties items of a generated level in pairs (designer GDD 1.4 Tied pair).</summary>
    public static class PairLayout
    {
        private const float Near = 120f, Far = 230f, Apart = 260f;   // room units: a ribbon's length, and pair to pair
        private const int MaxCovers = 2;

        /// <summary>
        /// Ties <paramref name="count"/> pairs: neighbours of different types, neither on the other, none in a cabinet. The first
        /// pair is free at the start and holds an item for an open box. The level is solved again after each; a pair the auto player cannot win
        /// with is not tied. Throws when too few fit.
        /// </summary>
        public static LevelData Tie(LevelData data, int count)
        {
            if (count <= 0) return data;
            var start = new LevelState(data);
            var pairs = new List<PairData>();
            var candidates = new List<(int A, int B, int Order)>();
            for (var a = 0; a < data.items.Length; a++)
            for (var b = a + 1; b < data.items.Length; b++)
            {
                if (data.items[a].type == data.items[b].type || start.DrawerOf(a) >= 0 || start.DrawerOf(b) >= 0) continue;
                var length = Distance(data.items[a].x - data.items[b].x, data.items[a].y - data.items[b].y);
                if (length < Near || length > Far || start.CoveredBy(a).Contains(b)) continue;
                if (start.CoverCount(a) > MaxCovers || start.CoverCount(b) > MaxCovers) continue;
                candidates.Add((a, b, (a * 7919 + b * 1299 + data.level * 31) % 10007));   // scattered, the same every time
            }

            foreach (var (a, b, _) in candidates.OrderBy(c => c.Order).ThenBy(c => c.A).ThenBy(c => c.B))
            {
                if (pairs.Count == count) break;
                if (pairs.Count == 0 && (start.IsCovered(a) || start.IsCovered(b)
                    || start.SlotFor(data.items[a].type) < 0 == start.SlotFor(data.items[b].type) < 0)) continue;
                if (pairs.Any(p => p.a == a || p.b == a || p.a == b || p.b == b || Distance(Middle(data, p.a, p.b, i => i.x) - Middle(data, a, b, i => i.x),
                        Middle(data, p.a, p.b, i => i.y) - Middle(data, a, b, i => i.y)) < Apart)) continue;
                pairs.Add(new PairData { a = a, b = b });
                data.pairs = pairs.ToArray();
                if (!RoomLayout.Solve(data)) pairs.RemoveAt(pairs.Count - 1);
            }

            data.pairs = pairs.ToArray();
            if (pairs.Count < count || !RoomLayout.Solve(data))
                throw new InvalidOperationException($"Level {data.level}: only {pairs.Count} of {count} tied pairs fit.");
            return data;
        }

        private static float Middle(LevelData data, int a, int b, Func<ItemData, float> of) => (of(data.items[a]) + of(data.items[b])) / 2f;
        private static float Distance(float x, float y) => (float)Math.Sqrt(x * x + y * y);
    }
}
