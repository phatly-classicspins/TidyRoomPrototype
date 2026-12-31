using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.Views
{
    /// <summary>One item. A tap counts only on the drawn picture, not on its rectangle, so its sprite's texture must be readable.</summary>
    public sealed class RoomItemView : MonoBehaviour, IPointerClickHandler
    {
        private const float HitAlpha = 0.5f;

        [SerializeField] private Image _image;
        [SerializeField] private TextMeshProUGUI _name;

        private Action<int> _tapped;
        private RectTransform _rect;
        private Coroutine _move;
        private RectTransform _flightTarget;
        private Action _arrive;
        private ItemFlightEffects _effects;
        private int _trail = -1;

        /// <summary>Level art preset; alpha hit testing, outlines and geometry stay unchanged.</summary>
        public void SetArtMaterial(Material material) => _image.material = material;

        public void SetFlightEffects(ItemFlightEffects effects) => _effects = effects;
        private Vector3 _restAngles;
        private float _mirror = 1f;   // -1: a painted picture lying mirrored
        private Outline _glow;        // made on first use: the held / flashing look
        private Coroutine _flash, _popUp, _pose, _shake;
        private bool _held;
        private ItemEdgeEffect _edge;

        public int Id { get; private set; }
        public float Size { get; private set; }
        public RectTransform Rect => _rect;

        public void Bind(int id, in RoomItemVisual item, Action<int> tapped)
        {
            Id = id;
            _tapped = tapped;
            name = $"Item {id} {item.Name}";
            _rect = (RectTransform)transform;
            // a picture has its own pixels per room unit; a placeholder silhouette is drawn one pixel per unit
            var size = item.Sprite.rect.size / (item.Painted ? item.Sprite.pixelsPerUnit : 1f) * (item.Scale > 0f ? item.Scale : 1f);
            Size = Mathf.Max(size.x, size.y);
            _rect.sizeDelta = size;
            _rect.anchoredPosition = new Vector2(item.X, item.Y);
            _restAngles = new Vector3(0f, 0f, item.Angle);
            _rect.localEulerAngles = _restAngles;
            _mirror = item.Painted && item.Mirror ? -1f : 1f;
            _rect.localScale = new Vector3(_mirror, 1f, 1f);
            _image.sprite = item.Sprite;
            _edge = _image.GetComponent<ItemEdgeEffect>();
            if (_edge != null) _edge.SetAvailable(true);
            _image.alphaHitTestMinimumThreshold = HitAlpha;
            _name.text = item.Name;
            // a tall, narrow item carries its name along its height
            bool upright = size.x >= 72f || size.y < 120f;
            _name.rectTransform.sizeDelta = upright
                ? new Vector2(size.x * 0.84f, Mathf.Min(size.y * 0.6f, 64f))
                : new Vector2(size.y * 0.84f, size.x * 0.9f);
            _name.rectTransform.localEulerAngles = new Vector3(0f, 0f, upright ? 0f : 90f);
            _name.gameObject.SetActive(!item.Painted);
            gameObject.SetActive(item.InRoom);
        }

        /// <summary>The label's face, for the numbers drawn next to items.</summary>
        public TextMeshProUGUI Label => _name;

        public void SetAvailable(bool available)
        {
            if (_edge != null) _edge.SetAvailable(available);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!eventData.dragging) _tapped(Id);
        }

        /// <summary>It leaves the room: from now on it only flies, and takes no taps.</summary>
        public void Detach(Transform layer)
        {
            _held = false;
            if (_edge != null) _edge.SetNeutral();
            StopPose();
            if (_popUp != null) { StopCoroutine(_popUp); _popUp = null; _rect.localScale = Scale(1f); }
            if (_glow != null) _glow.enabled = false;
            gameObject.SetActive(true);
            _image.raycastTarget = false;
            transform.SetParent(layer, true);
            transform.SetAsLastSibling();
        }

        /// <summary>Fly to the centre of <paramref name="target"/>, which may itself be moving, shrinking to fit
        /// <paramref name="fit"/> units. A new flight replaces the current one, which then counts as arrived.</summary>
        public void FlyTo(RectTransform target, float fit, float seconds, Action arrived)
        {
            if (_move != null) StopCoroutine(_move);
            StopPose();
            if (_popUp != null) { StopCoroutine(_popUp); _popUp = null; }
            Arrive();
            _arrive = arrived;
            _flightTarget = target;
            if (seconds <= 0f || !isActiveAndEnabled) { Place(target, fit); Arrive(); return; }
            _move = StartCoroutine(Fly(target, fit, seconds));
        }

        private void Arrive()
        {
            if (_effects != null) _effects.StopFollowing(_trail);
            _trail = -1;
            var arrive = _arrive;
            _move = null;
            _arrive = null;
            arrive?.Invoke();
        }

        private void Place(RectTransform target, float fit)
        {
            _rect.position = target.position;
            _rect.localEulerAngles = Vector3.zero;
            _rect.localScale = Scale(Mathf.Min(1f, fit / Size));
        }

        private IEnumerator Fly(RectTransform target, float fit, float seconds)
        {
            var from = _rect.position;
            if (_effects != null) _trail = _effects.Follow(_rect);
            float lift = Mathf.Min(80f, Vector3.Distance(from, target.position) / Mathf.Max(.001f, _rect.lossyScale.y) * .12f);
            var up = _rect.parent.TransformVector(Vector3.up * lift);
            float angle = Mathf.DeltaAngle(0f, _rect.localEulerAngles.z);
            float startScale = _rect.localScale.y, endScale = Mathf.Min(1f, fit / Size);
            for (float t = 0f; t < 1f;)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / seconds);
                // Brief lift, then accelerate toward the destination and brake on contact.
                float travel = Mathf.Clamp01((t - .12f) / .88f);
                float k = travel < .5f ? 4f * travel * travel * travel : 1f - Mathf.Pow(-2f * travel + 2f, 3f) / 2f;
                _rect.position = Vector3.LerpUnclamped(from, _flightTarget.position, k) + up * Mathf.Sin(t * Mathf.PI);
                _rect.localEulerAngles = new Vector3(0f, 0f, angle * (1f - k));
                float pickup = Mathf.Sin(Mathf.Clamp01(t / .3f) * Mathf.PI) * .1f * startScale;
                _rect.localScale = Scale(Mathf.Lerp(startScale, endScale, k) + pickup);
                yield return null;
            }

            Place(_flightTarget, fit);
            Arrive();
        }

        /// <summary>Close a tray gap without lifting, rotating, resizing or emitting a flight trail.
        /// An item still arriving keeps its original flight and lands in its updated slot.</summary>
        public void SlideTo(RectTransform target, float seconds)
        {
            if (_move != null && _arrive != null)
            {
                _flightTarget = target;
                return;
            }
            if (_move != null) StopCoroutine(_move);
            if (_effects != null) _effects.StopFollowing(_trail);
            _trail = -1;
            if (seconds <= 0f || !isActiveAndEnabled)
            {
                var at = _rect.position;
                at.x = target.position.x;
                _rect.position = at;
                _move = null;
                return;
            }
            _move = StartCoroutine(Slide(target, seconds));
        }

        private IEnumerator Slide(RectTransform target, float seconds)
        {
            var from = _rect.position;
            for (float t = 0f; t < 1f;)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / seconds);
                float k = 1f - Mathf.Pow(1f - t, 3f);
                var at = from;
                at.x = Mathf.Lerp(from.x, target.position.x, k);
                _rect.position = at;
                yield return null;
            }
            var end = from;
            end.x = target.position.x;
            _rect.position = end;
            _move = null;
        }

        private void OnDisable()
        {
            if (_effects != null) _effects.StopFollowing(_trail);
            _trail = -1;
            StopAllCoroutines();
            _pose = _shake = _popUp = _flash = null;
        }

        private void StopPose()
        {
            if (_pose != null) { StopCoroutine(_pose); _pose = null; }
            if (_shake != null)
            {
                StopCoroutine(_shake); _shake = null;
                _rect.anchoredPosition = _shakeOrigin;
                _rect.localEulerAngles = _restAngles;
            }
        }

        /// <summary>The object itself compresses on contact with a waiting place; its slot remains still.</summary>
        public void SettleInTray()
        {
            if (!isActiveAndEnabled) return;
            StopPose();
            _pose = StartCoroutine(Settle());
        }

        private IEnumerator Settle()
        {
            float rest = _rect.localScale.y;
            for (float t = 0f; t < 1f;)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / MotionTokens.ItemSettle);
                float squash = Mathf.Sin(t * Mathf.PI * 3f) * (1f - t) * (1f - t);
                _rect.localScale = new Vector3(_mirror * rest * (1f + .13f * squash), rest * (1f - .16f * squash), 1f);
                yield return null;
            }
            _rect.localScale = Scale(rest);
            _pose = null;
        }

        private Vector3 Scale(float size) => new Vector3(size * _mirror, size, 1f);

        /// <summary>Held (designer GDD 3.2): it glows and stands a little larger until let go.</summary>
        public void SetHeld(bool held)
        {
            _held = held;
            Glow(held);
            if (_move != null) return;
            if (_popUp != null) { StopCoroutine(_popUp); _popUp = null; }
            StopPose();
            if (isActiveAndEnabled) _pose = StartCoroutine(HeldPose(held ? 1.08f : 1f));
            else _rect.localScale = Scale(held ? 1.08f : 1f);
        }

        /// <summary>The tutorial points at it: a bright line around it until it is taken. It keeps its size, which the spotlight fits.</summary>
        public void SetGuided(bool guided)
        {
            if (_edge != null) _edge.SetGuided(guided);
            else Glow(guided || _held);
        }

        private IEnumerator HeldPose(float to)
        {
            float from = _rect.localScale.y;
            for (float t = 0f; t < 1f;)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / MotionTokens.ItemPickup);
                float k = 1f - Mathf.Pow(1f - t, 3f);
                _rect.localScale = Scale(Mathf.Lerp(from, to, k));
                yield return null;
            }
            _pose = null;
        }

        /// <summary>It comes up out of a drawer: a hop with a small overshoot, 0.25 s (designer GDD 3.3).</summary>
        public void PopUp()
        {
            gameObject.SetActive(true);
            if (!isActiveAndEnabled) return;
            StopPose();
            if (_popUp != null) StopCoroutine(_popUp);
            _popUp = StartCoroutine(PopUpRoutine());
        }

        private IEnumerator PopUpRoutine()
        {
            const float seconds = MotionTokens.ItemReveal;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = t / seconds;
                float eased = 1f + 2.70158f * Mathf.Pow(k - 1f, 3f) + 1.70158f * Mathf.Pow(k - 1f, 2f);
                _rect.localScale = Scale(Mathf.LerpUnclamped(.3f, _held ? 1.08f : 1f, eased));
                yield return null;
            }

            _rect.localScale = Scale(_held ? 1.08f : 1f);
            _popUp = null;
        }

        /// <summary>It lies on the item the player tapped (designer GDD 1.2): it blinks twice, 0.4 s.</summary>
        public void Flash()
        {
            if (!isActiveAndEnabled) return;
            if (_flash != null) StopCoroutine(_flash);
            _flash = StartCoroutine(FlashRoutine());
        }

        private IEnumerator FlashRoutine()
        {
            for (int blink = 0; blink < 4; blink++)
            {
                Glow(blink % 2 == 0 || _held);
                yield return new WaitForSeconds(0.1f);
            }

            Glow(_held);
            _flash = null;
        }

        private void Glow(bool on)
        {
            if (_edge != null) { _edge.SetEmphasis(on); return; }
            if (_glow == null)
            {
                if (!on) return;
                _glow = _image.gameObject.AddComponent<Outline>();
                _glow.effectColor = DesignTokens.ItemGlow;
                _glow.effectDistance = new Vector2(6f, -6f);
            }

            _glow.enabled = on;
        }

        /// <summary>Something still lies on it: it wiggles and stays.</summary>
        public void Shake()
        {
            if (_move != null || !isActiveAndEnabled) return;
            StopPose();
            if (_flash != null) StopCoroutine(_flash);
            if (_popUp != null) StopCoroutine(_popUp);
            _flash = _popUp = null;
            _rect.localScale = Scale(_held ? 1.08f : 1f);
            Glow(_held);
            if (_edge != null) _edge.Reject();
            _shakeOrigin = _rect.anchoredPosition;
            _shake = StartCoroutine(ShakeRoutine());
        }

        private Vector2 _shakeOrigin;

        private IEnumerator ShakeRoutine()
        {
            const float seconds = 0.3f;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float wave = Mathf.Sin(t * 60f) * (1f - t / seconds);
                _rect.localEulerAngles = _restAngles + new Vector3(0f, 0f, wave * 5f);
                _rect.anchoredPosition = _shakeOrigin + new Vector2(wave * 4f, 0f);
                yield return null;
            }

            _rect.localEulerAngles = _restAngles;
            _rect.anchoredPosition = _shakeOrigin;
            _shake = null;
        }
    }
}
