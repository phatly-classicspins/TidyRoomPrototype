using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.Views
{
    /// <summary>A cabinet in the room (designer GDD 1.4 Drawer): closed until it is pressed, then its drawer slides out and the top
    /// item stands in it, between the cabinet and the drawer's front. Built in code: the body lies under its items, the front and
    /// the number over them.</summary>
    public sealed class DrawerView : MonoBehaviour, IPointerClickHandler
    {
        private const float HitAlpha = 0.5f, SlideSeconds = 0.45f, NextPop = 0.3f, FadeSeconds = 0.3f, BadgeSize = 76f;
        private static readonly Vector2 In = new Vector2(79.7f, 46f);   // from fully out back to shut, in the picture's units

        private int _id;
        private Action<int> _tapped;
        private DrawerVisual _look;
        private Image _body, _inner, _front;      // the drawer's two halves slide, each inside its mask
        private Mask _innerMask, _frontMask;
        private RectTransform _bodyRect, _overRect;
        private CanvasGroup _bodyGroup, _overGroup;
        private GameObject _badge;
        private TextMeshProUGUI _count;
        private Coroutine _move, _pop, _slide;
        private RoomItemView _shown;

        public static DrawerView Create(int id, in DrawerVisual look, Transform parent, Action<int> tapped)
        {
            var view = NewImage($"Drawer {id}", parent, look.Closed).gameObject.AddComponent<DrawerView>();
            view._id = id;
            view._tapped = tapped;
            view._look = look;
            view._body = view.GetComponent<Image>();
            view._body.raycastTarget = true;
            view._body.alphaHitTestMinimumThreshold = HitAlpha;
            view._bodyRect = view._body.rectTransform;
            view._bodyGroup = view.gameObject.AddComponent<CanvasGroup>();
            view.Place(view._bodyRect);
            view._innerMask = Masked(view._bodyRect, look.Mask, look.Inner, out view._inner);
            var hit = view._innerMask.GetComponent<Image>();   // a press on the pulled-out drawer is one on the cabinet
            hit.raycastTarget = true;
            hit.alphaHitTestMinimumThreshold = HitAlpha;
            return view;
        }

        /// <summary>The parts drawn over the cabinet's items; called once those are in the room.</summary>
        public void AddFront(Transform parent, TMP_FontAsset font, Material fontMaterial)
        {
            var over = new GameObject($"Drawer {_id} front", typeof(RectTransform)) { layer = parent.gameObject.layer };
            _overRect = (RectTransform)over.transform;
            _overRect.SetParent(parent, false);
            _overRect.anchorMin = _overRect.anchorMax = _overRect.pivot = new Vector2(0.5f, 0.5f);
            _overGroup = over.AddComponent<CanvasGroup>();
            _overGroup.blocksRaycasts = false;
            Place(_overRect);
            _frontMask = Masked(_overRect, _look.Mask, _look.Front, out _front);

            var badge = NewImage("Badge", _overRect, BoosterArt.CountBadge);
            badge.rectTransform.sizeDelta = new Vector2(BadgeSize, BadgeSize);
            badge.rectTransform.anchoredPosition = new Vector2(150f, 118f);
            badge.rectTransform.localScale = new Vector3(_look.Flip ? -1f : 1f, 1f, 1f);   // the number never reads mirrored
            _badge = badge.gameObject;
            _count = new GameObject("Count", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            var rect = _count.rectTransform;
            rect.SetParent(badge.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            _count.font = font;
            _count.fontSharedMaterial = fontMaterial;
            _count.fontSize = DesignTokens.TypeCount;
            _count.color = DesignTokens.OnColor;
            _count.alignment = TextAlignmentOptions.Center;
            _count.raycastTarget = false;
        }

        public RectTransform Rect => _bodyRect;

        /// <summary>Show the cabinet as it is now. <paramref name="top"/> is the item standing in the drawer (null while it is
        /// closed or empty), <paramref name="count"/> the number on it (null for none).</summary>
        public void Set(bool open, bool empty, RoomItemView top, string count, bool animate)
        {
            bool opening = open && _body.sprite != _look.Open;
            _body.sprite = open ? _look.Open : _look.Closed;
            _innerMask.gameObject.SetActive(open);
            _frontMask.gameObject.SetActive(open);
            if (opening && animate && isActiveAndEnabled) _slide = StartCoroutine(Slide());
            else if (_slide == null) SlideTo(1f);
            _badge.SetActive(count != null);
            if (count != null) _count.text = count;

            if (empty)
            {
                _body.raycastTarget = false;
                _shown = null;
                if (_pop != null) StopCoroutine(_pop);
                if (_move != null) StopCoroutine(_move);
                if (!animate) { SetAlpha(0f); return; }
                _move = StartCoroutine(Fade());
                return;
            }

            if (animate && !opening) Bump();
            if (top == _shown) return;
            _shown = top;
            if (_pop != null) StopCoroutine(_pop);
            if (top == null) return;
            if (animate) _pop = StartCoroutine(PopUp(top, opening ? SlideSeconds : NextPop));
            else top.gameObject.SetActive(true);
        }

        /// <summary>Something lies on it, or it is open already: it wiggles.</summary>
        public void Bump()
        {
            if (!isActiveAndEnabled) return;
            if (_move != null) StopCoroutine(_move);
            _move = StartCoroutine(BumpRoutine());
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!eventData.dragging) _tapped(_id);
        }

        private IEnumerator PopUp(RoomItemView item, float delay)
        {
            yield return new WaitForSeconds(delay);
            _pop = null;
            if (item == _shown) item.PopUp();
        }

        // out of the cabinet, slowing to a stop
        private IEnumerator Slide()
        {
            for (float t = 0f; t < SlideSeconds; t += Time.deltaTime)
            {
                float left = 1f - t / SlideSeconds;
                SlideTo(1f - left * left * left);
                yield return null;
            }

            SlideTo(1f);
            _slide = null;
        }

        private void SlideTo(float share) => _inner.rectTransform.anchoredPosition = _front.rectTransform.anchoredPosition = In * (1f - share);

        private IEnumerator BumpRoutine()
        {
            const float seconds = 0.22f;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                SetScale(1f + 0.05f * Mathf.Sin(t / seconds * Mathf.PI));
                yield return null;
            }

            SetScale(1f);
            _move = null;
        }

        private IEnumerator Fade()
        {
            for (float t = 0f; t < FadeSeconds; t += Time.deltaTime)
            {
                SetAlpha(1f - t / FadeSeconds);
                SetScale(1f + 0.08f * t / FadeSeconds);
                yield return null;
            }

            SetAlpha(0f);
            _move = null;
        }

        private void SetAlpha(float alpha) => _bodyGroup.alpha = _overGroup.alpha = alpha;

        private void SetScale(float size)
        {
            size *= _look.Scale;
            _bodyRect.localScale = _overRect.localScale = new Vector3(_look.Flip ? -size : size, size, 1f);
        }

        private void Place(RectTransform rect)
        {
            rect.sizeDelta = _look.Closed.rect.size;
            rect.anchoredPosition = new Vector2(_look.X, _look.Y);
            rect.localScale = new Vector3(_look.Flip ? -_look.Scale : _look.Scale, _look.Scale, 1f);
        }

        // a picture that shows only inside the mask's shape
        private static Mask Masked(RectTransform parent, Sprite shape, Sprite sprite, out Image picture)
        {
            var image = NewImage("Mask", parent, shape);
            image.rectTransform.sizeDelta = shape.rect.size;
            var mask = image.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;
            picture = NewImage("Picture", image.transform, sprite);
            picture.rectTransform.sizeDelta = sprite.rect.size;
            return mask;
        }

        private static Image NewImage(string name, Transform parent, Sprite sprite)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)) { layer = parent.gameObject.layer }.GetComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            var rect = image.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            return image;
        }
    }
}
