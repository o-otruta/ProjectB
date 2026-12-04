using UnityEngine;

namespace ProjectB.Arena
{
    /// <summary>
    /// Sprint 20.6: a warm light pool on an arena prop (lantern, brazier). Not a URP light: LocalLightService feeds
    /// the nearest ones to <c>ProjectBLocalLights.hlsl</c>, so floor and units around the prop catch the light.
    /// Warm only (amber / yellow): red is reserved for danger.
    /// </summary>
    public sealed class ArenaLightSource : MonoBehaviour
    {
        [ColorUsage(false)] public Color color = new(1f, 0.8f, 0.55f);
        [Min(0f)] public float intensity = 1.4f;
        [Tooltip("Radius of the light pool, metres.")]
        [Min(0.5f)] public float range = 7f;
        [Tooltip("Light height above the prop pivot, metres (the flame or the lantern glass).")]
        [Min(0f)] public float height = 1.5f;
        [Tooltip("Warm haze on the floor, added regardless of the floor colour (share of the light colour x intensity).")]
        [Range(0f, 0.2f)] public float haze = 0.03f;
        [Tooltip("Share of the intensity that flickers (0 = steady lantern, ~0.2 = open fire).")]
        [Range(0f, 0.5f)] public float flicker;
        [Min(0f)] public float flickerSpeed = 7f;

        private float phase;

        public Vector3 LightPosition => transform.position + new Vector3(0f, height, 0f);

        private void Awake() => phase = (transform.position.x * 0.731f + transform.position.z * 1.37f) % 100f;

        /// <summary>Intensity at <paramref name="time"/> with two-octave flicker, deterministic per prop.</summary>
        public float IntensityAt(float time)
        {
            if (flicker <= 0f) return intensity;
            float t = time * flickerSpeed + phase;
            float n = Mathf.PerlinNoise(t, phase) * 0.7f + Mathf.PerlinNoise(t * 2.7f, phase + 13f) * 0.3f;
            return intensity * (1f + flicker * (n * 2f - 1f));
        }
    }
}
