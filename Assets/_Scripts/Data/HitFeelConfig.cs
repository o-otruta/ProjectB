using UnityEngine;

namespace ProjectB.Data
{
    /// <summary>How an enemy shows that it was hit (21.11).</summary>
    public enum HitFlashStyle
    {
        Full = 0,
        Soft = 1,
        Rim = 2,
        Off = 3
    }

    [CreateAssetMenu(menuName = "ProjectB/Rendering/Hit Feel Config", fileName = "HitFeelConfig")]
    public sealed class HitFeelConfig : ScriptableObject
    {
        public const string DEFAULT_RESOURCE_PATH = "HitFeelConfig";
        private static HitFeelConfig fallback;
        public static HitFeelConfig Default => fallback != null ? fallback :
            fallback = Resources.Load<HitFeelConfig>(DEFAULT_RESOURCE_PATH) ?? CreateInstance<HitFeelConfig>();

        [Header("Knockback")]
        [Min(0f)] public float directSpeed = 5f;
        [Range(0f, 1f)] public float blastScale = 0.85f;
        [Min(0.01f)] public float fodderMass = 1f;
        [Min(0.01f)] public float regularMass = 1.67f;
        [Min(0.01f)] public float heavyMass = 5.5f;
        [Min(0.01f)] public float knockbackDuration = 0.2f;
        [Min(0f)] public float impulseInterval = 0.08f;
        [Min(0.01f)] public float maxHitSpeed = 7.5f;
        [Min(0.01f)] public float maxScriptedSpeed = 36f;
        [Min(0.01f)] public float pursuitSuppressionSpeed = 0.8f;
        [Min(0f)] public float obstacleMargin = 0.05f;
        [Min(0f)] public float steamBlastDistance = 2.6f;

        [Header("Squash")]
        [Min(0.01f)] public float squashDuration = 0.11f;
        [Min(0f)] public float squashInterval = 0.1f;
        [Range(0f, 0.8f)] public float hitSquash = 0.12f;
        [Range(0f, 0.8f)] public float critSquash = 0.22f;
        [Range(0f, 1f)] public float bossSquashScale = 0.3f;
        [Range(0f, 1f)] public float squashOvershoot = 0.22f;
        [Range(0.1f, 0.9f)] public float squashRecoveryStart = 0.55f;

        [Header("Hit flash (21.11)")]
        [Tooltip("How an enemy shows a hit: Full — the whole model goes white; Soft — the model is lightened part way " +
                 "(no bloom); Rim — only the silhouette lights up, the model and its status hue stay readable; Off — no " +
                 "flash, knockback, squash and numbers carry the hit")]
        public HitFlashStyle hitFlashStyle = HitFlashStyle.Rim;
        [Min(0.01f)] public float hitFlashDuration = 0.08f;
        [Tooltip("An enemy hit again sooner than this does not flash again, so auras and fast multi-hits do not strobe " +
                 "the horde white (0 = every hit flashes)")]
        [Min(0f)] public float hitFlashMinInterval = 0.25f;
        [Tooltip("Soft: how far the model goes towards white at the start of the flash")]
        [Range(0f, 1f)] public float softFlashStrength = 0.45f;
        [Tooltip("Rim: silhouette colour at the start of the flash (HDR, alpha = strength)")]
        [ColorUsage(true, true)] public Color rimFlashColor = new(1.3f, 1.3f, 1.3f, 1f);
        [Tooltip("Rim: rim power at the start of the flash; lower is a wider band")]
        [Range(0.5f, 8f)] public float rimFlashPower = 1.4f;
        [Tooltip("Hit-flash strength on bosses and mini-bosses (19.6): many sources hit them every frame, a full white flash would hide the model")]
        [Range(0f, 1f)] public float bossHitFlash = 0.3f;

