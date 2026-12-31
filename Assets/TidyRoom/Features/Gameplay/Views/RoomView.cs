using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.Views
{
    /// <summary>The messy room: wider than the screen, dragged sideways. It shrinks to the height left between the tray and
    /// the bottom banner, and never grows past <see cref="MaxScale"/>. Where the level allows it (<see cref="RoomVisual.MaxZoom"/>)
    /// two fingers pinch it larger, up to that multiple of its fitted size, and back down to it, never smaller; a zoomed room
    /// drags both ways. The mouse wheel does the same in the Editor. Pointers arrive through the EventSystem only.</summary>
    public sealed class RoomView : MonoBehaviour, IDragHandler, IBeginDragHandler, IEndDragHandler, IPointerDownHandler, IPointerUpHandler, IScrollHandler
    {
        private const float WheelStep = 1.15f;     // one wheel notch zooms by this much
        private const float MaxScale = 2f / 3f;    // a level file's room units → canvas units (it counts 1080 to the screen's width)
        private const float Margin = 12f;          // air above and below the room
        private const float ItemMargin = 86f;      // an item this close to the screen's side is scrolled in before it is pointed at
        private const float SpanSlop = 2f;         // room units a picture may fall short of the safe area's side and still span it
        private const float HoldSeconds = 0.42f;   // designer GDD 1.2: a finger resting this long on an item holds it

        [SerializeField] private RectTransform _viewport;   // the part of the screen the room may use
        [SerializeField] private RectTransform _content;
        [SerializeField] private RectTransform _itemLayer;
        [SerializeField] private RoomBackdropView _backdrop;
        [SerializeField] private RoomItemView _itemTemplate;
        [SerializeField] private RectTransform _hintRing;
        [SerializeField] private RectTransform _hintHand;
        [SerializeField, Range(0.05f, 0.4f)] private float _hintHandSize = 0.15f;

        private RoomItemView[] _items = Array.Empty<RoomItemView>();
        private DrawerView[] _drawers = Array.Empty<DrawerView>();
        private RibbonView[] _ribbons = Array.Empty<RibbonView>();
        private Image[] _painted = Array.Empty<Image>();
        private readonly List<GameObject> _extras = new List<GameObject>();
        private RoomItemView _hinted;
        private const float AreaFade = 0.4f, AreaMinRadius = 150f, AreaPulse = 0.8f;   // GDD 3.4: dim over 0.4 s, ring 1 ↔ 1.07 every 0.8 s
        private Image _dim, _areaRing;
        private readonly Image[] _dimEdges = new Image[4];   // plain dark sheets around the hole, out past the room's edges
        private Vector2 _areaCenter;
        private float _areaRadius, _areaFrom;
        private bool _areaOn, _areaGuides;   // the circle is up; it is the tutorial's, not the Hint booster's
        public bool AreaShown => _areaOn && !_areaGuides;
        /// <summary>The circle's ring: what a text next to it keeps clear of.</summary>
        public RectTransform AreaRing => _areaRing.rectTransform;
        private Vector2 _size;
        private float _scale = 1f;
        private Vector2 _scroll, _scrollTarget, _low, _high;
        private Rect _safe;
        private float _safeOver;                      // how far the safe area's top rises past _safe, behind the tray; room units
        private bool _placed;                         // a painted room was put where the board puts it since it was built
        private bool _safeShown;                      // tester menu: the safe area is outlined over the room
        private RectTransform _safeFrame;             // that outline: four bars, drawn in room units so it zooms with the room
        private static readonly Color SafeColour = new Color(1f, 0.82f, 0.1f, 0.95f);   // the art board's yellow frame
        private const float SafeLine = 4f;            // the outline's thickness on screen, canvas units
        private float _zoom = 1f, _maxZoom = 1f;
        private readonly Dictionary<int, Vector2> _fingers = new Dictionary<int, Vector2>();   // pointer id → screen position
        private RoomItemView _pressed;                // the item under the only finger down, until it moves or lifts
        private int _pressPointer;
        private float _pressAt;
        private bool _holding, _swallowTap;           // a hold is not a tap: the click that ends it is dropped

        /// <summary>The room's scale on the canvas: fitted × zoom.</summary>
        private float Shown => _scale * _zoom;

        public event Action Dragged;
        /// <summary>A finger rested on an item for <see cref="HoldSeconds"/> without moving; <see cref="HoldEnded"/> when it lifts.</summary>
        public event Action<int> ItemHeld;
        public event Action HoldEnded;
        public event Action<int> DrawerTapped;

        /// <summary>The guide points at a place on screen, so the room must not move under it.</summary>
        public bool DragLocked { get; set; }

        public RoomItemView Item(int id) => _items[id];
        public DrawerView Drawer(int id) => _drawers[id];
        public RibbonView Ribbon(int pair) => _ribbons[pair];

        public void Build(in RoomVisual room, Action<int> itemTapped)
        {
            HideHint();
            foreach (var item in _items) if (item != null) Destroy(item.gameObject);
            foreach (var part in _extras) if (part != null) Destroy(part);
            _extras.Clear();
            _size = new Vector2(room.Width, room.Height);
            _content.sizeDelta = _size;
            Paint(room);
            var itemMaterial = room.Backdrop != null && room.Backdrop.Length > 0 ? room.Backdrop[0].ItemMaterial : null;
            _items = new RoomItemView[room.Items.Length];
            var drawers = room.Drawers ?? Array.Empty<DrawerVisual>();
            _drawers = new DrawerView[drawers.Length];
            var pairs = room.Pairs ?? Array.Empty<(int A, int B)>();
            _ribbons = new RibbonView[pairs.Length];
            for (int i = 0; i < _items.Length; i++)
            {
                int drawer = Array.FindIndex(drawers, d => i >= d.First && i < d.First + d.Count);
                if (drawer >= 0 && i == drawers[drawer].First)
                {
                    _drawers[drawer] = DrawerView.Create(drawer, drawers[drawer], _itemLayer, id => DrawerTapped?.Invoke(id));
                    _extras.Add(_drawers[drawer].gameObject);
                }

                _items[i] = Instantiate(_itemTemplate, _itemLayer, false);
                if (itemMaterial != null) _items[i].SetArtMaterial(itemMaterial);
                _items[i].Bind(i, room.Items[i], id =>
                {
                    if (_swallowTap) { _swallowTap = false; return; }
                    itemTapped(id);
                });
                int pair = Array.FindIndex(pairs, p => Mathf.Max(p.A, p.B) == i);   // over both items, under what lies on them
                if (pair >= 0)
                {
                    _ribbons[pair] = RibbonView.Create(_items[pairs[pair].A], _items[pairs[pair].B], _itemLayer);
                    _extras.Add(_ribbons[pair].gameObject);
                }

                if (drawer < 0) continue;
                _items[i].gameObject.SetActive(false);   // inside until the drawer shows it
                if (i < drawers[drawer].First + drawers[drawer].Count - 1) continue;
                _drawers[drawer].AddFront(_itemLayer, _itemTemplate.Label.font, _itemTemplate.Label.fontSharedMaterial);
                _extras.Add(_itemLayer.GetChild(_itemLayer.childCount - 1).gameObject);
            }

            _maxZoom = Mathf.Max(1f, room.MaxZoom);
            _safe = room.Safe.width > 0f && room.Safe.height > 0f ? room.Safe : default;
            _safeOver = _painted.Length > 0 && _safe.width > 0f ? Mathf.Max(0f, room.SafeOver) : 0f;
            _zoom = 1f;
            _fingers.Clear();
            _scroll = _scrollTarget = Vector2.zero;
            _placed = false;
            Fit();
            DrawSafeArea();
        }

        /// <summary>The level's painted backdrop, right above the stand-in and under the items, or the stand-in alone when it
        /// has none.</summary>
        private void Paint(in RoomVisual room)
        {
            foreach (var image in _painted) if (image != null) Destroy(image.gameObject);
            var layers = room.Backdrop ?? Array.Empty<RoomBackdropLayer>();
            if (layers.Length == 0) _backdrop.Draw(room.Width, room.Height, room.Hue);
            else _backdrop.Clear();

            _painted = new Image[layers.Length];
            int first = _backdrop.transform.GetSiblingIndex() + 1;
            for (int i = 0; i < layers.Length; i++)
            {
                var layer = layers[i];
                var go = new GameObject($"Painted{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)) { layer = gameObject.layer };
                var rect = (RectTransform)go.transform;
                rect.SetParent(_content, false);
                rect.SetSiblingIndex(first + i);
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(layer.Width, layer.Height);
                rect.anchoredPosition = new Vector2(layer.X, layer.Y);
                rect.localEulerAngles = new Vector3(0f, 0f, layer.Angle);
                rect.localScale = new Vector3(layer.Flip ? -1f : 1f, 1f, 1f);
                var image = go.GetComponent<Image>();
                image.sprite = layer.Sprite;
                if (layer.BackdropMaterial != null) image.material = layer.BackdropMaterial;
                image.raycastTarget = false;
                _painted[i] = image;
            }
        }

        /// <summary>The free height changed (a banner came or went, another screen): size and place the room again.</summary>
        public void Fit()
        {
            if (_size.y <= 0f) return;
            var free = _viewport.rect;
            // a painted room is fitted by its safe area (the art board's yellow frame; the whole room when the level set none):
            // the safe area's height fills the free height, from the tray down to the booster bar, and its centre sits in the
            // middle of it; the stand-in room shrinks to fit the free height and never grows past MaxScale
            var safe = SafeOrRoom;
            _scale = _painted.Length > 0 ? Mathf.Max(0.01f, free.height / safe.height) : Mathf.Clamp((free.height - 2f * Margin) / _size.y, 0.1f, MaxScale);
            if (_painted.Length > 0 && !_placed)
            {
                _scrollTarget = -safe.center * Shown;
                _scroll = _scrollTarget;
                _placed = true;
            }
            ApplyZoom();
        }

        /// <summary>Scale the content to <see cref="Shown"/> and keep the scroll inside the room's edges.</summary>
        private void ApplyZoom()
        {
            var free = _viewport.rect;
            _content.localScale = Vector3.one * Shown;
            DrawSafeArea();
            if (_painted.Length > 0)
            {
                // a painted room pans inside its safe area: the free area's centre (room units) stays within |safe - free| / 2
                // of the safe area's centre, so a safe area bigger than the free area always covers it (the pan stops when their
                // edges meet) and a smaller one stays inside it; zoomed, it also pans into the picture above and below (RoomBeyond)
                var safe = SafeOrRoom;
                for (int axis = 0; axis < 2; axis++)
                {
                    float slack = Mathf.Abs(safe.size[axis] / 2f - free.size[axis] / 2f / Shown), centre = safe.center[axis];
                    _low[axis] = -(centre + slack) * Shown;
                    _high[axis] = -(centre - slack) * Shown;
                }
                _low.y -= RoomBeyond(safe, 1f);
                _high.y += RoomBeyond(safe, -1f);
                _scrollTarget = Clamp(_scrollTarget);
                SetScroll(_scrollTarget);
                return;
            }
            var limit = new Vector2(Mathf.Max(0f, (_size.x * Shown - free.width) / 2f), Mathf.Max(0f, (_size.y * Shown - free.height + 2f * Margin) / 2f));
            _low = -limit;
            _high = limit;
            if (_safe.width > 0f)
            {
                // the safe area (the art board's yellow frame): bigger than the view, it must cover it (the pan stops when its
                // edge meets the screen's); smaller, it must stay inside it. Both: the view's centre within |safe - view| / 2 of
                // the safe area's centre. The room's own edges still win.
                var half = new Vector2(free.width / 2f, free.height / 2f - Margin) / Shown;
                for (int axis = 0; axis < 2; axis++)
                {
                    float centre = _safe.center[axis], slack = Mathf.Abs(_safe.size[axis] / 2f - half[axis]);
                    float low = Mathf.Max(_low[axis], -(centre + slack) * Shown), high = Mathf.Min(_high[axis], -(centre - slack) * Shown);
                    if (low > high) low = high = Mathf.Clamp(-centre * Shown, _low[axis], _high[axis]);
                    _low[axis] = low;
                    _high[axis] = high;
                }
            }
            _scrollTarget = Clamp(_scrollTarget);
            SetScroll(_scrollTarget);
        }

        /// <summary>How much further than the safe area a zoomed painted room may be looked at, canvas units: up
        /// (<paramref name="side"/> 1) into the picture the boxes and the tray cover at the fitted size, or down (-1) into the
        /// one behind the boosters. The picture's edge never comes further in than it is at the fitted size, nor inside the
        /// screen's edge, so nothing empty shows there; the allowance shrinks to 0 on the way back to the fitted size, so the
        /// room does not jump there. The part of the safe area that rises behind the tray (<see cref="_safeOver"/>) may be pulled
        /// down below it at any zoom, as far as the picture still covers the screen.</summary>
        private float RoomBeyond(Rect safe, float side)
        {
            float over = side > 0f ? _safeOver : 0f;
            if (_zoom <= 1f && over <= 0f) return 0f;
            float safeEdge = side * safe.center.y + safe.height / 2f;   // distances outward: up for 1, down for -1
            float edge = safeEdge;   // the furthest edge of a picture that spans the safe area's width
            foreach (var image in _painted)
            {
                if (image == null) continue;   // the room is being torn down
                var rect = image.rectTransform;
                Vector2 at = rect.anchoredPosition, half = rect.sizeDelta / 2f;
                if (Mathf.Abs(Mathf.DeltaAngle(rect.localEulerAngles.z, 0f)) > 0.01f) continue;
                if (at.x - half.x > safe.xMin + SpanSlop || at.x + half.x < safe.xMax - SpanSlop) continue;
                edge = Mathf.Max(edge, side * at.y + half.y);
            }

            var canvas = _viewport.GetComponentInParent<Canvas>();
            if (canvas == null) return 0f;
            var screen = (RectTransform)canvas.rootCanvas.transform;
            float screenY = side > 0f ? screen.rect.yMax : screen.rect.yMin;
            float screenEdge = side * _viewport.InverseTransformPoint(screen.TransformPoint(new Vector3(0f, screenY, 0f))).y;
            float freeEdge = side * _viewport.rect.center.y + _viewport.rect.height / 2f;
            float beyond = edge - safeEdge, covered = Mathf.Max(screenEdge - freeEdge, beyond * _scale);
            float zoomed = _zoom > 1f ? beyond * Shown - covered : 0f, raised = Mathf.Min(over * Shown, beyond * Shown - (screenEdge - freeEdge));
            return Mathf.Max(0f, Mathf.Max(zoomed, raised));
        }

        private Vector2 Clamp(Vector2 p) => new Vector2(Mathf.Clamp(p.x, _low.x, _high.x), Mathf.Clamp(p.y, _low.y, _high.y));

        /// <summary>Zoom to <paramref name="zoom"/> (kept within 1 and the level's maximum) keeping the room point under
        /// <paramref name="at"/> (the viewport's local position) where it is.</summary>
        private void ZoomAround(float zoom, Vector2 at)
        {
            zoom = Mathf.Clamp(zoom, 1f, _maxZoom);
            if (Mathf.Approximately(zoom, _zoom)) return;
            var at0 = at - _viewport.rect.center;
            var inRoom = (at0 - _scroll) / Shown;
            _zoom = zoom;
            _scrollTarget = at0 - inRoom * Shown;
            _scroll = _scrollTarget;
            ApplyZoom();
        }

        private Vector2 Local(Vector2 screen, Camera camera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewport, screen, camera, out var local);
            return local;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _fingers[eventData.pointerId] = eventData.position;
            _swallowTap = false;
            EndHold();   // a second finger is a pinch, not a hold
            var under = eventData.pointerCurrentRaycast.gameObject;
            _pressed = _fingers.Count == 1 && under != null ? under.GetComponentInParent<RoomItemView>() : null;
            _pressPointer = eventData.pointerId;
            _pressAt = Time.unscaledTime;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _fingers.Remove(eventData.pointerId);
            if (eventData.pointerId != _pressPointer) return;
            _swallowTap = _holding;   // the click comes right after this
            EndHold();
        }

        public void OnEndDrag(PointerEventData eventData) => _fingers.Remove(eventData.pointerId);

        private void EndHold()
        {
            bool held = _holding;
            _holding = false;
            _pressed = null;
            if (held) HoldEnded?.Invoke();
        }

        public void OnScroll(PointerEventData eventData)
        {
            if (DragLocked || _maxZoom <= 1f || Mathf.Approximately(eventData.scrollDelta.y, 0f)) return;
            ZoomAround(_zoom * Mathf.Pow(WheelStep, Mathf.Sign(eventData.scrollDelta.y)), Local(eventData.position, eventData.enterEventCamera));
        }

        /// <summary>Zoom by <paramref name="factor"/> around the middle of the view (within 1 and the level's maximum). For
        /// tools that have no wheel or second finger, such as the Editor's Device Simulator.</summary>
        public void ZoomBy(float factor)
        {
            if (DragLocked || _maxZoom <= 1f || factor <= 0f) return;
            ZoomAround(_zoom * factor, _viewport.rect.center);
        }

        private void OnRectTransformDimensionsChange() => Fit();

        /// <summary>Tester menu: outline the level's safe area (the art board's yellow frame; the whole room when the level
        /// set none) over the room, so it can be checked against the screen.</summary>
        public void ShowSafeArea(bool on)
        {
            _safeShown = on;
            DrawSafeArea();
        }

        /// <summary>The level's safe area, room units; the whole room when it set none.</summary>
        private Rect SafeOrRoom => _safe.width > 0f ? _safe : new Rect(-_size.x / 2f, -_size.y / 2f, _size.x, _size.y);

        private void DrawSafeArea()
        {
            if (_safeFrame == null)
            {
                if (!_safeShown) return;
                _safeFrame = new GameObject("SafeArea", typeof(RectTransform)).GetComponent<RectTransform>();
                _safeFrame.SetParent(_content, false);
                for (int i = 0; i < 4; i++)
                {
                    var bar = new GameObject("Edge", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                    bar.rectTransform.SetParent(_safeFrame, false);
                    bar.color = SafeColour;
                    bar.raycastTarget = false;
                }
            }

            _safeFrame.gameObject.SetActive(_safeShown && _size.x > 0f);
            if (!_safeFrame.gameObject.activeSelf) return;
            _safeFrame.SetAsLastSibling();
            var safe = SafeOrRoom;
            safe.yMax += _safeOver;
            _safeFrame.anchorMin = _safeFrame.anchorMax = _safeFrame.pivot = new Vector2(0.5f, 0.5f);
            _safeFrame.anchoredPosition = safe.center;
            _safeFrame.sizeDelta = safe.size;
            float line = SafeLine / Mathf.Max(0.01f, Shown);
            for (int i = 0; i < 4; i++)
            {
                var bar = (RectTransform)_safeFrame.GetChild(i);
                bool across = i < 2;   // 0 top, 1 bottom, 2 left, 3 right
                bar.anchorMin = across ? new Vector2(0f, i == 0 ? 1f : 0f) : new Vector2(i == 2 ? 0f : 1f, 0f);
                bar.anchorMax = across ? new Vector2(1f, i == 0 ? 1f : 0f) : new Vector2(i == 2 ? 0f : 1f, 1f);
                bar.pivot = across ? new Vector2(0.5f, i == 0 ? 1f : 0f) : new Vector2(i == 2 ? 0f : 1f, 0.5f);
                bar.anchoredPosition = Vector2.zero;
                bar.sizeDelta = across ? new Vector2(0f, line) : new Vector2(line, 0f);
            }
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            EndHold();   // a finger that moves looks around the room
            if (!DragLocked) Dragged?.Invoke();
        }

        public void OnDrag(PointerEventData eventData)
        {
            var camera = eventData.pressEventCamera;
            var id = eventData.pointerId;
            int other = 0;
            bool pinch = false;
            foreach (var key in _fingers.Keys) if (key != id) { other = key; pinch = true; break; }
            if (DragLocked) { _fingers[id] = eventData.position; return; }

            if (pinch && _maxZoom > 1f)
            {
                // two fingers: the room follows their midpoint and grows with their spread
                var mine = _fingers.TryGetValue(id, out var was) ? was : eventData.position - eventData.delta;
                var theirs = _fingers[other];
                float before = Vector2.Distance(Local(mine, camera), Local(theirs, camera));
                float after = Vector2.Distance(Local(eventData.position, camera), Local(theirs, camera));
                _fingers[id] = eventData.position;
                var midBefore = (Local(mine, camera) + Local(theirs, camera)) / 2f;
                var midAfter = (Local(eventData.position, camera) + Local(theirs, camera)) / 2f;
                _scrollTarget = Clamp(_scrollTarget + midAfter - midBefore);
                SetScroll(_scrollTarget);
                if (before > 1f) ZoomAround(_zoom * after / before, midAfter);
                return;
            }

            _fingers[id] = eventData.position;
            var move = Local(eventData.position, camera) - Local(eventData.position - eventData.delta, camera);
            if (_zoom <= 1f) move.y = 0f;   // at the fitted size the room only slides sideways, as before
            _scrollTarget = Clamp(_scrollTarget + move);
            SetScroll(_scrollTarget);
        }

        /// <summary>Glide until the item is inside the screen, if it is not already.</summary>
        public void ScrollTo(int id)
        {
            var at = _items[id].Rect.anchoredPosition * Shown;
            var half = _viewport.rect.size / 2f - new Vector2(ItemMargin, ItemMargin);
            if (Mathf.Abs(at.x + _scrollTarget.x) > half.x || Mathf.Abs(at.y + _scrollTarget.y) > Mathf.Max(0f, half.y))
                _scrollTarget = Clamp(-at);
        }

        public bool IsScrolling => (_scroll - _scrollTarget).sqrMagnitude > 0.25f;

        /// <summary>The item's centre is on the part of the room the screen shows now.</summary>
        public bool IsInView(int id) => _viewport.rect.Contains(_items[id].Rect.anchoredPosition * Shown + _scroll + _viewport.rect.center);

        /// <summary>A ring and the pointing hand on an item (GDD §3 Hints).</summary>
        public void ShowHint(int id)
        {
            _hinted = _items[id];
            ScrollTo(id);
            _hintRing.gameObject.SetActive(true);
            PlaceHint();
        }

        public void HideHint()
        {
            _hinted = null;
            _areaOn = _areaGuides = false;
            _hintRing.gameObject.SetActive(false);
            _hintHand.gameObject.SetActive(false);
            if (_dim != null) _dim.gameObject.SetActive(false);
            if (_areaRing != null) _areaRing.gameObject.SetActive(false);
        }

        /// <summary>The Hint booster (GDD 1.5): the room dims but for a circle; the item is inside it, up to 40% of the radius away
        /// from its centre, so the player still has to find it. A ring pulses on the circle's edge; the room pans to it.</summary>
        public void ShowArea(int id)
        {
            var item = _items[id];
            float radius = Mathf.Max(AreaMinRadius, item.Size * 1.3f);
            float angle = id * 2.39996f, away = 0.4f * radius * Mathf.Repeat(id * 0.618034f, 1f);   // fixed per item, no dice
            ShowCircle(item.Rect.anchoredPosition + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * away, radius);
        }

        /// <summary>The tutorial's circle: the Hint's look, centred on the items it points at.</summary>
        public void ShowGuideArea(IReadOnlyList<int> ids)
        {
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
            foreach (int id in ids)
            {
                Vector2 at = _items[id].Rect.anchoredPosition, half = Vector2.one * (_items[id].Size / 2f);
                min = Vector2.Min(min, at - half);
                max = Vector2.Max(max, at + half);
            }

            ShowCircle((min + max) / 2f, Mathf.Max(AreaMinRadius, Mathf.Max(max.x - min.x, max.y - min.y) * 0.75f));
            _areaGuides = true;
        }

        public void HideGuideArea()
        {
            if (_areaGuides) HideHint();
        }

        private void ShowCircle(Vector2 center, float radius)
        {
            HideHint();
            _areaCenter = center;
            _areaRadius = radius;
            _areaFrom = Time.unscaledTime;
            _areaOn = true;

            // the hole is drawn smooth at a fixed share of its sprite; four plain sheets carry the dark out past the room
            float side = _areaRadius * 2f / BoosterArt.DimHoleShare, reach = 2f * Mathf.Max(_size.x, _size.y) + side;
            if (_dim == null)
            {
                _dim = NewImage("HintDim", _hintRing.parent, BoosterArt.DimHole);
                for (int i = 0; i < 4; i++) _dimEdges[i] = NewImage("Edge", _dim.transform, null);
                _areaRing = NewImage("HintArea", _hintRing.parent, BoosterArt.AreaRing);
            }
            var rect = _dim.rectTransform;
            rect.sizeDelta = new Vector2(side, side);
            rect.anchoredPosition = _areaCenter;
            float h = side / 2f;
            PlaceEdge(0, new Vector2(0f, h + reach / 2f), new Vector2(side + 2f * reach, reach));    // above
            PlaceEdge(1, new Vector2(0f, -h - reach / 2f), new Vector2(side + 2f * reach, reach));   // below
            PlaceEdge(2, new Vector2(-h - reach / 2f, 0f), new Vector2(reach, side));                // left
            PlaceEdge(3, new Vector2(h + reach / 2f, 0f), new Vector2(reach, side));                 // right
            _areaRing.rectTransform.sizeDelta = Vector2.one * (2f * _areaRadius / BoosterArt.AreaRingShare);
            rect.SetAsLastSibling();                  // the dim over every item, the ring over the dim
            _areaRing.rectTransform.SetAsLastSibling();
            _dim.gameObject.SetActive(true);
            _areaRing.gameObject.SetActive(true);
            PlaceArea();

            var at = _areaCenter * Shown;
            var half = _viewport.rect.size / 2f - new Vector2(_areaRadius, _areaRadius) * Shown;
            if (Mathf.Abs(at.x + _scrollTarget.x) > Mathf.Max(0f, half.x) || Mathf.Abs(at.y + _scrollTarget.y) > Mathf.Max(0f, half.y))
                _scrollTarget = Clamp(-at);
        }

        private Image NewImage(string name, Transform parent, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)) { layer = gameObject.layer };
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            var rect = image.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            return image;
        }

        private void PlaceEdge(int index, Vector2 at, Vector2 size)
        {
            var rect = _dimEdges[index].rectTransform;
            rect.anchoredPosition = at;
            rect.sizeDelta = size;
        }

        /// <summary>The item lies inside the Hint's circle.</summary>
        public bool InArea(int id) => AreaShown && Vector2.Distance(_items[id].Rect.anchoredPosition, _areaCenter) <= _areaRadius;

        private void PlaceArea()
        {
            float t = Time.unscaledTime - _areaFrom;
            var dim = DesignTokens.HintDim;
            dim.a *= Mathf.Clamp01(t / AreaFade);
            _dim.color = dim;
            foreach (var edge in _dimEdges) edge.color = dim;
            float pulse = 1f + 0.07f * (0.5f - 0.5f * Mathf.Cos(t * 2f * Mathf.PI / AreaPulse));
            var ring = _areaRing.rectTransform;
            ring.anchoredPosition = _areaCenter;
            ring.localScale = Vector3.one * pulse;
        }

        private void Update()
        {
            if (_pressed != null && !_holding && Time.unscaledTime - _pressAt >= HoldSeconds && _pressed.isActiveAndEnabled)
            {
                _holding = true;
                ItemHeld?.Invoke(_pressed.Id);
            }

            if (IsScrolling) SetScroll(Vector2.Lerp(_scroll, _scrollTarget, 1f - Mathf.Exp(-10f * Time.deltaTime)));
            if (_hinted != null) PlaceHint();
            if (_areaOn) PlaceArea();
        }

        private void PlaceHint()
        {
            float beat = Mathf.Sin(Time.unscaledTime * 6f);
            Vector2 at = _hinted.Rect.anchoredPosition;
            _hintRing.anchoredPosition = at;
            _hintRing.localScale = Vector3.one * (_hinted.Size / _hintRing.rect.width * (1.25f + 0.08f * beat));
            // the hand lives in the content's space but keeps its size on screen; the tip taps the item
            var free = _viewport.rect;
            var bounds = new Rect(0f, 0f, free.width / Shown, free.height / Shown) { center = -_scroll / Shown };
            Vector2 away = new Vector2(0.7f, -0.7f) * (14f * (1f - beat));
            TutorialHand.Place(_hintHand, bounds, at + away, _hintHandSize);
        }

        private void SetScroll(Vector2 at)
        {
            _scroll = at;
            _content.anchoredPosition = at;
        }
    }
}
