using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.Views
{
    /// <summary>
    /// The playing field under the HUD: the box places (two or three open, the locked one, the Extra Basket's), the waiting tray, the room
    /// and the booster bar under it. It draws what it is told and relays taps
    /// as numbers; every decision is the controller's. Items in flight belong to it, so it knows when nothing moves.
    /// </summary>
    public sealed class RoomBoardView : MonoBehaviour
    {
        private const float FlySeconds = 0.52f, BoxItemSize = 48f, BoxPitch = 226f, BoxRowMargin = 8f, BannerSeconds = 1.8f, ToastSeconds = 1.4f, TopToastSeconds = 3f, TopToastWidth = 520f;
        // the tooltip is a smaller copy of the toast; "+20" and "Combo ×n!" rise from the box (designer GDD 1.2 / 3.2)
        private const float TipScale = 0.62f, TipGap = 12f, TipSeconds = 1.4f, PopSeconds = 0.75f, PopRise = 70f, StarSeconds = 0.35f;

        private const int BoxPlaces = 5;   // LevelState.SlotCount

        [SerializeField] private RoomView _room;
        [SerializeField] private RectTransform _roomArea;      // stretched; its bottom rises over the ad banner
        [SerializeField] private BoxSlotView[] _boxes;
        [SerializeField] private TrayView _tray;
        [SerializeField] private BoosterBarSkin _boosterSkin;
        [SerializeField] private ItemFlightEffects _itemEffects;
        [SerializeField] private RectTransform _flyLayer;
        [SerializeField] private RectTransform _cleanBanner;
        [SerializeField] private TextMeshProUGUI _cleanText;
        [SerializeField] private GameObject _toast;
        [SerializeField] private TextMeshProUGUI _toastText;
        [Tooltip("Booster and score typography is independent of the toast skin.")]
        [SerializeField] private TMP_FontAsset _boosterAndScoreFont;
        [SerializeField] private Material _boosterAndScoreMaterial;

        private int _flying, _builds;
        private float _bannerRest;
        private float? _boxHomeY;   // the row's height in the prefab
        private bool _started, _toastOnTop;
        private Vector2 _toastSize;   // in the prefab; the one at the top is wider
        private Coroutine _banner, _toastRoutine;
        private int _boxedFrame = -1;
        private BoosterBar _boosters;
        private RoomSparkles _sparkles;
        private BoardLayoutVisual _layout = new BoardLayoutVisual { BoxScale = 1f, TrayScale = 1f, BoosterScale = 1f };
        private float? _trayHomeY, _roomHomeTop;
        private float _bottomInset;
        private RectTransform _tip;
        private TextMeshProUGUI _tipText;
        private float _tipTextWidth;
        private Coroutine _tipRoutine;
        private bool _tipStays;       // a held item's name: only letting go takes it away
        private int _tipItem = -1;    // the waiting item the label names
        private readonly Stack<TextMeshProUGUI> _pops = new Stack<TextMeshProUGUI>();

        public event Action<int> ItemTapped, FillTapped, BoosterTapped;
        public event Action UnlockTapped, TraySlotTapped, Dragged;
        /// <summary>Designer GDD 1.2: a finger rests on a room item (then lifts), a waiting item or a box is tapped.</summary>
        public event Action<int> ItemHeld, TrayItemTapped, BoxTapped;
        public event Action HoldEnded;
        /// <summary>A locked tray place was tapped (boxes it waits for), and one opened.</summary>
        public event Action<int> LockTapped;
        public event Action LockOpened;
        /// <summary>A cabinet was pressed.</summary>
        public event Action<int> DrawerTapped;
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
            _toastSize = ((RectTransform)_toast.transform).sizeDelta;
            _room.Dragged += () => Dragged?.Invoke();
            _room.ItemHeld += item => ItemHeld?.Invoke(item);
            _room.DrawerTapped += drawer => DrawerTapped?.Invoke(drawer);
            _room.HoldEnded += () => HoldEnded?.Invoke();
            _tray.AddPressed += () => TraySlotTapped?.Invoke();
            _tray.LockTapped += left => LockTapped?.Invoke(left);
            _tray.LockOpened += () => LockOpened?.Invoke();
            _tray.ItemTapped += item => TrayItemTapped?.Invoke(item);
            AddBoxPlaces();
            foreach (var box in _boxes) box.SetEffects(_itemEffects);
            _tray.SetEffects(_itemEffects);
            _boosters = new BoosterBar((RectTransform)_roomArea.parent, _roomArea.GetSiblingIndex() + 1, _boosterAndScoreFont != null ? _boosterAndScoreFont : _toastText.font,
                _boosterAndScoreMaterial != null ? _boosterAndScoreMaterial : _toastText.fontSharedMaterial, i => BoosterTapped?.Invoke(i), _boosterSkin);
            SetBottomInset(0f);
            for (int i = 0; i < _boxes.Length; i++)
            {
                int slot = i;
                _boxes[i].FillPressed += () => FillTapped?.Invoke(slot);
                _boxes[i].UnlockPressed += () => UnlockTapped?.Invoke();
                _boxes[i].Completed += () => { BoxCompleted?.Invoke(); SendStars(slot); };
                _boxes[i].Tapped += () => BoxTapped?.Invoke(slot);
                _boxes[i].Closed += LayoutBoxes;
            }
        }

        // the prefab has three box places; the others a level can show (three open, the locked one, the Extra Basket's) are copies
        // of the last one, laid out with the rest
        private void AddBoxPlaces()
        {
            int had = _boxes.Length;
            if (had >= BoxPlaces) return;
            var last = _boxes[had - 1];
            Array.Resize(ref _boxes, BoxPlaces);
            for (int i = had; i < BoxPlaces; i++)
            {
                var extra = Instantiate(last, last.transform.parent, false);
                extra.name = "Box" + (i + 1);
                extra.transform.SetSiblingIndex(last.transform.GetSiblingIndex() + 1 + i - had);
                _boxes[i] = extra;
                extra.Begin(null, false);
            }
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
            // the tooltip and the score pops live in the fly layer and go with it: keep no reference to them
            HideTooltip();
            _tip = null;
            _pops.Clear();
            for (int i = _flyLayer.childCount - 1; i >= 0; i--) Destroy(_flyLayer.GetChild(i).gameObject);
            _flying = 0;
            if (_itemEffects != null) _itemEffects.ClearEffects();
            if (_sparkles != null) _sparkles.Stop();
            _builds++;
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

        public void BeginTray(int ads, int[] locks, Func<int, string> binLabel) => _tray.Begin(ads, locks, binLabel);

        /// <summary>Put an item where a resumed attempt left it, without motion.</summary>
        public void PlaceInTray(int item) => _tray.Add(Take(item), 0f, null);
        public void PlaceInBin(int item) => _tray.MoveToBin(Take(item), 0f, null);

        /// <summary>Set the size and height of the boxes, the tray and the boosters (canvas units up from their usual places).
        /// The room is fitted between the tray and the boosters, so call it before <see cref="BuildRoom"/>.</summary>
        public void SetLayout(in BoardLayoutVisual layout)
        {
            Begin();
            _layout = layout;
            var tray = (RectTransform)_tray.transform;
            _trayHomeY ??= tray.anchoredPosition.y;
            _roomHomeTop ??= _roomArea.offsetMax.y;
            tray.localScale = new Vector3(layout.TrayScale, layout.TrayScale, 1f);
            tray.anchoredPosition = new Vector2(tray.anchoredPosition.x, _trayHomeY.Value + layout.TrayLift);
            _roomArea.offsetMax = new Vector2(_roomArea.offsetMax.x, _roomHomeTop.Value + layout.TrayLift + tray.rect.height / 2f * (1f - layout.TrayScale));
            SetBottomInset(_bottomInset);
        }

        /// <summary>Spread the box places that show something evenly over the screen's width.</summary>
        public void LayoutBoxes()
        {
            _boxHomeY ??= ((RectTransform)_boxes[0].transform).anchoredPosition.y;
            int shown = 0;
            foreach (var box in _boxes) if (box.IsShown) shown++;
            if (shown == 0) return;
            // the chosen size, the same whatever the number of places; only a row too wide for the screen shrinks to fit
            float width = ((RectTransform)_boxes[0].transform.parent).rect.width - 2f * BoxRowMargin;
            float pitch = Mathf.Min(BoxPitch * _layout.BoxScale, width / shown), scale = pitch / BoxPitch;
            int at = 0;
            foreach (var box in _boxes)
            {
                box.Fit = scale;
                if (!box.IsShown) continue;
                var rect = (RectTransform)box.transform;
                rect.anchoredPosition = new Vector2((at++ - (shown - 1) / 2f) * pitch, _boxHomeY.Value + _layout.BoxLift);
            }
        }

        /// <summary>Keep <paramref name="units"/> of the screen's bottom free (the ad banner); the booster bar sits right above it
        /// and the room above the bar.</summary>
        public void SetBottomInset(float units)
        {
            units = _bottomInset = Mathf.Max(0f, units);
            units += _layout.BoosterLift;
            _boosters?.SetBottom(units, _layout.BoosterScale);
            units += BoosterBar.Height * _layout.BoosterScale;   // the bar's top
            _roomArea.offsetMin = new Vector2(_roomArea.offsetMin.x, units);
            PlaceToast();
            _room.Fit();
        }

        public void SetBoosters(BoosterTileVisual[] tiles) => _boosters.Set(tiles);

        /// <summary>The booster's picture (0 Hint, 1 Magnet, 2 Extra Basket), for its purchase offer.</summary>
        public Sprite BoosterIcon(int index) => _boosterSkin != null && index >= 0 && index < _boosterSkin.Icons.Length && _boosterSkin.Icons[index] != null
            ? _boosterSkin.Icons[index] : index == 0 && _boosterSkin?.Backgrounds.Length > 0
                ? _boosterSkin.Backgrounds[0] : BoosterArt.Icon(index);

        /// <summary>A booster tile as a world-space rectangle (what the tutorial's spotlight takes).</summary>
        public Rect BoosterRect(int index) => _boosters.TileRect(index);

        private void Update() => _boosters?.Tick(Time.unscaledTime);

        // ── play ────────────────────────────────────────────────────────────────

        /// <summary>The item flies to its box once that box shows, <paramref name="delay"/> seconds later (the tray's items go one
        /// by one); on landing the box shows <paramref name="points"/> and <paramref name="combo"/> when given.</summary>
        public void SendToBox(int item, int slot, int box, float delay = 0f, string points = null, string combo = null)
        {
            var view = Take(item);
            var target = _boxes[slot];
            int build = _builds;
            _flying++;
            target.WhenShowing(box, () =>
            {
                if (delay > 0f) StartCoroutine(After(delay, Go));
                else Go();
            });

            void Go()
            {
                if (build != _builds) return;   // another level: its items went with the room
                HideTrayTip(item);
                _tray.Release(view);
                view.FlyTo(target.Mouth, BoxItemSize, FlySeconds, () =>
                {
                    _flying--;
                    view.gameObject.SetActive(false);
                    if (_boxedFrame != Time.frameCount) ItemBoxed?.Invoke();   // Fill lands several at once: one sound
                    _boxedFrame = Time.frameCount;
                    target.Land();
                    if (points != null) Pop(target.Mouth, points, DesignTokens.TypeHud, DesignTokens.ScorePop, 0f);
                    if (combo != null) Pop(target.Body, combo, DesignTokens.TypeCombo, DesignTokens.ComboPop, -0.5f);
                });
            }
        }

        private static IEnumerator After(float seconds, Action run)
        {
            yield return new WaitForSeconds(seconds);
            run();
        }

        /// <summary>On landing a label under its place shows <paramref name="name"/>. <paramref name="late"/>: seconds it lands
        /// after the item it was tied to.</summary>
        public void SendToTray(int item, string name, float late = 0f)
        {
            var view = Take(item);
            _flying++;
            _tray.Add(view, FlySeconds + late, () =>
            {
                _flying--;
                // an item sent on to its box in mid-air never waited here; a held item keeps its own label
                if (!_tipStays && _tray.Holds(view)) ShowTrayTip(item, name);
                ItemTrayed?.Invoke();
            });
        }

        public void SendToBin(int item)
        {
            _flying++;
            HideTrayTip(item);
            _tray.MoveToBin(Take(item), FlySeconds, () => _flying--);
        }

        public void ShowNextBox(int slot, BoxVisual box)
        {
            bool shown = _boxes[slot].IsShown;
            _boxes[slot].ShowNext(box);
            if (!shown) LayoutBoxes();   // a place that showed nothing (the Extra Basket's) joins the row
        }
        public void CloseBox(int slot) => _boxes[slot].ShowNext(null);
        public void SetTrayAds(int opened) => _tray.SetAds(opened);

        // designer GDD 3.3: a star flies from the cleared box to each locked place, whose number then goes down
        private void SendStars(int slot)
        {
            if (_tray.Locks.Count == 0) return;
            var stars = new List<(RectTransform Star, Vector3 To)>();
            Vector3 from = _flyLayer.InverseTransformPoint(_boxes[slot].Mouth.position);
            foreach (var one in _tray.Locks)
                stars.Add((TrayLock.NewImage("Star", _flyLayer, BoosterArt.Star, 52f, Vector2.zero).rectTransform,
                    _flyLayer.InverseTransformPoint(one.Badge.position)));
            StartCoroutine(FlyStars(stars, from, _builds));
        }

        private IEnumerator FlyStars(List<(RectTransform Star, Vector3 To)> stars, Vector3 from, int build)
        {
            for (float t = 0f; t < 1f && build == _builds; t += Time.deltaTime / StarSeconds)
            {
                foreach (var (star, to) in stars)
                {
                    star.localPosition = Vector3.Lerp(from, to, t * t * (3f - 2f * t)) + new Vector3(0f, 40f * Mathf.Sin(t * Mathf.PI), 0f);
                    star.localEulerAngles = new Vector3(0f, 0f, -200f * t);
                }

                yield return null;
            }

            if (build != _builds) yield break;   // another level: its stars went with the room
            foreach (var (star, _) in stars) Destroy(star.gameObject);
            _tray.CountDown();
        }

        /// <summary>The next locked tray place to open, for its tooltip and the guide's spotlight.</summary>
        public Rect LockRect() => WorldRect((RectTransform)_tray.Locks[0].transform);
        /// <summary>The tooltip under the locked place that waits for <paramref name="left"/> boxes.</summary>
        public void ShowLockTip(int left, string text)
        {
            foreach (var one in _tray.Locks)
                if (one.Left == left) { ShowTip(text, (RectTransform)one.transform, true, false); return; }
        }

        // an item still in the room moves to the layer above boxes and tray; one from the tray is there already
        private RoomItemView Take(int item)
        {
            var view = _room.Item(item);
            view.SetFlightEffects(_itemEffects);
            if (view.transform.parent != _flyLayer) view.Detach(_flyLayer);
            return view;
        }

        // ── pointers ────────────────────────────────────────────────────────────

        /// <summary>Show a cabinet as the rules have it; <paramref name="top"/> is the item standing in it, -1 for none.</summary>
        public void SetDrawer(int drawer, bool open, bool empty, int top, string count, bool animate) =>
            _room.Drawer(drawer).Set(open, empty, top < 0 ? null : _room.Item(top), count, animate);

        public void CutRibbon(int pair, bool animate) { if (animate) _room.Ribbon(pair).Cut(); else _room.Ribbon(pair).Hide(); }
        public void WobbleRibbon(int pair) => _room.Ribbon(pair).Wobble();

        /// <summary>Two items as one rectangle in world space.</summary>
        public Rect ItemsRect(int a, int b)
        {
            Rect one = ItemRect(a), two = ItemRect(b);
            return Rect.MinMaxRect(Mathf.Min(one.xMin, two.xMin), Mathf.Min(one.yMin, two.yMin), Mathf.Max(one.xMax, two.xMax), Mathf.Max(one.yMax, two.yMax));
        }

        public void BumpDrawer(int drawer) => _room.Drawer(drawer).Bump();
        public Rect DrawerRect(int drawer) => WorldRect(_room.Drawer(drawer).Rect);

        public void ShakeItem(int item) => _room.Item(item).Shake();
        public void FlashItems(IEnumerable<int> items) { foreach (int item in items) _room.Item(item).Flash(); }
        public void SetItemAvailable(int item, bool available) => _room.Item(item).SetAvailable(available);

        public void SetHeld(int item, bool held) => _room.Item(item).SetHeld(held);
        public void SetGuided(int item, bool guided) => _room.Item(item).SetGuided(guided);
        /// <summary>The tutorial: the room dims but for a circle around <paramref name="items"/>, and pans to it.</summary>
        public void ShowGuideArea(IReadOnlyList<int> items) => _room.ShowGuideArea(items);
        public void HideGuideArea() => _room.HideGuideArea();
        /// <summary>The Hint's or the tutorial's circle on screen, in world space.</summary>
        public Rect AreaRect => WorldRect(_room.AreaRing);
        public void ScrollTo(int item) => _room.ScrollTo(item);
        public bool IsScrolling => _room.IsScrolling;
        public bool IsInView(int item) => _room.IsInView(item);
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
        public Rect BoxRect(int slot) => WorldRect(_boxes[slot].Body);
        public Rect ItemRect(int item) => WorldRect(_room.Item(item).Rect);

        private static Rect WorldRect(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Vector2 min = corners[0], max = corners[0];
            foreach (var corner in corners) { min = Vector2.Min(min, corner); max = Vector2.Max(max, corner); }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        public void ShowToast(string text) => ShowToast(text, false, ToastSeconds);

        /// <summary>The same toast at the top of the room, right under the tray, for longer.</summary>
        public void ShowTopToast(string text) => ShowToast(text, true, TopToastSeconds);

        private void ShowToast(string text, bool top, float seconds)
        {
            if (_toastRoutine != null) StopCoroutine(_toastRoutine);
            if (top && _tipItem >= 0) HideTooltip();   // both stand right under the tray: the newer one shows
            _toastOnTop = top;
            PlaceToast();
            _toastText.text = text;
            _toastRoutine = StartCoroutine(Toast(seconds));
        }

        // just above the booster bar, or just under the tray: the room area's edges
        private void PlaceToast()
        {
            var toast = (RectTransform)_toast.transform;
            toast.sizeDelta = new Vector2(_toastOnTop ? TopToastWidth : _toastSize.x, _toastSize.y);
            float away = toast.rect.height / 2f + 12f, edge = _toastOnTop ? 1f : 0f;
            toast.anchorMin = new Vector2(toast.anchorMin.x, edge);
            toast.anchorMax = new Vector2(toast.anchorMax.x, edge);
            toast.anchoredPosition = new Vector2(toast.anchoredPosition.x, _toastOnTop ? _roomArea.offsetMax.y - away : _roomArea.offsetMin.y + away);
        }

        private IEnumerator Toast(float seconds)
        {
            _toast.SetActive(true);
            yield return new WaitForSeconds(seconds);
            _toast.SetActive(false);
        }

        // ── tooltips and score pops (designer GDD 1.2) ─────────────────────────

        /// <summary>A small label naming a type, over a room item (<paramref name="stay"/>: until <see cref="HideTooltip"/>).</summary>
        public void ShowItemTip(int item, string text, bool stay) => ShowTip(text, _room.Item(item).Rect, false, stay);

        /// <summary>The same label under the tray, below a waiting item: over it the label would hide the boxes.</summary>
        public void ShowTrayTip(int item, string text)
        {
            if (_toastOnTop) _toast.SetActive(false);
            ShowTip(text, _room.Item(item).Rect, true, false, (RectTransform)_tray.transform);
            _tipItem = item;
        }

        // the named item leaves the tray: its label goes too
        private void HideTrayTip(int item)
        {
            if (_tipItem == item) HideTooltip();
        }

        /// <summary>The same label under a box.</summary>
        public void ShowBoxTip(int slot, string text) => ShowTip(text, _boxes[slot].Body, true, false);

        public void HideTooltip()
        {
            if (_tipRoutine != null) StopCoroutine(_tipRoutine);
            _tipRoutine = null;
            _tipStays = false;
            _tipItem = -1;
            if (_tip != null) _tip.gameObject.SetActive(false);
        }

        // frame: what the label stands clear of, when that is larger than the target it points at
        private void ShowTip(string text, RectTransform target, bool below, bool stay, RectTransform frame = null)
        {
            if (_tip == null) MakeTip();
            HideTooltip();
            _tipStays = stay;
            _tipText.text = text;
            // wider for a long name, never narrower than the toast it copies
            float need = _tipText.GetPreferredValues(text, float.PositiveInfinity, float.PositiveInfinity).x;
            float grow = Mathf.Clamp(need - _tipTextWidth, 0f, _tipTextWidth);
            _tip.sizeDelta = new Vector2(_toastSize.x + grow, _toastSize.y);
            _tip.pivot = new Vector2(0.5f, below ? 1f : 0f);
            _tip.gameObject.SetActive(true);
            _tip.SetAsLastSibling();

            // the target's top (or bottom) middle, in the fly layer; kept inside the board
            var corners = new Vector3[4];
            target.GetWorldCorners(corners);
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
            foreach (var corner in corners)
            {
                Vector2 local = _flyLayer.InverseTransformPoint(corner);
                min = Vector2.Min(min, local);
                max = Vector2.Max(max, local);
            }

            if (frame != null)
            {
                frame.GetWorldCorners(corners);
                min.y = _flyLayer.InverseTransformPoint(corners[0]).y;
                max.y = _flyLayer.InverseTransformPoint(corners[1]).y;
            }

            float half = _tip.sizeDelta.x * TipScale / 2f, edge = 8f;
            var area = _flyLayer.rect;
            float x = Mathf.Clamp((min.x + max.x) / 2f, area.xMin + half + edge, Mathf.Max(area.xMin + half + edge, area.xMax - half - edge));
            _tip.localPosition = new Vector3(x, below ? min.y - TipGap : max.y + TipGap, 0f);
            if (!stay) _tipRoutine = StartCoroutine(HideTipLater());
        }

        private IEnumerator HideTipLater()
        {
            yield return new WaitForSeconds(TipSeconds);
            _tipRoutine = null;
            _tipItem = -1;
            _tip.gameObject.SetActive(false);
        }

        // the tooltip is the toast's art at a smaller size: one look for both, taken from the prefab
        private void MakeTip()
        {
            _tip = (RectTransform)Instantiate(_toast, _flyLayer, false).transform;
            _tip.name = "Tooltip";
            _tip.anchorMin = _tip.anchorMax = new Vector2(0.5f, 0.5f);
            _tip.localScale = Vector3.one * TipScale;
            foreach (var graphic in _tip.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            _tipText = _tip.GetComponentInChildren<TextMeshProUGUI>(true);
            _tipText.enableWordWrapping = false;
            _tipTextWidth = Mathf.Max(1f, _toastSize.x + _toastText.rectTransform.sizeDelta.x);
        }

        // a word that rises from a box and fades; <paramref name="drop"/> × its height moves where it starts
        private void Pop(RectTransform from, string text, float size, Color colour, float drop)
        {
            var pop = _pops.Count > 0 ? _pops.Pop() : MakePop();
            pop.text = text;
            pop.fontSize = size;
            pop.color = colour;
            Vector3 at = _flyLayer.InverseTransformPoint(from.position);
            at.y += drop * from.rect.height * from.lossyScale.y / Mathf.Max(0.0001f, _flyLayer.lossyScale.y);
            pop.rectTransform.localPosition = at;
            pop.gameObject.SetActive(true);
            pop.rectTransform.SetAsLastSibling();
            StartCoroutine(Rise(pop, at));
        }

        private TextMeshProUGUI MakePop()
        {
            var pop = new GameObject("ScorePop", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            pop.rectTransform.SetParent(_flyLayer, false);
            pop.rectTransform.sizeDelta = new Vector2(420f, 90f);
            pop.font = _boosterAndScoreFont != null ? _boosterAndScoreFont : _toastText.font;
            pop.fontSharedMaterial = _boosterAndScoreMaterial != null ? _boosterAndScoreMaterial : _toastText.fontSharedMaterial;
            pop.alignment = TextAlignmentOptions.Center;
            pop.enableWordWrapping = false;
            pop.raycastTarget = false;
            return pop;
        }

        private IEnumerator Rise(TextMeshProUGUI pop, Vector3 from)
        {
            int build = _builds;
            for (float t = 0f; t < PopSeconds; t += Time.deltaTime)
            {
                float k = t / PopSeconds;
                pop.rectTransform.localPosition = from + new Vector3(0f, PopRise * (1f - (1f - k) * (1f - k)), 0f);
                pop.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(k * 4f));
                pop.alpha = k < 0.6f ? 1f : 1f - (k - 0.6f) / 0.4f;
                yield return null;
                if (build != _builds) yield break;   // another level: the pop went with the room
            }

            pop.gameObject.SetActive(false);
            _pops.Push(pop);
        }

        /// <summary>Stars twinkle all over the room, under the boxes and the boosters, for <paramref name="seconds"/>.</summary>
        public void Sparkle(float seconds)
        {
            if (_sparkles == null) _sparkles = RoomSparkles.Create((RectTransform)_roomArea.parent, _roomArea.GetSiblingIndex() + 1);
            _sparkles.Play(seconds);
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
