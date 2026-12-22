using System;
using UnityEngine;

namespace Game.Views
{
    /// <summary>The how-to card: a picture, two lines and OK. The event's picture: its items fill a bar that pays; the
    /// Leaderboard's: the podium.</summary>
    public sealed class HowToView : LiveOpsPopup
    {
        public event Action OkPressed;

        public static HowToView Create(Transform parent, TextFace face, string title, string text, string ok, bool podium)
        {
            const float height = 640f;
            var view = Create<HowToView>(parent, face, title, height, closable: true);
            view.ClosePressed += () => view.OkPressed?.Invoke();
            var frame = LiveOpsKit.Picture("Picture", view.Panel, BoosterArt.Ui("mint"), Color.white, 0f, 200f, 440f, 220f).transform;
            if (podium)
            {
                LiveOpsKit.Picture("Rays", frame, BoosterArt.Ui("rays"), Color.white, 0f, 104f, 210f, 210f);
                LiveOpsKit.Picture("Podium", frame, BoosterArt.Podium, Color.white, 0f, 104f, 170f, 170f);
            }
            else
            {
                LiveOpsKit.Picture("Item", frame, BoosterArt.Gem, DesignTokens.EventColors[2], -150f, 78f, 70f, 70f);
                LiveOpsKit.Picture("Item", frame, BoosterArt.Gem, DesignTokens.EventColors[2], -105f, 52f, 70f, 70f);
                LiveOpsKit.Picture("Item", frame, BoosterArt.Gem, DesignTokens.EventColors[2], -100f, 100f, 70f, 70f);
                LiveOpsKit.Picture("Reward", frame, BoosterArt.Ui("coin"), Color.white, 130f, 74f, 100f, 102f);
                LiveOpsKit.Picture("Bar", frame, BoosterArt.Ui("pill"), Color.white, 20f, 160f, 240f, 50f);
                LiveOpsKit.Picture("Fill", frame, BoosterArt.Card, DesignTokens.EventColors[2], -24f, 157f, 140f, 33f);
                LiveOpsKit.Picture("Item", frame, BoosterArt.Gem, DesignTokens.EventColors[2], -96f, 158f, 74f, 74f);
            }

            var body = LiveOpsKit.Label("Body", view.Panel, face, text, 32f, DesignTokens.Ink, false, 0f, 406f, 500f, 180f);
            body.enableWordWrapping = true;
            LiveOpsKit.Button("Ok", view.Panel, face, ok, "green", 0f, height - 96f, 270f, 92f, () => view.OkPressed?.Invoke());
            return view;
        }
    }
}
