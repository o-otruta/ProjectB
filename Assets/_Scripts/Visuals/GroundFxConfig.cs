using System;
using UnityEngine;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Colour sets. Values after <see cref="FrostDanger"/> are the hero's surfaces and clouds (Sprint 21.7c); they keep
    /// their own fill alpha instead of the field limit, like the poison puddle before them.
    /// </summary>
    public enum GroundFxPalette
    {
        Arcane, Poison, Fire, Ice, Lightning, Gold, Earth, Danger, FrostDanger,
        Water, Tar, ElectrifiedWater, Steam, FireSurface, IceSurface
    }
    public enum GroundFxShape { Disk, Ring, Sector, Capsule, CrackRing }
    /// <summary><see cref="Electric"/>: a soft puddle with a flickering rim and sparks (electrified water and steam, 21.7c).</summary>
    public enum GroundFxMotion { Field, Puddle, Vortex, Outline, Telegraph, Wave, Impact, SoftPuddle, Electric }

    [Serializable]
    public struct GroundFxColors
    {
        public Color Fill;
        public Color Rim;

        public GroundFxColors(Color fill, Color rim)
        {
            Fill = fill;
            Rim = rim;
        }
    }

    [CreateAssetMenu(menuName = "ProjectB/Rendering/Ground FX Config", fileName = "GroundFxConfig")]
    public sealed class GroundFxConfig : ScriptableObject
    {
        public const string DEFAULT_RESOURCE_PATH = "GroundFxConfig";

        public Material material;
        public Material bubbleMaterial;
        [Min(1)] public int capacity = 96;
        [Min(0)] public int dangerReserve = 16;
        [Min(0)] public int maxLargeFills = 2;
        [Min(0.1f)] public float largeRadius = 6f;
        [Tooltip("Radius where ability rims begin to fade. Danger rims retain their full contrast.")]
        [Min(0.1f)] public float rimFadeRadius = 8f;
        [Range(0f, 0.12f)] public float fieldFillLimit = 0.12f;
        [Range(0f, 1f)] public float rimAlphaLimit = 0.85f;
        [Min(0.01f)] public float voxelSize = 0.25f;
        [Min(0.01f)] public float rimWidth = 0.13f;
        [Min(0.01f)] public float waveWidth = 0.28f;
        [Min(0.01f)] public float fieldFadeDuration = 0.16f;
        [Min(0.01f)] public float impactDuration = 0.17f;
        [Min(0.01f)] public float explosionDuration = 0.32f;
        [Min(0.01f)] public float skyfallPulseDuration = 0.18f;
        [Min(0f)] public float floorOffset = 0.025f;
        [Min(1)] public int bubbleCapacity = 64;
        [Min(0.01f)] public float bubbleSize = 0.10f;
        [Range(0f, 1f)] public float bubbleOpacity = 0.65f;
        [Min(0.01f)] public float bubbleLifetime = 0.42f;
        [Min(0f)] public float bubbleSpeed = 0.9f;
        [Range(6, 10)] public int explosionParticles = 8;

        public GroundFxColors arcane = new GroundFxColors(
            new Color(0.25f, 0.10f, 0.52f, 0.12f), new Color(0.62f, 0.43f, 1f, 0.66f));
        public GroundFxColors poison = new GroundFxColors(
            new Color(0.78f, 0.93f, 0.10f, 0.34f), new Color(0.42f, 0.81f, 0.23f, 0.31f));
        public GroundFxColors fire = new GroundFxColors(
            new Color(0.95f, 0.53f, 0.08f, 0.12f), new Color(1f, 0.64f, 0.19f, 0.78f));
        public GroundFxColors ice = new GroundFxColors(
            new Color(0.29f, 0.78f, 0.94f, 0.10f), new Color(0.55f, 0.91f, 1f, 0.60f));
        public GroundFxColors lightning = new GroundFxColors(
            new Color(0.30f, 0.48f, 1f, 0.10f), new Color(0.52f, 0.68f, 1f, 0.72f));
        public GroundFxColors gold = new GroundFxColors(
            new Color(0.92f, 0.71f, 0.20f, 0.10f), new Color(1f, 0.82f, 0.34f, 0.82f));
        public GroundFxColors earth = new GroundFxColors(
            new Color(0.72f, 0.48f, 0.23f, 0.11f), new Color(0.94f, 0.68f, 0.39f, 0.72f));
        public GroundFxColors danger = new GroundFxColors(
            new Color(0.94f, 0.08f, 0.15f, 0.45f), new Color(1f, 0.23f, 0.28f, 0.84f));
        public GroundFxColors frostDanger = new GroundFxColors(
            new Color(0.26f, 0.74f, 0.90f, 0.12f), new Color(1f, 0.23f, 0.28f, 0.78f));
        [Header("Surfaces and clouds (21.7c)")]
        public GroundFxColors water = new GroundFxColors(
            new Color(0.13f, 0.36f, 0.86f, 0.30f), new Color(0.42f, 0.68f, 1f, 0.55f));
        public GroundFxColors tar = new GroundFxColors(
            new Color(0.06f, 0.045f, 0.03f, 0.62f), new Color(0.80f, 0.50f, 0.16f, 0.42f));
        public GroundFxColors electrifiedWater = new GroundFxColors(
            new Color(0.20f, 0.36f, 0.95f, 0.32f), new Color(0.80f, 0.72f, 1f, 0.85f));
        public GroundFxColors steam = new GroundFxColors(
            new Color(0.80f, 0.86f, 0.92f, 0.10f), new Color(0.92f, 0.95f, 1f, 0.30f));
        public GroundFxColors fireSurface = new GroundFxColors(
            new Color(0.95f, 0.42f, 0.06f, 0.30f), new Color(1f, 0.70f, 0.22f, 0.70f));
        public GroundFxColors iceSurface = new GroundFxColors(
            new Color(0.55f, 0.85f, 1f, 0.28f), new Color(0.85f, 0.97f, 1f, 0.65f));
        public Color impactRim = new Color(1f, 0.98f, 0.96f, 0.85f);
        [Tooltip("Initial fraction of an explosion Wave ring's life that flashes bright white on the leading edge (20.10g).")]
        [Range(0f, 0.6f)] public float waveFlashFraction = 0.28f;
        [Tooltip("HDR brightness boost applied to the white explosion rim at t = 0.")]
        [Range(0f, 2f)] public float waveFlashBoost = 1.25f;

        public GroundFxColors GetColors(GroundFxPalette palette) => palette switch
        {
            GroundFxPalette.Arcane => arcane,
            GroundFxPalette.Poison => poison,
            GroundFxPalette.Fire => fire,
            GroundFxPalette.Ice => ice,
            GroundFxPalette.Lightning => lightning,
            GroundFxPalette.Gold => gold,
            GroundFxPalette.Earth => earth,
            GroundFxPalette.Danger => danger,
            GroundFxPalette.FrostDanger => frostDanger,
            GroundFxPalette.Water => water,
            GroundFxPalette.Tar => tar,
            GroundFxPalette.ElectrifiedWater => electrifiedWater,
            GroundFxPalette.Steam => steam,
            GroundFxPalette.FireSurface => fireSurface,
            GroundFxPalette.IceSurface => iceSurface,
            _ => gold
        };
    }

    public struct GroundFxRequest
    {
        public Transform Owner;
        public Vector3 Position;
        public GroundFxShape Shape;
        public GroundFxMotion Motion;
        public GroundFxPalette Palette;
        public float Radius;
        public float InnerRadius;
        public float Length;
        public float AngleDegrees;
        public float YawDegrees;
        public float Duration;

        public GroundFxRequest(Transform owner, Vector3 position, float radius, GroundFxPalette palette,
            GroundFxMotion motion = GroundFxMotion.Field, float duration = 0f)
        {
            this = default;
            Owner = owner;
            Position = position;
            Radius = radius;
            Palette = palette;
            Motion = motion;
            Duration = duration;
        }

        public static GroundFxRequest Capsule(Transform owner, Vector3 start, Vector3 end, float halfWidth, float duration)
        {
            Vector3 direction = end - start;
            direction.y = 0f;
            return new GroundFxRequest(owner, (start + end) * 0.5f, halfWidth, GroundFxPalette.Danger,
                GroundFxMotion.Telegraph, duration)
            {
                Shape = GroundFxShape.Capsule,
                Length = direction.magnitude,
                YawDegrees = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg
            };
        }
    }
}
