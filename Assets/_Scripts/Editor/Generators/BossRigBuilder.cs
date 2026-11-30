using System;
using System.Collections.Generic;
using System.IO;
using ProjectB.Enemies;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.EditorScripts
{
    /// <summary>
    /// Sprint 19.6: rebuilds a boss prefab's <c>Visuals</c> from a part rig exported by
    /// <c>ArtSources/Blender/voxel_boss_builder.py</c> (one OBJ per part + <c>&lt;Model&gt;_rig.json</c>).
    /// Parts keep their joint pivots, so <see cref="BossRig"/> can animate them procedurally.
    /// </summary>
    public static class BossRigBuilder
    {
        public sealed class Spec
        {
            public string prefabPath;
            public string modelFolder;
            public string modelName;
            public Material templateMaterial;
            public Material templateGlowMaterial;
            public string materialFolder = "Assets/_Materials/Voxels";
            public float colliderRadius;
            public float colliderHeight;
            /// <summary>Optional extra setup on the loaded prefab root, with the base and glow materials (19.6.3).</summary>
            public Action<GameObject, Material, Material> configure;
        }

        [Serializable]
        private sealed class RigPart
        {
            public string name;
            public string mesh;
            public string parent;
            public float[] localPosition;
        }

        [Serializable]
        private sealed class RigFile
        {
            public string model;
            public string palette;
            public RigPart[] parts;
        }

        private static readonly int HeightAo = Shader.PropertyToID("_HeightAO");
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTex = Shader.PropertyToID("_MainTex");
        private static readonly int EmissionMap = Shader.PropertyToID("_EmissionMap");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        [MenuItem("ProjectB/Bosses/Rebuild Golem V2 Prefab")]
        public static void RebuildGolem()
        {
            Build(new Spec
            {
                prefabPath = "Assets/_Prefabs/Enemies/GolemBoss.prefab",
                modelFolder = "Assets/_VoxelModels/GolemV2",
                modelName = "GolemV2",
                templateMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Materials/Voxels/Golem_Mat.mat"),
                templateGlowMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Materials/Voxels/Golem_Glow_Mat.mat"),
                colliderRadius = 2.0f,
                colliderHeight = 5.0f,
            });
        }

        [MenuItem("ProjectB/Bosses/Rebuild Necromancer V2 Prefab")]
        public static void RebuildNecromancer()
        {
            Build(new Spec
            {
                prefabPath = "Assets/_Prefabs/Enemies/NecromancerBoss.prefab",
                modelFolder = "Assets/_VoxelModels/NecromancerV2",
                modelName = "NecromancerV2",
                templateMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Materials/Voxels/Necromancer_Mat.mat"),
                templateGlowMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Materials/Voxels/Necromancer_Glow_Mat.mat"),
                colliderRadius = 1.7f,
                colliderHeight = 6.2f,
            });
        }

        [MenuItem("ProjectB/Bosses/Rebuild Frost Lich V2 Prefab")]
        public static void RebuildFrostLich()
        {
            Build(new Spec
            {
                prefabPath = "Assets/_Prefabs/Enemies/FrostLichBoss.prefab",
                modelFolder = "Assets/_VoxelModels/FrostLichV2",
                modelName = "FrostLichV2",
                templateMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Materials/Voxels/FrostLich_Mat.mat"),
                templateGlowMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Materials/Voxels/FrostLich_Glow_Mat.mat"),
                colliderRadius = 1.7f,
                colliderHeight = 6.2f,
            });
        }

        [MenuItem("ProjectB/Bosses/Rebuild Demon Lord V2 Prefab")]
        public static void RebuildDemonLord()
        {
            Build(new Spec
            {
                prefabPath = "Assets/_Prefabs/Enemies/DemonLordBoss.prefab",
                modelFolder = "Assets/_VoxelModels/DemonLordV2",
                modelName = "DemonLordV2",
                templateMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Materials/Voxels/DemonLord_Mat.mat"),
                templateGlowMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Materials/Voxels/DemonLord_Glow_Mat.mat"),
                colliderRadius = 1.8f,
                colliderHeight = 6.2f,
                configure = ConfigureDemonLordPhase2Glow,
            });
        }

        // Phase 2 swaps the glow sub-mesh to a hotter copy: ~2x emission, shifted from amber to red-orange.
        private static readonly Color DemonEnragedEmission = new Color(4.2f, 2.0f, 1.0f, 1f);

        private static void ConfigureDemonLordPhase2Glow(GameObject root, Material baseMat, Material glowMat)
        {
            const string path = "Assets/_Materials/Voxels/DemonLordV2_GlowEnraged_Mat.mat";
            var hot = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (hot == null)
            {
                hot = new Material(glowMat);
                AssetDatabase.CreateAsset(hot, path);
            }
            else
            {
                hot.CopyPropertiesFromMaterial(glowMat);
            }
            hot.SetColor(EmissionColor, DemonEnragedEmission);
            hot.enableInstancing = true;
            EditorUtility.SetDirty(hot);

            var boss = root.GetComponent<DemonLordBoss>();
            if (boss == null) throw new InvalidOperationException("DemonLordBoss component missing");
            var so = new SerializedObject(boss);
            so.FindProperty("enragedGlowMaterial").objectReferenceValue = hot;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void Build(Spec spec)
        {
            string rigPath = Path.Combine(spec.modelFolder, spec.modelName + "_rig.json").Replace('\\', '/');
            var rig = JsonUtility.FromJson<RigFile>(File.ReadAllText(rigPath));
            if (rig?.parts == null || rig.parts.Length == 0)
                throw new InvalidOperationException($"Rig {rigPath} has no parts");

            var palette = AssetDatabase.LoadAssetAtPath<Texture2D>($"{spec.modelFolder}/{rig.palette}");
            if (palette == null) throw new InvalidOperationException($"Palette {rig.palette} not found in {spec.modelFolder}");
            Material baseMat = EnsureMaterial(spec.templateMaterial, palette, $"{spec.materialFolder}/{spec.modelName}_Mat.mat");
            Material glowMat = EnsureMaterial(spec.templateGlowMaterial, palette, $"{spec.materialFolder}/{spec.modelName}_Glow_Mat.mat");

            GameObject root = PrefabUtility.LoadPrefabContents(spec.prefabPath);
            try
            {
                Transform visuals = root.transform.Find("Visuals");
                if (visuals == null) throw new InvalidOperationException($"{spec.prefabPath} has no Visuals child");

                RemoveRendererComponents(visuals.gameObject);
                for (int i = visuals.childCount - 1; i >= 0; i--)
                    UnityEngine.Object.DestroyImmediate(visuals.GetChild(i).gameObject);
                visuals.localPosition = Vector3.zero;
                visuals.localRotation = Quaternion.identity;
                visuals.localScale = Vector3.one;

                var created = new Dictionary<string, Transform>(StringComparer.Ordinal);
                var pending = new List<RigPart>(rig.parts);
                // Parents may be listed after their children; resolve in passes.
                for (int guard = 0; pending.Count > 0 && guard < 16; guard++)
                {
                    for (int i = pending.Count - 1; i >= 0; i--)
                    {
                        RigPart part = pending[i];
                        Transform parent = visuals;
                        if (!string.IsNullOrEmpty(part.parent) && !created.TryGetValue(part.parent, out parent))
                            continue;
                        created[part.name] = CreatePart(part, parent, spec.modelFolder, baseMat, glowMat, visuals.gameObject.layer);
                        pending.RemoveAt(i);
                    }
                }
                if (pending.Count > 0)
                    throw new InvalidOperationException($"Rig {rigPath}: unresolved parent for {pending[0].name}");

                var rigComponent = visuals.GetComponent<BossRig>() ?? visuals.gameObject.AddComponent<BossRig>();
                rigComponent.EditorAssignParts(created);

                var capsule = root.GetComponent<CapsuleCollider>();
                if (capsule != null && spec.colliderRadius > 0f)
                {
                    capsule.radius = spec.colliderRadius;
                    capsule.height = Mathf.Max(spec.colliderHeight, spec.colliderRadius * 2f);
                    capsule.center = new Vector3(0f, capsule.height * 0.5f, 0f);
                }

                ClearLegacyPoseMeshes(root);
                spec.configure?.Invoke(root, baseMat, glowMat);
                PrefabUtility.SaveAsPrefabAsset(root, spec.prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[BossRigBuilder] {spec.prefabPath} rebuilt from {rigPath} ({rig.parts.Length} parts)");
        }

        private static Transform CreatePart(RigPart part, Transform parent, string folder, Material baseMat, Material glowMat, int layer)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{folder}/{part.mesh}.obj");
            if (mesh == null) throw new InvalidOperationException($"Mesh {folder}/{part.mesh}.obj not found");

            var go = new GameObject(part.name) { layer = layer };
            go.transform.SetParent(parent, false);
            float[] p = part.localPosition;
            go.transform.localPosition = p != null && p.Length == 3 ? new Vector3(p[0], p[1], p[2]) : Vector3.zero;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = mesh.subMeshCount > 1 ? new[] { baseMat, glowMat } : new[] { baseMat };
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
            return go.transform;
        }

        private static Material EnsureMaterial(Material template, Texture2D palette, string path)
        {
            if (template == null) throw new InvalidOperationException($"Template material for {path} is missing");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(template);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.CopyPropertiesFromMaterial(template);
            }
            if (mat.HasProperty(BaseMap)) mat.SetTexture(BaseMap, palette);
            if (mat.HasProperty(MainTex)) mat.SetTexture(MainTex, palette);
            if (mat.HasProperty(EmissionMap) && mat.GetTexture(EmissionMap) != null) mat.SetTexture(EmissionMap, palette);
            // Parts pivot at their joints, so object-space height AO would darken whole limbs.
            if (mat.HasProperty(HeightAo)) mat.SetFloat(HeightAo, 0f);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void RemoveRendererComponents(GameObject go)
        {
            var animator = go.GetComponent<ProjectB.Visuals.VoxelMeshAnimator>();
            if (animator != null) UnityEngine.Object.DestroyImmediate(animator);
            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null) UnityEngine.Object.DestroyImmediate(renderer);
            var filter = go.GetComponent<MeshFilter>();
            if (filter != null) UnityEngine.Object.DestroyImmediate(filter);
        }

        /// <summary>Pose-swap meshes and flipbook links of the single-mesh bosses no longer apply to part rigs.</summary>
        private static void ClearLegacyPoseMeshes(GameObject root)
        {
            ClearFields(root.GetComponent<GolemBoss>(), "bodyMeshFilter", "idleMesh", "slamWindupMesh", "slamImpactMesh");
            ClearFields(root.GetComponent<NecromancerBoss>(), "meshAnimator", "bodyMeshFilter", "castMesh");
            ClearFields(root.GetComponent<FrostLichBoss>(), "meshAnimator", "bodyMeshFilter", "castMesh");
            ClearFields(root.GetComponent<DemonLordBoss>(), "meshAnimator", "bodyMeshFilter", "chargePoseMesh", "castMesh");
        }

        private static void ClearFields(Component component, params string[] fields)
        {
            if (component == null) return;
            var so = new SerializedObject(component);
            foreach (string field in fields)
            {
                SerializedProperty prop = so.FindProperty(field);
                if (prop == null) throw new InvalidOperationException($"{component.GetType().Name} has no field {field}");
                prop.objectReferenceValue = null;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
