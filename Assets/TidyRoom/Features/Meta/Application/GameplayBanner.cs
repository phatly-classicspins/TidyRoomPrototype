using ClassicSpins.PrototypeFramework.Application;
using Game.Gen;

namespace Game.Application
{
    /// <summary>
    /// D-115 (P9 tech doc Banner_level, as Money Sort): the bottom banner is up while a level is played from
    /// <see cref="EconomyTuning.BannerFirstLevel"/> on, and down on the level-complete screen and off Gameplay. Remove Ads
    /// (the ad gate) keeps it down. The ads module decides how it draws.
    /// </summary>
    public sealed class GameplayBanner
    {
        private readonly IBannerAds _banner;
        private readonly IAdGate _gate;
        private readonly EconomyTuning _tuning;
        private bool _up;   // the level asked for it; a full-screen overlay (the Store) may hide it meanwhile

        public GameplayBanner(IBannerAds banner, IAdGate gate, EconomyTuning tuning)
        {
            _banner = banner; _gate = gate; _tuning = tuning;
        }

        /// <summary>Pure rule: shown from the first level on; 0 = never.</summary>
        public static bool ShouldShow(int level, int firstLevel) => firstLevel > 0 && level >= firstLevel;

        /// <summary>A level started (or restarted): show or hide for it. True when the banner is (asked to be) up, so the
        /// gameplay layout keeps room for it.</summary>
        public bool LevelStarted(int level)
        {
            bool up = ShouldShow(level, _tuning.BannerFirstLevel) && _gate.CanShow(AdPlacements.BannerGameplay);
            _up = up;
            if (up) _banner.Show(AdPlacements.BannerGameplay);
            else _banner.Hide();
            return up;
        }

        /// <summary>The level-complete screen, or leaving Gameplay.</summary>
        public void Hide()
        {
            _up = false;
            _banner.Hide();
        }

        /// <summary>A full-screen overlay over the level (the Store, QA 2026-12-16) opens: the banner goes down for it.</summary>
        public void HideForOverlay() => _banner.Hide();

        /// <summary>That overlay closed: the banner comes back when the level still wants it and ads may still show
        /// (Remove Ads bought in the Store keeps it down). True when it is up.</summary>
        public bool RestoreAfterOverlay()
        {
            _up = _up && _gate.CanShow(AdPlacements.BannerGameplay);
            if (_up) _banner.Show(AdPlacements.BannerGameplay);
            return _up;
        }
    }
}
