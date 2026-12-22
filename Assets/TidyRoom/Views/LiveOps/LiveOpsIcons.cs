using System;
using System.Collections;
using TMPro;
using UnityEngine;

namespace Game.Views
{
    /// <summary>What the event's Home icon shows; a null timer hides it.</summary>
    public struct LiveOpsIconsVisual
    {
        public string EventTimer, EventProgress, EventMultiplier;
        public int EventColor;
        public bool EventDone, EventWaiting, EventBadge;
    }

    /// <summary>The Home icon of the Collection Event, on the left under the offers. (The Leaderboard is a footer tab.)</summary>
    public sealed class LiveOpsIcons : MonoBehaviour
    {
        private const float Edge = 74f, Down = 640f, Size = 112f;

        private sealed class Icon
        {
            public GameObject Root, Badge, Check, MultiplierChip;
            public UnityEngine.UI.Image Picture;
            public TextMeshProUGUI Timer, Multiplier, Progress;
        }

        private Icon _event;

        public event Action EventPressed;

        public static LiveOpsIcons Create(Transform parent, TextFace face)
        {
            var root = LiveOpsKit.Stretch("LiveOpsIcons", parent);
            var view = root.gameObject.AddComponent<LiveOpsIcons>();
            view._event = view.Build(root, face, "Event", BoosterArt.Gem, () => view.EventPressed?.Invoke());
            return view;
        }

        private Icon Build(Transform parent, TextFace face, string name, Sprite sprite, Action pressed)
        {
            var plate = LiveOpsKit.Picture(name, parent, BoosterArt.Ui("mint"), Color.white, 0f, 0f, Size, Size);
            var rect = plate.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(Edge, -Down);
            UiKit.Button(plate, pressed);
            var icon = new Icon { Root = plate.gameObject };
            icon.Picture = LiveOpsKit.Picture("Picture", rect, sprite, Color.white, 0f, 50f, 88f, 88f);
            icon.Progress = LiveOpsKit.Label("Progress", rect, face, null, 24f, DesignTokens.OnColor, true, 0f, 92f, Size, 30f);
            icon.Timer = LiveOpsKit.Label("Timer", rect, face, null, 26f, DesignTokens.OnColor, true, 0f, Size + 18f, Size + 20f, 34f);
            var chip = LiveOpsKit.Picture("Multiplier", rect, BoosterArt.Ui("yellow"), Color.white, 46f, 4f, 58f, 44f);
            icon.MultiplierChip = chip.gameObject;
            icon.Multiplier = LiveOpsKit.Label(chip.transform, face, null, 26f, DesignTokens.OnColor, true);
            icon.Check = LiveOpsKit.Picture("Check", rect, BoosterArt.Check, Color.white, 0f, 50f, 70f, 70f).gameObject;
            icon.Badge = LiveOpsKit.Picture("Badge", rect, BoosterArt.CountBadge, Color.white, -46f, 6f, 34f, 34f).gameObject;
            icon.Root.SetActive(false);
            return icon;
        }

        public void Set(in LiveOpsIconsVisual v)
        {
            _event.Root.SetActive(v.EventTimer != null);
            _event.Picture.color = v.EventWaiting ? DesignTokens.BoosterTileLocked : DesignTokens.EventColors[v.EventColor];
            _event.Check.SetActive(v.EventDone);
            Show(_event, v.EventTimer, v.EventProgress, v.EventMultiplier, v.EventBadge);
        }

        private static void Show(Icon icon, string timer, string progress, string multiplier, bool badge)
        {
            UiKit.SetText(icon.Timer, timer);
            UiKit.SetText(icon.Progress, progress);
            UiKit.SetText(icon.Multiplier, multiplier);
            icon.MultiplierChip.SetActive(multiplier != null);
            icon.Badge.SetActive(badge);
        }
    }

    /// <summary>In the level: how many items of the event's colour are cleared. Each one flies in from its box.</summary>
    public sealed class EventCounterView : MonoBehaviour
    {
        private const float FlySeconds = 0.45f;
        private TextMeshProUGUI _count;
        private RectTransform _icon;
        private Color _color;
        private Transform _over;

        public static EventCounterView Create(Transform parent, Transform over, TextFace face)
        {
            var chip = LiveOpsKit.Picture("EventCounter", parent, BoosterArt.Card, DesignTokens.CounterBack, 0f, 0f, 116f, 50f);
            var rect = chip.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(76f, -372f);   // under the tray, over the room's corner
            var view = chip.gameObject.AddComponent<EventCounterView>();
            view._over = over;
            view._icon = LiveOpsKit.Picture("Item", rect, BoosterArt.Gem, Color.white, -32f, 25f, 46f, 46f).rectTransform;
            view._count = LiveOpsKit.Label("Count", rect, face, null, 30f, DesignTokens.OnColor, true, 24f, 25f, 60f, 44f);
            return view;
        }

        public void Set(int color, string count)
        {
            _color = DesignTokens.EventColors[color];
            _icon.GetComponent<UnityEngine.UI.Image>().color = _color;
            UiKit.SetText(_count, count);
        }

        /// <summary>One item from <paramref name="from"/> (world space); the count changes when it lands.</summary>
        public void Fly(Vector3 from, float wait, string count)
        {
            if (isActiveAndEnabled) StartCoroutine(FlyRoutine(from, wait, count));
            else UiKit.SetText(_count, count);
        }

        private IEnumerator FlyRoutine(Vector3 from, float wait, string count)
        {
            yield return new WaitForSeconds(wait);
            var item = LiveOpsKit.Picture("EventItem", _over, BoosterArt.Gem, _color, 0f, 0f, 46f, 46f).rectTransform;
            Vector3 start = _over.InverseTransformPoint(from), end = _over.InverseTransformPoint(_icon.position);
            for (float t = 0f; t < 1f; t += Time.deltaTime / FlySeconds)
            {
                item.localPosition = Vector3.Lerp(start, end, t * t * (3f - 2f * t)) + new Vector3(0f, 50f * Mathf.Sin(t * Mathf.PI), 0f);
                yield return null;
            }

            Destroy(item.gameObject);
            UiKit.SetText(_count, count);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.16f)
            {
                _icon.localScale = Vector3.one * (1f + 0.3f * Mathf.Sin(t * Mathf.PI));
                yield return null;
            }

            _icon.localScale = Vector3.one;
        }
    }
}
