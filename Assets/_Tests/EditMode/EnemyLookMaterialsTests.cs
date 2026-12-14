using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// 21.9: regular enemies write hit flash, rim, heal glow and status tint into per-enemy material copies, so they stay
    /// on the SRP Batcher; a MaterialPropertyBlock would send each enemy to the slow per-draw path. Bosses keep the block.
    /// </summary>
    public class EnemyLookMaterialsTests
    {
        private const string VoxelLitShaderName = "ProjectB/VoxelLit";
        private readonly List<Object> spawned = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = spawned.Count - 1; i >= 0; i--)
            {
                if (spawned[i] != null) Object.DestroyImmediate(spawned[i]);
            }
            spawned.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            spawned.Add(obj);
            return obj;
        }

        private EnemyBase SpawnEnemy(string prefabPath)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.IsNotNull(prefab, prefabPath);
            var go = Track(Object.Instantiate(prefab));
            var enemy = go.GetComponent<EnemyBase>();
            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.hp = 100;
            data.contactDamage = 5;
            enemy.Initialize(data, null, null, new GameEventBus(), 1f);
            return enemy;
        }

        private void TrackCopies(EnemyLookMaterials look)
        {
            for (int i = 0; i < look.CopyCount; i++) Track(look.GetCopy(i));
        }

        [Test]
        public void RegularEnemy_WritesLookIntoOwnMaterials_WithoutPropertyBlock()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Enemies/GoblinShooter.prefab");
            Material source = prefab.transform.Find("Visuals").GetComponent<MeshRenderer>().sharedMaterial;
            float sourceFlash = source.GetFloat("_HitFlash");
            Color sourceRim = source.GetColor("_RimColor");

            EnemyBase enemy = SpawnEnemy("Assets/_Prefabs/Enemies/GoblinShooter.prefab");
            var look = enemy.GetComponent<EnemyLookMaterials>();
            Assert.IsNotNull(look, "Regular enemies get per-enemy look materials");
            Assert.IsTrue(look.IsBound);
            TrackCopies(look);

            var mr = enemy.transform.Find("Visuals").GetComponent<MeshRenderer>();
            Material copy = mr.sharedMaterial;
            Assert.AreNotSame(source, copy, "The renderer draws a per-enemy copy, not the prefab material");
            Assert.AreEqual(source.shader, copy.shader);

            // The full white flash writes _HitFlash; the shipped style (Rim) is covered by HitFlashStyles_* below.
            HitFeelConfig feel = HitFeelConfig.Default;
            HitFlashStyle style = feel.hitFlashStyle;
            feel.hitFlashStyle = HitFlashStyle.Full;
            try
            {
                enemy.TakeDamage(10);
                Assert.IsTrue(enemy.IsHitFlashing);
                Assert.IsFalse(mr.HasPropertyBlock(), "A property block would take the enemy off the SRP Batcher");
                Assert.AreEqual(1f, copy.GetFloat("_HitFlash"), 0.01f);
                Assert.AreEqual(sourceFlash, source.GetFloat("_HitFlash"), 0.0001f, "The prefab material is never written");
            }
            finally
            {
                feel.hitFlashStyle = style;
            }

            enemy.MakeElite(EliteArchetype.Juggernaut, null);
            Color rim = copy.GetColor("_RimColor");
            Assert.Greater(rim.a, 0.5f);
            Assert.Greater(rim.r, 0.8f);
            Assert.AreEqual(sourceRim, source.GetColor("_RimColor"), "Elite rim stays on the copy");

            // Pool reuse: Initialize clears the look back to the source values.
            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.hp = 100;
            enemy.Initialize(data, null, null, new GameEventBus(), 1f);
            Assert.AreSame(copy, mr.sharedMaterial, "Pool reuse keeps the same copy");
            Assert.AreEqual(sourceFlash, copy.GetFloat("_HitFlash"), 0.0001f);
            Assert.AreEqual(source.GetColor("_RimColor"), copy.GetColor("_RimColor"));
            Assert.AreEqual(source.GetColor("_BaseColor"), copy.GetColor("_BaseColor"));
        }

        [Test]
        public void HitFlashStyles_OffSkips_SoftDims_RimLightsTheRim_AndTheGapLimitsRestarts()
        {
            HitFeelConfig feel = HitFeelConfig.Default;
            HitFlashStyle style = feel.hitFlashStyle;
            float interval = feel.hitFlashMinInterval;
            try
            {
                EnemyBase enemy = SpawnEnemy("Assets/_Prefabs/Enemies/GoblinShooter.prefab");
                // The flash fades in the tick, which runs only with a target.
                var data = Track(ScriptableObject.CreateInstance<EnemyData>());
                data.hp = 100;
                Transform hero = Track(new GameObject("Hero")).transform;
                hero.position = new Vector3(40f, 0f, 0f);
                enemy.Initialize(data, hero, null, new GameEventBus(), 1f);
                var look = enemy.GetComponent<EnemyLookMaterials>();
                TrackCopies(look);
                Material copy = enemy.transform.Find("Visuals").GetComponent<MeshRenderer>().sharedMaterial;
                float restFlash = copy.GetFloat("_HitFlash");
                feel.hitFlashMinInterval = 0f;

                feel.hitFlashStyle = HitFlashStyle.Off;
                enemy.TakeDamage(1);
                Assert.IsFalse(enemy.IsHitFlashing, "Off: no flash at all");
                Assert.AreEqual(restFlash, copy.GetFloat("_HitFlash"), 0.0001f);

                feel.hitFlashStyle = HitFlashStyle.Soft;
                enemy.TakeDamage(1);
                Assert.AreEqual(feel.softFlashStrength, copy.GetFloat("_HitFlash"), 0.01f, "Soft: a partial whitening");
                enemy.Tick(1f);
                Assert.IsFalse(enemy.IsHitFlashing);

                feel.hitFlashStyle = HitFlashStyle.Rim;
                enemy.TakeDamage(1);
                Assert.IsTrue(enemy.IsHitFlashing);
                Assert.AreEqual(restFlash, copy.GetFloat("_HitFlash"), 0.0001f, "Rim: the body is not whitened");
                Color rim = copy.GetColor("_RimColor");
                Assert.AreEqual(feel.rimFlashColor.r, rim.r, 0.01f);
                Assert.AreEqual(feel.rimFlashPower, copy.GetFloat("_RimPower"), 0.01f);
                enemy.Tick(1f);
                Assert.IsFalse(enemy.IsHitFlashing);

                feel.hitFlashStyle = HitFlashStyle.Full;
                feel.hitFlashMinInterval = 10f;
                enemy.TakeDamage(1);
                Assert.IsFalse(enemy.IsHitFlashing, "The gap since the last flash has not passed");
                feel.hitFlashMinInterval = 0f;
                enemy.TakeDamage(1);
                Assert.IsTrue(enemy.IsHitFlashing);
                Assert.AreEqual(1f, copy.GetFloat("_HitFlash"), 0.01f);
            }
            finally
            {
                feel.hitFlashStyle = style;
                feel.hitFlashMinInterval = interval;
            }
        }

        [Test]
        public void FrozenEnemy_IsDrawnAsIce_AndPoolReuseClearsTheIce()
        {
            EnemyBase enemy = SpawnEnemy("Assets/_Prefabs/Enemies/GoblinShooter.prefab");
            var look = enemy.GetComponent<EnemyLookMaterials>();
            TrackCopies(look);
            Material copy = enemy.transform.Find("Visuals").GetComponent<MeshRenderer>().sharedMaterial;
            Assert.AreEqual(0f, copy.GetFloat("_StatusIce"), 0.0001f);

            enemy.ApplyEnvironmentElement(ProjectB.Elements.Element.Water, ProjectB.Elements.ElementOwner.Hero);
            Assert.AreEqual(0f, copy.GetFloat("_StatusIce"), 0.0001f, "Wet is a tint, not ice");
            enemy.ApplyEnvironmentElement(ProjectB.Elements.Element.Frost, ProjectB.Elements.ElementOwner.Hero);
            Assert.IsTrue(enemy.IsFrozen, "Frost on a wet enemy freezes it at once");
            Assert.AreEqual(1f, copy.GetFloat("_StatusIce"), 0.0001f, "A frozen enemy is drawn as ice");

            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.hp = 100;
            enemy.Initialize(data, null, null, new GameEventBus(), 1f);
            Assert.AreEqual(0f, copy.GetFloat("_StatusIce"), 0.0001f, "Pool reuse melts the ice");
        }

        [Test]
        public void Boss_KeepsPropertyBlock()
        {
            EnemyBase boss = SpawnEnemy("Assets/_Prefabs/Enemies/GolemBoss.prefab");
            Assert.IsTrue(boss.IsBoss);
            Assert.IsNull(boss.GetComponent<EnemyLookMaterials>(), "Boss death proxies copy the boss property block");

            boss.TakeDamage(1);
            bool anyBlock = false;
            foreach (var mr in boss.GetComponentsInChildren<MeshRenderer>(true)) anyBlock |= mr.HasPropertyBlock();
            Assert.IsTrue(anyBlock, "Boss hit flash still goes through the property block");
        }

        [Test]
        public void Bind_SharesOneCopyPerSourceMaterial()
        {
            Shader shader = Shader.Find(VoxelLitShaderName);
            var matA = Track(new Material(shader));
            var matB = Track(new Material(shader));
            var root = Track(new GameObject("LookRoot"));
            var renderers = new Renderer[3];
            for (int i = 0; i < renderers.Length; i++)
            {
                var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
                part.transform.SetParent(root.transform, false);
                renderers[i] = part.GetComponent<MeshRenderer>();
            }
            renderers[0].sharedMaterials = new[] { matA, matB };
            renderers[1].sharedMaterial = matA;
            renderers[2].sharedMaterial = matB;

            var look = root.AddComponent<EnemyLookMaterials>();
            look.Bind(renderers);
            TrackCopies(look);

            Assert.AreEqual(2, look.CopyCount, "Parts that share a material share its copy");
            Assert.AreSame(renderers[0].sharedMaterials[0], renderers[1].sharedMaterial);
            Assert.AreSame(renderers[0].sharedMaterials[1], renderers[2].sharedMaterial);
            Assert.AreNotSame(matA, renderers[1].sharedMaterial);

            look.Bind(renderers);
            Assert.AreEqual(2, look.CopyCount, "A second Bind is ignored");
        }

        [Test]
        public void Apply_And_Clear_DoNotAllocate()
        {
            Shader shader = Shader.Find(VoxelLitShaderName);
            var mat = Track(new Material(shader));
            mat.EnableKeyword("_EMISSION");
            var go = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            var look = go.AddComponent<EnemyLookMaterials>();
            look.Bind(new Renderer[] { renderer });
            TrackCopies(look);

            Color rim = new Color(1f, 0.5f, 0.2f, 1f);
            Color tint = new Color(0.4f, 0.8f, 1f, 0.7f);
            // Warm-up: first property writes may grow the material's native property sheet.
            look.Apply(Color.white, rim, 2.1f, 1f, tint, true, Color.red);
            look.Clear();

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 100; i++)
            {
                float flash = 1f - i * 0.01f;
                look.Apply(Color.white, rim, 2.1f, flash, tint, (i & 1) == 0, Color.red);
                look.ApplyBaseColor(new Color(1f, flash, flash, 1f));
                look.Clear();
            }
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, "Look writes run on every hit flash frame and must not allocate");

            Material copy = look.GetCopy(0);
            Assert.AreEqual(mat.GetColor("_EmissionColor"), copy.GetColor("_EmissionColor"), "Clear restores emission");
            Assert.AreEqual(0f, copy.GetFloat("_HitFlash"), 0.0001f);
        }

        [Test]
        public void Apply_SkipsUnchangedLook_AndRestoresEmissionWhenGlowEnds()
        {
            Shader shader = Shader.Find(VoxelLitShaderName);
            var mat = Track(new Material(shader));
            mat.SetColor("_EmissionColor", new Color(0.2f, 0.3f, 0.4f, 1f));
            var go = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            var look = go.AddComponent<EnemyLookMaterials>();
            look.Bind(new Renderer[] { renderer });
            TrackCopies(look);
            Material copy = look.GetCopy(0);

            look.Apply(Color.white, Color.clear, 2.6f, 0.5f, Color.clear, true, Color.green);
            Assert.AreEqual(Color.green, copy.GetColor("_EmissionColor"));

            // An outside write is not undone by an identical Apply: proof that unchanged looks are skipped.
            copy.SetFloat("_HitFlash", 0.9f);
            look.Apply(Color.white, Color.clear, 2.6f, 0.5f, Color.clear, true, Color.green);
            Assert.AreEqual(0.9f, copy.GetFloat("_HitFlash"), 0.0001f);

            look.Apply(Color.white, Color.clear, 2.6f, 0.25f, Color.clear, false, default);
            Assert.AreEqual(0.25f, copy.GetFloat("_HitFlash"), 0.0001f);
            Assert.AreEqual(mat.GetColor("_EmissionColor"), copy.GetColor("_EmissionColor"), "Glow end restores emission");

            // Base colour alone after a clear: the next full Apply must still write everything.
            look.Clear();
            look.ApplyBaseColor(Color.red);
            look.Apply(Color.red, Color.clear, 2.6f, 0f, Color.clear, false, default);
            Assert.AreEqual(Color.red, copy.GetColor("_BaseColor"));
        }

        [Test]
        public void Apply_WritesOnlyTheValuesThatChanged()
        {
            Shader shader = Shader.Find(VoxelLitShaderName);
            var mat = Track(new Material(shader));
            var go = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            var look = go.AddComponent<EnemyLookMaterials>();
            look.Bind(new Renderer[] { renderer });
            TrackCopies(look);
            Material copy = look.GetCopy(0);
            Color tint = new Color(0.4f, 0.8f, 1f, 0.7f);

            look.Apply(Color.white, Color.clear, 2.6f, 1f, tint, false, default);

            // Outside writes to the values that stay the same survive a hit flash step: only _HitFlash is written.
            copy.SetColor("_BaseColor", Color.magenta);
            copy.SetColor("_StatusTint", Color.yellow);
            look.Apply(Color.white, Color.clear, 2.6f, 0.5f, tint, false, default);
            Assert.AreEqual(0.5f, copy.GetFloat("_HitFlash"), 0.0001f);
            Assert.AreEqual(Color.magenta, copy.GetColor("_BaseColor"));
            Assert.AreEqual(Color.yellow, copy.GetColor("_StatusTint"));

            // A value that does change is written.
            look.Apply(Color.white, Color.clear, 2.6f, 0.5f, Color.clear, false, default);
            Assert.AreEqual(Color.clear, copy.GetColor("_StatusTint"));

            // After Clear the next Apply writes the whole look again.
            look.Clear();
            copy.SetColor("_BaseColor", Color.magenta);
            look.Apply(Color.white, Color.clear, 2.6f, 0.5f, Color.clear, false, default);
            Assert.AreEqual(Color.white, copy.GetColor("_BaseColor"));
        }

        [Test]
        public void VoxelLit_IsSrpBatcherCompatible()
        {
            Shader shader = Shader.Find(VoxelLitShaderName);
            Assert.IsNotNull(shader);
            MethodInfo codeMethod = typeof(ShaderUtil).GetMethod("GetSRPBatcherCompatibilityCode",
                BindingFlags.NonPublic | BindingFlags.Static);
            MethodInfo reasonMethod = typeof(ShaderUtil).GetMethod("GetSRPBatcherCompatibilityIssueReason",
                BindingFlags.NonPublic | BindingFlags.Static);
            if (codeMethod == null || reasonMethod == null) Assert.Inconclusive("ShaderUtil SRP Batcher API not found");

            // The code is only known after the shader has been rendered once: draw it in a preview scene.
            bool previousAsync = EditorSettings.asyncShaderCompilation;
            EditorSettings.asyncShaderCompilation = false;
            var preview = EditorSceneManager.NewPreviewScene();
            var target = new RenderTexture(32, 32, 24);
            var material = new Material(shader);
            try
            {
                var cameraGo = new GameObject("SrpCheckCamera");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cameraGo, preview);
                var camera = cameraGo.AddComponent<Camera>();
                camera.scene = preview;
                camera.targetTexture = target;
                camera.transform.position = new Vector3(0f, 0f, -3f);
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cube, preview);
                cube.GetComponent<MeshRenderer>().sharedMaterial = material;

                // Right after another shader is reimported the editor may not have the code yet
                // ("Not initialized"): that says nothing about compatibility, so draw again and,
                // if it never settles, report the run as inconclusive instead of failing it.
                int code = 0;
                string reason = string.Empty;
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    camera.Render();
                    code = (int)codeMethod.Invoke(null, new object[] { shader, 0 });
                    reason = (string)reasonMethod.Invoke(null, new object[] { shader, 0, code });
                    if (code == 0 || !IsNotInitialized(reason)) break;
                }
                if (code != 0 && IsNotInitialized(reason))
                    Assert.Inconclusive($"The SRP Batcher code of VoxelLit is not known yet: {reason}");
                Assert.AreEqual(0, code,
                    $"VoxelLit must stay SRP Batcher compatible (one UnityPerMaterial layout in every pass): {reason}");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
                EditorSettings.asyncShaderCompilation = previousAsync;
                target.Release();
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(material);
            }
        }

        static bool IsNotInitialized(string reason) =>
            reason != null && reason.StartsWith("Not initialized", System.StringComparison.OrdinalIgnoreCase);
    }
}
