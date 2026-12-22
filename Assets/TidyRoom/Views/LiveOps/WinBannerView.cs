using System;
using System.Collections;
using UnityEngine;

namespace Game.Views
{
    /// <summary>The Collection banner at the foot of the Level Complete screen: it slides in, then the level's items fill the bar.</summary>
    public sealed class WinBannerView : MonoBehaviour
    {
        private const float Height = 236f;
        private RectTransform _rect;
        private EventBarView _bar;

        public static WinBannerView Create(Transform parent, TextFace face, string title)
        {
            var root = LiveOpsKit.Stretch("WinBanner", parent);
            root.anchorMax = new Vector2(1f, 0f);
            root.offsetMin = new Vector2(-30f, -30f);
            root.offsetMax = new Vector2(30f, Height);
            var view = root.gameObject.AddComponent<WinBannerView>();
            view._rect = root;
            var back = root.gameObject.AddComponent<UnityEngine.UI.Image>();
            back.sprite = BoosterArt.Ui("plate");
            back.type = UnityEngine.UI.Image.Type.Sliced;
            back.raycastTarget = true;
            var tab = LiveOpsKit.Picture("Title", root, BoosterArt.Ui("ribbon"), Color.white, 0f, -4f, 300f, 76f);
            LiveOpsKit.Label(tab.transform, face, title, 34f, DesignTokens.OnColor, true, margin: new Vector4(24f, 2f, 24f, 12f));
            view._bar = EventBarView.Create(root, face, 0f, 118f, barFirst: false);
            return view;
        }

        public void Play(EventBarVisual before, int to, EventBarVisual after, Action filled)
        {
            _bar.Set(before);
            StartCoroutine(Run(before, to, after, filled));
        }

        private IEnumerator Run(EventBarVisual before, int to, EventBarVisual after, Action filled)
        {
            var place = _rect.anchoredPosition;
            yield return LiveOpsKit.Tween(0.3f, t => _rect.anchoredPosition = place + new Vector2(0f, -(Height + 60f) * (1f - t) * (1f - t)));
            yield return _bar.Play(before, to, after, 0.5f, filled);
        }
    }
}
