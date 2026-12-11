using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>
    /// Sprint 21.7g, 21.18: how surfaces look — one <c>ProjectB/ElementSurface</c> material per kind, the map window
    /// and animation of the puddle cells, the particles above them (pixel flames, voxel embers, sparks, toxic fumes, drops) and the lights of burning
    /// ground and live current. Colours of the puddles themselves live in the materials.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectB/Elements/Surface Visual Config", fileName = "SurfaceVisualConfig")]
    public sealed class SurfaceVisualConfig : ScriptableObject
    {
        public const string DEFAULT_RESOURCE_PATH = "SurfaceVisualConfig";

        [Header("Materials (ProjectB/ElementSurface, one per kind)")]
        public Material fireMaterial;
        public Material waterMaterial;
        public Material iceMaterial;
        public Material electrifiedWaterMaterial;
        public Material poisonMaterial;
        public Material tarMaterial;

        [Header("Shape")]
        [Tooltip("Height of the surface meshes above the floor, metres")]
        [Min(0f)] public float height = 0.02f;
        [Tooltip("Cells (0.5 m) along each side of the map window around the camera that the puddles are drawn from; a multiple of 16, larger than the widest view (boss fights zoom out)")]
        [Range(64, 256)] public int mapWindowCells = 160;

        [Header("Edge")]
        [Tooltip("The hero's puddles fade out over a band this wide, metres, centred on their border (half opaque on it); 0 = a crisp edge with a light rim")]
        [Min(0f)] public float softEdge = 1.2f;
        [Tooltip("The same for enemy puddles; 0 = a crisp edge. The pulsing red danger outline stays crisp on the border either way: it is the only thing that tells them from the hero's own")]
        [Min(0f)] public float dangerSoftEdge = 1.2f;
        [Tooltip("Share of the light rim (the burning front of fire) kept in a soft edge, spread over the fade; 0 = none")]
        [Range(0f, 1f)] public float softEdgeRim = 0f;

        [Header("Animation")]
        [Tooltip("A new puddle cell splashes out over this time")]
        [Min(0.01f)] public float growSeconds = 0.24f;
        [Tooltip("A drying cell shrinks away over this time before it is gone")]
        [Min(0.01f)] public float fadeSeconds = 0.5f;
        [Tooltip("Cross-fade when a puddle turns into another kind (water under current, current running out)")]
        [Min(0.01f)] public float restyleSeconds = 0.3f;
        [Tooltip("A new or transformed puddle flares for this long")]
        [Min(0.01f)] public float flashSeconds = 0.45f;

        [Header("Particles")]
        [Tooltip("Additive pixel flames: a horizontal flipbook of flame frames (ProjectB/ElementGlowParticle)")]
        public Material flameMaterial;
        [Tooltip("Frames in the flame flipbook (one row)")]
        [Min(1)] public int flameSheetFrames = 8;
        [Tooltip("Width of a flame sprite relative to its height (frame aspect)")]
        [Range(0.2f, 2f)] public float flameAspect = 0.6667f;
        [Tooltip("Additive glowing cubes: embers")]
        public Material glowCubeMaterial;
        [Tooltip("Additive glowing dots: embers, sparks, fumes")]
        public Material glowDotMaterial;
        [Tooltip("Opaque cubes: drops from popping poison and tar bubbles")]
        public Material dropMaterial;
        [Min(16)] public int particleCapacity = 512;
        [Tooltip("Particles emitted per frame at most, over all surfaces and kinds")]
        [Min(1)] public int particlesPerFrame = 48;
        [Tooltip("Flame columns per square metre of burning ground; each emits a stack of rising voxel flames")]
        [Min(0f)] public float flameSourcesPerSquareMetre = 0.9f;
        [Range(1, 32)] public int maxFlameSources = 14;
        [Tooltip("A flame column moves to a new spot after this long, seconds")]
        public Vector2 flameSourceLife = new(0.7f, 1.4f);
        [Tooltip("Flames one column emits per second")]
        [Min(0f)] public float flamesPerSource = 4.5f;
        [Min(0f)] public float maxFlamesPerSecond = 90f;
        [Tooltip("Height of a flame sprite, metres")]
        public Vector2 flameSize = new(0.38f, 0.58f);
        public Vector2 flameLifetime = new(0.5f, 0.85f);
        public Vector2 flameSpeed = new(0.25f, 0.5f);
        [Min(0f)] public float embersPerSquareMetre = 1.3f;
        public Vector2 emberSize = new(0.07f, 0.12f);
        public Vector2 emberLifetime = new(0.9f, 1.6f);
        public Vector2 sparkBurstInterval = new(0.06f, 0.16f);
        public Vector2Int sparksPerBurst = new(3, 6);
        public Vector2 sparkSize = new(0.05f, 0.09f);
        public Vector2 sparkLifetime = new(0.18f, 0.34f);
        public Vector2 sparkSpeed = new(2.5f, 4.5f);
        [Min(0f)] public float fumesPerSquareMetre = 0.5f;
        public Vector2 fumeSize = new(0.45f, 0.8f);
        public Vector2 fumeLifetime = new(1.3f, 2f);
        [Min(0f)] public float poisonDropsPerSquareMetre = 0.35f;
        [Min(0f)] public float tarDropsPerSquareMetre = 0.12f;
        public Vector2 dropSize = new(0.05f, 0.09f);
        [Tooltip("Tint of the flame sprites (their own colours come from the flipbook)")]
        public Color flameColor = new(1f, 1f, 1f, 0.9f);
        public Color emberColor = new(1f, 0.62f, 0.24f, 1f);
        public Color sparkColor = new(0.8f, 0.9f, 1f, 1f);
        public Color fumeColor = new(0.62f, 1f, 0.24f, 0.4f);
        public Color poisonDropColor = new(0.7f, 1f, 0.3f, 1f);
        public Color tarDropColor = new(0.16f, 0.1f, 0.05f, 1f);

        [Header("Lights (effect slots of LocalLightService; night only, scaled like lanterns)")]
        [Range(0, 4)] public int maxLights = 3;
        [Tooltip("Light reach past the puddle edge, metres")]
        [Min(0f)] public float lightReach = 2.5f;
        public Color fireLightColor = new(1f, 0.56f, 0.24f, 1f);
        [Min(0f)] public float fireLightIntensity = 2.2f;
        [Min(0f)] public float fireLightHeight = 0.9f;
        [Range(0f, 1f)] public float fireLightHaze = 0.4f;
        [Tooltip("Flicker of the fire light: share of the intensity")]
        [Range(0f, 1f)] public float fireLightFlicker = 0.25f;
        public Color electricLightColor = new(0.5f, 0.68f, 1f, 1f);
        [Min(0f)] public float electricLightIntensity = 1.7f;
        [Min(0f)] public float electricLightHeight = 0.6f;
        [Range(0f, 1f)] public float electricLightHaze = 0.3f;

        public Material GetMaterial(SurfaceType type) => type switch
        {
            SurfaceType.Fire => fireMaterial,
            SurfaceType.Water => waterMaterial,
            SurfaceType.Ice => iceMaterial,
            SurfaceType.ElectrifiedWater => electrifiedWaterMaterial,
            SurfaceType.Poison => poisonMaterial,
            SurfaceType.Tar => tarMaterial,
            _ => null
        };
    }
}
