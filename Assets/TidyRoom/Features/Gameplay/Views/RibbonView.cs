using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Views
{
    /// <summary>The ribbon between two tied items (designer GDD 1.4 Tied pair): two halves that meet in the middle, each with its
    /// knot on an item. Built in code; it takes no taps.</summary>
    public sealed class RibbonView : MonoBehaviour
    {
        private const float Band = 20f, Knot = 58f, Inset = 0.22f, StretchSeconds = 0.1f, FallSeconds = 0.4f, FallBy = 120f;

        private readonly RectTransform[] _halves = new RectTransform[2];
        private CanvasGroup _group;
        private Vector2 _middle;
        private bool _cut;

        public static RibbonView Create(RoomItemView a, RoomItemView b, Transform parent)
        {
            var go = new GameObject($"Ribbon {a.Id}-{b.Id}", typeof(RectTransform)) { layer = parent.gameObject.layer };
            var view = go.AddComponent<RibbonView>();
            view._group = go.AddComponent<CanvasGroup>();
            view._group.blocksRaycasts = false;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);

            // the knots sit on the items, a little toward each other
            Vector2 from = a.Rect.anchoredPosition, to = b.Rect.anchoredPosition, way = (to - from).normalized;
            from += way * (a.Size * Inset);
            to -= way * (b.Size * Inset);
            view._middle = (from + to) / 2f;
            rect.anchoredPosition = view._middle;
            view._halves[0] = Half(rect, from - view._middle);
            view._halves[1] = Half(rect, to - view._middle);
            return view;
        }

        // from the knot at its outer end to the ribbon's middle
        private static RectTransform Half(RectTransform parent, Vector2 end)
        {
            var band = TrayLock.NewImage("Half", parent, null, Band, end);
            band.color = DesignTokens.Ribbon;
            var rect = band.rectTransform;
            rect.pivot = new Vector2(0f, 0.5f);
            rect.sizeDelta = new Vector2(end.magnitude + 1f, Band);
            rect.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(-end.y, -end.x) * Mathf.Rad2Deg);
            var shine = TrayLock.NewImage("Shine", rect, null, 0f, Vector2.zero);
            shine.color = DesignTokens.RibbonShine;
            shine.rectTransform.anchorMin = new Vector2(0f, 0.6f);
            shine.rectTransform.anchorMax = new Vector2(1f, 0.8f);
            shine.rectTransform.sizeDelta = Vector2.zero;
            var knot = TrayLock.NewImage("Knot", rect, BoosterArt.Bow, Knot, Vector2.zero);
            knot.rectTransform.anchorMin = knot.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            knot.rectTransform.anchoredPosition = Vector2.zero;
            knot.rectTransform.rotation = parent.rotation;   // the bow stays upright
            return rect;
        }

        /// <summary>One item of the pair is covered: the ribbon wobbles with the items.</summary>
        public void Wobble()
        {
            if (!_cut && isActiveAndEnabled) StartCoroutine(WobbleRoutine());
        }

        /// <summary>It snaps in the middle; both halves fall and fade.</summary>
        public void Cut()
        {
            if (_cut) return;
            _cut = true;
            StopAllCoroutines();
            if (isActiveAndEnabled) StartCoroutine(CutRoutine());
            else gameObject.SetActive(false);
        }

        public void Hide()
        {
            _cut = true;
            gameObject.SetActive(false);
        }

        private IEnumerator WobbleRoutine()
        {
            var rect = (RectTransform)transform;
            for (float t = 0f; t < 0.3f; t += Time.deltaTime)
            {
                rect.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(t * 60f) * 4f * (1f - t / 0.3f));
                yield return null;
            }

            rect.localEulerAngles = Vector3.zero;
        }

        private IEnumerator CutRoutine()
        {
            transform.localEulerAngles = Vector3.zero;
            for (float t = 0f; t < 1f; t += Time.deltaTime / StretchSeconds)
            {
                transform.localScale = Vector3.one * (1f + 0.12f * t);
                yield return null;
            }

            float left = _halves[0].localEulerAngles.z, right = _halves[1].localEulerAngles.z;
            var rect = (RectTransform)transform;
            for (float t = 0f; t < 1f; t += Time.deltaTime / FallSeconds)
            {
                rect.anchoredPosition = _middle - new Vector2(0f, FallBy * t * t);
                _halves[0].localEulerAngles = new Vector3(0f, 0f, left - 50f * t);
                _halves[1].localEulerAngles = new Vector3(0f, 0f, right + 50f * t);
                _group.alpha = 1f - t;
                yield return null;
            }

            gameObject.SetActive(false);
        }
    }
}
