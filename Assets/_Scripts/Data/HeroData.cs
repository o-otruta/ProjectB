using UnityEngine;
using ProjectB.Data.Combat;

namespace ProjectB.Data
{
    public enum HeroPassiveType
    {
        None = 0,
        MaxHpPercent = 1,
        GlobalDamagePercent = 2,
        MoveSpeedPercent = 3,
        XpAndMagnetPercent = 4
    }

    public enum HeroUltimateType
    {
        Shield = 0,
        MeteorStrike = 1,
        ArrowRain = 2,
        SoulNova = 3
    }

    [CreateAssetMenu(fileName = "HeroData", menuName = "ProjectB/Data/HeroData")]
    public class HeroData : ScriptableObject
    {
        [Header("Identity")]
        public string id = "knight";
        public string heroName = "Knight";
        [Tooltip("Short role tag shown on the hero name plate (Sprint 13), e.g. \"Tank\".")]
        public string role = "Tank";
        [TextArea(2, 4)]
        public string description = "Sturdy warrior firing steady bolts (10 dmg, 2/s, 8m range) and protected by an impenetrable shield.";
        [Header("Localization")]
        public string nameKey;
        public string roleKey;
        public string descriptionKey;
        public string passiveNameKey;
        public string passiveDescriptionKey;
        public string ultimateNameKey;
        public string ultimateDescriptionKey;
        public Sprite icon;
        public bool unlockedByDefault = true;

        [Header("Movement")]
        [Tooltip("Hero base movement speed")]
        public float moveSpeed = 5f;
        
        [Tooltip("Visual model turn speed towards movement direction")]
        public float rotationSpeed = 15f;
        
        [Header("Stats")]
        [Tooltip("Base maximum health before passive and meta bonuses")]
        public int maxHp = 100;

        [Header("Loadout & Visuals")]
        [Tooltip("Optional override for hero starting weapon")]
        public WeaponData startingWeapon;
        [Tooltip("Optional visual model prefab for menu preview / future heroes")]
        public GameObject visualModelPrefab;

        [Header("Passive Ability")]
        public HeroPassiveType passiveType = HeroPassiveType.MaxHpPercent;
        [Tooltip("Percentage bonus value, e.g. 100 = +100%")]
        public float passiveValue = 100f;
        public string passiveName = "Iron Will";
        [TextArea(1, 3)]
        public string passiveDescription = "+100% Max HP\n<b>Weapon:</b> Steady Bolt (10 dmg, 2/s, 8m range)";

        [Header("Ultimate Ability")]
        public HeroUltimateType ultimateType = HeroUltimateType.Shield;
        public string ultimateName = "Aegis Shield";
        [TextArea(1, 3)]
        public string ultimateDescription = "Become completely invulnerable to all damage for 5 seconds.";
        public float ultimateDuration = 5f;
        public float ultimateCooldown = 25f;
        public Sprite ultimateIcon;

        [Header("Ultimate Parameters — Shield (Knight)")]
        [Min(0f)] public float shieldPulseRadius = 4.5f;
        [Min(0f)] public float shieldPulseDamage = 40f;
        [Min(0f)] public float shieldPulseKnockback = 2.5f;

        [Header("Ultimate Parameters — Meteor Strike (Mage)")]
        [Min(1)] public int meteorCount = 6;
        [Min(1f)] public float meteorSearchRadius = 7f;
        [Min(0.5f)] public float meteorExplosionRadius = 3.5f;
        [Min(0f)] public float meteorBaseDamage = 80f;
        [Tooltip("Sprint 21.7d: each meteor touches surfaces with fire and leaves fire over this radius (× area).")]
        [Min(0f)] public float meteorFirePuddleRadius = 2f;
        [Min(0f)] public float meteorFirePuddleDuration = 3f;
        [Tooltip("Sprint 21.18: a burning crater; area bonuses grow it a little and throw small fires round it")]
        public ProjectB.Elements.SurfaceShape meteorFirePuddleShape = ProjectB.Elements.SurfaceShape.Make(
            ProjectB.Elements.SurfaceShapeKind.Scatter, 2, 4, 0.32f, 0.51f, countGrowth: 0.72f, sizeGrowth: 0.1f, reachGrowth: 0.5f)
            .GrowingFromCore(0.3f, 0.25f, 0.3f, 0.5f);

        [Header("Ultimate Parameters — Arrow Rain (Ranger)")]
        [Min(1)] public int arrowRainWaveCount = 3;
        [Min(1f)] public float arrowRainRadius = 8f;
        [Min(0f)] public float arrowRainWaveDamage = 50f;
        [Range(0.1f, 1f)] public float arrowRainSlowFactor = 0.5f;
        [Min(0f)] public float arrowRainSlowDuration = 4.0f;

        [Header("Ultimate Parameters — Soul Nova (Necromancer)")]
        [Min(1)] public int soulNovaBoltCount = 12;
        [Min(0f)] public float soulNovaBaseDamage = 60f;
        [Min(1f)] public float soulNovaRange = 10f;
        [Min(1f)] public float soulNovaSpeed = 16f;
        [Min(0.1f)] public float soulNovaHitRadius = 0.42f;
        [Range(0f, 1f)] public float soulNovaHealPercent = 0.35f;
    }
}
