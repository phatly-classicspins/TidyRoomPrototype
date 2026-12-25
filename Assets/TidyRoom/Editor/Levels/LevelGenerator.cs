using System;
using System.Collections.Generic;
using System.Linq;
using Game.Domain;

namespace Game.Editor
{
    /// <summary>
    /// Builds a level from its box queue. It first writes down a winning pick order, then stacks the items
    /// in reverse: what is picked later lies lower. An item can therefore only be covered by items picked
    /// before it, so the level is always winnable without ads. Many seeds are tried and the one whose
    /// tray use (played by AutoPlayer) is nearest to the spec is kept.
    /// </summary>
    public sealed class LevelGenerator
    {
        private const float RoomWidth = 1728f;
        private const float RoomHeight = 1240f;
        private const float Cell = 4f;
        private const float WallShare = 0.10f;

        /// <summary>An overlap blocks when it hides this share of the lower item, or most of the upper one lies on it.</summary>
        private const float BlockLower = 0.07f;
        private const float BlockUpper = 0.35f;
        private const float MinVisible = 0.38f;
        /// <summary>The most items a generated level may need in the tray at once. The levels were tuned when the tray had 5 places;
        /// this stays 4 so that Rebuild keeps the same layouts now that it has 7 (their difficulty is to be tuned again).</summary>
        private const int MaxTray = 4;

        private static readonly int Cols = (int)(RoomWidth / Cell);
        private static readonly int Rows = (int)(RoomHeight / Cell);
        private static readonly float[] Hues = { 0f, 28f, 48f, 88f, 135f, 172f, 200f, 225f, 262f, 290f, 328f };

        private readonly LevelSpec _spec;
        private readonly Random _random;
        private readonly List<int> _touched = new List<int>();
        private int[] _hidden;

        private LevelGenerator(LevelSpec spec, int seed)
        {
            _spec = spec;
            _random = new Random(seed);
        }

        public static LevelData Build(LevelSpec spec, int tries = 60)
        {
            LevelData best = null;
            var bestMiss = int.MaxValue;
            for (var i = 0; i < tries && bestMiss > 0; i++)
            {
                var data = new LevelGenerator(spec, spec.level * 1000 + i).BuildOnce();
                var played = AutoPlayer.Play(data);
                if (!played.Won || played.TrayPeak > MaxTray) continue;
                var miss = Math.Abs(played.TrayPicks - spec.trayPicks);
                if (miss >= bestMiss) continue;
                bestMiss = miss;
                best = data;
                best.trayPicks = played.TrayPicks;
                best.trayPeak = played.TrayPeak;
            }

            if (best == null) throw new InvalidOperationException($"Level {spec.level}: no seed gave a playable layout.");
            return best;
        }

        // ---- step 1: the pick order -------------------------------------------------------------------

        private struct Pick
        {
            public int Type;
            public bool ToTray;
        }

        private List<Pick> BuildPicks()
        {
            var boxes = _spec.boxes;
            var left = boxes.Select(b => b.count).ToArray();
            var open = new List<int>();
            var next = 0;
            while (open.Count < LevelData.BaseOpenBoxes && next < boxes.Length) open.Add(next++);

            var picks = new List<Pick>();
            var tray = new List<int>();
            var trayLeft = _spec.trayPicks;
            var itemsLeft = boxes.Sum(b => b.count);
            var slot = 0;
            while (open.Count > 0)
            {
                if (slot >= open.Count || _random.NextDouble() < 0.3) slot = _random.Next(open.Count);
                var useful = Math.Max(1.0, itemsLeft - 25);
                if (trayLeft > 0 && tray.Count < MaxTray - 1 && _random.NextDouble() < 1.5 * trayLeft / useful)
                {
                    var type = FutureType(boxes, left, open, next, tray);
                    if (type >= 0)
                    {
                        picks.Add(new Pick { Type = type, ToTray = true });
                        tray.Add(type);
                        trayLeft--;
                        itemsLeft--;
                    }
                }

                var at = slot;
                for (var s = 0; s < open.Count; s++)
                    if (boxes[open[s]].type == boxes[open[slot]].type) { at = s; break; }
                picks.Add(new Pick { Type = boxes[open[at]].type });
                itemsLeft--;
                left[open[at]]--;
                while (at >= 0 && left[open[at]] == 0)
                {
                    if (next < boxes.Length) open[at] = next++;
                    else { open.RemoveAt(at); break; }
                    for (var i = tray.Count - 1; i >= 0 && left[open[at]] > 0; i--)
                    {
                        if (tray[i] != boxes[open[at]].type) continue;
                        tray.RemoveAt(i);
                        left[open[at]]--;
                    }
                }
            }

            return picks;
        }

