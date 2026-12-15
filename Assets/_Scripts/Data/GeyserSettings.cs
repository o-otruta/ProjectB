using System;
using UnityEngine;

namespace ProjectB.Data
{
    [Serializable]
    public sealed class GeyserSettings
    {
        public bool Enabled;
        public GameObject VentPrefab;
        public Material SteamMaterial;
        [Tooltip("Vent count per hectare of arena with this snow cover.")]
        public Vector2 DensityPerHectare = new(11.5f, 17.3f);
        [Min(0f)] public float SafeRadius = 14f;
        [Min(0f)] public float MinSpacing = 12f;
        [Min(0f)] public float VentClearance = 1.15f;
        public Vector2 IdleSeconds = new(7f, 11f);
        [Min(0.05f)] public float WarningSeconds = 1f;
        [Min(0.05f)] public float EruptionSeconds = 0.5f;
        [Min(0.1f)] public float Radius = 2f;
        [Min(0.1f)] public float IceRadius = 2.5f;
        [Min(0.1f)] public float IceSeconds = 4f;
        [Min(0f)] public float EffectMargin = 5f;
        public Color SteamTint = new(0.67f, 0.88f, 1f, 0.58f);
        [Min(0f)] public float SteamOriginHeight = 0.28f;
        [Min(0f)] public float SteamSpread = 0.36f;
        [Min(0f)] public float ShakeDistance = 0.065f;
        public GeyserSteam IdleSteam = new(0.55f, 1, 0.45f, new(0.42f, 0.72f), new(0.7f, 1.6f), new(0.5f, 0.8f));
        public GeyserSteam WarningSteam = new(0.10f, 1, 0.70f, new(0.42f, 0.72f), new(0.7f, 1.6f), new(0.5f, 0.8f));
        public GeyserSteam EruptionSteam = new(0.035f, 3, 1f, new(0.8f, 1.45f), new(4.5f, 8.2f), new(0.4f, 0.66f));
    }

    [Serializable]
    public struct GeyserSteam
    {
        [Min(0.01f)] public float Interval;
        [Min(0)] public int Count;
        [Range(0f, 1f)] public float Opacity;
        public Vector2 Size;
        public Vector2 RiseSpeed;
        public Vector2 Lifetime;

        public GeyserSteam(float interval, int count, float opacity, Vector2 size, Vector2 riseSpeed, Vector2 lifetime)
        {
            Interval = interval;
            Count = count;
            Opacity = opacity;
            Size = size;
            RiseSpeed = riseSpeed;
            Lifetime = lifetime;
        }
    }
}
