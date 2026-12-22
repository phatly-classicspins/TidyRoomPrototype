using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Views
{
    /// <summary>Pictures of the Collection Event and the Leaderboard: Squad Sort's UI art (<c>Resources/LiveOps</c>, stand-ins until the
    /// game has its own), and a few drawn in code. White ones are tinted by their Image.</summary>
    internal static partial class BoosterArt
    {
        private static Sprite _card, _dot, _gem, _podium, _avatar, _check;
        private static readonly Dictionary<string, Sprite> Loaded = new Dictionary<string, Sprite>();

        /// <summary>A picture of <c>Resources/LiveOps</c>; the plain plate if it is missing.</summary>
        public static Sprite Ui(string name)
        {
            if (!Loaded.TryGetValue(name, out var sprite) || sprite == null) Loaded[name] = sprite = Resources.Load<Sprite>("LiveOps/" + name);
            return sprite != null ? sprite : Card;
        }

        private static Sprite Sliced(int size, float border, Action<Painter> draw)
        {
            var whole = Paint(size, draw);
            return Sprite.Create(whole.texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 1f, 0, SpriteMeshType.FullRect, Vector4.one * border);
        }

        /// <summary>A white rounded plate (9-slice): rows, buttons, bars and chips.</summary>
        public static Sprite Card => _card ??= Sliced(64, 24f, p => p.Fill((x, y) => Box(x, y, 0f, 0f, 31f, 31f, 20f), Color.white));

        public static Sprite Dot => _dot ??= Paint(96, p => p.Fill((x, y) => Circle(x, y, 0f, 0f, 46f), Color.white));

        /// <summary>One coloured item (white, tinted).</summary>
        public static Sprite Gem => _gem ??= Paint(96, p =>
        {
            Func<float, float, float> body = (x, y) => Box((x + y) * 0.7071f, (x - y) * 0.7071f, 0f, 0f, 30f, 30f, 12f);
            p.Fill((x, y) => body(x, y) - 4f, new Color(0.35f, 0.35f, 0.35f));
            p.Fill(body, Color.white);
            p.Fill((x, y) => Math.Max(body(x, y) + 3f, y + 4f), new Color(0.78f, 0.78f, 0.78f, 0.8f), 8f);
        });

        public static Sprite Podium => _podium ??= Paint(128, p =>
        {
            void Step(float cx, float top, string color)
            {
                float h = (top + 52f) / 2f;
                p.Fill((x, y) => Box(x, y, cx, -52f + h, 20f, h + 3f, 6f), Line);
                p.Fill((x, y) => Box(x, y, cx, -52f + h, 17f, h, 4f), DesignTokens.Hex(color));
            }

            Step(-36f, -8f, "C9D1DA");
            Step(36f, -22f, "D98E4A");
            Step(0f, 16f, "FFC93C");
            p.Fill((x, y) => Circle(x, y, 0f, 40f, 17f), Line);
            p.Fill((x, y) => Circle(x, y, 0f, 40f, 13f), DesignTokens.Hex("FFEF48"));
        });

        /// <summary>A bunny's head (white, on a plate the row tints).</summary>
        public static Sprite Avatar => _avatar ??= Paint(96, p =>
        {
            Func<float, float, float> head = (x, y) => Math.Min(Circle(x, y, 0f, -10f, 25f), Rod(Math.Abs(x), y, 10f, 8f, 13f, 32f, 8f));
            p.Outline(head, 3f, Line);
            p.Fill(head, Color.white);
            p.Fill((x, y) => Rod(Math.Abs(x), y, 10.5f, 14f, 12.5f, 30f, 3.5f), DesignTokens.RibbonShine);
            p.Fill((x, y) => Circle(Math.Abs(x), y, 9f, -7f, 3.5f), Line);
            p.Fill((x, y) => Circle(x, y, 0f, -16f, 3f), DesignTokens.Ribbon);
        });

        public static Sprite Check => _check ??= Paint(64, p =>
        {
            Func<float, float, float> tick = (x, y) => Math.Min(Rod(x, y, -16f, -1f, -5f, -13f, 5f), Rod(x, y, -5f, -13f, 17f, 13f, 5f));
            p.Outline(tick, 5f, Color.white);
            p.Fill(tick, DesignTokens.BoosterPlus);
        });

        public static Sprite Reward(RewardIcon icon) => icon switch
        {
            RewardIcon.Coin => Ui("coin"),
            RewardIcon.Heart => Ui("heart"),
            RewardIcon.Hint => Icon(0),
            RewardIcon.Magnet => Icon(1),
            _ => Icon(2),
        };
    }
}
