using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectB.EditorScripts.Build
{
    /// <summary>
    /// Keeps URP's ten film grain noise textures (about 1.25 MB of the Web data) out of player builds. Film grain is
    /// off in every volume profile, yet each renderer's <see cref="PostProcessData"/> references all ten textures.
    /// The assets cannot simply be emptied: after every domain reload the editor reloads URP's global texture
    /// resources and each renderer copies them into its PostProcessData again. So the renderers' grain arrays are
    /// emptied in memory for the duration of a build and restored afterwards (also when the build fails).
    /// A build with film grain switched on in any volume profile fails instead of losing the grain silently.
    /// </summary>
    public sealed class FilmGrainBuildStripper : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        private static readonly Dictionary<PostProcessData, Texture2D[]> Removed = new Dictionary<PostProcessData, Texture2D[]>();

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            string profile = FindActiveFilmGrain();
            if (profile != null)
            {
                throw new BuildFailedException(
                    $"Film grain is on in '{profile}', but {nameof(FilmGrainBuildStripper)} removes its textures from the " +
                    "build. Remove the stripper or switch the film grain off.");
            }

            StripRenderers();
            // A failed build skips OnPostprocessBuild; the next editor tick puts the textures back either way.
            EditorApplication.delayCall += Restore;
        }

        public void OnPostprocessBuild(BuildReport report) => Restore();

        /// <summary>Empties the grain textures of every renderer's PostProcessData under Assets, in memory only.</summary>
        public static int StripRenderers()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:UniversalRendererData", new[] { "Assets" }))
            {
                var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(AssetDatabase.GUIDToAssetPath(guid));
                PostProcessData data = renderer != null ? renderer.postProcessData : null;
                if (data == null || data.textures == null || Removed.ContainsKey(data)) continue;
                Removed[data] = data.textures.filmGrainTex;
                data.textures.filmGrainTex = new Texture2D[0];
            }
            return Removed.Count;
        }

        /// <summary>Puts the grain textures back into the renderers' PostProcessData after the build.</summary>
        public static void Restore()
        {
            foreach (KeyValuePair<PostProcessData, Texture2D[]> pair in Removed)
            {
                if (pair.Key != null && pair.Key.textures != null) pair.Key.textures.filmGrainTex = pair.Value;
            }
            Removed.Clear();
        }

        /// <summary>The path of the first volume profile under Assets with an active film grain, or null.</summary>
        public static string FindActiveFilmGrain()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:VolumeProfile", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
                if (profile != null && profile.TryGet(out FilmGrain grain) && grain.active && grain.IsActive()) return path;
            }
            return null;
        }
    }
}
