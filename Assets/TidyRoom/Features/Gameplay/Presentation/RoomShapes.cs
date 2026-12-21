using System.Threading.Tasks;
using Game.Domain;
using UnityEngine;

namespace Game.Presentation
{
    /// <summary>The item pictures of one level, drawn from the same silhouettes the level generator laid out, into one readable
    /// texture. The stand-in until the items have their own art (GDD: art later). A mirrored picture is drawn only for the
    /// type and tone that some item lies mirrored in.</summary>
    internal sealed class RoomShapes
    {
        private const int Variants = 3;
        private const int Pad = 3;
        private const float Line = 4f;

        private readonly Texture2D _texture;
        private readonly Sprite[] _sprites;
        private readonly int[] _mirrored;   // plain picture → its mirrored copy, 0 when none is needed

        public RoomShapes(LevelData data)
        {
            int plain = data.types.Length * Variants;
            _mirrored = new int[plain];
            int count = plain;
            foreach (var item in data.items)
                if (item.flip && _mirrored[item.type * Variants + item.variant] == 0) _mirrored[item.type * Variants + item.variant] = count++;
            var source = new int[count];
            for (int i = 0; i < plain; i++)
            {
                source[i] = i;
                if (_mirrored[i] > 0) source[_mirrored[i]] = i;
            }

            var pixels = new Color32[count][];
            var sizes = new Vector2Int[count];
            var colors = new (Color Base, Color Detail, Color Line)[count];
            for (int i = 0; i < count; i++) colors[i] = ColorsOf(data.types[source[i] / Variants].hue, source[i] % Variants);
            Parallel.For(0, count, i =>
            {
                var shape = ShapeLibrary.Get(data.types[source[i] / Variants].shape);
                sizes[i] = new Vector2Int(Mathf.CeilToInt(shape.Width) + 2 * Pad, Mathf.CeilToInt(shape.Height) + 2 * Pad);
                pixels[i] = Draw(shape, i >= plain, sizes[i], colors[i].Base, colors[i].Detail, colors[i].Line);
            });

            var parts = new Texture2D[count];
            for (int i = 0; i < count; i++)
            {
                parts[i] = new Texture2D(sizes[i].x, sizes[i].y, TextureFormat.RGBA32, false);
                parts[i].SetPixels32(pixels[i]);
                parts[i].Apply();
            }

            _texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var rects = _texture.PackTextures(parts, 2, 4096, false);
            _sprites = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                var r = rects[i];
                var area = new Rect(r.x * _texture.width, r.y * _texture.height, r.width * _texture.width, r.height * _texture.height);
                _sprites[i] = Sprite.Create(_texture, area, new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect);
                Object.Destroy(parts[i]);
            }
        }

        public Sprite Get(int type, int variant, bool mirrored = false)
        {
            int plain = type * Variants + variant;
            return _sprites[mirrored && _mirrored[plain] > 0 ? _mirrored[plain] : plain];
        }

        public void Dispose()
        {
            foreach (var sprite in _sprites) Object.Destroy(sprite);
            Object.Destroy(_texture);
        }

        private static (Color, Color, Color) ColorsOf(float hue, int variant)
        {
            float h = Mathf.Repeat(hue + (variant - 1) * 9f, 360f) / 360f;
            float value = variant == 2 ? 0.84f : 0.95f;
            return (Color.HSVToRGB(h, variant == 0 ? 0.42f : 0.58f, value), Color.HSVToRGB(h, 0.20f, 1f), Color.HSVToRGB(h, 0.65f, 0.33f));
        }

        private static Color32[] Draw(Shape shape, bool mirrored, Vector2Int size, Color fill, Color detail, Color line)
        {
            var pixels = new Color32[size.x * size.y];
            for (int py = 0; py < size.y; py++)
            for (int px = 0; px < size.x; px++)
            {
                float x = px + 0.5f - size.x / 2f, y = py + 0.5f - size.y / 2f;
                if (mirrored) x = -x;
                float d = shape.Outline(x, y);
                var color = line;
                if (d < 1f)
                {
                    var inner = Color.Lerp(fill, detail, Mathf.Clamp01(0.5f - shape.Detail(x, y)));
                    color = Color.Lerp(line, inner, Mathf.Clamp01(-d - Line + 0.5f));
                }

                color.a = Mathf.Clamp01(0.5f - d);
                pixels[py * size.x + px] = color;
            }

            return pixels;
        }
    }
}
