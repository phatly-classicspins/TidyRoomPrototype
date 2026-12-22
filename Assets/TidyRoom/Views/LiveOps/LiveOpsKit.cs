using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Views
{
    public enum RewardIcon { Coin, Heart, Hint, Magnet, ExtraBasket }

    /// <summary>One thing a reward pays: its picture and its amount, localized.</summary>
    public readonly struct RewardPart
    {
        public readonly RewardIcon Icon;
        public readonly string Text;
        public RewardPart(RewardIcon icon, string text) { Icon = icon; Text = text; }
    }

    /// <summary>The screen's own font, taken from one of its authored labels, with that label's outline.</summary>
    public readonly struct TextFace
    {
        public readonly TMP_FontAsset Font;
        public readonly Material Outline;
        public TextFace(TMP_Text from) { Font = from.font; Outline = from.fontSharedMaterial; }
    }

    /// <summary>Builders for the event and leaderboard popups, in canvas units: (x, y) is a node's centre, from the middle of its
    /// parent's top edge, y down.</summary>
    internal static class LiveOpsKit
    {
        public static RectTransform Node(string name, Transform parent, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
            return rect;
        }

        public static RectTransform Stretch(string name, Transform parent)
        {
            var rect = Node(name, parent, 0f, 0f, 0f, 0f);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        public static Image Picture(string name, Transform parent, Sprite sprite, Color color, float x, float y, float w, float h)
        {
            var image = Node(name, parent, x, y, w, h).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            var border = sprite != null ? sprite.border : Vector4.zero;
            image.type = border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            // a plate smaller than its corners: shrink them evenly, so round ends stay round
            if (image.type == Image.Type.Sliced && w > 0f && h > 0f)
                image.pixelsPerUnitMultiplier = Mathf.Max(1f, (border.y + border.w) / h, (border.x + border.z) / w);
            return image;
        }

        /// <summary>Text that fills its parent, inset by <paramref name="margin"/> (left, top, right, bottom).</summary>
        public static TextMeshProUGUI Label(Transform parent, TextFace face, string text, float size, Color color, bool outlined,
            TextAlignmentOptions align = TextAlignmentOptions.Center, Vector4 margin = default)
        {
            var label = Stretch("Text", parent).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = face.Font;
            label.fontSharedMaterial = outlined ? face.Outline : face.Font.material;
            label.fontSize = label.fontSizeMax = size;
            label.fontSizeMin = size * 0.6f;
            label.enableAutoSizing = true;
            label.color = color;
            label.alignment = align;
            label.margin = margin;
            label.raycastTarget = false;
            label.enableWordWrapping = false;
            label.text = text ?? string.Empty;
            return label;
        }

        public static TextMeshProUGUI Label(string name, Transform parent, TextFace face, string text, float size, Color color, bool outlined,
            float x, float y, float w, float h, TextAlignmentOptions align = TextAlignmentOptions.Center) =>
            Label(Node(name, parent, x, y, w, h), face, text, size, color, outlined, align);

        public static Button Button(string name, Transform parent, TextFace face, string text, string plate, float x, float y, float w, float h, Action pressed)
        {
            var back = Picture(name, parent, BoosterArt.Ui(plate), Color.white, x, y, w, h);
            Label(back.transform, face, text, h * 0.46f, DesignTokens.OnColor, true, margin: new Vector4(16f, 2f, 16f, h * 0.1f));
            return UiKit.Button(back, pressed);
        }

        /// <summary>The round "i".</summary>
        public static Button Info(Transform parent, TextFace face, string text, float x, float y, Action pressed)
        {
            var plate = Picture("Info", parent, BoosterArt.Ui("yellow"), Color.white, x, y, 64f, 66f);
            Label(plate.transform, face, text, 38f, DesignTokens.OnColor, true, margin: new Vector4(4f, 0f, 4f, 6f));
            return UiKit.Button(plate, pressed);
        }

        /// <summary>The countdown: a dark pill with a clock on its left end.</summary>
        public static TextMeshProUGUI Timer(Transform parent, TextFace face, float x, float y)
        {
            var pill = Picture("Timer", parent, BoosterArt.Ui("pill"), Color.white, x, y, 210f, 52f);
            Picture("Clock", pill.transform, BoosterArt.Ui("clock"), Color.white, -94f, 24f, 57f, 65f);
            return Label(pill.transform, face, null, 28f, DesignTokens.OnColor, true, margin: new Vector4(42f, 0f, 14f, 6f));
        }

        /// <summary>A picture that covers its parent, cropped rather than stretched.</summary>
        public static void Cover(Transform parent, Sprite sprite)
        {
            var image = Stretch("Ground", parent).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            var fit = image.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectRatio = sprite.rect.width / sprite.rect.height;
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        }

        /// <summary>One frame-by-frame move of <paramref name="seconds"/>, given 0 → 1 (the last call is 1).</summary>
        public static IEnumerator Tween(float seconds, Action<float> step)
        {
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / seconds)
            {
                step(t);
                yield return null;
            }

            step(1f);
        }

        public static float Smooth(float t) => t * t * (3f - 2f * t);

        /// <summary>One small picture from a node to another, along a bow, under <paramref name="over"/>.</summary>
        public static IEnumerator Fly(RectTransform over, Sprite sprite, Color color, float size, Transform from, Transform to, float wait, float seconds, Action landed)
        {
            yield return new WaitForSecondsRealtime(wait);
            if (from == null || to == null) yield break;
            var item = Picture("Fly", over, sprite, color, 0f, 0f, size, size).rectTransform;
            Vector3 start = over.InverseTransformPoint(from.position) + new Vector3(UnityEngine.Random.Range(-24f, 24f), UnityEngine.Random.Range(-16f, 16f), 0f);
            float bow = UnityEngine.Random.Range(-90f, 90f);
            yield return Tween(seconds, t =>
            {
                if (item == null || to == null) return;
                item.localPosition = Vector3.Lerp(start, over.InverseTransformPoint(to.position), Smooth(t)) + new Vector3(bow * Mathf.Sin(t * Mathf.PI), 0f, 0f);
            });
            if (item != null) UnityEngine.Object.Destroy(item.gameObject);
            landed?.Invoke();
        }

        public static IEnumerator Punch(Transform node, float by)
        {
            yield return Tween(0.22f, t => { if (node != null) node.localScale = Vector3.one * (1f + by * Mathf.Sin(t * Mathf.PI)); });
        }

        /// <summary>The reward's pictures with their amounts, side by side around <paramref name="x"/>.</summary>
        public static RectTransform Rewards(Transform parent, TextFace face, IReadOnlyList<RewardPart> parts, float x, float y, float icon)
        {
            var root = Node("Rewards", parent, x, y, 0f, icon);
            float gap = icon * 0.16f, width = -gap * 2f;
            var labels = new List<(TextMeshProUGUI Text, float Width)>();
            foreach (var part in parts)
            {
                Picture("Icon", root, BoosterArt.Reward(part.Icon), Color.white, 0f, icon / 2f, icon, icon);
                var text = Label("Amount", root, face, part.Text, icon * 0.58f, DesignTokens.Ink, false, 0f, icon / 2f, 10f, icon, TextAlignmentOptions.Left);
                text.enableAutoSizing = false;
                float w = text.GetPreferredValues(part.Text).x + 2f;
                labels.Add((text, w));
                width += icon + gap + w + gap * 2f;
            }

            float at = -width / 2f;
            for (int i = 0; i < labels.Count; i++)
            {
                var picture = (RectTransform)root.GetChild(i * 2);
                var holder = (RectTransform)root.GetChild(i * 2 + 1);
                picture.anchoredPosition = new Vector2(at + icon / 2f, -icon / 2f);
                at += icon + gap;
                holder.sizeDelta = new Vector2(labels[i].Width, icon);
                holder.anchoredPosition = new Vector2(at + labels[i].Width / 2f, -icon / 2f);
                at += labels[i].Width + gap * 2f;
            }

            return root;
        }

        /// <summary>A reward in little room: its one picture with the amount over its foot, or a chest for several.</summary>
        public static RectTransform RewardIcon(RectTransform parent, TextFace face, IReadOnlyList<RewardPart> parts, float x, float y, float size)
        {
            var root = Node("Reward", parent, x, y, size, size);
            if (parts.Count > 1) { Picture("Chest", root, BoosterArt.Ui("chest"), Color.white, 0f, size / 2f, size * 1.25f, size * 1.05f); return root; }
            Picture("Icon", root, BoosterArt.Reward(parts[0].Icon), Color.white, 0f, size * 0.42f, size * 0.88f, size * 0.88f);
            Label("Amount", root, face, parts[0].Text, size * 0.42f, DesignTokens.OnColor, true, 0f, size * 0.84f, size * 1.7f, size * 0.46f);
            return root;
        }

        /// <summary>What a chest or a gift holds, on a plate over its row.</summary>
        public static GameObject Bubble(Transform parent, TextFace face, IReadOnlyList<RewardPart> parts, float x, float y, float w)
        {
            var plate = Picture("Bubble", parent, BoosterArt.Ui("plate"), Color.white, x, y, w, 88f);
            Rewards(plate.transform, face, parts, 0f, 41f, parts.Count > 3 ? 38f : 46f);
            return plate.gameObject;
        }

        /// <summary>A vertical list: the content node to fill, <paramref name="contentHeight"/> tall.</summary>
        public static (ScrollRect Scroll, RectTransform Content) List(Transform parent, float x, float y, float w, float h, float contentHeight)
        {
            var view = Node("List", parent, x, y, w, h);
            view.gameObject.AddComponent<RectMask2D>();
            view.gameObject.AddComponent<CanvasRenderer>();
            view.gameObject.AddComponent<HitArea>().raycastTarget = true;   // drags between the rows too
            var content = Node("Content", view, 0f, 0f, w, contentHeight);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            var scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.viewport = view;
            scroll.content = content;
            return (scroll, content);
        }

        /// <summary>Scroll so that <paramref name="y"/> of the content is in the middle, as far as the ends allow.</summary>
        public static void ScrollTo(ScrollRect scroll, float y)
        {
            float view = scroll.viewport.rect.height, most = Mathf.Max(0f, scroll.content.sizeDelta.y - view);
            scroll.content.anchoredPosition = new Vector2(0f, Mathf.Clamp(y - view / 2f, 0f, most));
        }

        public static void Clear(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }
        }
    }

    /// <summary>The win streak ×1–×5 (designer GDD 7.5, 7.6): one strip, the multiplier in use lit.</summary>
    public sealed class StreakStrip
    {
        private readonly TextFace _face;
        private readonly RectTransform _root;
        private readonly float _width, _height;

        /// <summary>The lit step: what the level collected flies out of it.</summary>
        public RectTransform Lit { get; private set; }

        internal StreakStrip(Transform parent, TextFace face, float x, float y, float w, float h)
        {
            _face = face; _width = w; _height = h;
            _root = LiveOpsKit.Picture("Streak", parent, BoosterArt.Ui("plate"), Color.white, x, y, w, h).rectTransform;
        }

        public void Set(string[] steps, int lit)
        {
            LiveOpsKit.Clear(_root);
            float each = (_width - 12f) / Mathf.Max(1, steps.Length), mid = _height * 0.47f;
            for (int i = 0; i < steps.Length; i++)
            {
                float x = -(_width - 12f) / 2f + each * (i + 0.5f);
                bool on = i == lit;
                RectTransform cell;
                if (on) Lit = cell = LiveOpsKit.Picture("Step", _root, BoosterArt.Ui("yellow"), Color.white, x, mid, each + 4f, _height * 1.02f).rectTransform;
                else cell = LiveOpsKit.Node("Step", _root, x, mid, each, _height);
                LiveOpsKit.Label(cell, _face, steps[i], _height * (on ? 0.5f : 0.44f), on ? DesignTokens.OnColor : DesignTokens.Ink, on, margin: new Vector4(4f, 0f, 4f, on ? 4f : 0f));
                if (i > 0 && !on && i != lit + 1)
                    LiveOpsKit.Picture("Line", _root, null, DesignTokens.StripLine, x - each / 2f, mid, 3f, _height * 0.5f);
            }
        }
    }

    /// <summary>A popup of the event or the leaderboard, built in code: the dim, the panel, its title and the close button. It opens with
    /// a small pop.</summary>
    public abstract class LiveOpsPopup : MonoBehaviour
    {
        protected const float Width = 640f;
        protected TextFace Face;
        protected RectTransform Panel;

        public event Action ClosePressed;

        protected static T Create<T>(Transform parent, TextFace face, string title, float height, bool closable) where T : LiveOpsPopup
        {
            var root = LiveOpsKit.Stretch(typeof(T).Name, parent);
            var dim = LiveOpsKit.Stretch("Dim", root).gameObject.AddComponent<Image>();
            dim.color = DesignTokens.Scrim;
            dim.raycastTarget = true;
            var view = root.gameObject.AddComponent<T>();
            view.Face = face;
            var panel = LiveOpsKit.Picture("Panel", root, BoosterArt.Ui("panel"), Color.white, 0f, 0f, Width, height);
            panel.raycastTarget = true;
            view.Panel = panel.rectTransform;
            view.Panel.anchorMin = view.Panel.anchorMax = new Vector2(0.5f, 0.5f);
            view.Panel.anchoredPosition = Vector2.zero;
            var ribbon = LiveOpsKit.Picture("Title", view.Panel, BoosterArt.Ui("ribbon"), Color.white, 0f, 10f, 470f, 112f);
            LiveOpsKit.Label(ribbon.transform, face, title, 48f, DesignTokens.OnColor, true, margin: new Vector4(34f, 6f, 34f, 18f));
            if (closable)
                UiKit.Button(LiveOpsKit.Picture("Close", view.Panel, BoosterArt.Ui("close"), Color.white, Width / 2f - 30f, 22f, 80f, 82f), () => view.ClosePressed?.Invoke());
            return view;
        }

        private void OnEnable() => StartCoroutine(Pop());

        private IEnumerator Pop()
        {
            yield return null;   // the panel is built right after the component is added
            yield return LiveOpsKit.Tween(0.22f, t =>
            {
                float back = 1f - t;
                Panel.localScale = Vector3.one * (1f - back * back * 0.3f + 0.05f * Mathf.Sin(t * Mathf.PI));
            });
        }
    }
}
