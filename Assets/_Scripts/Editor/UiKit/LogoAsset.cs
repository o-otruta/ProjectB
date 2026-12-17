using UnityEditor;
using UnityEngine;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// The game's logo picture (22.8, author's Gemini art 17.12.2026): <c>Assets/_UI/Logo/starlit_horde_logo.png</c>, cropped
    /// from <c>ArtSources/Logo/</c> to the art with a 40 px margin whose glow fades out, 1024 px wide. Shown on the hub and
    /// the loading screen through <see cref="ProjectB.UI.UiTheme.logoSprite"/>. Imported as a crunched sprite (Web: at most
    /// 1024 px) to keep the build small; crunch blocks do not show at hub size.
    /// </summary>
    public static class LogoAsset
    {
        public const string PATH = "Assets/_UI/Logo/starlit_horde_logo.png";
        private const int MAX_SIZE = 1024;
        private const int CRUNCH_QUALITY = 80;

        /// <summary>Applies the import settings (idempotent) and returns the logo sprite, or null if the file is missing.</summary>
        public static Sprite Ensure()
        {
            var importer = AssetImporter.GetAtPath(PATH) as TextureImporter;
            if (importer == null) return null;

            bool dirty = importer.textureType != TextureImporterType.Sprite
                || importer.spriteImportMode != SpriteImportMode.Single
                || importer.mipmapEnabled
                || !importer.alphaIsTransparency
                || importer.maxTextureSize != MAX_SIZE
                || !importer.crunchedCompression
                || importer.compressionQuality != CRUNCH_QUALITY;
            if (dirty)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.maxTextureSize = MAX_SIZE;
                importer.textureCompression = TextureImporterCompression.Compressed;
                importer.crunchedCompression = true;
                importer.compressionQuality = CRUNCH_QUALITY;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(PATH);
        }
    }
}
