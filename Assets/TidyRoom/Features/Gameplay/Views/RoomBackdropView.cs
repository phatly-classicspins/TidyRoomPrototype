using UnityEngine;
using UnityEngine.UI;

namespace Game.Views
{
    /// <summary>Two walls, a floor and a rug in the level's own tint: the stand-in until each room has its painted picture
    /// (GDD: art later). Drawn as one flat mesh, larger than the room so no screen shape shows an edge.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class RoomBackdropView : MaskableGraphic
    {
        private const float Side = 900f, Above = 1600f, Below = 1200f;   // how far it reaches past the room

        private readonly (Color32 Colour, Vector2[] Points)[] _parts = new (Color32, Vector2[])[4];
        // not kept over a script reload: the parts it vouches for are not serialized, so they come back empty
        [System.NonSerialized] private bool _drawn;

        public void Draw(float width, float height, float hue)
        {
            float w = width / 2f + Side, bottom = -height / 2f - Below, top = height / 2f + Above;
            float edge = height * 0.17f - Side * 0.35f, corner = height * 0.40f;
            _parts[0] = (Tint(hue, 0.22f, 0.74f), new[] { new Vector2(-w, edge), new Vector2(-w, top), new Vector2(0f, top), new Vector2(0f, corner) });
            _parts[1] = (Tint(hue, 0.20f, 0.82f), new[] { new Vector2(0f, corner), new Vector2(0f, top), new Vector2(w, top), new Vector2(w, edge) });
            _parts[2] = (Tint(0.09f, 0.26f, 0.80f), new[] { new Vector2(0f, corner), new Vector2(w, edge), new Vector2(w, bottom), new Vector2(-w, bottom), new Vector2(-w, edge) });
            _parts[3] = (Tint(hue + 0.5f, 0.20f, 0.88f), new[] { new Vector2(-620f, -110f), new Vector2(0f, 190f), new Vector2(620f, -110f), new Vector2(0f, -410f) });
            _drawn = true;
            SetVerticesDirty();
        }

        /// <summary>The level has its painted backdrop: draw nothing, but stay the surface the room is dragged by.</summary>
        public void Clear()
        {
            _drawn = false;
            SetVerticesDirty();
        }

        private static Color32 Tint(float hue, float saturation, float value) => Color.HSVToRGB(Mathf.Repeat(hue, 1f), saturation, value);

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (!_drawn) return;
            foreach (var (colour, points) in _parts)
            {
                if (points == null) continue;
                int first = vh.currentVertCount;
                foreach (var point in points) vh.AddVert(point, colour, Vector4.zero);
                for (int i = 2; i < points.Length; i++) vh.AddTriangle(first, first + i - 1, first + i);
            }
        }
    }
}
