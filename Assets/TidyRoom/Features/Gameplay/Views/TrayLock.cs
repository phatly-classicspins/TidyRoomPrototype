using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Views
{
    /// <summary>The lid on a tray place that starts locked (designer GDD 1.4 Locked slot): a wooden lid, a padlock and how many
    /// boxes are still to clear. Built in code over the place.</summary>
    public sealed class TrayLock : MonoBehaviour
    {
        private const float Size = 68f, PadlockSize = 46f, BadgeSize = 32f, OpenSeconds = 0.3f, CountType = 20f;

        private RectTransform _padlock, _badge;
        private TextMeshProUGUI _count;
        private CanvasGroup _group;
        private Coroutine _shake;

        public int Left { get; private set; }
        public RectTransform Badge => _badge;

        public static TrayLock Create(RectTransform place, int left, TextMeshProUGUI face)
        {
            var lid = NewImage("Lock", place, BoosterArt.Lid, Size, Vector2.zero);
            var view = lid.gameObject.AddComponent<TrayLock>();
            view._group = lid.gameObject.AddComponent<CanvasGroup>();
            view._group.blocksRaycasts = false;   // the tray takes the taps
            view._padlock = NewImage("Padlock", lid.transform, BoosterArt.Padlock, PadlockSize, new Vector2(0f, -3f)).rectTransform;
            view._badge = NewImage("Badge", lid.transform, BoosterArt.CountBadge, BadgeSize, new Vector2(24f, 26f)).rectTransform;
            view._count = new GameObject("Count", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            var rect = view._count.rectTransform;
            rect.SetParent(view._badge, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            view._count.font = face.font;
            view._count.fontSharedMaterial = face.fontSharedMaterial;
            view._count.fontSize = CountType;
            view._count.color = DesignTokens.OnColor;
            view._count.alignment = TextAlignmentOptions.Center;
            view._count.enableWordWrapping = false;
            view._count.raycastTarget = false;
            view.SetLeft(left);
            return view;
        }

        private void SetLeft(int left)
        {
            Left = left;
            _count.text = left.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>One more box was cleared: the number bumps down.</summary>
        public void CountDown()
        {
            SetLeft(Mathf.Max(0, Left - 1));
            if (isActiveAndEnabled) StartCoroutine(Bump());
        }

        public void Shake()
        {
            if (!isActiveAndEnabled) return;
            if (_shake != null) StopCoroutine(_shake);
            _shake = StartCoroutine(ShakeRoutine());
        }

        /// <summary>The padlock drops, the lid slides off, and the place is free.</summary>
        public void Open()
        {
            if (!isActiveAndEnabled) { Destroy(gameObject); return; }
            StopAllCoroutines();
            StartCoroutine(OpenRoutine());
        }

        private IEnumerator Bump()
        {
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.18f)
            {
                _badge.localScale = Vector3.one * (1f + 0.35f * Mathf.Sin(t * Mathf.PI));
                yield return null;
            }

            _badge.localScale = Vector3.one;
        }

        private IEnumerator ShakeRoutine()
        {
            for (float t = 0f; t < 0.3f; t += Time.deltaTime)
            {
                _padlock.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(t * 60f) * 12f * (1f - t / 0.3f));
                yield return null;
            }

            _padlock.localEulerAngles = Vector3.zero;
            _shake = null;
        }

        private IEnumerator OpenRoutine()
        {
            var lid = (RectTransform)transform;
            Vector2 from = lid.anchoredPosition, padlock = _padlock.anchoredPosition;
            _badge.gameObject.SetActive(false);
            for (float t = 0f; t < 1f; t += Time.deltaTime / OpenSeconds)
            {
                _padlock.anchoredPosition = padlock + new Vector2(0f, 30f * t - 90f * t * t);
                _padlock.localScale = Vector3.one * (1f + 0.3f * Mathf.Sin(t * Mathf.PI));
                lid.anchoredPosition = from + new Vector2(Size * 0.8f * t * t, 0f);
                _group.alpha = 1f - t * t;
                yield return null;
            }

            Destroy(gameObject);
        }

        internal static Image NewImage(string name, Transform parent, Sprite sprite, float size, Vector2 at)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)) { layer = parent.gameObject.layer }.GetComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            var rect = image.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(size, size);
            rect.anchoredPosition = at;
            return image;
        }
    }
}
