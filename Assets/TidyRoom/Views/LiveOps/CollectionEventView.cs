using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Game.Views
{
    public enum MilestoneLook { Locked, Active, Done }

    public struct MilestoneVisual
    {
        public string Number;
        public MilestoneLook Look;
        public IReadOnlyList<RewardPart> Reward;
    }

    /// <summary>The Collection Event popup (designer GDD 7.5): the active bar with its reward, the win streak ×1–×5, and the road of
    /// milestones climbing from the first one at the bottom.</summary>
    public sealed class CollectionEventView : LiveOpsPopup
    {
        private const float Height = 1090f, RowHeight = 104f, ListWidth = 520f, ListHeight = 690f, RoadX = -150f, GiftX = 80f;
        private TextMeshProUGUI _timer;
        private UnityEngine.UI.ScrollRect _scroll;
        private RectTransform _rows;
        private GameObject _bubble;

        public EventBarView Bar { get; private set; }
        public event Action InfoPressed;

        public static CollectionEventView Create(Transform parent, TextFace face, string title, string info)
        {
            var view = Create<CollectionEventView>(parent, face, title, Height, closable: true);
            LiveOpsKit.Info(view.Panel, face, info, -Width / 2f + 34f, 24f, () => view.InfoPressed?.Invoke());
            view._timer = LiveOpsKit.Timer(view.Panel, face, 10f, 104f);
            view.Bar = EventBarView.Create(view.Panel, face, 0f, 226f, barFirst: true);
            var back = LiveOpsKit.Picture("Road", view.Panel, BoosterArt.Ui("mint"), Color.white, 0f, 670f, ListWidth + 24f, ListHeight + 24f);
            LiveOpsKit.Picture("Sky", back.transform, BoosterArt.Card, DesignTokens.TrackBack, 0f, (ListHeight + 24f) / 2f - 2f, ListWidth + 6f, ListHeight + 6f);
            (view._scroll, view._rows) = LiveOpsKit.List(view.Panel, 0f, 668f, ListWidth, ListHeight, 0f);
            return view;
        }

        public void SetTimer(string text) => UiKit.SetText(_timer, text);

        /// <param name="scrollTo">The milestone to show in the lower part of the road; -1 leaves the road where it is.</param>
        public void SetMilestones(IReadOnlyList<MilestoneVisual> list, int scrollTo)
        {
            _bubble = null;
            LiveOpsKit.Clear(_rows);
            float all = list.Count * RowHeight + 20f;
            _rows.sizeDelta = new Vector2(ListWidth, all);
            float Y(int i) => all - 10f - (i + 0.5f) * RowHeight;
            for (int i = 1; i < list.Count; i++)
            {
                bool done = list[i - 1].Look == MilestoneLook.Done;
                LiveOpsKit.Picture("Line", _rows, null, DesignTokens.OnColor, RoadX, Y(i) + RowHeight / 2f, 22f, RowHeight);
                LiveOpsKit.Picture("Line", _rows, null, done ? DesignTokens.EventColors[0] : DesignTokens.TrackOff, RoadX, Y(i) + RowHeight / 2f, 12f, RowHeight);
            }

            for (int i = 0; i < list.Count; i++)
            {
                var m = list[i];
                float y = Y(i);
                bool lit = m.Look != MilestoneLook.Locked;
                LiveOpsKit.Picture("Ring", _rows, BoosterArt.Dot, DesignTokens.OnColor, RoadX, y, 68f, 68f);
                var dot = LiveOpsKit.Picture("Dot", _rows, BoosterArt.Dot, lit ? DesignTokens.EventColors[0] : DesignTokens.TrackOff, RoadX, y, 56f, 56f);
                LiveOpsKit.Label(dot.transform, Face, m.Number, 30f, DesignTokens.OnColor, true);
                var plate = LiveOpsKit.Picture("Gift", _rows, BoosterArt.Ui(m.Look == MilestoneLook.Active ? "yellow" : "ribbon"), Color.white, GiftX, y, 240f, RowHeight - 10f);
                if (m.Look == MilestoneLook.Done) LiveOpsKit.Picture("Check", plate.transform, BoosterArt.Check, Color.white, 0f, 44f, 74f, 74f);
                else
                {
                    LiveOpsKit.RewardIcon(plate.rectTransform, Face, m.Reward, 0f, 42f, 72f);
                    if (m.Reward.Count > 1) UiKit.Button(plate, () => ShowParts(m.Reward, y));
                }
            }

            if (scrollTo >= 0) LiveOpsKit.ScrollTo(_scroll, Y(scrollTo) - ListHeight * 0.3f);
        }

        // what a chest holds, over the row until the next tap on it
        private void ShowParts(IReadOnlyList<RewardPart> parts, float y)
        {
            bool same = _bubble != null && Mathf.Approximately(((RectTransform)_bubble.transform).anchoredPosition.y, -y);
            if (_bubble != null) Destroy(_bubble);
            _bubble = same ? null : LiveOpsKit.Bubble(_rows, Face, parts, 0f, y, ListWidth - 20f);
        }
    }
}
