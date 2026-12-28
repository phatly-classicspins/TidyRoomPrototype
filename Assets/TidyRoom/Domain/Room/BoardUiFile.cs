using System;

namespace Game.Domain
{
    /// <summary>
    /// What the art board sets for the gameplay screen as a whole, the same on every level; stored in
    /// Resources/Backgrounds/board-ui.json. Plain fields so JsonUtility can read it.
    /// </summary>
    [Serializable]
    public sealed class BoardUiFile
    {
        public const string Schema = "tidyroom-board-ui/v1";
        public const string FileName = "board-ui";
        public const float SmallestBasket = 0.5f;

        public string schema;

        /// <summary>The baskets' size as a part of the full one, which already fills the screen's width; 0 (not set) is full.</summary>
        public float basketScale;

        /// <summary>How far the basket row is moved up (canvas units; below 0: down) from where the prefab has it.</summary>
        public float basketLift;

        /// <summary>The waiting tray's size (1 as the prefab has it; 0 is not set) and how far it is moved up (canvas units).</summary>
        public float trayScale, trayLift;

        /// <summary>The booster row's size (1 as the game has it; 0 is not set) and how far it is moved up (canvas units).</summary>
        public float boosterScale, boosterLift;

        /// <summary><see cref="basketScale"/> as the game should use it: <see cref="SmallestBasket"/> to 1.</summary>
        public float BasketScale => Size(basketScale, 1f);

        /// <summary><see cref="trayScale"/> as the game should use it; full size already fills the screen's width.</summary>
        public float TrayScale => Size(trayScale, 1f);

        /// <summary><see cref="boosterScale"/> as the game should use it.</summary>
        public float BoosterScale => Size(boosterScale, LargestBooster);

        /// <summary><see cref="trayLift"/> as the game should use it: up as long as the baskets still fit between the settings
        /// button and the tray.</summary>
        public float TrayLift => Within(trayLift, -Farthest, 204f - HalfTray * TrayScale - 2f * HalfBasket * BasketScale);

        /// <summary><see cref="basketLift"/> as the game should use it: between the settings button and the tray, wherever the
        /// tray is.</summary>
        public float BasketLift => Within(basketLift, HalfBasket * BasketScale + HalfTray * TrayScale + TrayLift - 129f, 75f - HalfBasket * BasketScale);

        /// <summary><see cref="boosterLift"/> as the game should use it: down to the screen's safe bottom.</summary>
        public float BoosterLift => Within(boosterLift, -16f * BoosterScale, Farthest);

        public const float LargestBooster = 1.15f;
        private const float HalfBasket = 74f, HalfTray = 55f, Farthest = 200f;

        private static float Size(float stored, float largest) => stored > 0f ? Math.Min(largest, Math.Max(SmallestBasket, stored)) : 1f;
        private static float Within(float stored, float low, float high) => Math.Min(high, Math.Max(low, float.IsNaN(stored) ? 0f : stored));
    }
}