        private int FutureType(BoxData[] boxes, int[] left, List<int> open, int next, List<int> tray)
        {
            for (var attempt = 0; attempt < 8; attempt++)
            {
                var box = next + 1 + _random.Next(6);
                if (box >= boxes.Length) continue;
                var type = boxes[box].type;
                if (open.Any(o => boxes[o].type == type)) continue;
                var first = next;
                while (boxes[first].type != type) first++;
                if (tray.Count(t => t == type) < left[first] - 1) return type;
            }

            return -1;
        }

        // ---- step 2: stacking -------------------------------------------------------------------------

        private sealed class Stamp
        {
            public int[] Cells;
            public int Area;
            public int Visible;
        }

        private LevelData BuildOnce()
        {
            var picks = BuildPicks();
            var n = picks.Count;
            var shapes = _spec.types.Select(t => ShapeLibrary.Get(TypeShapes.For(t))).ToArray();
            var items = new ItemData[n];
            var stamps = new Stamp[n];
            var top = new int[Cols * Rows];
            for (var i = 0; i < top.Length; i++) top[i] = -1;
            var layers = new List<int>[Cols * Rows];
            var coveredBy = new List<int>[n];
            var perType = new int[_spec.types.Length];

            for (var i = 0; i < n; i++)
            {
                coveredBy[i] = new List<int>();
                var pick = picks[n - 1 - i];
                var shape = shapes[pick.Type];
                // A tray pick must sit on the item picked right after it, which was placed just before.
                var target = pick.ToTray && i > 0 ? i - 1 : -1;
                ItemData bestItem = null;
                Stamp bestStamp = null;
                var bestScore = float.MinValue;
                for (var attempt = 0; attempt < 36; attempt++)
                {
                    var item = new ItemData
                    {
                        type = pick.Type,
                        rot = _random.Next(-5, 6) * 7f,
                        variant = perType[pick.Type] % 3
                    };
                    Place(item, shape, target < 0 ? null : items[target]);
                    var stamp = Rasterize(item, shape);
                    if (stamp == null) continue;
                    var score = Score(stamp, top, stamps, target, layers);
                    if (score <= bestScore) continue;
                    bestScore = score;
                    bestItem = item;
                    bestStamp = stamp;
                }

                if (bestItem == null) throw new InvalidOperationException($"Level {_spec.level}: no room for an item.");
                perType[pick.Type]++;
                items[i] = bestItem;
                stamps[i] = bestStamp;
                var overlap = new Dictionary<int, int>();
                foreach (var cell in bestStamp.Cells)
                {
                    if (top[cell] >= 0) stamps[top[cell]].Visible--;
                    top[cell] = i;
                    var layer = layers[cell] ?? (layers[cell] = new List<int>());
                    foreach (var below in layer)
                        overlap[below] = overlap.TryGetValue(below, out var c) ? c + 1 : 1;
                    layer.Add(i);
                }

                foreach (var pair in overlap)
                    if (Blocks(pair.Value, stamps[pair.Key].Area, bestStamp.Area)) coveredBy[pair.Key].Add(i);
            }

            return ToLevel(picks, items, coveredBy);
        }

        internal static bool Blocks(int overlap, int lowerArea, int upperArea) =>
            overlap >= lowerArea * BlockLower || overlap >= upperArea * BlockUpper;

        private void Place(ItemData item, Shape shape, ItemData target)
        {
            var angle = item.rot * Math.PI / 180.0;
            float cos = (float)Math.Abs(Math.Cos(angle)), sin = (float)Math.Abs(Math.Sin(angle));
            var halfX = RoomWidth / 2 - (shape.Width * cos + shape.Height * sin) / 2 - Cell;
            var halfHeight = (shape.Width * sin + shape.Height * cos) / 2 + Cell;
            float minY = -RoomHeight / 2 + halfHeight, maxY = RoomHeight * (0.5f - WallShare) - halfHeight;
            if (target == null)
            {
                item.x = Lerp(-halfX, halfX);
                item.y = Lerp(minY, maxY);
                return;
            }

            item.x = Snap(Math.Max(-halfX, Math.Min(halfX, target.x + Lerp(-90f, 90f))));
            item.y = Snap(Math.Max(minY, Math.Min(maxY, target.y + Lerp(-80f, 80f))));
        }

        private float Lerp(float from, float to) => Snap(from + (to - from) * (float)_random.NextDouble());

