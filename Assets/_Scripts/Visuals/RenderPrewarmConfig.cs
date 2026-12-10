using UnityEngine;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Materials drawn once on WebGL (see <see cref="FirstDrawPrewarmer"/>), one per unique shader variant used by combat
    /// prefabs and VFX. The browser compiles each shader program on first draw; doing it up front moves those hitches out
    /// of combat (first hit, first barrel explosion). <see cref="materials"/> are what the first seconds of a run draw
    /// (enemies, pickups, hits, the arena's props): drawn on the first Gameplay frames, under the loading screen.
    /// <see cref="laterMaterials"/> are ability and element content (abilities come from the LevelUp cards, puddles and
    /// clouds from abilities) and secrets: drawn in quiet moments (21.17).
    /// Rebuilt by <c>ProjectB/Rendering/Rebuild Render Prewarm Config</c>.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectB/Rendering/Render Prewarm Config", fileName = "RenderPrewarmConfig")]
    public sealed class RenderPrewarmConfig : ScriptableObject
    {
        public const string RESOURCE_PATH = "Rendering/RenderPrewarmConfig";

        [Tooltip("One material per unique shader + keyword set; drawn as a tiny mesh in front of the camera.")]
        public Material[] materials = System.Array.Empty<Material>();

        [Tooltip("Materials of GPU-instanced mesh particle systems: emitted once through a temporary ParticleSystem " +
                 "to compile the procedural-instancing variant.")]
        public Material[] instancedParticleMaterials = System.Array.Empty<Material>();

        [Tooltip("Ability, element and secret materials no run draws in its first seconds: drawn one per frame in quiet " +
                 "moments (LevelUp, pause, Game Over panel, menu) instead of on the first frames.")]
        public Material[] laterMaterials = System.Array.Empty<Material>();

        [Tooltip("Instanced mesh particle materials of the later content (element embers).")]
        public Material[] laterInstancedParticleMaterials = System.Array.Empty<Material>();

        [Tooltip("How many frames the prewarm draws are submitted.")]
        [Min(1)] public int frames = 2;
    }
}
