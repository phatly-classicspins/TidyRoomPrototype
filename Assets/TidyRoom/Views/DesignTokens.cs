using UnityEngine;

namespace Game.Views
{
    /// <summary>The SKU's single source of visual truth (rule #17, G21): the colours, text sizes and durations the views draw with
    /// in code. Everything authored in a prefab stays there.</summary>
    public static class DesignTokens
    {
        public static Color Hex(string rrggbb, float alpha = 1f)
        {
            if (!ColorUtility.TryParseHtmlString("#" + rrggbb, out var c)) c = Color.magenta;
            c.a = alpha;
            return c;
        }

        /// <summary>D-126 / D-127: every dim — popup backdrops (prefabs) and tutorials — sits at 240/255.</summary>
        public const float PopupDim = 240f / 255f;
        public static readonly Color Scrim = Hex("000000", PopupDim);
        public static readonly Color Ink = Hex("5A3415");
        public static readonly Color InkSoft = Hex("9A6A3F");
        public static readonly Color Secondary = Hex("E8613C");
        public static readonly Color OnColor = Color.white;
        /// <summary>D-069: the countdown under the Home Starter Pack icon (Money Sort HomeUI "TimerText").</summary>
        public static readonly Color MsTimer = Hex("FFEF48");
        /// <summary>The booster bar (designer GDD 1.5): the tile, a locked tile, the count badge and the "+" badge when none is left;
        /// the Hint dims the room this dark around its circle.</summary>
        public static readonly Color BoosterTile = Hex("56B9FF");
        public static readonly Color BoosterTileLocked = Hex("A9B3BD");
        public static readonly Color BoosterBadge = Hex("F0433A");
        public static readonly Color BoosterPlus = Hex("43B84F");
        public static readonly Color HintDim = Hex("1B1006", 0.72f);
        /// <summary>Designer GDD 1.2 / 3.2: the glow round an item held or flashing (it lies on the one tapped), the "+20" a box shows
        /// when the tray fills it, and the "Combo ×n!" under it.</summary>
        public static readonly Color ItemGlow = Hex("FFF06A", 0.95f);
        public static readonly Color Ribbon = Hex("E8476A"), RibbonShine = Hex("FF9DB2");
        public static readonly Color ScorePop = OnColor;
        public static readonly Color ComboPop = Hex("FFEF48");

        public const float TypeCount = 40f, TypeHud = 44f, TypeCombo = 58f, TypeDisplay = 84f, TypeLogo = 150f;

        public static class Motion
        {
            public const float TabFade = 0.2f;   // Home ⇄ Shop footer tab: the Shop page fades in / out over Home, the footer stays put
        }
    }
}
