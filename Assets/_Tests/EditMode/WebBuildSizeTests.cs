using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectB.EditorScripts.Build;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Guards the Web build size savings of 21.8: WebGL builds only the Web quality level, film grain
    /// stays off so its noise textures can be stripped (and come back after the build), and VoxelLit draws its own
    /// depth normals instead of pulling Simple Lit into the build as a fallback; instanced project shaders declare
    /// fixed instance arrays on WebGL so the player compiles each program once.
    /// </summary>
    public class WebBuildSizeTests
    {
        private const string VOXEL_LIT = "ProjectB/VoxelLit";

        [TearDown]
        public void TearDown() => FilmGrainBuildStripper.Restore();

        [Test]
        public void WebGL_BuildsOnlyTheWebQualityLevel()
        {
            // The list SRP gathers for the build: URP strips SSAO, shader variants and pipeline resources by it.
            var assets = new List<RenderPipelineAsset>();
            Assert.IsTrue(BuildTargetExtensions.TryGetRenderPipelineAssets(BuildTarget.WebGL, assets));
            CollectionAssert.AreEqual(new[] { "Web_RPAsset" }, assets.Select(a => a.name).ToArray(),
                "other quality levels bring their renderers (the PC one with SSAO) and shader variants into the Web build");
        }

        [Test]
        public void FilmGrain_IsOffInEveryVolumeProfile()
        {
            Assert.IsNull(FilmGrainBuildStripper.FindActiveFilmGrain(),
                "the build strips the film grain textures; switching grain on fails the build");
        }

        [Test]
        public void StripRenderers_EmptiesGrainTextures_AndRestorePutsThemBack()
        {
            PostProcessData data = AssetDatabase.FindAssets("t:UniversalRendererData", new[] { "Assets" })
                .Select(guid => AssetDatabase.LoadAssetAtPath<UniversalRendererData>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(r => r != null && r.postProcessData != null && r.postProcessData.textures != null)
                .Select(r => r.postProcessData)
                .FirstOrDefault();
            Assert.IsNotNull(data, "a renderer with post-processing data");
            Texture2D[] before = data.textures.filmGrainTex;
            Assume.That(before != null && before.Length > 0, "the editor holds the grain textures");

            Assert.Greater(FilmGrainBuildStripper.StripRenderers(), 0);
            Assert.AreEqual(0, data.textures.filmGrainTex.Length);
            Assert.IsFalse(EditorUtility.IsDirty(data), "the asset on disk keeps its textures");

            FilmGrainBuildStripper.Restore();
            CollectionAssert.AreEqual(before, data.textures.filmGrainTex);
        }

        [TestCase("ProjectB/VoxelLit")]
        [TestCase("ProjectB/GroundFX")]
        [TestCase("ProjectB/GroundMark")]
        [TestCase("ProjectB/IceAuraGround")]
        public void InstancedShaders_UseFixedInstanceArrays_OnWebGLOnly(string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            Assert.IsNotNull(shader, shaderName);
            ShaderData.Pass pass = ShaderUtil.GetShaderData(shader).GetSubshader(0).GetPass(0);

            Assert.AreEqual("32", InstanceArraySize(pass, UnityEditor.Rendering.ShaderCompilerPlatform.GLES3x, BuildTarget.WebGL),
                "WebGL compiles each instanced program twice when the array is left flexible (ProjectBInstancing.hlsl)");
            Assert.AreEqual("2", InstanceArraySize(pass, UnityEditor.Rendering.ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64),
                "other platforms keep the flexible batch size");
        }

        private static string InstanceArraySize(ShaderData.Pass pass, UnityEditor.Rendering.ShaderCompilerPlatform platform, BuildTarget target)
        {
            var variant = pass.PreprocessVariant(
                UnityEditor.Rendering.ShaderType.Vertex, new[] { "INSTANCING_ON" }, platform, target, true);
            Assert.IsTrue(variant.Success, $"{pass.Name} preprocesses for {platform}");
            System.Text.RegularExpressions.Match match = System.Text.RegularExpressions.Regex.Match(
                variant.PreprocessedCode, @"Builtins0Array\s*\[\s*(\d+)\s*\]");
            Assert.IsTrue(match.Success, $"{pass.Name} declares the per-instance builtins for {platform}");
            return match.Groups[1].Value;
        }

        [Test]
        public void VoxelLit_DrawsItsOwnDepthNormals_WithoutFallback()
        {
            Shader voxelLit = Shader.Find(VOXEL_LIT);
            Assert.IsNotNull(voxelLit);
            Assert.IsFalse(ShaderUtil.ShaderHasError(voxelLit));

            var shaderData = ShaderUtil.GetShaderData(voxelLit);
            ShaderData.Subshader subshader = shaderData.GetSubshader(0);
            var lightModes = Enumerable.Range(0, subshader.PassCount)
                .Select(i => subshader.GetPass(i).FindTagValue(new ShaderTagId("LightMode")).name)
                .ToArray();
            CollectionAssert.Contains(lightModes, "DepthNormals", "the PC renderer's SSAO reads depth normals");

            string source = System.IO.File.ReadAllText(AssetDatabase.GetAssetPath(voxelLit));
            StringAssert.Contains("Fallback Off", source, "a fallback shader ships in the Web build with all its variants");
        }
    }
}