        [Header("Debris")]
        public Material debrisMaterial;
        [Min(1)] public int debrisCapacity = 1500;
        [Min(1)] public int debrisFrameBudget = 160;
        [Min(1)] public int fodderDebris = 8;
        [Range(0.1f, 1f)] public float fodderDebrisScale = 0.72f;
        [Min(1)] public int regularDebris = 15;
        [Min(1)] public int heavyDebris = 19;
        [Min(1)] public int miniBossDebris = 24;
        [Min(1)] public int bossDebris = 200;
        public Color eliteDebris = new(0.9f, 0.35f, 1f);
        public Color juggernautDebris = new(1f, 0.76f, 0.18f);
        public Color hasteDebris = new(0.2f, 0.95f, 1f);
        [Range(0f, 1f)] public float eliteColorBlend = 0.38f;
        [Range(0f, 0.99f)] public float debrisShrinkStart = 0.55f;
        public Vector2 debrisLifetime = new(0.28f, 0.52f);
        public Vector2 debrisSize = new(0.11f, 0.22f);
        public Vector2 bossDebrisSize = new(0.24f, 0.48f);
        public Vector2 debrisSpeed = new(1.1f, 3.8f);
        public Vector2 debrisLift = new(2.4f, 4.6f);
        [Min(0f)] public float debrisGravity = 2.2f;
        [Min(0.01f)] public float debrisFallbackRadius = 0.45f;
        [Min(0.01f)] public float debrisFallbackHeight = 1f;
        [Min(0.01f)] public float deathFlashDuration = 0.075f;
        [Min(0.01f)] public float deathFlashMaxHeightScale = 2f;
        [Min(0f)] public float deathFlashSize = 0.50f;
        [Range(0f, 1f)] public float deathFlashLighten = 0.28f;
        [Min(0f)] public float viewportPadding = 0.08f;

        [Header("Ground marks")]
        public Material markMaterial;
        [Range(1, 64)] public int markCapacity = 64;
        [Min(1)] public int marksPerSecond = 12;
        public Vector2 markLifetime = new(10f, 20f);
        [Min(0.01f)] public float markFade = 4f;
        [Min(0f)] public float markMergeDistance = 0.8f;
        [Range(0f, 1f)] public float fodderMarkChance = 0.3f;
        [Tooltip("Floor voxel of scorch and slime stains; bones lie one per two voxels.")]
        [Min(0.01f)] public float markVoxelSize = 0.125f;
        [Min(0f)] public float markFloorOffset = 0.012f;
        public Vector2 markRadius = new(0.45f, 2.2f);
        [Min(0.01f)] public float explosionMarkScale = 0.62f;
        // Marks multiply the floor drawn under them (2 x multiply), so they are lit like the floor: rgb 0.5 keeps the
        // floor, below darkens, above brightens; a = strength.
        [Tooltip("2 x multiply factor of explosion soot (0.5 keeps the floor), a = strength.")]
        public Color scorchMark = new(0.22f, 0.2f, 0.19f, 0.8f);
        [Tooltip("Multiplies the enemy's death colour into the slime stain factor, a = strength.")]
        public Color slimeMark = new(0.75f, 0.75f, 0.75f, 0.45f);
        [Tooltip("2 x multiply factor of the bone pieces (0.5 keeps the floor), a = strength.")]
        public Color boneMark = new(0.95f, 0.9f, 0.78f, 1f);

        [Header("Hit-stop")]
        [Min(0f)] public float eliteStop = 0.045f;
        [Min(0f)] public float miniBossStop = 0.05f;
        [Min(0f)] public float bossStop = 0.06f;
        [Min(0f)] public float barrelStop = 0.05f;
        [Min(0f)] public float ultimateStop = 0.05f;
        [Min(0f)] public float shellStop = 0.04f;
        [Min(0f)] public float stopInterval = 0.5f;
        [Range(0f, 1f)] public float stopTimeFraction = 0.028f;
        [Min(0f)] public float stopBurstBudget = 0.08f;
        [Min(0)] public int bigBarrelChainDepth = 2;
        [Min(0f)] public float bigBarrelRadius = 4.5f;

        [Header("Camera trauma")]
        [Min(0.01f)] public float traumaDecay = 2.5f;
        [Min(0.01f)] public float noiseFrequency = 22f;
        [Min(0f)] public float shakeTranslation = 0.48f;
        [Min(0f)] public float shakeRotation = 3f;
        [Min(0f)] public float legacyIntensityScale = 1.7f;
        [Min(0f)] public float legacyDurationScale = 1.15f;
        [Range(0f, 1f)] public float heroHitTrauma = 0.24f;
        [Range(0f, 1f)] public float heroHitTraumaCap = 0.35f;
        [Min(0f)] public float heroHitShakeInterval = 0.22f;
        [Range(0f, 1f)] public float reducedShakeScale = 0.5f;
    }
}
