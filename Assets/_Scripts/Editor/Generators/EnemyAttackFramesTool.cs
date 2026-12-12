using ProjectB.Visuals;
using UnityEditor;
using UnityEngine;

namespace ProjectB.EditorScripts
{
    /// <summary>
    /// 22.3f: puts the attack frames of the first map's enemies (wind-up, then strike; exported with the models in 22.3c)
    /// on the <see cref="VoxelMeshAnimator"/> of each prefab's model. Running it again changes nothing.
    /// </summary>
    public static class EnemyAttackFramesTool
    {
        private const string PrefabFolder = "Assets/_Prefabs/Enemies/";
        private const string ModelFolder = "Assets/_VoxelModels/";

        private static readonly (string prefab, string model, string clip)[] Entries =
        {
            ("GoblinRaider", "GoblinRaider", "Attack"),
            ("OrcCharger", "OrcCharger", "Attack"),
            ("ShieldOrc", "ShieldOrc", "Attack"),
            ("GoblinShooter", "GoblinShooter", "Throw"),
            ("GoblinShaman", "GoblinShaman", "Cast"),
        };

        [MenuItem("ProjectB/Enemies/Assign Attack Frames")]
        public static void AssignAll()
        {
            int changed = 0;
            foreach (var (prefab, model, clip) in Entries)
            {
                if (Assign(prefab, model, clip)) changed++;
            }
            Debug.Log($"[EnemyAttackFrames] {changed} of {Entries.Length} prefabs changed");
        }

        /// <summary>Returns true when the prefab was changed and saved.</summary>
        public static bool Assign(string prefabName, string modelName, string clip)
        {
            Mesh first = LoadMesh($"{ModelFolder}{modelName}/{modelName}_{clip}_00.obj");
            Mesh second = LoadMesh($"{ModelFolder}{modelName}/{modelName}_{clip}_01.obj");
            if (first == null || second == null)
            {
                Debug.LogError($"[EnemyAttackFrames] {modelName}: {clip} frames are not imported");
                return false;
            }

            string path = PrefabFolder + prefabName + ".prefab";
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                Transform visuals = root.transform.Find("Visuals");
                VoxelMeshAnimator animator = visuals != null ? visuals.GetComponentInChildren<VoxelMeshAnimator>(true) : null;
                if (animator == null)
                {
                    Debug.LogError($"[EnemyAttackFrames] {prefabName}: no VoxelMeshAnimator under Visuals");
                    return false;
                }

                var so = new SerializedObject(animator);
                SerializedProperty frames = so.FindProperty("actionFrames");
                if (frames.arraySize == 2 && frames.GetArrayElementAtIndex(0).objectReferenceValue == first &&
                    frames.GetArrayElementAtIndex(1).objectReferenceValue == second)
                {
                    return false;
                }
                frames.arraySize = 2;
                frames.GetArrayElementAtIndex(0).objectReferenceValue = first;
                frames.GetArrayElementAtIndex(1).objectReferenceValue = second;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static Mesh LoadMesh(string objPath)
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(objPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Mesh mesh) return mesh;
            }
            return null;
        }
    }
}
