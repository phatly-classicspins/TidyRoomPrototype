using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Views
{
    /// <summary>Sprite-alpha outline on an expanded UI quad. State is supplied by the presenter;
    /// the mesh carries per-item settings so every item can share one material.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Image))]
    public sealed class ItemEdgeEffect : BaseMeshEffect
    {
        [SerializeField, Min(0f)] private float _width = 1.5f;
        [SerializeField, Min(0f)] private float _stateWidth = 7.5f;   // selected / rejected: wider, so it reads over the thin resting line
        [SerializeField, Min(0f)] private float _guideWidth = 12f;    // the item the tutorial points at: wider still, to be found at once
        [SerializeField] private Color _availableColor = new Color(0f, 0f, 0f, .35f);
        [SerializeField] private Color _blockedColor = new Color(0f, 0f, 0f, .35f);
        [SerializeField] private Color _selectedColor = Color.white;
        [SerializeField] private Color _rejectedColor = Color.white;
        [SerializeField, Range(0f, 1f)] private float _blockedDesaturation = .22f;
        private bool _available = true, _neutral, _emphasis, _guided, _rejected;
        private Coroutine _reject;

        public void SetAvailable(bool available)
        {
            if (_available == available && !_neutral) return;
            _available = available; _neutral = false; Dirty();
        }
        public void SetNeutral()
        {
            _neutral = true; _emphasis = false; _guided = false; _rejected = false;
            if (_reject != null) { StopCoroutine(_reject); _reject = null; }
            Dirty();
        }
        public void SetEmphasis(bool on)
        {
            if (_emphasis == on) return;
            _emphasis = on; Dirty();
        }
        /// <summary>The tutorial points at it: the held look with a wider line.</summary>
        public void SetGuided(bool on)
        {
            if (_guided == on) return;
            _guided = on; Dirty();
        }
        public void Reject()
        {
            if (!isActiveAndEnabled) return;
            if (_reject != null) StopCoroutine(_reject);
            _reject = StartCoroutine(RejectRoutine());
        }
        private IEnumerator RejectRoutine()
        {
            _rejected = true; Dirty();
            yield return new WaitForSeconds(.3f);
            _rejected = false; _reject = null; Dirty();
        }
        private void Dirty() { if (graphic != null) graphic.SetVerticesDirty(); }
        private void Channels()
        {
            if (graphic != null && graphic.canvas != null)
                graphic.canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1 |
                    AdditionalCanvasShaderChannels.TexCoord2 | AdditionalCanvasShaderChannels.TexCoord3;
        }
        protected override void OnEnable() { base.OnEnable(); Channels(); Dirty(); }
        protected override void OnCanvasHierarchyChanged() { base.OnCanvasHierarchyChanged(); Channels(); }
        protected override void OnDisable()
        {
            if (_reject != null) StopCoroutine(_reject);
            _reject = null; _rejected = _emphasis = _guided = false;
            base.OnDisable();
        }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive() || mesh.currentVertCount != 4 || _width <= 0f) return;
            var v = UIVertex.simpleVert;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            Vector2 uvMin = min, uvMax = max;
            for (int i = 0; i < 4; i++)
            {
                mesh.PopulateUIVertex(ref v, i);
                min = Vector2.Min(min, v.position); max = Vector2.Max(max, v.position);
                uvMin = Vector2.Min(uvMin, v.uv0); uvMax = Vector2.Max(uvMax, v.uv0);
            }
            var span = max - min;
            if (span.x <= .001f || span.y <= .001f) return;
            var uvPerUnit = new Vector2((uvMax.x - uvMin.x) / span.x, (uvMax.y - uvMin.y) / span.y);
            var center = (min + max) * .5f;
            bool lit = _emphasis || _guided || _rejected;
            float width = _guided ? _guideWidth : lit ? _stateWidth : _width;
            var edge = _rejected ? _rejectedColor : lit ? _selectedColor :
                _neutral || _available ? _availableColor : _blockedColor;
            var settings = new Vector4(uvPerUnit.x * width, uvPerUnit.y * width,
                !_neutral && !_available ? _blockedDesaturation : 0f, lit ? 1f : 0f);
            for (int i = 0; i < 4; i++)
            {
                mesh.PopulateUIVertex(ref v, i);
                float dx = v.position.x < center.x ? -width : width;
                float dy = v.position.y < center.y ? -width : width;
                v.position += new Vector3(dx, dy, 0f);
                v.uv0 += new Vector4(dx * uvPerUnit.x, dy * uvPerUnit.y, 0f, 0f);
                v.uv1 = new Vector4(uvMin.x, uvMin.y, uvMax.x, uvMax.y);
                v.uv2 = edge;
                v.uv3 = settings;
                mesh.SetUIVertex(v, i);
            }
        }
    }
}
