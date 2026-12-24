using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.Views
{
    /// <summary>The waiting tray: its free places, the locked ones at their end, the ones an ad opens, and the bin beside it that holds what Play On cleared.
    /// A tap on a waiting item is relayed (designer GDD 1.2: it names its box).</summary>
    public sealed class TrayView : MonoBehaviour, IPointerClickHandler
    {
        private const float ItemSize = 60f, BinItemSize = 42f, CloseGapSeconds = 0.15f, WarnRate = 7f;

        [SerializeField] private RectTransform[] _slots;
        [SerializeField] private Button[] _adds;            // the ad buttons, on the last places
        [SerializeField] private Image[] _warnings;         // red, over each place: the last free one blinks
        [SerializeField] private RectTransform _bin;
        [SerializeField] private TextMeshProUGUI _binCount;

        private readonly List<RoomItemView> _items = new List<RoomItemView>();
        private readonly List<RoomItemView> _binned = new List<RoomItemView>();
        private Func<int, string> _binLabel;
        private readonly List<TrayLock> _locks = new List<TrayLock>();   // on the last base places, the next to open first
        private int _ads;
        private ItemFlightEffects _effects;
        private Coroutine[] _landing;
        public void SetEffects(ItemFlightEffects effects) => _effects = effects;

        private int Base => _slots.Length - _adds.Length;
        private int Open => Base - _locks.Count + _ads;

        // the n-th open place: the locked ones are stepped over
        private RectTransform Place(int n)
        {
            if (n >= Base - _locks.Count) n += _locks.Count;
            return _slots[Mathf.Min(n, _slots.Length - 1)];
        }

        public event Action AddPressed;
        public event Action<int> ItemTapped;
        /// <summary>A locked place was tapped: how many boxes it still waits for.</summary>
        public event Action<int> LockTapped;
        public event Action LockOpened;

        private void Awake()
        {
            TapArea.Ensure((RectTransform)transform);
            foreach (var add in _adds)
            {
                ClickSound.Ensure(add);
                add.onClick.AddListener(() => AddPressed?.Invoke());
            }
        }

        public void Begin(int ads, int[] locks, Func<int, string> binLabel)
        {
            StopAllCoroutines();
            _landing = new Coroutine[_slots.Length];
            foreach (var slot in _slots) slot.localScale = Vector3.one;
            _items.Clear();
            _binned.Clear();
            _binLabel = binLabel;
            foreach (var old in _locks) if (old != null) Destroy(old.gameObject);
            _locks.Clear();
            for (int i = 0; i < locks.Length; i++) _locks.Add(TrayLock.Create(_slots[Base - locks.Length + i], locks[i], _binCount));
            SetAds(ads);
            RefreshBin();
        }

        public IReadOnlyList<TrayLock> Locks => _locks;

        /// <summary>A cleared box reached the locks: each counts one down, and one at 0 opens.</summary>
        public void CountDown()
        {
            foreach (var one in _locks) one.CountDown();
            while (_locks.Count > 0 && _locks[0].Left <= 0) OpenLock();
        }

        private void OpenLock()
        {
            _locks[0].Open();
            _locks.RemoveAt(0);
            for (int i = 0; i < _items.Count; i++)   // an item in an ad's place moves into the freed one
                if (i >= Base - _locks.Count - 1) _items[i].FlyTo(Place(i), ItemSize, CloseGapSeconds, null);
            LockOpened?.Invoke();
        }

        /// <summary>How many of the last places an ad has opened.</summary>
        public void SetAds(int opened)
        {
            _ads = opened;
            for (int i = 0; i < _adds.Length; i++) _adds[i].gameObject.SetActive(i >= opened);
        }

        public void Add(RoomItemView item, float seconds, Action arrived)
        {
            _items.Add(item);
            // the rules run ahead of the picture: a place that is open by now opens on screen too
            while (_items.Count > Open && _locks.Count > 0) OpenLock();
            var target = Place(_items.Count - 1);
            item.FlyTo(target, ItemSize, seconds, () =>
            {
                // Restoring a save is a placement, not a landing effect.
                if (seconds > 0f && _items.Contains(item))
                {
                    item.SettleInTray();
                    if (_effects != null) _effects.Burst(target);
                    int index = System.Array.IndexOf(_slots, target);
                    if (_landing[index] != null) StopCoroutine(_landing[index]);
                    _landing[index] = StartCoroutine(Land(target, index));
                }
                arrived?.Invoke();
            });
        }

        private System.Collections.IEnumerator Land(RectTransform target, int index)
        {
            for (float t = 0f; t < 1f;)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / MotionTokens.BasketReceive);
                float wave = Mathf.Sin(t * Mathf.PI * 3f) * (1f - t) * (1f - t);
                target.localScale = new Vector3(1f + .1f * wave, 1f - .13f * wave, 1f);
                yield return null;
            }
            target.localScale = Vector3.one;
            _landing[index] = null;
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            foreach (var slot in _slots) if (slot != null) slot.localScale = Vector3.one;
        }

        public void MoveToBin(RoomItemView item, float seconds, Action arrived)
        {
            _items.Remove(item);
            _binned.Add(item);
            RefreshBin();
            item.FlyTo(_bin, BinItemSize, seconds, () =>
            {
                item.gameObject.SetActive(false);
                arrived?.Invoke();
            });
        }

        /// <summary>Let an item go to its box, and close the gap it leaves.</summary>
        public void Release(RoomItemView item)
        {
            if (_binned.Remove(item))
            {
                item.gameObject.SetActive(true);
                RefreshBin();
                return;
            }

            int at = _items.IndexOf(item);
            if (at < 0) return;
            _items.RemoveAt(at);
            for (int i = at; i < _items.Count; i++)
                _items[i].FlyTo(Place(i), ItemSize, CloseGapSeconds, null);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.dragging) return;
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < _items.Count; i++)
            {
                var slot = Place(i);
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(slot, eventData.position, eventData.pressEventCamera, out var at)) continue;
                float distance = at.magnitude, reach = Mathf.Max(slot.rect.width, slot.rect.height, ItemSize) * 0.6f;
                if (distance > reach || distance >= bestDistance) continue;
                best = i;
                bestDistance = distance;
            }

            if (best >= 0) { ItemTapped?.Invoke(_items[best].Id); return; }
            foreach (var one in _locks)
                if (RectTransformUtility.RectangleContainsScreenPoint((RectTransform)one.transform, eventData.position, eventData.pressEventCamera))
                {
                    one.Shake();
                    LockTapped?.Invoke(one.Left);
                    return;
                }
        }

        private void RefreshBin()
        {
            _bin.gameObject.SetActive(_binned.Count > 0);
            _binCount.text = _binLabel(_binned.Count);
        }

        private void Update()
        {
            // one place left (designer GDD 1.2 / 3.2) or none: the whole tray pulses red, the last place the strongest
            int open = Open;
            bool warn = _items.Count >= open - 1;
            var last = Place(open - 1);
            float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * WarnRate);
            for (int i = 0; i < _warnings.Length; i++)
            {
                bool locked = i < Base && i >= Base - _locks.Count, on = warn && !locked && i < Base + _ads;
                _warnings[i].enabled = on;
                if (on) _warnings[i].canvasRenderer.SetAlpha(_slots[i] == last ? 0.5f + 0.5f * wave : 0.2f + 0.25f * wave);
            }
        }
    }
}