        private static float Snap(float value) => (float)Math.Round(value / Cell) * Cell;

        private static readonly Dictionary<(Shape, float), (int X, int Y)[]> Masks = new Dictionary<(Shape, float), (int X, int Y)[]>();

        /// <summary>Grid cells inside a rotated silhouette, relative to its centre.</summary>
        private static (int X, int Y)[] MaskOf(Shape shape, float rot)
        {
            lock (Masks)
            {
                if (Masks.TryGetValue((shape, rot), out var mask)) return mask;
                var reach = (int)Math.Ceiling(Math.Sqrt(shape.Width * shape.Width + shape.Height * shape.Height) / 2 / Cell);
                var angle = rot * Math.PI / 180.0;
                float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
                var cells = new List<(int X, int Y)>();
                for (var y = -reach; y <= reach; y++)
                for (var x = -reach; x <= reach; x++)
                {
                    float dx = x * Cell, dy = y * Cell;
                    if (shape.Outline(dx * cos + dy * sin, dy * cos - dx * sin) <= 0) cells.Add((x, y));
                }

                return Masks[(shape, rot)] = cells.ToArray();
            }
        }

        private static Stamp Rasterize(ItemData item, Shape shape)
        {
            var mask = MaskOf(shape, item.rot);
            var cells = new int[mask.Length];
            int cx = (int)((item.x + RoomWidth / 2) / Cell), cy = (int)((item.y + RoomHeight / 2) / Cell);
            for (var i = 0; i < mask.Length; i++)
            {
                int x = cx + mask[i].X, y = cy + mask[i].Y;
                if (x < 0 || y < 0 || x >= Cols || y >= Rows) return null;
                cells[i] = y * Cols + x;
            }

            return new Stamp { Cells = cells, Area = cells.Length, Visible = cells.Length };
        }

        /// <summary>Prefers open floor, and refuses to bury anything so deep that it cannot be found.</summary>
        private float Score(Stamp stamp, int[] top, Stamp[] stamps, int target, List<int>[] layers)
        {
            if (_hidden == null || _hidden.Length < stamps.Length) _hidden = new int[stamps.Length];
            _touched.Clear();
            var onTarget = 0;
            var overlap = 0;
            foreach (var cell in stamp.Cells)
            {
                var below = top[cell];
                if (below < 0) continue;
                overlap++;
                if (_hidden[below]++ == 0) _touched.Add(below);
                if (target >= 0 && layers[cell].Contains(target)) onTarget++;
            }

            var score = -(float)overlap / stamp.Area + (float)_random.NextDouble() * 0.5f;
            foreach (var below in _touched)
            {
                var visible = (float)(stamps[below].Visible - _hidden[below]) / stamps[below].Area;
                _hidden[below] = 0;
                if (visible < MinVisible) score -= 4f + 20f * (MinVisible - visible);
            }

            if (target >= 0 && !Blocks(onTarget, stamps[target].Area, stamp.Area)) score -= 30f;
            return score;
        }

        // ---- step 3: the level file -------------------------------------------------------------------

        private LevelData ToLevel(List<Pick> picks, ItemData[] items, List<int>[] coveredBy)
        {
            var start = new int[items.Length + 1];
            var covers = new List<int>();
            for (var i = 0; i < items.Length; i++)
            {
                start[i] = covers.Count;
                covers.AddRange(coveredBy[i]);
            }

            start[items.Length] = covers.Count;
            return new LevelData
            {
                level = _spec.level,
                label = _spec.label,
                room = _spec.room,
                roomWidth = RoomWidth,
                roomHeight = RoomHeight,
                types = TypesOf(_spec.level, _spec.types),
                items = items,
                boxes = _spec.boxes,
                coverStart = start,
                covers = covers.ToArray(),
                solution = Enumerable.Range(0, items.Length).Select(i => items.Length - 1 - i).ToArray()
            };
        }

        /// <summary>Types that share a silhouette get hues far apart.</summary>
        internal static TypeData[] TypesOf(int level, string[] names, Func<string, string> shapeOf = null)
        {
            var used = new Dictionary<string, int>();
            var result = new TypeData[names.Length];
            for (var t = 0; t < result.Length; t++)
            {
                var shape = shapeOf != null ? shapeOf(names[t]) : TypeShapes.For(names[t]);
                used.TryGetValue(shape, out var twin);
                used[shape] = twin + 1;
                result[t] = new TypeData
                {
                    name = names[t],
                    shape = shape,
                    hue = Hues[(t * 4 + twin * 5 + level) % Hues.Length]
                };
            }

            return result;
        }
    }
}
