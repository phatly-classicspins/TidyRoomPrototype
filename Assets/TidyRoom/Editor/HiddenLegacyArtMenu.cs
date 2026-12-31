using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>
    /// Takes the old SqadSort pictures and mockups off UI parts that are switched off and that no code switches on. A picture on
    /// a hidden part still ships, so each of these made the APK bigger for nothing. The parts and the picture files stay.
    /// </summary>
    /// <remarks>The list was read by hand against the views (2026-12-30). Do not add OutOfSpaceUI's SlotPreview cells, the footer's
    /// "Unselected" icons or LevelUpUI's ExcellentTextImage: their views turn them on at run time.</remarks>
    internal static class HiddenLegacyArtMenu
    {
        private const string Popups = "Assets/Vendor/MoneySort/Source/Game/Prefabs/UI/";
        private const string Squad = "Assets/TidyRoom/Content/UI/SquadTheme/";
        private const string Flick = "Assets/Vendor/MoneySort/Source/Game/Sprite/FlicksortSprite/";
        private const string Sprites = "Assets/TidyRoom/Content/Sprites/";
        private const string Home = "Assets/TidyRoom/Prefabs/Home/HomeView.prefab";
        private const string Hud = "Assets/TidyRoom/Prefabs/Gameplay/GameplayHud.prefab";
        private const string Settings = "Assets/Vendor/MoneySort/Settings/Prefabs/SettingsUI.prefab";
        private const string Restore = "Assets/TidyRoom/Prefabs/UI/RestorePurchaseUI.prefab";

        // prefab, the object that draws the picture, the picture
        private static readonly (string Prefab, string Part, string Picture)[] Targets =
        {
            (Popups + "HomeUI.prefab", "MockupReference", "Assets/~Fake/WFHome.png"),
            (Popups + "LoadingUI.prefab", "Panel", "Assets/~Fake/Loading.png"),
            (Settings, "Panel", "Assets/~Fake/WFSetting.png"),
            (Popups + "ShopUI.prefab", "CloseButton", "Assets/TidyRoom/Content/UI/Settings/MoneySort/c8a04f046a684cd40f5f578ccd0199540a92f2bb.png"),
            (Popups + "ShopUI.prefab", "OpaqueBackdrop", Squad + "Aligned/Native/garden.png"),
            (Home, "OpaqueBackdrop", Squad + "Aligned/Native/shop-background-pink-720x1280.png"),
            (Home, "PoolHomeBackground", Sprites + "bg 2.png"),
            (Restore, "Panel (1)", Squad + "Generated/popup-720x1280.png"),
            (Popups + "PurchaseFailedUI.prefab", "Panel", Squad + "Generated/popup-720x1280.png"),
            (Popups + "PurchaseRewardUI.prefab", "OfferCard", Squad + "Generated/popup-720x1280.png"),
            (Popups + "PurchaseRewardUI.prefab", "Background", Squad + "Generated/popup-552x673.png"),
            (Popups + "PurchaseRewardUI.prefab", "Panel", Squad + "Generated/popup-475x383.png"),
            (Popups + "NoInternetUI.prefab", "Background", Squad + "Generated/popup-552x673.png"),
            (Popups + "OutOfLivesUI.prefab", "Frame", Squad + "Generated/popup-628x618.png"),
            (Popups + "RemoveAdsUI.prefab", "Background", Squad + "Generated/popup-520x744.png"),
            (Popups + "LoseUI.prefab", "Frame", Flick + "804de02a618c9692c8acb73e72ab5da3cacbae11.png"),
            (Popups + "LevelUpUI.prefab", "Content", Sprites + "bg.png"),
            (Popups + "LevelUpUI.prefab", "Sunburst", Flick + "955a430c3d2e3f1592af98b12e86d948d9d26e9c.png"),
            (Popups + "LevelUpUI.prefab", "HeaderRays", "Assets/TidyRoom/Content/UI/Win/Figma/win_rays.png"),
            (Popups + "HomeUI.prefab", "ChipAwayLogo", "Assets/TidyRoom/Content/UI/Loading/title 2.png"),
            (Hud, "HardLevelSlab", Sprites + "TidyRoom/frame_level.png"),
            (Popups + "ErrorUI.prefab", "MockupTopper", Sprites + "top_popup2 1.png"),
            (Popups + "LoseUI.prefab", "MockupTopper", Sprites + "top_popup2 1.png"),
            (Popups + "NoInternetUI.prefab", "MockupTopper", Sprites + "top_popup2 1.png"),
            (Popups + "OutOfLivesUI.prefab", "MockupTopper", Sprites + "top_popup2 1.png"),
            (Popups + "PurchaseFailedUI.prefab", "Ribbon", Sprites + "top_popup2 1.png"),
            (Popups + "SkipLevelUI.prefab", "PoolDuck", Sprites + "top_popup2 1.png"),
            (Settings, "MockupTopper", Sprites + "top_popup1 1.png"),
            (Popups + "LevelUpUI.prefab", "PoolDuck", Sprites + "top_popup1 1.png"),
            (Popups + "OutOfSpaceUI.prefab", "PoolDuck", Sprites + "top_popup1 1.png"),
            (Popups + "RatingUI.prefab", "MockupTopper", Sprites + "top_popup1 1.png"),
        };

        [MenuItem("TidyRoom/Art/Check Hidden Legacy Art")]
        private static void Check() => Run(false);

        [MenuItem("TidyRoom/Art/Remove Hidden Legacy Art")]
        private static void Remove() => Run(true);

        private static void Run(bool write)
        {
            var log = new StringBuilder();
            int found = 0, kept = 0;
            foreach (var prefab in Targets.GroupBy(t => t.Prefab))
            {
                var root = PrefabUtility.LoadPrefabContents(prefab.Key);
                try
                {
                    var changed = false;
                    foreach (var target in prefab)
                    {
                        var hits = root.GetComponentsInChildren<Behaviour>(true)
                            .Where(g => g != null && g.name == target.Part && Drawn(g) is { } drawn &&
                                        AssetDatabase.GetAssetPath(drawn.objectReferenceValue) == target.Picture).ToArray();
                        if (hits.Length == 0) { log.AppendLine($"  not there (already removed?): {prefab.Key} / {target.Part}"); continue; }
                        foreach (var graphic in hits)
                        {
                            // someone has switched it on since, or it belongs to a nested prefab: it stays
                            if (Shows(graphic, root.transform) || PrefabUtility.IsPartOfPrefabInstance(graphic))
                            {
                                kept++;
                                log.AppendLine($"  KEPT, in use or nested: {prefab.Key} / {target.Part}");
                                continue;
                            }

                            found++;
                            log.AppendLine($"  {(write ? "removed" : "would remove")}: {prefab.Key} / {target.Part} <- {target.Picture}");
                            if (!write) continue;
                            var picture = Drawn(graphic);
                            picture.objectReferenceValue = null;
                            picture.serializedObject.ApplyModifiedPropertiesWithoutUndo();
                            changed = true;
                        }
                    }

                    if (changed) PrefabUtility.SaveAsPrefabAsset(root, prefab.Key);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            Debug.Log($"[HiddenArt] {(write ? "Removed" : "Would remove")} {found}, kept {kept}.\n{log}");
        }

        // an Image's sprite or a RawImage's texture, null when it has none; read by property name, as this assembly does not reference uGUI
        private static SerializedProperty Drawn(Behaviour part)
        {
            var data = new SerializedObject(part);
            var picture = data.FindProperty("m_Sprite") ?? data.FindProperty("m_Texture");
            return picture != null && picture.propertyType == SerializedPropertyType.ObjectReference && picture.objectReferenceValue != null ? picture : null;
        }

        // the root's own state does not count: a popup's root may be saved switched off
        private static bool Shows(Behaviour part, Transform root)
        {
            if (!part.enabled) return false;
            for (var t = part.transform; t != null && t != root; t = t.parent)
                if (!t.gameObject.activeSelf) return false;
            return true;
        }
    }
}
