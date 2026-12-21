using System;
using System.Collections.Generic;

namespace Game.Domain
{
    /// <summary>
    /// Placeholder silhouettes, described as signed distances in canvas pixels (negative = inside, y up).
    /// The level builder uses them to find what covers what and the views draw the same outline, so what
    /// looks covered is covered. Replaced by real sprites later.
    /// </summary>
    public sealed class Shape
    {
        private readonly Func<float, float, float> _outline;
        private readonly Func<float, float, float> _detail;

        public Shape(float width, float height, Func<float, float, float> outline, Func<float, float, float> detail = null)
        {
            Width = width;
            Height = height;
            _outline = outline;
            _detail = detail;
        }

        public float Width { get; }
        public float Height { get; }

        public float Outline(float x, float y) => _outline(x, y);

        /// <summary>Inner part drawn in a second tone; positive everywhere when the shape has none.</summary>
        public float Detail(float x, float y) => _detail == null ? 1000f : _detail(x, y);
    }

    public static class ShapeLibrary
    {
        private static readonly Dictionary<string, Shape> Shapes = Build();

        public static IEnumerable<string> Ids => Shapes.Keys;

        public static Shape Get(string id) =>
            Shapes.TryGetValue(id, out var shape) ? shape : throw new KeyNotFoundException($"Unknown shape '{id}'.");

        public static bool Has(string id) => Shapes.ContainsKey(id);

        // ---- distance helpers -------------------------------------------------------------------------

        private static float Min(float a, float b) => a < b ? a : b;
        private static float Min(float a, float b, float c) => Min(Min(a, b), c);
        private static float Min(float a, float b, float c, float d) => Min(Min(a, b), Min(c, d));
        private static float Cut(float a, float b) => a > -b ? a : -b;
        private static float Len(float x, float y) => (float)Math.Sqrt(x * x + y * y);
        private static float Circle(float x, float y, float cx, float cy, float r) => Len(x - cx, y - cy) - r;

        private static float Oval(float x, float y, float cx, float cy, float rx, float ry)
        {
            float px = (x - cx) / rx, py = (y - cy) / ry;
            var k = Len(px, py);
            var g = Len(px / rx, py / ry);
            return g < 1e-5f ? -Min(rx, ry) : k * (k - 1f) / g;
        }

        private static float Box(float x, float y, float cx, float cy, float hw, float hh, float r)
        {
            float qx = Math.Abs(x - cx) - hw + r, qy = Math.Abs(y - cy) - hh + r;
            return Len(Math.Max(qx, 0), Math.Max(qy, 0)) + Math.Min(Math.Max(qx, qy), 0) - r;
        }

        private static float Rod(float x, float y, float ax, float ay, float bx, float by, float r)
        {
            float px = x - ax, py = y - ay, dx = bx - ax, dy = by - ay;
            var t = Math.Max(0f, Math.Min(1f, (px * dx + py * dy) / (dx * dx + dy * dy)));
            return Len(px - dx * t, py - dy * t) - r;
        }

        private static float Poly(float x, float y, float r, params float[] p)
        {
            var n = p.Length / 2;
            float d = float.MaxValue, s = 1f;
            for (int i = 0, j = n - 1; i < n; j = i, i++)
            {
                float ix = p[2 * i], iy = p[2 * i + 1], jx = p[2 * j], jy = p[2 * j + 1];
                float ex = jx - ix, ey = jy - iy, wx = x - ix, wy = y - iy;
                var t = Math.Max(0f, Math.Min(1f, (wx * ex + wy * ey) / (ex * ex + ey * ey)));
                float bx = wx - ex * t, by = wy - ey * t;
                d = Math.Min(d, bx * bx + by * by);
                bool a = y >= iy, b = y < jy, c = ex * wy > ey * wx;
                if ((a && b && c) || (!a && !b && !c)) s = -s;
            }

            return s * (float)Math.Sqrt(d) - r;
        }

        // ---- the silhouettes --------------------------------------------------------------------------

