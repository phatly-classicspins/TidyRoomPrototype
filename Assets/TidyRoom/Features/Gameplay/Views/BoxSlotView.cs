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
    /// One box position. The rules run ahead of the picture, so each slot plays its own queue: a box leaves once its last item has
    /// landed, then the next one drops in and takes what was waiting for it.
    /// </summary>
    public sealed class BoxSlotView : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] private RectTransform _body;      // pops when an item lands
        [SerializeField] private RectTransform _mouth;     // items fly to it
        [SerializeField] private GameObject _open;         // the box itself: name and count
        [SerializeField] private GameObject _locked;       // the third place before its ad
        [SerializeField] private TextMeshProUGUI _name;
        [SerializeField] private Image _icon;             // one of the type's items, sitting on the frame's top edge
        [SerializeField] private TextMeshProUGUI _count;
        [SerializeField] private Button _fill;
        [SerializeField] private Button _unlock;
        [SerializeField] private TextMeshProUGUI _fillText;
        [SerializeField] private TextMeshProUGUI _unlockText;

        private enum Shows { Nothing, Lock, Box }

        private readonly Queue<BoxVisual> _upcoming = new Queue<BoxVisual>();   // null = the place closes
        private readonly List<(int Box, Action Run)> _waiting = new List<(int, Action)>();
        private Shows _shows;
        private BoxVisual _box;
        private int _landed;
        private bool _busy;
        private Coroutine _pop;
        private ItemFlightEffects _effects;
        public void SetEffects(ItemFlightEffects effects) => _effects = effects;

        public event Action FillPressed, UnlockPressed, Completed, Closed;
        /// <summary>The box itself was tapped (designer GDD 1.2: it names its type); not the lock, not Fill.</summary>
        public event Action Tapped;

        public RectTransform Mouth => _mouth;
        public RectTransform Body => _body;

        /// <summary>How much the row shrank this place to fit (four places with the Extra Basket); every scale here is times it.</summary>
        public float Fit
        {
            get => _fit;
            set { _fit = value; transform.localScale = Vector3.one * value; }
        }
        private float _fit = 1f;
        public bool IsShown => _shows != Shows.Nothing || _upcoming.Count > 0;
        public bool IsIdle => !_busy && _waiting.Count == 0 && _upcoming.Count == 0;

        private void Awake()
        {
            TapArea.Ensure(_body);
            ClickSound.Ensure(_fill);
            ClickSound.Ensure(_unlock);
            _fill.onClick.AddListener(() => FillPressed?.Invoke());
            _unlock.onClick.AddListener(() => UnlockPressed?.Invoke());
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!eventData.dragging && _shows == Shows.Box) Tapped?.Invoke();
        }

        public void SetLabels(string fill, string unlock) { _fillText.text = fill; _unlockText.text = unlock; }

        /// <summary>Show a box (null = none) or the lock at once, without motion.</summary>
        public void Begin(BoxVisual box, bool locked)
        {
            StopAllCoroutines();
            _pop = null;
            _upcoming.Clear();
            _waiting.Clear();
            _busy = false;
            _box = box;
            _shows = box != null ? Shows.Box : locked ? Shows.Lock : Shows.Nothing;
            _landed = box?.Filled ?? 0;
            transform.localScale = Vector3.one * _fit;
            _body.localScale = Vector3.one;
            Refresh();
        }

        /// <summary>This box comes next, after the one on screen is full; null closes the place.</summary>
        public void ShowNext(BoxVisual box)
        {
            _upcoming.Enqueue(box);
            gameObject.SetActive(true);   // a place that showed nothing has to run its own motion
            Advance();
        }

        /// <summary>Runs when that box is the one on screen, at once if it already is.</summary>
        public void WhenShowing(int box, Action run)
        {
            if (!_busy && _shows == Shows.Box && _box.Id == box) run();
            else _waiting.Add((box, run));
        }

        /// <summary>One item landed.</summary>
        public void Land()
        {
            _landed++;
            Refresh();
            if (_pop != null) StopCoroutine(_pop);
            if (_effects != null) _effects.Burst(_mouth);
            _pop = StartCoroutine(Pop());
            Advance();
        }

        private void Advance()
        {
            if (_busy || _upcoming.Count == 0) return;
            if (_shows == Shows.Box && _landed < _box.Capacity) return;
            StartCoroutine(Swap());
        }

        private IEnumerator Swap()
        {
            _busy = true;
            if (_shows == Shows.Box)
            {
                if (_pop != null) { StopCoroutine(_pop); _pop = null; }
                if (_effects != null) _effects.Burst(_mouth, true);
                Completed?.Invoke();
                for (float t = 0f; t < 1f;)
                {
                    t = Mathf.Min(1f, t + Time.deltaTime / MotionTokens.BasketComplete);
                    float pulse = Mathf.Sin(t * Mathf.PI);
                    _body.localScale = new Vector3(1f + .12f * pulse, 1f + .18f * pulse, 1f);
                    yield return null;
                }
                _body.localScale = Vector3.one;
            }

            yield return Scale(1f, 0f, MotionTokens.BasketExit);
            _box = _upcoming.Dequeue();
            _shows = _box != null ? Shows.Box : Shows.Nothing;
            _landed = _box?.Filled ?? 0;
            if (_box == null)
            {
                _busy = false;
                Refresh();
                Closed?.Invoke();
                yield break;
            }

            Refresh();
            yield return Scale(0f, 1f, MotionTokens.BasketEnter);
            _busy = false;
            for (int i = 0; i < _waiting.Count;)
            {
                if (_waiting[i].Box != _box.Id) { i++; continue; }
                var run = _waiting[i].Run;
                _waiting.RemoveAt(i);
                run();
            }

            Advance();
        }

        private IEnumerator Scale(float from, float to, float seconds)
        {
            for (float t = 0f; t < 1f;)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / seconds);
                float k = to > from ? 1f + 2.70158f * Mathf.Pow(t - 1f, 3f) + 1.70158f * Mathf.Pow(t - 1f, 2f) : t * t;
                transform.localScale = _fit * new Vector3(Mathf.LerpUnclamped(from, to, k), Mathf.LerpUnclamped(0.7f + 0.3f * from, 0.7f + 0.3f * to, k), 1f);
                yield return null;
            }
        }

        private IEnumerator Pop()
        {
            for (float t = 0f; t < 1f;)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / MotionTokens.BasketReceive);
                float squash = Mathf.Sin(t * Mathf.PI * 3f) * (1f - t) * (1f - t);
                _body.localScale = new Vector3(1f + .14f * squash, 1f - .18f * squash, 1f);
                yield return null;
            }
        }

        private void OnDisable()
        {
            _pop = null;
            if (_body != null) _body.localScale = Vector3.one;
        }

        private void Refresh()
        {
            gameObject.SetActive(IsShown);
            _open.SetActive(_shows == Shows.Box);
            _locked.SetActive(_shows == Shows.Lock);
            if (_shows != Shows.Box) return;
            _name.text = _box.Name;
            if (_icon != null)
            {
                _icon.sprite = _box.Icon;
                _icon.gameObject.SetActive(_box.Icon != null);
            }
            _count.text = _box.CountLabel(_landed);
        }
    }
}
