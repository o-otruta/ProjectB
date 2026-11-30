using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Sprint 19.6: part rig of a boss model (one transform per voxel part, pivoted at its joint).
    /// Lives on the boss's <c>Visuals</c> child. Built by <c>BossRigBuilder</c>; procedural animation is added in 19.6.4.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BossRig : MonoBehaviour
    {
        [Serializable]
        public struct PartRef
        {
            public string name;
            public Transform transform;
        }

        [SerializeField] private PartRef[] parts = Array.Empty<PartRef>();

        public int PartCount => parts.Length;

        public Transform GetPart(string partName)
        {
            for (int i = 0; i < parts.Length; i++)
            {
                if (string.Equals(parts[i].name, partName, StringComparison.Ordinal)) return parts[i].transform;
            }
            return null;
        }

#if UNITY_EDITOR
        public void EditorAssignParts(IReadOnlyDictionary<string, Transform> map)
        {
            var list = new List<PartRef>(map.Count);
            foreach (var pair in map) list.Add(new PartRef { name = pair.Key, transform = pair.Value });
            list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            parts = list.ToArray();
        }
#endif
    }
}