        private static Dictionary<string, Shape> Build()
        {
            return new Dictionary<string, Shape>
            {
                ["clock"] = new Shape(124, 136,
                    (x, y) => Min(Circle(x, y, 0, -4, 56), Circle(x, y, -36, 48, 18), Circle(x, y, 36, 48, 18)),
                    (x, y) => Circle(x, y, 0, -4, 40)),
                ["jar"] = new Shape(116, 112,
                    (x, y) => Min(Box(x, y, 0, -12, 54, 40, 16), Box(x, y, 0, 38, 46, 16, 6)),
                    (x, y) => Box(x, y, 0, 38, 46, 16, 6)),
                ["carton"] = new Shape(150, 108,
                    (x, y) => Min(Box(x, y, 0, -10, 72, 42, 8), Poly(x, y, 4, -26, 28, 26, 28, 14, 48, -18, 46)),
                    (x, y) => Poly(x, y, 4, -26, 28, 26, 28, 14, 48, -18, 46)),
                ["mask"] = new Shape(156, 84,
                    (x, y) => Cut(Min(Oval(x, y, -34, 0, 42, 38), Oval(x, y, 34, 0, 42, 38), Box(x, y, 0, 8, 40, 26, 8)), Circle(x, y, 0, -44, 20)),
                    (x, y) => Min(Rod(x, y, -50, 2, -24, 2, 5), Rod(x, y, 24, 2, 50, 2, 5))),
                ["clip"] = new Shape(104, 62,
                    (x, y) => Min(Rod(x, y, -34, -8, 34, -8, 18), Circle(x, y, -26, 12, 17), Circle(x, y, 26, 12, 17)),
                    (x, y) => Rod(x, y, -30, -8, 30, -8, 6)),
                ["key"] = new Shape(132, 64,
                    (x, y) => Min(Cut(Circle(x, y, -36, 0, 28), Circle(x, y, -42, 0, 9)), Box(x, y, 24, 2, 40, 10, 4), Box(x, y, 34, -12, 7, 14, 3), Box(x, y, 54, -12, 7, 14, 3))),
                ["candle"] = new Shape(86, 132,
                    (x, y) => Min(Box(x, y, 0, -22, 38, 42, 10), Oval(x, y, 0, 42, 13, 22), Box(x, y, 0, 22, 3, 12, 1)),
                    (x, y) => Oval(x, y, 0, 42, 13, 22)),
                ["bottle"] = new Shape(76, 168,
                    (x, y) => Min(Box(x, y, 0, -20, 34, 62, 14), Box(x, y, 0, 54, 14, 26, 5)),
                    (x, y) => Box(x, y, 0, -22, 34, 26, 2)),
                ["spray"] = new Shape(102, 144,
                    (x, y) => Min(Box(x, y, 0, -22, 44, 48, 14), Box(x, y, 0, 36, 14, 14, 3), Box(x, y, -8, 56, 28, 14, 6)),
                    (x, y) => Box(x, y, 0, -24, 30, 22, 6)),
                ["tube"] = new Shape(72, 152,
                    (x, y) => Min(Poly(x, y, 5, -20, -40, 20, -40, 29, 68, -29, 68), Box(x, y, 0, -58, 18, 15, 4)),
                    (x, y) => Box(x, y, 0, -58, 18, 15, 4)),
                ["mirror"] = new Shape(104, 172,
                    (x, y) => Min(Circle(x, y, 0, 34, 49), Rod(x, y, 0, -20, 0, -70, 12)),
                    (x, y) => Circle(x, y, 0, 34, 35)),
                ["book"] = new Shape(134, 108,
                    (x, y) => Box(x, y, 0, 0, 64, 51, 7),
                    (x, y) => Min(Box(x, y, -50, 0, 5, 51, 1), Box(x, y, 12, 18, 34, 12, 3))),
                ["phone"] = new Shape(84, 152,
                    (x, y) => Box(x, y, 0, 0, 39, 73, 13),
                    (x, y) => Box(x, y, 0, 4, 31, 56, 5)),
                ["flower"] = new Shape(116, 162,
                    (x, y) => Min(Min(Circle(x, y, 0, 60, 19), Circle(x, y, -30, 38, 19), Circle(x, y, 30, 38, 19), Circle(x, y, -18, 10, 19)), Circle(x, y, 18, 10, 19), Min(Circle(x, y, 0, 34, 22), Rod(x, y, 0, 10, 0, -72, 6), Oval(x, y, 22, -38, 22, 10))),
                    (x, y) => Circle(x, y, 0, 34, 15)),
                ["skirt"] = new Shape(170, 142,
                    (x, y) => Min(Poly(x, y, 6, -44, 42, 44, 42, 76, -62, -76, -62), Box(x, y, 0, 54, 48, 14, 5)),
                    (x, y) => Box(x, y, 0, 54, 48, 14, 5)),
                ["blanket"] = new Shape(214, 152,
                    (x, y) => Box(x, y, 0, 0, 103, 72, 20),
                    (x, y) => Min(Box(x, y, 0, 40, 103, 9, 1), Box(x, y, 0, -14, 103, 9, 1))),
                ["towel"] = new Shape(162, 108,
                    (x, y) => Box(x, y, 0, 0, 78, 50, 15),
                    (x, y) => Min(Box(x, y, -54, 0, 6, 50, 1), Box(x, y, 54, 0, 6, 50, 1))),
                ["tee"] = new Shape(182, 156,
                    (x, y) => Cut(Poly(x, y, 6, -42, 68, 42, 68, 84, 30, 64, -2, 46, 12, 46, -70, -46, -70, -46, 12, -64, -2, -84, 30), Circle(x, y, 0, 78, 22)),
                    (x, y) => Box(x, y, 0, -4, 26, 20, 5)),
                ["pants"] = new Shape(130, 170,
                    (x, y) => Poly(x, y, 5, -50, 78, 50, 78, 58, -78, 16, -78, 0, 24, -16, -78, -58, -78),
                    (x, y) => Box(x, y, 0, 70, 54, 9, 2)),
                ["glasses"] = new Shape(152, 66,
                    (x, y) => Min(Circle(x, y, -42, 0, 30), Circle(x, y, 42, 0, 30), Rod(x, y, -18, 6, 18, 6, 6)),
                    (x, y) => Min(Circle(x, y, -42, 0, 20), Circle(x, y, 42, 0, 20))),
                ["pillow"] = new Shape(188, 138,
                    (x, y) => Poly(x, y, 14, -78, 52, 0, 46, 78, 52, 70, 0, 78, -52, 0, -46, -78, -52, -70, 0),
                    (x, y) => Box(x, y, 0, 0, 46, 26, 16)),
                ["basket"] = new Shape(170, 152,
                    (x, y) => Min(Poly(x, y, 6, -74, 18, 74, 18, 58, -66, -58, -66), Cut(Oval(x, y, 0, 18, 62, 54), Oval(x, y, 0, 18, 48, 40))),
                    (x, y) => Min(Box(x, y, 0, 10, 80, 7, 1), Box(x, y, 0, -26, 70, 5, 1))),
                ["bin"] = new Shape(142, 182,
                    (x, y) => Min(Poly(x, y, 6, -60, 54, 60, 54, 48, -82, -48, -82), Box(x, y, 0, 70, 66, 12, 5), Box(x, y, 0, 84, 16, 6, 2)),
                    (x, y) => Box(x, y, 0, 70, 66, 12, 5)),
                ["lamp"] = new Shape(142, 182,
                    (x, y) => Min(Poly(x, y, 5, -34, 84, 34, 84, 64, 14, -64, 14), Box(x, y, 0, -22, 7, 44, 2), Box(x, y, 0, -74, 42, 14, 8)),
                    (x, y) => Poly(x, y, 5, -34, 84, 34, 84, 64, 14, -64, 14)),
                ["frame"] = new Shape(142, 162,
                    (x, y) => Box(x, y, 0, 0, 68, 78, 5),
                    (x, y) => Box(x, y, 0, 0, 48, 58, 2)),
                ["hanger"] = new Shape(186, 104,
                    (x, y) => Min(Cut(Poly(x, y, 8, 0, 22, 82, -38, -82, -38), Poly(x, y, 2, 0, 4, 46, -28, -46, -28)), Rod(x, y, 0, 20, 0, 38, 6), Circle(x, y, 8, 40, 10))),
                ["brush"] = new Shape(60, 178,
                    (x, y) => Min(Rod(x, y, 0, -76, 0, 34, 10), Box(x, y, 0, 58, 23, 30, 8)),
                    (x, y) => Box(x, y, 0, 70, 23, 18, 8)),
                ["pen"] = new Shape(46, 168,
                    (x, y) => Min(Box(x, y, 0, 12, 16, 68, 5), Poly(x, y, 2, -14, -54, 14, -54, 0, -80)),
                    (x, y) => Box(x, y, 0, 66, 16, 14, 4)),
                ["cue"] = new Shape(34, 262,
                    (x, y) => Poly(x, y, 5, -10, -124, 10, -124, 4, 124, -4, 124),
                    (x, y) => Box(x, y, 0, -86, 16, 40, 1)),
                ["cup"] = new Shape(98, 126,
                    (x, y) => Min(Poly(x, y, 5, -42, 48, 42, 48, 30, -56, -30, -56), Box(x, y, 0, 50, 47, 9, 4)),
                    (x, y) => Box(x, y, 0, -4, 38, 18, 2)),
                ["mug"] = new Shape(132, 112,
                    (x, y) => Min(Box(x, y, -14, 0, 48, 53, 12), Cut(Circle(x, y, 36, 0, 28), Circle(x, y, 36, 0, 15))),
                    (x, y) => Box(x, y, -14, 38, 40, 9, 5)),
                ["glass"] = new Shape(88, 156,
                    (x, y) => Min(Oval(x, y, 0, 38, 41, 38), Box(x, y, 0, -24, 6, 38, 2), Oval(x, y, 0, -66, 36, 10)),
                    (x, y) => Oval(x, y, 0, 28, 32, 24)),
                ["plate"] = new Shape(164, 112,
                    (x, y) => Oval(x, y, 0, 0, 80, 54),
                    (x, y) => Oval(x, y, 0, 2, 54, 32)),
                ["bowl"] = new Shape(150, 98,
                    (x, y) => Min(Cut(Circle(x, y, 0, 34, 72), Box(x, y, 0, 84, 90, 54, 0)), Box(x, y, 0, -38, 30, 9, 3)),
                    (x, y) => Box(x, y, 0, 22, 72, 9, 4)),
                ["pan"] = new Shape(206, 112,
                    (x, y) => Min(Circle(x, y, -46, 0, 54), Rod(x, y, 4, 0, 90, 0, 12)),
                    (x, y) => Circle(x, y, -46, 0, 38)),
                ["bag"] = new Shape(156, 172,
                    (x, y) => Min(Box(x, y, 0, -24, 74, 60, 14), Cut(Box(x, y, 0, 42, 40, 42, 26), Box(x, y, 0, 38, 25, 28, 18))),
                    (x, y) => Box(x, y, 0, -20, 40, 10, 5)),
                ["case"] = new Shape(186, 142,
                    (x, y) => Min(Box(x, y, 0, -12, 90, 57, 12), Cut(Box(x, y, 0, 50, 32, 20, 8), Box(x, y, 0, 46, 19, 10, 4))),
                    (x, y) => Box(x, y, 0, 2, 90, 6, 1)),
                ["hat"] = new Shape(170, 106,
                    (x, y) => Min(Oval(x, y, 0, -28, 83, 22), Box(x, y, 0, 10, 48, 40, 26)),
                    (x, y) => Box(x, y, 0, -10, 49, 8, 1)),
                ["cone"] = new Shape(118, 152,
                    (x, y) => Min(Poly(x, y, 5, 0, 58, 52, -68, -52, -68), Circle(x, y, 0, 60, 14)),
                    (x, y) => Min(Circle(x, y, 0, 60, 14), Box(x, y, 0, -32, 40, 8, 2))),
                ["shoe"] = new Shape(166, 98,
                    (x, y) => Min(Box(x, y, -44, 10, 34, 36, 12), Oval(x, y, 22, -12, 58, 30), Box(x, y, 0, -36, 80, 10, 5)),
                    (x, y) => Box(x, y, 0, -36, 80, 10, 5)),
                ["ball"] = new Shape(122, 122,
                    (x, y) => Circle(x, y, 0, 0, 59),
                    (x, y) => Min(Box(x, y, 0, 0, 7, 59, 1), Oval(x, y, 0, 0, 59, 14))),
                ["hammer"] = new Shape(124, 176,
                    (x, y) => Min(Box(x, y, 0, 60, 58, 24, 8), Box(x, y, 0, -24, 13, 62, 6)),
                    (x, y) => Box(x, y, 0, 60, 58, 24, 8)),
                ["drill"] = new Shape(176, 132,
                    (x, y) => Min(Box(x, y, -24, 34, 54, 28, 10), Box(x, y, -42, -24, 20, 40, 8), Rod(x, y, 30, 34, 80, 34, 7)),
                    (x, y) => Box(x, y, -42, -50, 28, 13, 5)),
                ["scissors"] = new Shape(118, 168,
                    (x, y) => Min(Rod(x, y, -24, -40, 18, 74, 9), Rod(x, y, 24, -40, -18, 74, 9), Cut(Circle(x, y, -30, -54, 26), Circle(x, y, -30, -54, 11)), Cut(Circle(x, y, 30, -54, 26), Circle(x, y, 30, -54, 11)))),
                ["saw"] = new Shape(206, 96,
                    (x, y) => Min(Poly(x, y, 4, -40, 34, 96, 12, 96, -10, -40, -26), Box(x, y, -66, 2, 34, 42, 14)),
                    (x, y) => Box(x, y, -66, 2, 15, 20, 8)),
                ["wedge"] = new Shape(142, 112,
                    (x, y) => Poly(x, y, 6, -62, -44, 62, -44, 62, 12, -8, 46, -62, 8),
                    (x, y) => Box(x, y, 0, -14, 70, 8, 1)),
                ["ring"] = new Shape(122, 122,
                    (x, y) => Cut(Circle(x, y, 0, 0, 59), Circle(x, y, 0, 0, 19)),
                    (x, y) => Math.Abs(Circle(x, y, 0, 0, 40)) - 9),
                ["bun"] = new Shape(152, 116,
                    (x, y) => Min(Box(x, y, 0, 24, 68, 32, 30), Box(x, y, 0, -12, 74, 12, 6), Box(x, y, 0, -36, 68, 20, 14)),
                    (x, y) => Box(x, y, 0, -12, 74, 12, 6)),
                ["roll"] = new Shape(176, 88,
                    (x, y) => Min(Rod(x, y, -50, -8, 50, -8, 33), Rod(x, y, -66, 8, 66, 8, 19)),
                    (x, y) => Rod(x, y, -66, 8, 66, 8, 12)),
                ["card"] = new Shape(124, 88,
                    (x, y) => Box(x, y, 0, 0, 60, 42, 8),
                    (x, y) => Box(x, y, 0, 18, 60, 9, 1)),
                ["tile"] = new Shape(92, 92,
                    (x, y) => Box(x, y, 0, 0, 44, 44, 11),
                    (x, y) => Min(Circle(x, y, -20, 20, 8), Circle(x, y, 0, 0, 8), Circle(x, y, 20, -20, 8))),
                ["car"] = new Shape(172, 104,
                    (x, y) => Min(Box(x, y, 0, -8, 82, 25, 12), Box(x, y, -6, 22, 46, 25, 15), Circle(x, y, -44, -32, 18), Circle(x, y, 44, -32, 18)),
                    (x, y) => Min(Circle(x, y, -44, -32, 18), Circle(x, y, 44, -32, 18))),
                ["racket"] = new Shape(116, 226,
                    (x, y) => Min(Oval(x, y, 0, 46, 55, 64), Rod(x, y, 0, -20, 0, -98, 11)),
                    (x, y) => Oval(x, y, 0, 46, 42, 50)),
                ["umbrella"] = new Shape(182, 168,
                    (x, y) => Min(Cut(Circle(x, y, 0, -10, 88), Box(x, y, 0, -62, 100, 54, 0)), Rod(x, y, 0, -4, 0, -70, 6), Rod(x, y, 0, -72, 20, -72, 6)),
                    (x, y) => Min(Rod(x, y, 0, 74, 0, -6, 5), Rod(x, y, 0, 74, 44, -6, 5), Rod(x, y, 0, 74, -44, -6, 5))),
                ["guitar"] = new Shape(112, 238,
                    (x, y) => Min(Circle(x, y, 0, -62, 54), Circle(x, y, 0, -4, 40), Box(x, y, 0, 64, 11, 52, 3)),
                    (x, y) => Circle(x, y, 0, -34, 17)),
                ["horn"] = new Shape(196, 100,
                    (x, y) => Min(Poly(x, y, 5, 36, 10, 92, 44, 92, -44, 36, -10), Rod(x, y, -88, 0, 40, 0, 11), Box(x, y, -18, -14, 34, 20, 8)),
                    (x, y) => Box(x, y, 88, 0, 8, 48, 3)),
                ["balloon"] = new Shape(112, 176,
                    (x, y) => Min(Oval(x, y, 0, 28, 54, 58), Poly(x, y, 2, 0, -28, 12, -44, -12, -44), Rod(x, y, 0, -44, 0, -84, 4)),
                    (x, y) => Oval(x, y, -20, 48, 10, 16)),
                ["gift"] = new Shape(132, 142,
                    (x, y) => Min(Box(x, y, 0, -16, 64, 52, 7), Circle(x, y, -22, 50, 19), Circle(x, y, 22, 50, 19)),
                    (x, y) => Min(Box(x, y, 0, -16, 10, 52, 1), Box(x, y, 0, -10, 64, 9, 1))),
                ["fries"] = new Shape(114, 148,
                    (x, y) => Min(Poly(x, y, 5, -48, 8, 48, 8, 36, -68, -36, -68), Box(x, y, -24, 34, 11, 34, 2), Min(Box(x, y, 0, 40, 11, 32, 2), Box(x, y, 24, 32, 11, 34, 2))),
                    (x, y) => Min(Box(x, y, -24, 42, 11, 26, 2), Box(x, y, 0, 46, 11, 26, 2), Box(x, y, 24, 40, 11, 26, 2))),
                ["pop"] = new Shape(98, 168,
                    (x, y) => Min(Circle(x, y, 0, 34, 47), Rod(x, y, 0, -10, 0, -78, 6)),
                    (x, y) => Math.Abs(Circle(x, y, 0, 34, 24)) - 5),
                ["plant"] = new Shape(142, 184,
                    (x, y) => Min(Poly(x, y, 5, -42, -18, 42, -18, 30, -86, -30, -86), Oval(x, y, 0, 40, 24, 48), Min(Oval(x, y, -38, 20, 30, 34), Oval(x, y, 38, 20, 30, 34))),
                    (x, y) => Poly(x, y, 5, -42, -18, 42, -18, 30, -86, -30, -86)),
                ["chair"] = new Shape(156, 202,
                    (x, y) => Min(Box(x, y, 0, 56, 64, 42, 10), Box(x, y, 0, -8, 74, 16, 6), Rod(x, y, -56, -14, -66, -90, 8), Rod(x, y, 56, -14, 66, -90, 8)),
                    (x, y) => Box(x, y, 0, -8, 74, 16, 6)),
                ["ladder"] = new Shape(122, 232,
                    (x, y) => Min(Min(Rod(x, y, -44, -106, -36, 106, 9), Rod(x, y, 44, -106, 36, 106, 9)), Min(Box(x, y, 0, 66, 42, 8, 2), Box(x, y, 0, 14, 42, 8, 2), Box(x, y, 0, -38, 42, 8, 2), Box(x, y, 0, -84, 44, 8, 2)))),
                ["can"] = new Shape(82, 126,
                    (x, y) => Min(Box(x, y, 0, 0, 38, 52, 9), Box(x, y, 0, 0, 30, 61, 6)),
                    (x, y) => Box(x, y, 0, 0, 38, 24, 1)),
                ["machine"] = new Shape(162, 136,
                    (x, y) => Min(Box(x, y, 0, 0, 78, 54, 10), Box(x, y, -50, -58, 14, 8, 2), Box(x, y, 50, -58, 14, 8, 2)),
                    (x, y) => Box(x, y, -18, 4, 46, 34, 6)),
                ["robot"] = new Shape(128, 172,
                    (x, y) => Min(Min(Circle(x, y, 0, 42, 40), Circle(x, y, -34, 70, 15), Circle(x, y, 34, 70, 15)), Oval(x, y, 0, -32, 46, 50), Min(Circle(x, y, -44, -10, 17), Circle(x, y, 44, -10, 17))),
                    (x, y) => Min(Circle(x, y, -14, 48, 6), Circle(x, y, 14, 48, 6), Oval(x, y, 0, -32, 26, 30))),
                ["bow"] = new Shape(142, 84,
                    (x, y) => Min(Poly(x, y, 7, -62, 32, 0, 6, 0, -6, -62, -32), Poly(x, y, 7, 62, 32, 62, -32, 0, -6, 0, 6), Box(x, y, 0, 0, 16, 18, 6)),
                    (x, y) => Box(x, y, 0, 0, 16, 18, 6)),
                ["tie"] = new Shape(66, 198,
                    (x, y) => Min(Poly(x, y, 4, -12, 60, 12, 60, 28, -62, 0, -94, -28, -62), Poly(x, y, 4, -20, 92, 20, 92, 11, 64, -11, 64)),
                    (x, y) => Poly(x, y, 4, -20, 92, 20, 92, 11, 64, -11, 64)),
                ["glove"] = new Shape(118, 152,
                    (x, y) => Min(Box(x, y, 8, 22, 42, 50, 32), Rod(x, y, -40, 18, -14, -10, 14), Box(x, y, 8, -52, 42, 20, 6)),
                    (x, y) => Box(x, y, 8, -52, 42, 20, 6)),
                ["sock"] = new Shape(126, 152,
                    (x, y) => Min(Box(x, y, -22, 22, 32, 50, 10), Rod(x, y, -24, -40, 32, -44, 29), Box(x, y, -22, 64, 35, 10, 4)),
                    (x, y) => Box(x, y, -22, 64, 35, 10, 4)),
                ["kite"] = new Shape(134, 186,
                    (x, y) => Min(Poly(x, y, 4, 0, 86, 60, 24, 0, -62, -60, 24), Rod(x, y, 0, -62, 14, -86, 4)),
                    (x, y) => Min(Box(x, y, 0, 12, 4, 74, 1), Box(x, y, 0, 24, 60, 4, 1))),
                ["crown"] = new Shape(142, 100,
                    (x, y) => Poly(x, y, 5, -62, -42, 62, -42, 66, 40, 30, 4, 0, 42, -30, 4, -66, 40),
                    (x, y) => Box(x, y, 0, -32, 64, 10, 2)),
                ["coil"] = new Shape(144, 118,
                    (x, y) => Cut(Oval(x, y, 0, 0, 70, 57), Oval(x, y, 0, 0, 33, 21)),
                    (x, y) => Math.Abs(Oval(x, y, 0, 0, 52, 39)) - 3),
                ["bulb"] = new Shape(98, 146,
                    (x, y) => Min(Circle(x, y, 0, 24, 47), Box(x, y, 0, -42, 22, 28, 6)),
                    (x, y) => Box(x, y, 0, -48, 22, 22, 6)),
                ["magnet"] = new Shape(122, 124,
                    (x, y) => Cut(Min(Circle(x, y, 0, 2, 58), Box(x, y, 0, -30, 58, 30, 3)), Min(Circle(x, y, 0, 2, 26), Box(x, y, 0, -34, 26, 34, 0))),
                    (x, y) => Min(Box(x, y, -42, -48, 18, 13, 2), Box(x, y, 42, -48, 18, 13, 2))),
                ["plane"] = new Shape(172, 112,
                    (x, y) => Poly(x, y, 4, -80, 8, 80, 50, 24, -50, -8, -18, -30, -42, -34, -8),
                    (x, y) => Rod(x, y, -30, -8, 78, 48, 4)),
                ["pie"] = new Shape(170, 102,
                    (x, y) => Min(Poly(x, y, 5, -70, 8, 70, 8, 52, -44, -52, -44), Oval(x, y, 0, 10, 80, 34)),
                    (x, y) => Oval(x, y, 0, 14, 58, 19)),
                ["snack"] = new Shape(122, 156,
                    (x, y) => Poly(x, y, 5, -50, 70, 50, 70, 46, 48, 54, 0, 46, -48, 50, -70, -50, -70, -46, -48, -54, 0, -46, 48),
                    (x, y) => Oval(x, y, 0, -8, 32, 24)),
                ["pin"] = new Shape(72, 190,
                    (x, y) => Min(Oval(x, y, 0, -40, 34, 52), Circle(x, y, 0, 66, 25), Box(x, y, 0, 22, 14, 36, 5)),
                    (x, y) => Box(x, y, 0, 32, 15, 7, 1))
            };
        }
    }
}
