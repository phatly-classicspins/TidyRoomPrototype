using UnityEngine;
using UnityEngine.UI;

namespace Game.Views
{
    /// <summary>A part whose art takes no taps (the tray, a box) gets one invisible sheet behind its children, so a tap on it
    /// reaches its click handler. Its buttons still take their own taps: they are drawn after it.</summary>
    internal static class TapArea
    {
        private const string Name = "TapArea";

        public static void Ensure(RectTransform parent)
        {
            if (parent == null || parent.Find(Name) != null) return;   // a copied view already has one
            var sheet = new GameObject(Name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            var rect = sheet.rectTransform;
            rect.SetParent(parent, false);
            rect.SetAsFirstSibling();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            sheet.color = Color.clear;   // draws nothing; a raycast does not look at the colour
        }
    }
}
