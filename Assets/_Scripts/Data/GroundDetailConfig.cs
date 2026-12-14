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

        [Serializable]
        public sealed class MushroomHalo
        {
            public GameObject Prefab;
            public Vector2 LocalCenter;
            [Min(0f)] public float Radius = 0.9f;
            [Range(0f, 1f)] public float Strength = 0.65f;
        }

        [Min(1)] public float PixelsPerMetre = 4f;
        public Stamp[] Stamps;
        public MushroomHalo[] MushroomHalos;

        public GameObject[] RootPrefabs;
        [Range(0f, 1f)] public float RootChance;
        public Vector2Int RootCount = new(2, 4);
        public Vector2 RootLength = new(0.5f, 1.2f);
        [Min(0f)] public float RootWidth = 0.055f;
        [Min(0f)] public float RootStart = 0.27f;
        [Min(0f)] public float RootBend = 0.12f;
    }
}
