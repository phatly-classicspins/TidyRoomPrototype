using UnityEngine;

namespace Game.Views
{
    /// <summary>
    /// Fits this RectTransform to Screen.safeArea. Parent is expected to fill the whole screen.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        [SerializeField] private bool useTopSafeArea = true;
        [SerializeField] private bool useBottomSafeArea = true;
        [Tooltip("Canvas units the top edge may rise into a device top inset (notch / Dynamic Island), so a HUD designed with " +
                 "its own top margin hugs the notch instead of stacking that margin under it. Never above the screen; 0 = off.")]
        [SerializeField, Min(0f)] private float topInsetOverlap;

        private RectTransform _rect;
        private Rect _lastSafeArea;
        private Vector2Int _lastScreenSize;
        private bool _lastUseTopSafeArea;
        private bool _lastUseBottomSafeArea;
        private float _lastTopInsetOverlap = -1f;
        private float _bottomInset;   // canvas units kept above the device safe bottom (the MAX banner)

        private void Awake()
        {
            _rect = (RectTransform)transform;
        }

        private void OnEnable()
        {
            Refresh(true);
        }

        private void Update()
        {
            Refresh(false);
        }

        private void Refresh(bool force)
        {
            var screenSize = new Vector2Int(Screen.width, Screen.height);
            var safeArea = Screen.safeArea;
            if (!force && screenSize == _lastScreenSize && safeArea == _lastSafeArea &&
                useTopSafeArea == _lastUseTopSafeArea &&
                useBottomSafeArea == _lastUseBottomSafeArea &&
                topInsetOverlap == _lastTopInsetOverlap)
                return;

            _lastScreenSize = screenSize;
            _lastSafeArea = safeArea;
            _lastUseTopSafeArea = useTopSafeArea;
            _lastUseBottomSafeArea = useBottomSafeArea;
            _lastTopInsetOverlap = topInsetOverlap;
            Apply(safeArea, screenSize);
        }

        private void Apply(Rect safeArea, Vector2Int screenSize)
        {
            var width = Mathf.Max(1f, screenSize.x);
            var height = Mathf.Max(1f, screenSize.y);
            _rect.anchorMin = new Vector2(
                safeArea.xMin / width,
                useBottomSafeArea ? safeArea.yMin / height : 0f);
            _rect.anchorMax = new Vector2(
                safeArea.xMax / width,
                useTopSafeArea ? Mathf.Min(height, safeArea.yMax + TopOverlapPixels(height - safeArea.yMax, height)) / height : 1f);
            _rect.offsetMin = new Vector2(0f, _bottomInset);
            _rect.offsetMax = Vector2.zero;
        }

        /// <summary>Raises the bottom edge by <paramref name="canvasUnits"/> above the device safe bottom, for something
        /// drawn over the screen's bottom (the MAX banner), so children keep their authored local positions. 0 = none.</summary>
        public float BottomSafeInsetUnits
        {
            get
            {
                if (!useBottomSafeArea || Screen.height <= 0) return 0f;
                var parent = transform.parent as RectTransform;
                return parent != null ? parent.rect.height * Screen.safeArea.yMin / Screen.height : 0f;
            }
        }

        public void SetBottomInset(float canvasUnits)
        {
            _bottomInset = Mathf.Max(0f, canvasUnits);
            if (_rect == null) _rect = (RectTransform)transform;
            Refresh(true);
        }

        // topInsetOverlap in screen pixels, capped at the inset. The parent fills the screen, so its height maps canvas units to pixels.
        private float TopOverlapPixels(float insetPixels, float screenHeight)
        {
            if (topInsetOverlap <= 0f || insetPixels <= 0f) return 0f;
            var parent = _rect.parent as RectTransform;
            float unitsPerPixel = parent != null && parent.rect.height > 0f ? parent.rect.height / screenHeight : 1f;
            return Mathf.Min(insetPixels, topInsetOverlap / unitsPerPixel);
        }
    }
}
