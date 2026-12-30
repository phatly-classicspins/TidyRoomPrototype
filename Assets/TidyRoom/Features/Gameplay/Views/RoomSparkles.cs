using UnityEngine;
using UnityEngine.UI;

namespace Game.Views
{
    /// <summary>The cleaned room glitters (Ethan 2026-12-29): four-point stars with a soft glow twinkle all over it for a few
    /// seconds before the win popup. One canvas mesh, no GameObject per star; it hides itself when the last star is out.</summary>
    public sealed class RoomSparkles : MaskableGraphic
    {
        private const int Count = 180, GlowSides = 14;
        private const float MinLife = 0.55f, MaxLife = 1.05f, MinSize = 14f, MaxSize = 58f;
        private const float Waist = 0.13f;       // how thin the star is between its points
        private const float Soft = 1.35f;        // the faded edge around the star, as a multiple of its size

        private struct Star { public Vector2 At; public float Start, Life, Size, Turn; public Color Tint; }

        private readonly Star[] _stars = new Star[Count];
        private float _time, _seconds;

        /// <summary>A layer over all of <paramref name="parent"/>, at <paramref name="sibling"/> in its order.</summary>
        public static RoomSparkles Create(RectTransform parent, int sibling)
        {
            var go = new GameObject("RoomSparkles", typeof(RectTransform), typeof(CanvasRenderer)) { layer = parent.gameObject.layer };
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.SetSiblingIndex(sibling);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var sparkles = go.AddComponent<RoomSparkles>();
            sparkles.raycastTarget = false;
            go.SetActive(false);
            return sparkles;
        }

        public void Play(float seconds)
        {
            _seconds = Mathf.Max(MaxLife, seconds);
            _time = 0f;
            for (int i = 0; i < Count; i++)
            {
                float life = Mathf.Lerp(MinLife, MaxLife, Spread(i, 0.7548777f));
                float size = Spread(i, 0.4142136f);
                _stars[i] = new Star
                {
                    // the two steps of the R2 sequence: scattered, yet no bare corner and no clump
                    At = new Vector2(Spread(i, 0.7548777f, 0.5f), Spread(i, 0.5698403f, 0.5f)),
                    Life = life,
                    Start = (_seconds - life) * Spread(i, 0.6180340f),
                    Size = Mathf.Lerp(MinSize, MaxSize, size * size),   // many small ones, a few big ones
                    Turn = (Spread(i, 0.3247180f) - 0.5f) * 0.5f,
                    Tint = i % 3 == 0 ? DesignTokens.SparkleWhite : DesignTokens.SparkleGold
                };
            }

            gameObject.SetActive(true);
            SetVerticesDirty();
        }

        public void Stop() => gameObject.SetActive(false);

        private static float Spread(int i, float step, float from = 0f) => Mathf.Repeat(from + (i + 1) * step, 1f);

        private void Update()
        {
            _time += Time.unscaledDeltaTime;
            if (_time >= _seconds) Stop();
            else SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var area = rectTransform.rect;
            foreach (var star in _stars)
            {
                float k = star.Life > 0f ? (_time - star.Start) / star.Life : -1f;
                if (k <= 0f || k >= 1f) continue;
                float shine = Mathf.Sin(k * Mathf.PI);
                var at = new Vector2(Mathf.Lerp(area.xMin, area.xMax, star.At.x), Mathf.Lerp(area.yMin, area.yMax, star.At.y));
                float size = star.Size * (0.3f + 0.7f * shine);
                Glow(mesh, at, size * 1.2f, star.Tint, 0.7f * shine);
                Points(mesh, at, size, star.Turn * (k - 0.5f), star.Tint, shine);
            }
        }

        private static void Glow(VertexHelper mesh, Vector2 at, float radius, Color tint, float alpha)
        {
            int start = mesh.currentVertCount;
            tint.a = alpha;
            mesh.AddVert(at, tint, Vector2.zero);
            tint.a = 0f;
            for (int i = 0; i < GlowSides; i++)
            {
                float angle = i * Mathf.PI * 2f / GlowSides;
                mesh.AddVert(at + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, tint, Vector2.zero);
                mesh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % GlowSides);
            }
        }

        // white in the middle, the tint toward the points, and a ring that fades out so the edge is not jagged
        private static void Points(VertexHelper mesh, Vector2 at, float size, float turn, Color tint, float alpha)
        {
            const int sides = 8;
            int start = mesh.currentVertCount;
            mesh.AddVert(at, new Color(1f, 1f, 1f, alpha), Vector2.zero);
            for (int ring = 0; ring < 2; ring++)
            {
                tint.a = ring == 0 ? alpha : 0f;
                for (int i = 0; i < sides; i++)
                {
                    float angle = turn + i * Mathf.PI / 4f, radius = size * (i % 2 == 0 ? 1f : Waist) * (ring == 0 ? 1f : Soft);
                    mesh.AddVert(at + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, tint, Vector2.zero);
                }
            }

            for (int i = 0; i < sides; i++)
            {
                int a = start + 1 + i, b = start + 1 + (i + 1) % sides;
                mesh.AddTriangle(start, a, b);
                mesh.AddTriangle(a, a + sides, b + sides);
                mesh.AddTriangle(a, b + sides, b);
            }
        }
    }
}
