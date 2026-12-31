using System;
using UnityEditor;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>
    /// Compresses sprites with mipmaps to ASTC 4x4 on Android and iOS. Unity's importer leaves such a texture as RGBA32 when its
    /// size is not a power of two, even with an ASTC override, so nearly every item picture shipped uncompressed. ASTC itself takes any
    /// size: the finished texture is compressed here, and keeps its size, mipmaps, readability and sprite.
    /// </summary>
    /// <remarks>Only where the importer asks for compression. For an uncompressed sprite choose Compression = None, or override
    /// the platform with an explicit format.</remarks>
    internal sealed class MipmappedSpriteCompression : AssetPostprocessor
    {
        private const string ScopeRoot = "Assets/";
        private const TextureFormat Format = TextureFormat.ASTC_4x4;

        // a new number imports every texture again: raise it when the result changes
        public override uint GetVersion() => 1;

        private void OnPostprocessTexture(Texture2D texture)
        {
            if (!assetPath.StartsWith(ScopeRoot, StringComparison.Ordinal)) return;
            if (texture.mipmapCount <= 1 || texture.format != TextureFormat.RGBA32 && texture.format != TextureFormat.RGB24) return;
            var importer = (TextureImporter)assetImporter;
            if (importer.textureType != TextureImporterType.Sprite) return;

            var target = context.selectedBuildTarget;
            if (target != BuildTarget.Android && target != BuildTarget.iOS) return;
            var platform = importer.GetPlatformTextureSettings(target == BuildTarget.iOS ? "iPhone" : "Android");
            if (platform.overridden && platform.format != TextureImporterFormat.Automatic) return;
            var compression = platform.overridden ? platform.textureCompression : importer.textureCompression;
            if (compression == TextureImporterCompression.Uncompressed) return;

            EditorUtility.CompressTexture(texture, Format, TextureCompressionQuality.Normal);
        }
    }
}
