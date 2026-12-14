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

            [Tooltip("Pixel rows along local +Z. A dot is transparent. 1–2 are bone, 3–4 are stone, 5–6 are wood.")]
            public string[] Rows;
        }

        [Min(1)] public float PixelsPerMetre = 4f;
        public Stamp[] Stamps;
    }
}
