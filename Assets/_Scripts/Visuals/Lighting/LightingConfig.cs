using UnityEngine;

namespace ProjectB.Visuals
{
    /// <summary>Sprint 19.7 (D3): the arena lighting presets and the one a run starts with.</summary>
    [CreateAssetMenu(fileName = "LightingConfig", menuName = "ProjectB/Visuals/Lighting Config")]
    public sealed class LightingConfig : ScriptableObject
    {
        public const string ResourcePath = "LightingConfig";

        public LightingPreset[] presets;
        [Min(0)] public int defaultPreset;
        [Tooltip("Priority of the runtime grading volume over the scene's Global Volume.")]
        public float gradingPriority = 10f;

        public int Count => presets != null ? presets.Length : 0;

        public LightingPreset Get(int index) =>
            Count == 0 ? null : presets[Mathf.Clamp(index, 0, Count - 1)];
    }
}
