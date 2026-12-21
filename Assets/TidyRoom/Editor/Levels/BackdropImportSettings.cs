using UnityEditor;

namespace Game.Editor
{
    /// <summary>
    /// Every picture written into Resources/Backgrounds or Resources/Items, by the board's sync or by Import Board Export, imports as one UI
    /// sprite at PPU 1 (the rig ruler), full size, no mipmaps. A file dropped there by hand gets the same, so no one has to
    /// set it up in the Inspector.
    /// </summary>
    internal sealed class BackdropImportSettings : AssetPostprocessor
    {
        public const string Folder = "Assets/TidyRoom/Resources/Backgrounds/";
        public const string ItemFolder = "Assets/TidyRoom/Resources/Items/";

        // default order 0 runs after SpriteImportDefaults, which only pins the PPU
        private void OnPreprocessTexture()
        {
            var item = assetPath.StartsWith(ItemFolder, System.StringComparison.Ordinal);
            if (!item && !assetPath.StartsWith(Folder, System.StringComparison.Ordinal)) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 1f;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.maxTextureSize = 4096;
            importer.textureCompression = TextureImporterCompression.Compressed;
            // a tap counts only on an item's drawn pixels (RoomItemView), which reads the texture
            importer.isReadable = item;
        }
    }
}
