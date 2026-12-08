using UnityEngine;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Sprint 21.7g: short-lived effect lights (burning ground, live current) for <see cref="LocalLightService"/>,
    /// which places them after the hero and boss lights and before the arena lanterns. The writer clears and refills
    /// the buffer every frame; nothing is allocated.
    /// </summary>
    public sealed class EffectLightBuffer
    {
        public const int Capacity = 4;

        private readonly Vector4[] positions = new Vector4[Capacity];
        private readonly Color[] colors = new Color[Capacity];
        private readonly Vector2[] amounts = new Vector2[Capacity];

        public int Count { get; private set; }

        public void Clear() => Count = 0;

        /// <summary>Adds one light; false when the buffer is full or the light is too weak to matter.</summary>
        public bool Add(Vector3 position, float radius, Color color, float intensity, float haze = 0f)
        {
            if (Count >= Capacity || intensity <= 0.001f || radius <= 0f) return false;
            positions[Count] = new Vector4(position.x, position.y, position.z, radius);
            colors[Count] = color;
            amounts[Count] = new Vector2(intensity, haze);
            Count++;
            return true;
        }

        public void Get(int index, out Vector3 position, out float radius, out Color color, out float intensity,
            out float haze)
        {
            Vector4 p = positions[index];
            position = new Vector3(p.x, p.y, p.z);
            radius = p.w;
            color = colors[index];
            intensity = amounts[index].x;
            haze = amounts[index].y;
        }
    }
}
