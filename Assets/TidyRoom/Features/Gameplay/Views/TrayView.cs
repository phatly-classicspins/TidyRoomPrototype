using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.Views
{
    /// <summary>The waiting tray: its free places, the ones an ad opens, and the bin beside it that holds what Play On cleared.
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
        private int _open;

        public event Action AddPressed;
        public event Action<int> ItemTapped;

        private void Awake()
        {
            TapArea.Ensure((RectTransform)transform);
            foreach (var add in _adds)
            {
                ClickSound.Ensure(add);
                add.onClick.AddListener(() => AddPressed?.Invoke());
            }
        }

        public void Begin(int open, Func<int, string> binLabel)
        {
            _items.Clear();
            _binned.Clear();
            _binLabel = binLabel;
            SetOpen(open);
            RefreshBin();
        }

        public void SetOpen(int open)
        {
            _open = open;
            int first = _slots.Length - _adds.Length;
            for (int i = 0; i < _adds.Length; i++) _adds[i].gameObject.SetActive(first + i >= open);
        }

        public void Add(RoomItemView item, float seconds, Action arrived)
        {
            _items.Add(item);
            item.FlyTo(_slots[Mathf.Min(_items.Count, _slots.Length) - 1], ItemSize, seconds, arrived);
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
                _items[i].FlyTo(_slots[Mathf.Min(i, _slots.Length - 1)], ItemSize, CloseGapSeconds, null);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.dragging) return;
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < _items.Count; i++)
            {
                var slot = _slots[Mathf.Min(i, _slots.Length - 1)];
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(slot, eventData.position, eventData.pressEventCamera, out var at)) continue;
                float distance = at.magnitude, reach = Mathf.Max(slot.rect.width, slot.rect.height, ItemSize) * 0.6f;
                if (distance > reach || distance >= bestDistance) continue;
                best = i;
                bestDistance = distance;
            }

            if (best >= 0) ItemTapped?.Invoke(_items[best].Id);
        }

        private void RefreshBin()
        {
            _bin.gameObject.SetActive(_binned.Count > 0);
            _binCount.text = _binLabel(_binned.Count);
        }

        private void Update()
        {
            // one place left (designer GDD 1.2 / 3.2) or none: the whole tray pulses red, the last place the strongest
            bool warn = _items.Count >= _open - 1;
            float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * WarnRate);
            for (int i = 0; i < _warnings.Length; i++)
            {
                bool on = warn && i < _open;
                _warnings[i].enabled = on;
                if (on) _warnings[i].canvasRenderer.SetAlpha(i == _open - 1 ? 0.5f + 0.5f * wave : 0.2f + 0.25f * wave);
            }
        }
    }
}
