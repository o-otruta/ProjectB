using System;
using UnityEngine;

namespace ProjectB.Data
{
    [CreateAssetMenu(menuName = "ProjectB/Arena Ground Details")]
    public sealed class GroundDetailConfig : ScriptableObject
    {
        [Serializable]
        public sealed class Stamp
        {
            public GameObject[] Prefabs;
            public Vector2 Size = Vector2.one;
            public Vector2 LocalCenter;

            [Tooltip("Pixel rows along local +Z. A dot is transparent. 1–2 are bone, 3–4 are stone.")]
            public string[] Rows;
        }

        /// <summary>Which of the floor's two halo colours a glow takes: _MushroomHalo or _MushroomHaloAlt.</summary>
        public enum HaloTint
        {
            Main = 0,
            Second = 1,
        }

        /// <summary>A soft glow painted on the ground around a prop (glowing mushrooms, crystals, a brazier's fire).</summary>
        [Serializable]
        public sealed class MushroomHalo
        {
            public GameObject Prefab;
            public Vector2 LocalCenter;
            [Min(0f)] public float Radius = 0.9f;
            [Range(0f, 1f)] public float Strength = 0.65f;
            public HaloTint Tint = HaloTint.Main;
        }

        [Min(1)] public float PixelsPerMetre = 4f;
        public Stamp[] Stamps;
        public MushroomHalo[] MushroomHalos;

        /// <summary>Roots creeping out from the base of a prop (trees, stumps, columns), painted into the ground.</summary>
        [Serializable]
        public sealed class RootSource
        {
            public GameObject[] Prefabs;
            [Range(0f, 1f)] public float Chance = 0.5f;
            public Vector2Int Count = new(2, 4);
            [Tooltip("Distance from the pivot where a root leaves the base, metres.")]
            [Min(0f)] public float Start = 0.27f;
            public Vector2 Length = new(0.6f, 1.3f);
            [Tooltip("Width where the root leaves the base, metres; it narrows to a quarter at the tip.")]
            [Min(0f)] public float Width = 0.11f;
            [Range(0f, 1f)] public float BranchChance = 0.5f;
        }

        /// <summary>Fallen sticks lying on the ground around some props.</summary>
        [Serializable]
        public sealed class StickSource
        {
            public GameObject[] Prefabs;
            [Range(0f, 1f)] public float Chance = 0.4f;
            public Vector2Int Count = new(1, 2);
            public Vector2 Distance = new(0.9f, 2.6f);
            public Vector2 Length = new(0.3f, 0.7f);
            [Min(0f)] public float Width = 0.05f;
        }

        public RootSource[] Roots;
        public StickSource[] Sticks;
        [Tooltip("Sideways bend of a root at its tip, metres (random either way).")]
        [Min(0f)] public float RootBend = 0.14f;

        public bool HasRootInk => (Roots != null && Roots.Length > 0) || (Sticks != null && Sticks.Length > 0);
    }
}
