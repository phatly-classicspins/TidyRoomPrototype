using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Views
{
    /// <summary>The gameplay HUD's top bar (Money Sort's GameplayUI): coins, lives, the level sign, settings and restart.</summary>
    public sealed class GameplayUI : UIBase
    {
        [SerializeField] private GameObject _normalLevelRoot, _hardLevelRoot;
        [SerializeField] private TextMeshProUGUI _hardLevelTitle, _hardLevelLabel;
        [SerializeField] private Button _settingsButton;
        [SerializeField] private Button _restartButton;   // Abhi's HUD: replay beside settings
        [Tooltip("HUD coin bar: opens the Shop over gameplay.")]
        [SerializeField] private Button _moneyButton;
        [Tooltip("Optional: where reward coins land. Falls back to the coin bar.")]
        [SerializeField] private RectTransform _coinFlyTarget;
        [Tooltip("HUD lives bar, drawn above the lose popups.")]
        [SerializeField] private GameObject _livesHud;

        private bool _initialized;
        private System.Action _openSettings, _restart, _openShop;

        public override void Init(object manager)
        {
            if (_initialized) return;
            _initialized = true;
            base.Init(manager);
            if (_settingsButton != null) _settingsButton.onClick.AddListener(() => _openSettings?.Invoke());
            if (_restartButton != null) _restartButton.onClick.AddListener(() => _restart?.Invoke());
            if (_moneyButton != null) _moneyButton.onClick.AddListener(() => _openShop?.Invoke());
        }

        public void InitializeSettings(System.Action openSettings) => _openSettings = openSettings;
        public void InitializeRestart(System.Action restart) => _restart = restart;
        public void InitializeShop(System.Action openShop) => _openShop = openShop;

        public void SetHardLevel(bool hard, string levelTitle, string hardLabel)
        {
            if (_normalLevelRoot != null) _normalLevelRoot.SetActive(!hard);
            if (_hardLevelRoot != null) _hardLevelRoot.SetActive(hard);
            if (_hardLevelTitle != null) _hardLevelTitle.text = levelTitle;
            if (_hardLevelLabel != null) _hardLevelLabel.text = hardLabel;
        }

        public RectTransform CoinFlyTarget =>
            _coinFlyTarget != null
                ? _coinFlyTarget
                : _moneyButton != null ? _moneyButton.transform as RectTransform : null;

        /// <summary>Draw the coin and lives bars above a popup's dark backdrop until the result is disposed.</summary>
        public System.IDisposable HighlightResources(Transform popup) =>
            CanvasLift.IntoPopup(popup, _moneyButton != null ? _moneyButton.gameObject : null, _livesHud);

        // D-118: the bottom MAX banner covers this many canvas units from the screen bottom. A banner's height is in dp, so it
        // differs per device. MAX banners are 50 dp on a phone (adaptive ones more) and 90 dp on a tablet: keep 92 / 90 dp + 8 dp of
        // air (see BannerUnits). Returns the space kept above the device's safe bottom, in canvas units (= world units on the rig ruler).
        public float ReserveBannerSpace(bool bannerUp)
        {
            var safeArea = GetComponentInChildren<SafeAreaFitter>(true);
            if (safeArea == null) return 0f;
            // BannerUnits measures from the screen bottom. The fitter already reserves the device
            // safe bottom through its anchors, so only add the uncovered remainder.
            float units = bannerUp ? Mathf.Max(0f, BannerUnits() - safeArea.BottomSafeInsetUnits) : 0f;
            safeArea.SetBottomInset(units);
            return units;
        }

        private float BannerUnits()
        {
            float pxPerDp = Screen.dpi > 0f ? Screen.dpi / 160f : Screen.width / 393f;   // no dpi: a 393 dp wide phone
            // The Editor mock uses a standard 50 dp phone banner. The device simulator reports
            // the simulated phone DPI, but does not turn that mock into Android's adaptive creative.
            // Keep the Android QA reserve on device; using it for the mock adds 42 dp of empty space.
#if UNITY_EDITOR
            float dp = (Screen.width / pxPerDp >= 728f ? 90f : 50f) + 8f;
#else
            // Android adaptive QA (including MuMu): 92 dp covers the creative and SDK gap.
            float dp = (Screen.width / pxPerDp >= 728f ? 90f : 92f) + 8f;
#endif
            float px = dp * pxPerDp;
            var cam = GetComponentInParent<Canvas>()?.rootCanvas.worldCamera;
            if (cam != null && cam.orthographic && Screen.height > 0) return px * cam.orthographicSize * 2f / Screen.height;
            var canvas = GetComponentInParent<Canvas>();
            return px / Mathf.Max(0.01f, canvas != null ? canvas.rootCanvas.scaleFactor : 1f);
        }
    }
}
