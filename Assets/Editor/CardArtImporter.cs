using UnityEditor;
using UnityEngine;

namespace TikTokBattleChaos.Editor
{
    /// <summary>
    /// Ensures all custom illustrated card artworks under Assets/Resources/CardArt/
    /// import cleanly as crisp clamped transparent Sprites with zero dark edge fringing.
    /// </summary>
    public sealed class CardArtImporter : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            string path = assetPath.Replace('\\', '/');
            if (!path.Contains("/Resources/CardArt/")) return;

            TextureImporter importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.maxTextureSize = 256;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
        }
    }
}
