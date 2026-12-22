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

        /// <summary>Tray places that start locked: for each, how many boxes open it, smallest first. Empty for none.</summary>
        public int[] LockedSlots;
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

        /// <summary>Empty for an item; "drawer" for a cabinet (designer GDD 1.4), which has no Id but <see cref="Inside"/>.</summary>
        public string Kind;

        /// <summary>A drawer's 2 to 4 item ids, the top one first.</summary>
        public string[] Inside;

        /// <summary>0 for none; two items with the same number are tied together (designer GDD 1.4 Tied pair).</summary>
        public int Tie;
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

            var drawers = new List<DrawerData>();
            var at = 0;
            foreach (var item in config.Items)
            {
                if (item.Kind != Drawer) { at++; continue; }
                drawers.Add(new DrawerData
                {
                    x = Round(item.X * Units), y = Round((item.Y - middle) * Units), scale = item.ScaleX == 0f ? 1f : Math.Abs(item.ScaleX),
                    flip = item.ScaleX < 0f, first = at, count = item.Inside.Length
                });
                at += item.Inside.Length;
            }

            var items = Contents(config).Select(item =>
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
                boxes = config.Orders.Select(o => new BoxData { type = typeOf[o.Type], count = o.Count }).ToArray(),
                drawers = drawers.ToArray(), lockedSlots = config.LockedSlots ?? Array.Empty<int>(), pairs = Pairs(config)
            };

            for (var k = 0; k < data.lockedSlots.Length; k++)
                if (data.lockedSlots[k] < 1 || data.lockedSlots[k] >= data.boxes.Length || k > 0 && data.lockedSlots[k] < data.lockedSlots[k - 1])
                    throw Fail(config, $"LockedSlots must be 1 to {data.boxes.Length - 1}, smallest first");

            foreach (var s in Sizes)
            {
                var sized = Resize(data, s);
                if (!Solve(sized)) continue;
                size = s;
                return sized;
            }

            throw Fail(config, $"the auto player cannot win it, even with items at {Sizes[Sizes.Length - 1]:0.##} of their size");
        }

        private const string Drawer = "drawer";

        private static PairData[] Pairs(LevelConfig config) => Contents(config).Select((item, i) => (item.Tie, i)).Where(t => t.Tie != 0)
            .GroupBy(t => t.Tie).Select(g => g.Count() == 2
                ? new PairData { a = g.First().i, b = g.Last().i }
                : throw Fail(config, $"Tie {g.Key} is on {g.Count()} items, not 2")).ToArray();

        /// <summary>Every item, a drawer's in its place, bottom one first.</summary>
        private static IEnumerable<LevelItem> Contents(LevelConfig config) => config.Items.SelectMany(i => i.Kind != Drawer
            ? new[] { i }
            : Enumerable.Reverse(i.Inside ?? Array.Empty<string>()).Select(id => new LevelItem { Id = id, X = i.X, Y = i.Y, ScaleX = 1f, ScaleY = 1f }));

        /// <summary>Every item has a box place, and every box place an item.</summary>
        private static void Check(LevelConfig config, Dictionary<int, int> typeOf)
        {
            if (config.Difficulty < 0 || config.Difficulty > 2) throw Fail(config, $"difficulty {config.Difficulty} is not 0, 1 or 2");
            if (config.Items.Any(i => i.Kind == Drawer && (i.Inside == null || i.Inside.Length < DrawerLayout.MinItems || i.Inside.Length > DrawerLayout.MaxItems)))
                throw Fail(config, $"a drawer needs {DrawerLayout.MinItems} to {DrawerLayout.MaxItems} item ids in Inside");
            if (config.Orders.Any(o => o.Count <= 0)) throw Fail(config, "a box holds nothing");
            var have = new Dictionary<int, int>();
            foreach (var item in Contents(config))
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
                roomWidth = data.roomWidth, roomHeight = data.roomHeight, types = data.types, boxes = data.boxes, drawers = data.drawers, lockedSlots = data.lockedSlots, pairs = data.pairs,
                items = data.items.Select(i => new ItemData
                {
                    type = i.type, x = i.x, y = i.y, rot = i.rot, variant = i.variant, scale = Round(i.scale * size), flip = i.flip, art = i.art
                }).ToArray()
            };
            foreach (var d in copy.drawers)
                for (var i = d.first; i < d.first + d.count; i++) DrawerLayout.Seat(copy.items[i], d, ShapeLibrary.Get(copy.types[copy.items[i].type].shape));
            Cover(copy);
            return copy;
        }

        // ---- what covers what --------------------------------------------------------------------------

        /// <summary>By the placeholder silhouettes, the same rule the art board's layouts use.</summary>
        private static void Cover(LevelData data) => RoomLayout.Cover(data, item => ShapeLibrary.Get(data.types[item.type].shape));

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
