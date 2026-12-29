using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>
    /// Every picture written into Resources/Backgrounds or Resources/Items, by the board's sync or by Import Board Export, imports as one UI
    /// sprite, full size. Backgrounds keep PPU 1 (the rig ruler) and have no mipmaps. An item picture has more pixels than room units, so
    /// that it stays sharp on a phone: its PPU is its pixels per room unit, read from its tap outline (ItemMasks, in room
    /// units), and it has mipmaps for the tray and the boxes, where it is drawn small. A file dropped there by hand gets the same, so no one has to
    /// set it up in the Inspector.
    /// </summary>
    internal sealed class BackdropImportSettings : AssetPostprocessor
    {
        public const string Folder = "Assets/TidyRoom/Resources/Backgrounds/";
        public const string ItemFolder = "Assets/TidyRoom/Resources/Items/";
        private const string MaskFolder = "Assets/TidyRoom/Editor/Levels/ItemMasks/";

        // default order 0 runs after SpriteImportDefaults, which only pins the PPU
        private void OnPreprocessTexture()
        {
            var item = assetPath.StartsWith(ItemFolder, System.StringComparison.Ordinal);
            if (!item && !assetPath.StartsWith(Folder, System.StringComparison.Ordinal)) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = item ? PixelsPerUnit(importer) : 1f;
            importer.mipmapEnabled = item;
            if (item)
            {
                importer.filterMode = FilterMode.Trilinear;
                importer.mipMapBias = -0.5f;   // the sharper of two mip levels
            }

            importer.alphaIsTransparency = true;
            importer.maxTextureSize = 4096;
            importer.textureCompression = TextureImporterCompression.Compressed;
            // a tap counts only on an item's drawn pixels (RoomItemView), which reads the texture
            importer.isReadable = item;
        }

        /// <summary>The picture's long side over its outline's; 1 for a picture without an outline (the drawer's).</summary>
        private float PixelsPerUnit(TextureImporter importer)
        {
            var mask = MaskFolder + Path.GetFileNameWithoutExtension(assetPath) + ".txt";
            if (!File.Exists(mask)) return 1f;
            context.DependsOnSourceAsset(mask);   // a new size on the board changes only the outline
            using var reader = new StreamReader(mask);
            var head = (reader.ReadLine() ?? "").Split(' ');
            if (head.Length != 2 || !int.TryParse(head[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var w) ||
                !int.TryParse(head[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var h) || w <= 0 || h <= 0) return 1f;
            importer.GetSourceTextureWidthAndHeight(out var pw, out var ph);
            return Mathf.Max(pw, ph) / (float)Mathf.Max(w, h);
        }
    }
}
