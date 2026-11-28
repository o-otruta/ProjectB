using UnityEngine;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Materials drawn once on the first Gameplay frames on WebGL (see <see cref="FirstDrawPrewarmer"/>), one per unique
    /// shader variant used by combat prefabs and VFX. The browser compiles each shader program on first draw; doing it
    /// under the HTML loading overlay moves those hitches out of combat (first hit, first barrel explosion).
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

        [Tooltip("How many frames the prewarm draws are submitted.")]
        [Min(1)] public int frames = 2;
    }
}
