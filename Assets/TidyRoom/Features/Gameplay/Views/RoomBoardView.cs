using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Game.Views
{
    /// <summary>
    /// The playing field under the HUD: the box places (two, the locked third, the Extra Basket's fourth), the waiting tray, the room
    /// and the booster bar under it. It draws what it is told and relays taps
    /// as numbers; every decision is the controller's. Items in flight belong to it, so it knows when nothing moves.
    /// </summary>
    public sealed class RoomBoardView : MonoBehaviour
    {
        private const float FlySeconds = 0.32f, BoxItemSize = 48f, BoxPitch = 226f, BoxRowMargin = 8f, BannerSeconds = 1.8f, ToastSeconds = 1.4f;

        [SerializeField] private RoomView _room;
        [SerializeField] private RectTransform _roomArea;      // stretched; its bottom rises over the ad banner
        [SerializeField] private BoxSlotView[] _boxes;
        [SerializeField] private TrayView _tray;
        [SerializeField] private RectTransform _flyLayer;
        [SerializeField] private RectTransform _cleanBanner;
        [SerializeField] private TextMeshProUGUI _cleanText;
        [SerializeField] private GameObject _toast;
        [SerializeField] private TextMeshProUGUI _toastText;

        private int _flying;
        private float _bannerRest;
        private bool _started;
        private Coroutine _banner, _toastRoutine;
        private int _boxedFrame = -1;
        private BoosterBar _boosters;

        public event Action<int> ItemTapped, FillTapped, BoosterTapped;
        public event Action UnlockTapped, TraySlotTapped, Dragged;
        /// <summary>The moments that sound: an item landed in its box or in the tray, a full box leaves.</summary>
        public event Action ItemBoxed, ItemTrayed, BoxCompleted;

        /// <summary>Nothing is moving: every item has landed and every box has finished changing.</summary>
        public bool IsIdle
        {
            get
            {
                foreach (var box in _boxes) if (!box.IsIdle) return false;
                return _flying == 0;
            }
        }

        public bool IsBoxIdle(int slot) => _boxes[slot].IsIdle;

        private void Awake() => Begin();

        private void Begin()
        {
            if (_started) return;
            _started = true;
            _bannerRest = _cleanBanner.anchoredPosition.x;
            _cleanBanner.gameObject.SetActive(false);
            _toast.SetActive(false);
            _room.Dragged += () => Dragged?.Invoke();
            _tray.AddPressed += () => TraySlotTapped?.Invoke();
            AddExtraBoxPlace();
            _boosters = new BoosterBar((RectTransform)_roomArea.parent, _roomArea.GetSiblingIndex() + 1, _toastText.font,
                _toastText.fontSharedMaterial, i => BoosterTapped?.Invoke(i));
            SetBottomInset(0f);
            for (int i = 0; i < _boxes.Length; i++)
            {
                int slot = i;
                _boxes[i].FillPressed += () => FillTapped?.Invoke(slot);
                _boxes[i].UnlockPressed += () => UnlockTapped?.Invoke();
                _boxes[i].Completed += () => BoxCompleted?.Invoke();
                _boxes[i].Closed += LayoutBoxes;
            }
        }

        // the prefab has three box places; the Extra Basket's fourth is a copy of the last one, laid out with the others
        private void AddExtraBoxPlace()
        {
            if (_boxes.Length >= 4) return;
            var last = _boxes[_boxes.Length - 1];
            var extra = Instantiate(last, last.transform.parent, false);
            extra.name = "Box4";
            extra.transform.SetSiblingIndex(last.transform.GetSiblingIndex() + 1);
            Array.Resize(ref _boxes, 4);
            _boxes[3] = extra;
            extra.Begin(null, false);
        }

        // a finger is wider than the default 10 pixels of a dense screen: a tap must not turn into a drag of the room
        private void OnEnable()
        {
            if (EventSystem.current != null) EventSystem.current.pixelDragThreshold = Mathf.Max(10, Screen.height / 90);
        }

        // ── start ───────────────────────────────────────────────────────────────

        public void BuildRoom(in RoomVisual room)
        {
            Begin();
            for (int i = _flyLayer.childCount - 1; i >= 0; i--) Destroy(_flyLayer.GetChild(i).gameObject);
            _flying = 0;
            if (_banner != null) StopCoroutine(_banner);
            _cleanBanner.gameObject.SetActive(false);
            _toast.SetActive(false);
            _room.Build(room, id => ItemTapped?.Invoke(id));
        }

        public void SetLabels(string fill, string unlock)
        {
            foreach (var box in _boxes) box.SetLabels(fill, unlock);
        }

        public void BeginBox(int slot, BoxVisual box, bool locked) => _boxes[slot].Begin(box, locked);

        public void BeginTray(int open, Func<int, string> binLabel) => _tray.Begin(open, binLabel);

        /// <summary>Put an item where a resumed attempt left it, without motion.</summary>
        public void PlaceInTray(int item) => _tray.Add(Take(item), 0f, null);
        public void PlaceInBin(int item) => _tray.MoveToBin(Take(item), 0f, null);

        /// <summary>Spread the box places that show something evenly over the screen's width.</summary>
        public void LayoutBoxes()
        {
            int shown = 0;
            foreach (var box in _boxes) if (box.IsShown) shown++;
            if (shown == 0) return;
            // four places (the Extra Basket's) do not fit the width at full size: the row shrinks to fit, all places alike
            float width = ((RectTransform)_boxes[0].transform.parent).rect.width - 2f * BoxRowMargin;
            float pitch = Mathf.Min(BoxPitch, width / shown), scale = pitch / BoxPitch;
            int at = 0;
            foreach (var box in _boxes)
            {
                box.Fit = scale;
                if (!box.IsShown) continue;
                var rect = (RectTransform)box.transform;
                rect.anchoredPosition = new Vector2((at++ - (shown - 1) / 2f) * pitch, rect.anchoredPosition.y);
            }
        }

        /// <summary>Keep <paramref name="units"/> of the screen's bottom free (the ad banner); the booster bar sits right above it
        /// and the room above the bar.</summary>
        public void SetBottomInset(float units)
        {
            units = Mathf.Max(0f, units);
            _boosters?.SetBottom(units);
            var toast = (RectTransform)_toast.transform;   // the toast floats just above the bar
            toast.anchoredPosition = new Vector2(toast.anchoredPosition.x, units + BoosterBar.Height + toast.rect.height / 2f + 12f);
            _roomArea.offsetMin = new Vector2(_roomArea.offsetMin.x, units + BoosterBar.Height);
            _room.Fit();
        }

        public void SetBoosters(BoosterTileVisual[] tiles) => _boosters.Set(tiles);

        /// <summary>The booster's picture (0 Hint, 1 Magnet, 2 Extra Basket), for its purchase offer.</summary>
        public Sprite BoosterIcon(int index) => BoosterArt.Icon(index);

        /// <summary>A booster tile as a world-space rectangle (what the tutorial's spotlight takes).</summary>
        public Rect BoosterRect(int index) => _boosters.TileRect(index);

        private void Update() => _boosters?.Tick(Time.unscaledTime);

        // ── play ────────────────────────────────────────────────────────────────

        public void SendToBox(int item, int slot, int box)
        {
            var view = Take(item);
            var target = _boxes[slot];
            _flying++;
            target.WhenShowing(box, () =>
            {
                _tray.Release(view);
                view.FlyTo(target.Mouth, BoxItemSize, FlySeconds, () =>
                {
                    _flying--;
                    view.gameObject.SetActive(false);
                    if (_boxedFrame != Time.frameCount) ItemBoxed?.Invoke();   // Fill lands several at once: one sound
                    _boxedFrame = Time.frameCount;
                    target.Land();
                });
            });
        }

        public void SendToTray(int item)
        {
            _flying++;
            _tray.Add(Take(item), FlySeconds, () => { _flying--; ItemTrayed?.Invoke(); });
        }

        public void SendToBin(int item)
        {
            _flying++;
            _tray.MoveToBin(Take(item), FlySeconds, () => _flying--);
        }

        public void ShowNextBox(int slot, BoxVisual box)
        {
            bool shown = _boxes[slot].IsShown;
            _boxes[slot].ShowNext(box);
            if (!shown) LayoutBoxes();   // a place that showed nothing (the Extra Basket's) joins the row
        }
        public void CloseBox(int slot) => _boxes[slot].ShowNext(null);
        public void SetTrayOpen(int open) => _tray.SetOpen(open);

        // an item still in the room moves to the layer above boxes and tray; one from the tray is there already
        private RoomItemView Take(int item)
        {
            var view = _room.Item(item);
            if (view.transform.parent != _flyLayer) view.Detach(_flyLayer);
            return view;
        }

        // ── pointers ────────────────────────────────────────────────────────────

        public void ShakeItem(int item) => _room.Item(item).Shake();
        public void ScrollTo(int item) => _room.ScrollTo(item);
        public bool IsScrolling => _room.IsScrolling;
        public void LockDrag(bool locked) => _room.DragLocked = locked;
        public void ShowSafeArea(bool on) => _room.ShowSafeArea(on);
        public void ZoomBy(float factor) => _room.ZoomBy(factor);
        public void ShowHint(int item) => _room.ShowHint(item);
        public void HideHint() => _room.HideHint();
        /// <summary>The Hint booster: the room dims but for a circle around <paramref name="item"/>, not centred on it.</summary>
        public void ShowHintArea(int item) => _room.ShowArea(item);
        public bool IsInHintArea(int item) => _room.InArea(item);
        public bool HintAreaShown => _room.AreaShown;

        /// <summary>An item on screen as a rectangle in world space (what the tutorial's spotlight takes).</summary>
        public Rect ItemRect(int item)
        {
            var corners = new Vector3[4];
            _room.Item(item).Rect.GetWorldCorners(corners);
            Vector2 min = corners[0], max = corners[0];
            foreach (var corner in corners) { min = Vector2.Min(min, corner); max = Vector2.Max(max, corner); }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        public void ShowToast(string text)
        {
            if (_toastRoutine != null) StopCoroutine(_toastRoutine);
            _toastText.text = text;
            _toastRoutine = StartCoroutine(Toast());
        }

        private IEnumerator Toast()
        {
            _toast.SetActive(true);
            yield return new WaitForSeconds(ToastSeconds);
            _toast.SetActive(false);
        }

        /// <summary>"50% Clean": a tab that slides in from the right and back out.</summary>
        public void ShowClean(string text)
        {
            if (_banner != null) StopCoroutine(_banner);
            _cleanText.text = text;
            _banner = StartCoroutine(Banner());
        }

        private IEnumerator Banner()
        {
            float y = _cleanBanner.anchoredPosition.y, away = _bannerRest + _cleanBanner.rect.width + 40f;
            _cleanBanner.gameObject.SetActive(true);
            for (float t = 0f; t < BannerSeconds; t += Time.deltaTime)
            {
                float k = Mathf.Clamp01(Mathf.Min(t, BannerSeconds - t) / 0.25f);
                _cleanBanner.anchoredPosition = new Vector2(Mathf.Lerp(away, _bannerRest, k * (2f - k)), y);
                yield return null;
            }

            _cleanBanner.anchoredPosition = new Vector2(_bannerRest, y);
            _cleanBanner.gameObject.SetActive(false);
        }
    }
}
