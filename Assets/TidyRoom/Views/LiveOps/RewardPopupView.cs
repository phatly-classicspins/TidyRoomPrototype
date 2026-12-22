using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Views
{
    /// <summary>A result with its reward and one button: the event's end, the round's final rank, or just news (no reward).</summary>
    public sealed class RewardPopupView : LiveOpsPopup
    {
        public event Action ActionPressed;

        public static RewardPopupView Create(Transform parent, TextFace face, string title, string body, IReadOnlyList<RewardPart> reward, string action, bool podium)
        {
            bool gift = reward != null && reward.Count > 0;
            float height = gift ? 640f : 520f;
            var view = Create<RewardPopupView>(parent, face, title, height, closable: false);
            LiveOpsKit.Picture("Rays", view.Panel, BoosterArt.Ui("rays"), Color.white, 0f, 165f, 260f, 260f);
            LiveOpsKit.Picture("Picture", view.Panel, podium ? BoosterArt.Podium : BoosterArt.Ui("chest"), Color.white, 0f, 160f, 170f, 170f);
            var text = LiveOpsKit.Label("Body", view.Panel, face, body, 36f, DesignTokens.Ink, false, 0f, 310f, 520f, 110f);
            text.enableWordWrapping = true;
            if (gift) LiveOpsKit.Rewards(view.Panel, face, reward, 0f, 425f, reward.Count > 3 ? 48f : 62f);
            LiveOpsKit.Button("Action", view.Panel, face, action, "green", 0f, height - 96f, 300f, 92f, () => view.ActionPressed?.Invoke());
            return view;
        }
    }
}
