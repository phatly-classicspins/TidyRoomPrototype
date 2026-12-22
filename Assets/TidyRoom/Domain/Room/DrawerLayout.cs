using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Domain
{
    /// <summary>Where a level spec wants a cabinet (level-specs.json); its items are taken from those lying there.</summary>
    [Serializable]
    public sealed class DrawerSpot
    {
        public float x;
        public float y;
        public bool flip;
        public float scale = 1f;
        public int count = 3;
    }

    /// <summary>The cabinet's outline and the place of its top item, in the units of its picture (Resources/Items/drawer_*.png,
    /// one pixel per room unit, y up from the centre), and what puts cabinets into a level.</summary>
    public static class DrawerLayout
    {
        public const int MinItems = 2, MaxItems = 4;   // designer GDD 1.4
        private const float MouthX = -58f, MouthY = 0f, SeatSize = 125f;

        // the cabinet with its drawer pulled out, clockwise from the top corner
        private static readonly (float X, float Y)[] Corners =
            { (12, 185), (189, 83), (189, -107), (64, -187), (-27, -110), (-169, -28), (-169, 32), (-113, 113) };

        public static readonly Shape Outline = new Shape(400f, 400f, (x, y) =>
        {
            var inside = false;
            for (int i = 0, j = Corners.Length - 1; i < Corners.Length; j = i++)
            {
                var (ax, ay) = Corners[i];
                var (bx, by) = Corners[j];
                if (ay > y != by > y && x < (bx - ax) * (y - ay) / (by - ay) + ax) inside = !inside;
            }

            return inside ? -1f : 1f;
        });

        /// <summary>Stands an item in the pulled-out drawer: upright, its lower part behind the drawer's front.</summary>
        public static void Seat(ItemData item, DrawerData drawer, Shape shape)
        {
            var size = Math.Max(shape.Width, shape.Height) * item.Scale;
            if (size > SeatSize * drawer.Scale) item.scale = Round(item.Scale * SeatSize * drawer.Scale / size);
            item.rot = 0f;
            item.x = Round(drawer.x + (drawer.flip ? -MouthX : MouthX) * drawer.Scale);
            item.y = Round(drawer.y + MouthY * drawer.Scale + shape.Height * item.Scale * 0.32f);
        }

        /// <summary>
        /// <paramref name="data"/> with a cabinet on top of the pile at each spot. Its items are ones of different types that lay
        /// under it, the first the stored solution picks on top. Covers and the solution are worked out again.
        /// </summary>
        public static LevelData Put(LevelData data, DrawerSpot[] spots, Func<ItemData, Shape> shapeOf)
        {
            if (spots == null || spots.Length == 0) return data;
            var turn = new int[data.items.Length];
            for (var k = 0; k < data.solution.Length; k++) turn[data.solution[k]] = k;
            var left = Enumerable.Range(0, data.items.Length).ToList();
            var cabinets = new List<(DrawerData Drawer, List<int> Inside)>();
            foreach (var spot in spots)
            {
                var drawer = new DrawerData { x = spot.x, y = spot.y, flip = spot.flip, scale = spot.scale > 0f ? spot.scale : 1f, count = spot.count };
                var inside = left.OrderBy(i => Distance(data.items[i], drawer)).GroupBy(i => data.items[i].type).Select(g => g.First())
                    .Take(spot.count).OrderByDescending(i => turn[i]).ToList();   // bottom first
                left.RemoveAll(inside.Contains);
                cabinets.Add((drawer, inside));
            }

            var items = left.Select(i => data.items[i]).ToList();
            foreach (var (drawer, inside) in cabinets)
            {
                drawer.first = items.Count;
                foreach (var i in inside)
                {
                    Seat(data.items[i], drawer, shapeOf(data.items[i]));
                    items.Add(data.items[i]);
                }
            }

            data.items = items.ToArray();
            data.drawers = cabinets.Select(c => c.Drawer).ToArray();
            RoomLayout.Cover(data, shapeOf);
            if (!RoomLayout.Solve(data)) throw new InvalidOperationException($"Level {data.level}: the auto player cannot win it with its drawers.");
            return data;
        }

        private static float Distance(ItemData item, DrawerData drawer) =>
            (item.x - drawer.x) * (item.x - drawer.x) + (item.y - drawer.y) * (item.y - drawer.y);

        private static float Round(float value) => (float)Math.Round(value, 2);
    }
}
