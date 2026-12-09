using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// Packs the icons the gameplay HUD draws (abilities, ultimates, the slot lock) into one sprite atlas with the same
    /// look as the loose files: point filter, no mipmaps, uncompressed. Each loose icon is its own texture, and UGUI
    /// cannot batch across textures, so every ability icon used to be a separate HUD draw call (about ten a frame).
    /// Run again after <see cref="VoxelIconGenerator"/> adds icons; it does that itself.
    /// </summary>
    public static class HudIconAtlasBuilder
    {
        public const string ATLAS_PATH = "Assets/_UI/Icons/HudIcons.spriteatlasv2";
        public const string ICON_DIR = "Assets/_UI/Icons/Generated";

        /// <summary>Files of <see cref="ICON_DIR"/> that belong in the atlas.</summary>
        public static bool IsHudIcon(string fileName)
        {
            return fileName.EndsWith(".png")
                && (fileName.StartsWith("ability_") || fileName.StartsWith("ult_") || fileName == "ui_slot_lock.png");
        }

        public static List<Sprite> CollectIcons()
        {
            var sprites = new List<Sprite>();
            if (!Directory.Exists(ICON_DIR)) return sprites;
            string[] files = Directory.GetFiles(ICON_DIR, "*.png");
            System.Array.Sort(files, System.StringComparer.Ordinal);
            foreach (string file in files)
            {
                if (!IsHudIcon(Path.GetFileName(file))) continue;
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(file.Replace('\\', '/'));
                if (sprite != null) sprites.Add(sprite);
            }
            return sprites;
        }

        [MenuItem("ProjectB/UI/Build HUD Icon Atlas")]
        public static void Build()
        {
            List<Sprite> icons = CollectIcons();
            bool exists = File.Exists(ATLAS_PATH);
            SpriteAtlasAsset asset = exists ? SpriteAtlasAsset.Load(ATLAS_PATH) : new SpriteAtlasAsset();

            if (exists)
            {
                var packed = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(ATLAS_PATH);
                Object[] old = packed != null ? packed.GetPackables() : null;
                if (old != null && old.Length > 0) asset.Remove(old);
            }
            asset.Add(icons.ToArray());
            SpriteAtlasAsset.Save(asset, ATLAS_PATH);
            AssetDatabase.ImportAsset(ATLAS_PATH, ImportAssetOptions.ForceUpdate);

            // The settings live on the importer (the .meta), as for UiKit.spriteatlasv2.
            var importer = (SpriteAtlasImporter)AssetImporter.GetAtPath(ATLAS_PATH);
            importer.includeInBuild = true;
            importer.packingSettings = new SpriteAtlasPackingSettings
            {
                blockOffset = 1,
                padding = 4,
                enableRotation = false,
                enableTightPacking = false,
                enableAlphaDilation = true
            };
            importer.textureSettings = new SpriteAtlasTextureSettings
            {
                filterMode = FilterMode.Point,
                generateMipMaps = false,
                readable = false,
                sRGB = true,
                anisoLevel = 0
            };
            TextureImporterPlatformSettings platform = importer.GetPlatformSettings("DefaultTexturePlatform");
            platform.maxTextureSize = 2048;
            platform.format = TextureImporterFormat.RGBA32;
            platform.textureCompression = TextureImporterCompression.Uncompressed;
            platform.crunchedCompression = false;
            importer.SetPlatformSettings(platform);
            importer.SaveAndReimport();

            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(ATLAS_PATH);
            if (atlas != null) SpriteAtlasUtility.PackAtlases(new[] { atlas }, EditorUserBuildSettings.activeBuildTarget);
            Debug.Log($"[HudIconAtlasBuilder] {icons.Count} HUD icons packed into {ATLAS_PATH}.");
        }
    }
}
