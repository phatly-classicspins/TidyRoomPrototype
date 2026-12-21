using System;
using System.Collections.Generic;
using System.Linq;
using Game.Domain;

namespace Game.Editor
{
    /// <summary>
    /// A hand-made level: Configs/level_000NN.json. Items are listed bottom layer first; positions are in screen units
    /// (1080 to the screen's width) from the room's centre left to right, and from the screen's centre up and down: the room
    /// spans Y -750 to 330. See GDD §6.
    /// </summary>
    [Serializable]
    public sealed class LevelConfig
    {
        public int LevelNumber;
        public string Title;
        public string Background;

        /// <summary>Seconds. Not used: the game has no timer.</summary>
        public int TimeLimit;

        /// <summary>0 Normal, 1 Hard, 2 Super Hard.</summary>
        public int Difficulty;

        /// <summary>The room's width in screen units; 0 means 1440.</summary>
        public float PlayAreaWidth;

        /// <summary>The box queue, in order. Type is an id of item-catalog.json.</summary>
        public LevelOrder[] Orders;
        public LevelItem[] Items;
    }

    [Serializable]
    public sealed class LevelOrder
    {
        public int Type;
        public int Count;
    }

    [Serializable]
    public sealed class LevelItem
    {
        /// <summary>"type-picture": "12-2" is a catalog type 12 drawn with its picture 2.</summary>
        public string Id;

        /// <summary>Reserved for special items; empty for now.</summary>
        public string Kind;
        public float X;
        public float Y;

        /// <summary>Size; a negative value mirrors the item.</summary>
        public float ScaleX;
        public float ScaleY;

        /// <summary>Degrees, counter-clockwise.</summary>
        public float Angle;
    }

    /// <summary>item-catalog.json: every item type a config may use.</summary>
    [Serializable]
    public sealed class ItemCatalog
    {
        public CatalogItem[] items;
    }

    [Serializable]
    public sealed class CatalogItem
    {
        public int id;
        public string name;

        /// <summary>The placeholder silhouette (ShapeLibrary) until the type has its own picture.</summary>
        public string shape;
    }

    /// <summary>
    /// Turns a <see cref="LevelConfig"/> into a level file. Items keep their place, turn, size, mirroring and layer, and the box
    /// queue is kept as it is. What covers what is worked out from the placeholder silhouettes by the generator's rule, so what
    /// looks covered is covered. If the auto player cannot win it at the config's size, the placeholders are tried smaller
    /// (they are fuller than the pictures they stand in for); a level that cannot be won at any of <see cref="Sizes"/> is refused.
    /// </summary>
    public static class LevelConfigImporter
    {
        /// <summary>Room units per screen unit: the room counts 1620 to the screen's width.</summary>
        public const float Units = 1.5f;

        private const float DefaultWidth = 1440f;
        private const float Top = 330f;
        private const float Bottom = -750f;
        private const float Edge = 30f;
        private const float Cell = 4f;

        /// <summary>Placeholder sizes tried, largest first, as a share of the config's size.</summary>
        public static readonly float[] Sizes = { 1f, 0.95f, 0.9f, 0.85f, 0.8f, 0.75f, 0.7f, 0.65f, 0.6f };

        public static LevelData Build(LevelConfig config, ItemCatalog catalog, out float size)
        {
            var known = catalog.items.ToDictionary(i => i.id);
            var ids = config.Orders.Select(o => o.Type).Distinct().ToArray();
            foreach (var id in ids)
                if (!known.ContainsKey(id)) throw Fail(config, $"type {id} is not in the item catalog");
            var typeOf = ids.Select((id, t) => (id, t)).ToDictionary(p => p.id, p => p.t);
            Check(config, typeOf);

            var width = Math.Max(config.PlayAreaWidth > 0f ? config.PlayAreaWidth : DefaultWidth, 2f * (config.Items.Max(i => Math.Abs(i.X)) + Edge));
            var top = Math.Max(Top, config.Items.Max(i => i.Y) + Edge);
            var bottom = Math.Min(Bottom, config.Items.Min(i => i.Y) - Edge);
            var middle = (top + bottom) / 2f;

            var items = config.Items.Select(item =>
            {
                var (type, picture) = Parse(config, item.Id);
                // upside down is mirrored left to right and turned half a turn
                float sx = item.ScaleX, rot = item.Angle;
                if (item.ScaleY < 0f) { sx = -sx; rot += 180f; }
                return new ItemData
                {
                    type = typeOf[type],
                    x = Round(item.X * Units),
                    y = Round((item.Y - middle) * Units),
                    rot = Round(Normalize(rot)),
                    variant = (Math.Max(1, picture) - 1) % 3,
                    scale = Math.Abs(sx),
                    flip = sx < 0f,
                    art = item.Id
                };
            }).ToArray();

            var shapes = ids.ToDictionary(id => known[id].name,
                id => string.IsNullOrEmpty(known[id].shape) ? TypeShapes.For(known[id].name) : known[id].shape);
            var types = LevelGenerator.TypesOf(config.LevelNumber, ids.Select(id => known[id].name).ToArray(), name => shapes[name]);
            for (var t = 0; t < types.Length; t++) types[t].id = ids[t];

            var data = new LevelData
            {
                level = config.LevelNumber,
                label = config.Difficulty == 2 ? "Super Hard" : config.Difficulty == 1 ? "Hard" : "Normal",
                room = config.Title,
                timeLimit = config.TimeLimit,
                roomWidth = (float)Math.Ceiling(width * Units),
                roomHeight = (float)Math.Ceiling((top - bottom) * Units),
                types = types,
                items = items,
                boxes = config.Orders.Select(o => new BoxData { type = typeOf[o.Type], count = o.Count }).ToArray()
            };

            foreach (var s in Sizes)
            {
                var sized = Resize(data, s);
                if (!Solve(sized)) continue;
                size = s;
                return sized;
            }

            throw Fail(config, $"the auto player cannot win it, even with items at {Sizes[Sizes.Length - 1]:0.##} of their size");
        }

