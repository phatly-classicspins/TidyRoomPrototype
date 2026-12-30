using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Game.Domain
{
    /// <summary>
    /// Where the art board put the items of one level: Editor/Levels/Layouts/levelNN.json. Items are listed bottom layer
    /// first, each with its type, tone and picture, so the level's box queue still fits them.
    /// </summary>
    [Serializable]
    public sealed class LayoutFile
    {
        public const string Schema = "tidyroom-layout/v1";

        /// <summary>A layout that also names the level's item types: the board added or took away kinds of items. The box
        /// queue is then worked out again (<see cref="RoomLayout.Boxes"/>).</summary>
        public const string SchemaWithTypes = "tidyroom-layout/v2";

        public string schema;
        public int level;

        /// <summary>v2 only: the level's types, which <see cref="LayoutItem.type"/> indexes; empty keeps the level's own.</summary>
        public LayoutType[] types;
        public LayoutItem[] items;

        /// <summary>The library groups in the order their boxes open, as chosen on the board; empty leaves the order to the game
        /// (<see cref="RoomLayout.Boxes"/>).</summary>
        public string[] boxOrder;
    }

    [Serializable]
    public sealed class LayoutType
    {
        public string group = "";
        public string name;
        public string shape;
        public float hue;
        public int id;
    }

    [Serializable]
    public sealed class LayoutItem
    {
        public int type;
        public int variant;
        public string art = "";
        public float x;
        public float y;
        public float rot;
        public float scale = 1f;
        public bool flip;
    }

    /// <summary>The name an item's picture goes by, shared by the art board, the level tools and the game.</summary>
    public static class ItemArt
    {
        /// <summary>"12-2" for a config item (catalog type 12, picture 2); "candle-1" for a generated one (type name, tone 1).</summary>
        public static string Key(LevelData data, ItemData item) =>
            !string.IsNullOrEmpty(item.art) ? item.art : $"{Slug(data.types[item.type].name)}-{item.variant + 1}";

        /// <summary>The library group of type <paramref name="type"/>: its board group, else its catalog number ("16"), else
        /// its name ("table_clock"). An item's art key is "&lt;group&gt;-&lt;picture&gt;".</summary>
        public static string Group(LevelData data, int type)
        {
            var t = data.types[type];
            return !string.IsNullOrEmpty(t.group) ? t.group : t.id > 0 ? t.id.ToString(CultureInfo.InvariantCulture) : Slug(t.name);
        }

        /// <summary>The picture's file name without extension, under Resources/Items: "item_12_2", "item_candle_1".</summary>
        public static string FileName(string key) => "item_" + Slug(key).Replace('-', '_');

        private static string Slug(string text)
        {
            var b = new StringBuilder();
            foreach (var c in (text ?? "").ToLowerInvariant())
                if (c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-') b.Append(c);
                else if (b.Length > 0 && b[b.Length - 1] != '_') b.Append('_');
            return b.ToString().Trim('_');
        }

        /// <summary>
        /// A picture's outline from its mask file (Editor/Levels/ItemMasks): "w h", then one line per pixel row from the top,
        /// each a list of "start:length" runs of pixels a tap counts on. One pixel is one room unit, the picture's centre is
        /// the item's centre.
        /// </summary>
        public static Shape ParseMask(string text)
        {
            var lines = text.Replace("\r", "").Split('\n');
            var head = lines[0].Split(' ');
            int w = int.Parse(head[0], CultureInfo.InvariantCulture), h = int.Parse(head[1], CultureInfo.InvariantCulture);
            if (w <= 0 || h <= 0 || lines.Length < h + 1) throw new FormatException("mask has the wrong size");
            var inside = new bool[w * h];
            for (var row = 0; row < h; row++)
                foreach (var run in lines[row + 1].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var p = run.Split(':');
                    int start = int.Parse(p[0], CultureInfo.InvariantCulture), length = int.Parse(p[1], CultureInfo.InvariantCulture);
                    for (var x = Math.Max(0, start); x < Math.Min(w, start + length); x++) inside[row * w + x] = true;
                }

            return new Shape(w, h, (x, y) =>
            {
                int px = (int)Math.Floor(x + w / 2f), py = (int)Math.Floor(h / 2f - y);
                return px >= 0 && py >= 0 && px < w && py < h && inside[py * w + px] ? -1f : 1f;
            });
        }
    }

    /// <summary>
    /// Lays a level's items out again (from the art board) and works out once more what covers what and a winning pick order,
    /// from each item's own picture where it has one and its placeholder silhouette otherwise.
    /// </summary>
    public static class RoomLayout
    {
        public const float Cell = 4f;
        public const float BlockLower = 0.07f;
        public const float BlockUpper = 0.35f;

        public static bool Blocks(int overlap, int lowerArea, int upperArea) =>
            overlap >= lowerArea * BlockLower || overlap >= upperArea * BlockUpper;

        /// <summary>
        /// <paramref name="data"/> with <paramref name="layout"/>'s items (or its own when null), covers and solution worked out
        /// again. <paramref name="pictureOf"/> gives an art key's outline, or null for none yet. Throws with the reason when the
        /// layout does not fit the level or the auto player cannot win it. <paramref name="backdrop"/> is the level's backdrop
        /// file, if any: a safe area wider or taller than the room makes the room that big, since the player can pan all over it, and
        /// its number of boxes open at the start becomes the level's.
        /// </summary>
        public static LevelData Build(LevelData data, LayoutFile layout, Func<string, Shape> pictureOf, RoomBackdropFile backdrop = null)
        {
            var withTypes = layout?.types != null && layout.types.Length > 0;
            if (layout != null && !withTypes && (data.drawers.Length > 0 || data.pairs.Length > 0))
                throw new InvalidOperationException("the level has drawers or tied pairs, which the art board cannot lay out yet");
            var items = layout == null ? data.items.Select(Copy).ToArray() : withTypes ? NewItems(layout) : Items(data, layout);
            var copy = new LevelData
            {
                level = data.level, label = data.label, room = data.room, timeLimit = data.timeLimit,
                roomWidth = data.roomWidth, roomHeight = data.roomHeight, types = data.types, boxes = data.boxes, items = items, lockedSlots = data.lockedSlots,
                // they name items by number: a layout with items of its own (user, 2026-12-29) leaves them out
                drawers = withTypes ? Array.Empty<DrawerData>() : data.drawers, pairs = withTypes ? Array.Empty<PairData>() : data.pairs
            };
            copy.openBoxes = backdrop != null ? backdrop.openBoxes : data.openBoxes;
            if (copy.openBoxes == LevelData.BaseOpenBoxes) copy.openBoxes = 0;
            if (backdrop != null && backdrop.TryGetSafe(out var safeX, out var safeY, out var safeWidth, out var safeHeight))
            {
                copy.roomWidth = Math.Max(copy.roomWidth, 2f * Math.Abs(safeX) + safeWidth);   // the room is centred on 0, 0
                copy.roomHeight = Math.Max(copy.roomHeight, Math.Max(2f * Math.Abs(safeY) + safeHeight, 2f * (safeY + backdrop.SafeOver) + safeHeight));
            }

            if (withTypes)
            {
                if (layout.level != data.level) throw new InvalidOperationException($"the layout is for level {layout.level}");
                copy.types = layout.types.Select(t => new TypeData { name = t.name, shape = t.shape, hue = t.hue, id = t.id, group = t.group ?? "" }).ToArray();
                foreach (var t in copy.types)
                    if (!ShapeLibrary.Has(t.shape)) throw new InvalidOperationException($"type {t.name} has no placeholder shape '{t.shape}'");
                if (items.Length == 0) throw new InvalidOperationException("the level has no items");
                copy.boxes = Boxes(data, copy);
            }

            var ordered = layout?.boxOrder != null && layout.boxOrder.Length > 0;
            if (ordered) copy.boxes = OrderedBoxes(copy, layout.boxOrder);

            var outside = Enumerable.Range(0, items.Length)
                .Where(i => Math.Abs(items[i].x) > copy.roomWidth / 2 || Math.Abs(items[i].y) > copy.roomHeight / 2)
                .Select(i => $"item {i + 1} ({ItemArt.Key(copy, items[i])}) has its centre outside the room").ToArray();
            if (outside.Length > 0) throw new InvalidOperationException(string.Join("; ", outside));

            Cover(copy, item => pictureOf(ItemArt.Key(copy, item)) ?? ShapeLibrary.Get(copy.types[item.type].shape));
            var won = Solve(copy);
            if (!won && ordered)
                throw new InvalidOperationException($"the auto player cannot win it with the board's box order and {LevelState.BaseTraySlots} tray slots");
            if (!won && !(withTypes && SolveWithOtherQueue(copy))) throw new InvalidOperationException($"the auto player cannot win it with {LevelState.BaseTraySlots} tray slots: too many items lie on each other");
            var problems = LevelCheck.Problems(copy);
            if (problems.Count > 0) throw new InvalidOperationException(string.Join("; ", problems));
            return copy;
        }

        private static ItemData[] Items(LevelData data, LayoutFile layout)
        {
            if (layout.level != data.level) throw new InvalidOperationException($"the layout is for level {layout.level}");
            var want = data.items.Select(i => (i.type, i.variant, art: i.art ?? "")).OrderBy(t => t).ToList();
            var have = layout.items.Select(i => (i.type, i.variant, art: i.art ?? "")).OrderBy(t => t).ToList();
            if (!want.SequenceEqual(have))
                throw new InvalidOperationException("the layout's items are not the level's items: the level changed since the board loaded it");
            return layout.items.Select(i => new ItemData
            {
                type = i.type, variant = i.variant, art = i.art ?? "", x = Round(i.x), y = Round(i.y),
                rot = Round(Normalize(i.rot)), scale = Round(i.scale > 0f ? i.scale : 1f), flip = i.flip
            }).ToArray();
        }

        private static ItemData[] NewItems(LayoutFile layout)
        {
            var n = layout.types.Length;
            var used = new bool[n];
            var items = layout.items.Select((i, k) =>
            {
                if (i.type < 0 || i.type >= n) throw new InvalidOperationException($"item {k + 1} names type {i.type}, which the layout does not have");
                used[i.type] = true;
                return new ItemData
                {
                    type = i.type, variant = Math.Max(0, i.variant) % 3, art = i.art ?? "", x = Round(i.x), y = Round(i.y),
                    rot = Round(Normalize(i.rot)), scale = Round(i.scale > 0f ? i.scale : 1f), flip = i.flip
                };
            }).ToArray();
            for (var t = 0; t < n; t++)
                if (!used[t]) throw new InvalidOperationException($"type {layout.types[t].name} has no item");
            var groups = layout.types.Select(t => t.group ?? "").Where(g => g.Length > 0).ToList();
            if (groups.Count != groups.Distinct().Count()) throw new InvalidOperationException("two types are the same library group");
            return items;
        }

        /// <summary>
        /// The box queue after the board changed the level's items. A type whose item count did not change keeps its boxes as
        /// they were; one that changed gets one box of all its items where its first box was; a new type gets one box at the
        /// end; a type with no items left loses its boxes. Types are matched by <see cref="ItemArt.Group"/>.
        /// </summary>
        public static BoxData[] Boxes(LevelData before, LevelData after)
        {
            var count = new int[after.types.Length];
            foreach (var item in after.items) count[item.type]++;
            var typeOf = new Dictionary<string, int>();
            for (var t = 0; t < after.types.Length; t++) typeOf[ItemArt.Group(after, t)] = t;
            var had = new Dictionary<string, int>();
            foreach (var item in before.items)
            {
                var g = ItemArt.Group(before, item.type);
                had[g] = had.TryGetValue(g, out var c) ? c + 1 : 1;
            }

            var boxes = new List<BoxData>();
            var placed = new bool[after.types.Length];
            foreach (var box in before.boxes)
            {
                if (!typeOf.TryGetValue(ItemArt.Group(before, box.type), out var t)) continue;
                var g = ItemArt.Group(after, t);
                if (had.TryGetValue(g, out var old) && old == count[t]) boxes.Add(new BoxData { type = t, count = box.count });
                else if (!placed[t]) boxes.Add(new BoxData { type = t, count = count[t] });
                placed[t] = true;
            }

            for (var t = 0; t < after.types.Length; t++)
                if (!placed[t]) boxes.Add(new BoxData { type = t, count = count[t] });
            return boxes.ToArray();
        }

        /// <summary>
        /// The box queue the board asked for: one box per group, in the order of <paramref name="order"/>. A listed group the
        /// level has no items of is passed over, a group the list leaves out comes last, in the order of the types.
        /// </summary>
        public static BoxData[] OrderedBoxes(LevelData data, string[] order)
        {
            var twice = order.GroupBy(g => g).FirstOrDefault(g => g.Count() > 1);
            if (twice != null) throw new InvalidOperationException($"the box order names group {twice.Key} twice");
            var count = new int[data.types.Length];
            foreach (var item in data.items) count[item.type]++;
            int Place(int type)
            {
                var at = Array.IndexOf(order, ItemArt.Group(data, type));
                return at < 0 ? order.Length : at;
            }

            return Enumerable.Range(0, count.Length).Where(t => count[t] > 0).OrderBy(Place)   // stable: ties keep the types' order
                .Select(t => new BoxData { type = t, count = count[t] }).ToArray();
        }

        /// <summary>
        /// Without a <see cref="LayoutFile.boxOrder"/> nobody picks the box order, and new groups queue up last whatever lies on them, so a level can be
        /// lost only by its order. Looks for one the auto player wins, starting from the present one and moving one box at a
        /// time, always the same way for the same level. False, with the boxes as they were, when it finds none.
        /// </summary>
        public static bool SolveWithOtherQueue(LevelData data)
        {
            const int Tries = 6000, Restart = 500;
            var original = data.boxes;
            if (original.Length < 2) return false;
            uint seed = (uint)data.level * 2654435761u + 1u;
            int Next(int below)
            {
                seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                return (int)(seed % (uint)below);
            }

            var at = original;
            var left = LeftOver(data);
            for (var i = 1; i <= Tries; i++)
            {
                var queue = new List<BoxData>(at);
                for (var moves = i % Restart == 0 ? queue.Count : 1; moves > 0; moves--)
                {
                    var from = Next(queue.Count);
                    var box = queue[from];
                    queue.RemoveAt(from);
                    queue.Insert(Next(queue.Count + 1), box);
                }

                data.boxes = queue.ToArray();
                var now = LeftOver(data);
                if (now == 0 && Solve(data)) return true;
                if (now > left && i % Restart != 0) continue;
                left = now;
                at = data.boxes;
            }

            data.boxes = original;
            return false;
        }

        // the items still in the room when the auto player's game ends
        private static int LeftOver(LevelData data)
        {
            var state = new LevelState(data);
            var facts = new List<Fact>();
            while (state.Status == LevelStatus.Playing)
            {
                var tap = AutoPlayer.NextTap(state);
                if (tap < 0 || !state.Apply(tap, facts)) break;
            }

            if (state.Status == LevelStatus.Won) return 0;
            var left = 1;
            for (var i = 0; i < data.items.Length; i++) if (state.InRoom(i)) left++;
            return left;
        }

        private static ItemData Copy(ItemData i) => new ItemData
        {
            type = i.type, x = i.x, y = i.y, rot = i.rot, variant = i.variant, scale = i.scale, flip = i.flip, art = i.art
        };

        /// <summary>Later items lie on earlier ones; a large enough overlap blocks.</summary>
        public static void Cover(LevelData data, Func<ItemData, Shape> shapeOf)
        {
            int cols = (int)Math.Ceiling(data.roomWidth / Cell), rows = (int)Math.Ceiling(data.roomHeight / Cell);
            var layers = new List<int>[cols * rows];
            var areas = new int[data.items.Length];
            var coveredBy = new List<int>[data.items.Length];
            for (var i = 0; i < coveredBy.Length; i++) coveredBy[i] = new List<int>();

            for (var i = 0; i < data.items.Length; i++)
            {
                // a cabinet is one thing in the pile, laid where its first item is; its items stand for it together
                var drawer = Array.Find(data.drawers, d => i >= d.first && i < d.first + d.count);
                if (drawer != null && i > drawer.first) continue;
                var item = drawer == null ? data.items[i] : new ItemData { x = drawer.x, y = drawer.y, scale = drawer.Scale, flip = drawer.flip };
                var overlap = new Dictionary<int, int>();
                int ox = (int)((item.x + data.roomWidth / 2f) / Cell), oy = (int)((item.y + data.roomHeight / 2f) / Cell);
                foreach (var (x, y) in Mask(drawer == null ? shapeOf(item) : DrawerLayout.Outline, item))
                {
                    areas[i]++;
                    int cx = ox + x, cy = oy + y;
                    if (cx < 0 || cy < 0 || cx >= cols || cy >= rows) continue;
                    var layer = layers[cy * cols + cx] ?? (layers[cy * cols + cx] = new List<int>());
                    foreach (var below in layer) overlap[below] = overlap.TryGetValue(below, out var c) ? c + 1 : 1;
                    layer.Add(i);
                }

                foreach (var pair in overlap)
                {
                    if (!Blocks(pair.Value, areas[pair.Key], areas[i])) continue;
                    var under = Array.Find(data.drawers, d => d.first == pair.Key);
                    for (var below = 0; below < (under?.count ?? 1); below++)
                    for (var above = 0; above < (drawer?.count ?? 1); above++) coveredBy[pair.Key + below].Add(i + above);
                }
            }

            foreach (var drawer in data.drawers)   // inside, each lies under those above it
                for (var below = drawer.first; below < drawer.first + drawer.count; below++)
                for (var above = below + 1; above < drawer.first + drawer.count; above++) coveredBy[below].Add(above);

            var start = new int[data.items.Length + 1];
            var covers = new List<int>();
            for (var i = 0; i < coveredBy.Length; i++)
            {
                start[i] = covers.Count;
                coveredBy[i].Sort();
                covers.AddRange(coveredBy[i]);
            }

            start[coveredBy.Length] = covers.Count;
            data.coverStart = start;
            data.covers = covers.ToArray();
        }

        /// <summary>Grid cells inside the item's outline, relative to its centre: mirrored, sized, then turned.</summary>
        private static List<(int X, int Y)> Mask(Shape shape, ItemData item)
        {
            var scale = item.Scale;
            var reach = (int)Math.Ceiling(Math.Sqrt(shape.Width * shape.Width + shape.Height * shape.Height) * scale / 2 / Cell);
            var angle = item.rot * Math.PI / 180.0;
            float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
            var cells = new List<(int X, int Y)>();
            for (var y = -reach; y <= reach; y++)
            for (var x = -reach; x <= reach; x++)
            {
                float dx = x * Cell, dy = y * Cell;
                float lx = (dx * cos + dy * sin) / scale, ly = (dy * cos - dx * sin) / scale;
                if (shape.Outline(item.flip ? -lx : lx, ly) <= 0) cells.Add((x, y));
            }

            return cells;
        }

        /// <summary>Stores the auto player's winning taps; false when it needs help.</summary>
        public static bool Solve(LevelData data)
        {
            var state = new LevelState(data);
            var facts = new List<Fact>();
            var taps = new List<int>();
            while (state.Status == LevelStatus.Playing)
            {
                var tap = AutoPlayer.NextTap(state);
                if (tap < 0 || !state.Apply(tap, facts)) break;
                taps.Add(tap);
            }

            var report = AutoPlayer.Replay(data, taps);
            if (!report.Won || report.TrayPeak >= LevelState.BaseTraySlots) return false;
            data.solution = taps.ToArray();
            data.trayPicks = report.TrayPicks;
            data.trayPeak = report.TrayPeak;
            return true;
        }

        private static float Normalize(float degrees)
        {
            degrees %= 360f;
            if (degrees > 180f) degrees -= 360f;
            if (degrees <= -180f) degrees += 360f;
            return degrees;
        }

        private static float Round(float value) => (float)Math.Round(value, 2);
    }
}
