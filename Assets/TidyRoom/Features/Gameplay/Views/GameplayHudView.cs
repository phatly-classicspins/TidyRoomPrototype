using System;
using UnityEngine;

namespace Game.Views
{
    /// <summary>
    /// The gameplay HUD over the room: SqadSort's Money Sort top bar, the guide's spotlight and the Hard level banner. It shows
    /// what it is given and relays presses; every decision is the controller's.
    /// </summary>
    public sealed class GameplayHudView : MonoBehaviour
    {
        [SerializeField] private GameplayUI _moneySortHud;
        [SerializeField] private CanvasGroup _hardLevelIntro;
        [SerializeField] private FlickSortFtueController _moneySortTutorial;

        private bool _wired;

        public event Action RestartPressed, PausePressed, ShopPressed;

        public CanvasGroup HardLevelIntro => _hardLevelIntro;
        public RectTransform CoinFlyTarget => _moneySortHud.CoinFlyTarget;
        public IDisposable HighlightResources(Transform popup) => _moneySortHud.HighlightResources(popup);

        private void Awake() => Wire();

        private void Wire()
        {
            if (_wired) return;
            _wired = true;
            _moneySortHud.Init(null);
            _moneySortHud.InitializeSettings(() => PausePressed?.Invoke());
            _moneySortHud.InitializeRestart(() => RestartPressed?.Invoke());
            _moneySortHud.InitializeShop(() => ShopPressed?.Invoke());
        }

        public void SetHud(string levelLabel, string coinsLabel)
        {
            _moneySortHud.SetLabel("_levelText", levelLabel);
            _moneySortHud.SetLabel("_moneyText", coinsLabel);
        }

        public void SetHardLevel(bool hard, string levelTitle, string hardLabel) => _moneySortHud.SetHardLevel(hard, levelTitle, hardLabel);

        /// <summary>The lives pill: the count on the heart and "Full" or the time to the next life (both localized).</summary>
        public void SetLives(string count, string next)
        {
            _moneySortHud.SetLabel("@ResoureGroup/LivesHud/HeartIcon/LivesText", count);
            _moneySortHud.SetLabel("@ResoureGroup/LivesHud/LifeTimerText", next);
        }

        /// <summary>Show or hide the whole HUD (alpha + taps, layout kept). The screen hides it from instantiation until its
        /// first level is drawn, so the prefab's sample values never flash before the board.</summary>
        public void SetShown(bool shown)
        {
            var group = GetComponent<CanvasGroup>();
            if (group == null) group = gameObject.AddComponent<CanvasGroup>();
            group.alpha = shown ? 1f : 0f;
            group.blocksRaycasts = shown;
            group.interactable = shown;
        }

        /// <summary>D-118: keep the bottom banner's place free (or give it back); the space kept, in canvas units.</summary>
        public float ReserveBannerSpace(bool bannerUp) => _moneySortHud.ReserveBannerSpace(bannerUp);

        /// <summary>The guide: the screen dims except a hole around <paramref name="pointAt"/> (world rect; empty = no hole, no
        /// hand), with the pointing hand on it and a bubble with <paramref name="text"/>. The dim takes the taps outside the hole.
        /// With <paramref name="circle"/> (world rect) the room already draws a circle around the target: the dim and the hole are
        /// not drawn, they only take the taps, and the bubble keeps clear of the circle.</summary>
        public void ShowTutorial(Rect pointAt, string text, Rect? circle = null)
        {
            _moneySortTutorial.gameObject.SetActive(true);
            _moneySortTutorial.ShowExternal(ToScreen(pointAt), text, circle.HasValue ? ToScreen(circle.Value) : (Rect?)null);
        }

        public void ShowBoosterTutorial(Rect pointAt, string text, bool pointsAtBooster, Rect? circle = null)
        {
            _moneySortTutorial.gameObject.SetActive(true);
            _moneySortTutorial.ShowBoosterExternal(ToScreen(pointAt), text, pointsAtBooster, circle.HasValue ? ToScreen(circle.Value) : (Rect?)null);
        }

        private Rect ToScreen(Rect world)
        {
            var canvas = GetComponentInParent<Canvas>();
            var camera = canvas != null ? canvas.worldCamera : null;
            float z = transform.position.z;
            var min = RectTransformUtility.WorldToScreenPoint(camera, new Vector3(world.xMin, world.yMin, z));
            var max = RectTransformUtility.WorldToScreenPoint(camera, new Vector3(world.xMax, world.yMax, z));
            return new Rect(min, max - min);
        }

        private EventCounterView _eventCounter;

        /// <summary>The Collection Event's counter: its colour and the items cleared so far; <paramref name="color"/> -1 hides it.</summary>
        public void SetEventCounter(int color, string count)
        {
            if (_eventCounter == null)
            {
                if (color < 0) return;
                var safe = _moneySortHud.transform.Find("SafeArea");
                _eventCounter = EventCounterView.Create(safe != null ? safe : transform, transform,
                    new TextFace(_moneySortHud.GetComponentInChildren<TMPro.TMP_Text>(true)));
            }

            _eventCounter.gameObject.SetActive(color >= 0);
            if (color >= 0) _eventCounter.Set(color, count);
        }

        /// <summary>One item flies from its box (world rect) into the counter, which then shows <paramref name="count"/>.</summary>
        public void FlyToEventCounter(Rect from, float wait, string count) =>
            _eventCounter.Fly(new Vector3(from.center.x, from.center.y, transform.position.z), wait, count);

        public void HideTutorial()
        {
            _moneySortTutorial.CancelTutorial();
            _moneySortTutorial.gameObject.SetActive(false);
        }
    }
}