        /// <summary>Every item has a box place, and every box place an item.</summary>
        private static void Check(LevelConfig config, Dictionary<int, int> typeOf)
        {
            if (config.Difficulty < 0 || config.Difficulty > 2) throw Fail(config, $"difficulty {config.Difficulty} is not 0, 1 or 2");
            if (config.Orders.Any(o => o.Count <= 0)) throw Fail(config, "a box holds nothing");
            var have = new Dictionary<int, int>();
            foreach (var item in config.Items)
            {
                var (type, _) = Parse(config, item.Id);
                if (!typeOf.ContainsKey(type)) throw Fail(config, $"item {item.Id} has no box");
                have[type] = have.TryGetValue(type, out var n) ? n + 1 : 1;
            }

            foreach (var group in config.Orders.GroupBy(o => o.Type))
            {
                have.TryGetValue(group.Key, out var n);
                if (n != group.Sum(o => o.Count)) throw Fail(config, $"type {group.Key} has {n} items for {group.Sum(o => o.Count)} box places");
            }
        }

        private static (int Type, int Picture) Parse(LevelConfig config, string id)
        {
            var parts = (id ?? "").Split('-');
            if (parts.Length != 2 || !int.TryParse(parts[0], out var type) || !int.TryParse(parts[1], out var picture))
                throw Fail(config, $"item id '{id}' is not \"type-picture\"");
            return (type, picture);
        }

        /// <summary>The same level with every item at <paramref name="size"/> of its config size, covers worked out again.</summary>
        private static LevelData Resize(LevelData data, float size)
        {
            var copy = new LevelData
            {
                level = data.level, label = data.label, room = data.room, timeLimit = data.timeLimit,
                roomWidth = data.roomWidth, roomHeight = data.roomHeight, types = data.types, boxes = data.boxes,
                items = data.items.Select(i => new ItemData
                {
                    type = i.type, x = i.x, y = i.y, rot = i.rot, variant = i.variant, scale = Round(i.scale * size), flip = i.flip, art = i.art
                }).ToArray()
            };
            Cover(copy);
            return copy;
        }

        // ---- what covers what --------------------------------------------------------------------------

        /// <summary>Later items lie on earlier ones; a large enough overlap blocks, by the generator's rule.</summary>
        private static void Cover(LevelData data)
        {
            int cols = (int)Math.Ceiling(data.roomWidth / Cell), rows = (int)Math.Ceiling(data.roomHeight / Cell);
            var layers = new List<int>[cols * rows];
            var areas = new int[data.items.Length];
            var coveredBy = new List<int>[data.items.Length];
            for (var i = 0; i < coveredBy.Length; i++) coveredBy[i] = new List<int>();

            for (var i = 0; i < data.items.Length; i++)
            {
                var item = data.items[i];
                var overlap = new Dictionary<int, int>();
                int ox = (int)((item.x + data.roomWidth / 2f) / Cell), oy = (int)((item.y + data.roomHeight / 2f) / Cell);
                foreach (var (x, y) in Mask(ShapeLibrary.Get(data.types[item.type].shape), item))
                {
                    areas[i]++;
                    int cx = ox + x, cy = oy + y;
                    if (cx < 0 || cy < 0 || cx >= cols || cy >= rows) continue;
                    var layer = layers[cy * cols + cx] ?? (layers[cy * cols + cx] = new List<int>());
                    foreach (var below in layer) overlap[below] = overlap.TryGetValue(below, out var c) ? c + 1 : 1;
                    layer.Add(i);
                }

                foreach (var pair in overlap)
                    if (LevelGenerator.Blocks(pair.Value, areas[pair.Key], areas[i])) coveredBy[pair.Key].Add(i);
            }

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

        /// <summary>Grid cells inside the item's silhouette, relative to its centre: mirrored, sized, then turned.</summary>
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
        private static bool Solve(LevelData data)
        {
            var state = new LevelState(data);
            var facts = new List<Fact>();
            var taps = new List<int>();
            while (state.Status == LevelStatus.Playing)
            {
                var tap = AutoPlayer.NextTap(state);
                if (tap < 0) break;
                taps.Add(tap);
                state.Apply(tap, facts);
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

        private static Exception Fail(LevelConfig config, string why) => new InvalidOperationException($"Config level {config.LevelNumber}: {why}.");
    }
}
