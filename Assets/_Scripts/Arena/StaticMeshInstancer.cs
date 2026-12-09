using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Arena
{
    /// <summary>
    /// Draws static arena objects (obstacles, lanterns, braziers) through GPU instancing instead of one renderer each.
    /// On the weak Web tablet ~225 such renderers cost about 1.5 ms of main thread per frame: Unity culls each of them
    /// for the camera and the shadow map, and WebGL pays ~10 GL calls per draw. Here a plain box test finds the visible
    /// ones (the ground their shadow falls on included) and each mesh, submesh and material goes out in one instanced
    /// call. The objects keep their colliders and scripts; only their renderers are switched off. Materials, shadow
    /// modes, layers and rendering layers stay the renderers' own, so the picture does not change. Play mode only:
    /// arenas generated in edit mode (tests, tools) keep their renderers.
    /// </summary>
    [DefaultExecutionOrder(1000)] // after the camera has followed the hero this frame
    public sealed class StaticMeshInstancer : MonoBehaviour
    {
        private const int MaxInstancesPerDraw = 1023;
        // A low sun stretches shadows without end; past this length per metre of height the culling box stops growing.
        private const float MaxShadowStretch = 3f;

        private sealed class Slot
        {
            public RenderParams Params;
            public Mesh Mesh;
            public int SubMesh;
            public Matrix4x4[] Buffer;
            public int Count;
            public Bounds Bounds;
        }

        private struct Instance
        {
            public int Slot;
            public Matrix4x4 Matrix;
            public Vector3 Center;
            public Vector3 Extents;
            public float Height;
            public bool CastsShadows;
        }

        private readonly List<Slot> slots = new List<Slot>();
        private Instance[] instances = System.Array.Empty<Instance>();
        private readonly List<Renderer> switchedOff = new List<Renderer>();
        private readonly List<Material> ownedMaterials = new List<Material>();
        private readonly Plane[] planes = new Plane[6];
        private Camera cachedCamera;

        /// <summary>Instanced mesh parts (a renderer with two submeshes counts twice).</summary>
        public int InstanceCount => instances.Length;
        /// <summary>Distinct mesh, submesh and material combinations: instanced draws when all are in view.</summary>
        public int SlotCount => slots.Count;
        /// <summary>Renderers switched off and drawn here instead.</summary>
        public int RendererCount => switchedOff.Count;
        public int LastVisibleInstances { get; private set; }
        public int LastDrawCalls { get; private set; }

        /// <summary>Takes over the renderers under <paramref name="objects"/> (play mode only).</summary>
        public void Build(IReadOnlyList<GameObject> objects)
        {
            if (Application.isPlaying) BuildNow(objects);
        }

        /// <summary><see cref="Build"/> without the play mode check (EditMode tests).</summary>
        public void BuildNow(IReadOnlyList<GameObject> objects)
        {
            Clear();
            if (objects == null) return;

            // Light probes would light each renderer from its own spot; an instanced draw gets the ambient probe. The
            // arena has none, so both are the same; with probes baked, renderers that blend them keep drawing alone.
            bool sceneHasProbes = LightmapSettings.lightProbes != null && LightmapSettings.lightProbes.count > 0;
            var slotIndex = new Dictionary<SlotKey, int>();
            var instanceList = new List<Instance>(objects.Count * 2);
            var renderers = new List<MeshRenderer>();
            var materialCache = new Dictionary<Material, Material>();

            for (int o = 0; o < objects.Count; o++)
            {
                GameObject go = objects[o];
                if (go == null) continue;
                go.GetComponentsInChildren(false, renderers);
                for (int r = 0; r < renderers.Count; r++)
                {
                    MeshRenderer mr = renderers[r];
                    if (!CanInstance(mr, sceneHasProbes, out Mesh mesh)) continue;

                    Material[] materials = mr.sharedMaterials;
                    int subMeshes = Mathf.Min(mesh.subMeshCount, materials.Length);
                    Matrix4x4 matrix = mr.transform.localToWorldMatrix;
                    Bounds bounds = mr.bounds;
                    bool castsShadows = mr.shadowCastingMode != ShadowCastingMode.Off;
                    for (int sub = 0; sub < subMeshes; sub++)
                    {
                        Material material = materials[sub];
                        if (material == null) continue;
                        var key = new SlotKey(mesh, sub, material, mr);
                        if (!slotIndex.TryGetValue(key, out int slot))
                        {
                            slot = slots.Count;
                            slotIndex.Add(key, slot);
                            slots.Add(new Slot
                            {
                                Params = MakeParams(mr, Instanced(material, materialCache)),
                                Mesh = mesh,
                                SubMesh = sub
                            });
                        }
                        instanceList.Add(new Instance
                        {
                            Slot = slot,
                            Matrix = matrix,
                            Center = bounds.center,
                            Extents = bounds.extents,
                            Height = bounds.size.y,
                            CastsShadows = castsShadows
                        });
                    }
                    mr.enabled = false;
                    switchedOff.Add(mr);
                }
            }

            instances = instanceList.ToArray();
            var totals = new int[slots.Count];
            for (int i = 0; i < instances.Length; i++) totals[instances[i].Slot]++;
            for (int s = 0; s < slots.Count; s++) slots[s].Buffer = new Matrix4x4[totals[s]];
        }

        private static bool CanInstance(MeshRenderer mr, bool sceneHasProbes, out Mesh mesh)
        {
            mesh = null;
            if (!mr.enabled || mr.forceRenderingOff || mr.HasPropertyBlock()) return false;
            if (!mr.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) return false;
            if (sceneHasProbes && mr.lightProbeUsage == LightProbeUsage.BlendProbes) return false;
            // A mirrored object flips its triangle winding; one instanced draw cannot mix both windings.
            if (mr.transform.localToWorldMatrix.determinant < 0f) return false;
            mesh = filter.sharedMesh;
            return true;
        }

        private static RenderParams MakeParams(MeshRenderer mr, Material material)
        {
            return new RenderParams(material)
            {
                layer = mr.gameObject.layer,
                renderingLayerMask = mr.renderingLayerMask,
                shadowCastingMode = mr.shadowCastingMode,
                receiveShadows = mr.receiveShadows,
                lightProbeUsage = LightProbeUsage.Off,
                reflectionProbeUsage = mr.reflectionProbeUsage,
                motionVectorMode = mr.motionVectorGenerationMode
            };
        }

        private Material Instanced(Material source, Dictionary<Material, Material> cache)
        {
            if (source.enableInstancing) return source;
            if (cache.TryGetValue(source, out Material clone)) return clone;
            clone = new Material(source) { name = source.name + "_Instanced", enableInstancing = true };
            cache.Add(source, clone);
            ownedMaterials.Add(clone);
            return clone;
        }

        private void LateUpdate()
        {
            if (instances.Length == 0) return;
            if (cachedCamera == null || !cachedCamera.isActiveAndEnabled)
            {
                cachedCamera = Camera.main;
                if (cachedCamera == null) return;
            }

            GeometryUtility.CalculateFrustumPlanes(cachedCamera, planes);
            LastVisibleInstances = Collect(planes, ShadowStretch(RenderSettings.sun));
            LastDrawCalls = Submit();
        }

        /// <summary>
        /// How far the shadow of a point one metre above the ground lands from it (horizontal), for a sun casting
        /// shadows; zero otherwise.
        /// </summary>
        public static Vector3 ShadowStretch(Light sun)
        {
            if (sun == null || !sun.enabled || !sun.gameObject.activeInHierarchy || sun.shadows == LightShadows.None)
            {
                return Vector3.zero;
            }
            Vector3 d = sun.transform.forward;
            // The horizontal part of d is at most 1 long, so capping 1 / height-drop caps the stretch.
            float k = 1f / Mathf.Max(1f / MaxShadowStretch, -d.y);
            return new Vector3(d.x * k, 0f, d.z * k);
        }

        /// <summary>
        /// Gathers the instances inside <paramref name="frustum"/> into their slots. A shadow caster counts as the box
        /// swept from it to where its shadow falls (<paramref name="shadowStretch"/> per metre of height), so a tree
        /// just off screen still shades the ground in view. Returns the number of instances gathered.
        /// </summary>
        public int Collect(Plane[] frustum, Vector3 shadowStretch)
        {
            for (int s = 0; s < slots.Count; s++) slots[s].Count = 0;
            int visible = 0;
            for (int i = 0; i < instances.Length; i++)
            {
                ref readonly Instance inst = ref instances[i];
                Vector3 c = inst.Center;
                Vector3 e = inst.Extents;
                if (inst.CastsShadows)
                {
                    float sx = shadowStretch.x * inst.Height;
                    float sz = shadowStretch.z * inst.Height;
                    c.x += sx * 0.5f;
                    c.z += sz * 0.5f;
                    e.x += Mathf.Abs(sx) * 0.5f;
                    e.z += Mathf.Abs(sz) * 0.5f;
                }
                if (!Intersects(frustum, c, e)) continue;

                Slot slot = slots[inst.Slot];
                var box = new Bounds(c, e * 2f);
                if (slot.Count == 0) slot.Bounds = box;
                else slot.Bounds.Encapsulate(box);
                slot.Buffer[slot.Count++] = inst.Matrix;
                visible++;
            }
            return visible;
        }

        /// <summary>Instances gathered into a slot by the last <see cref="Collect"/> (tests and the device probe).</summary>
        public int GatheredIn(int slot) => slot >= 0 && slot < slots.Count ? slots[slot].Count : 0;

        private int Submit()
        {
            int draws = 0;
            for (int s = 0; s < slots.Count; s++)
            {
                Slot slot = slots[s];
                if (slot.Count == 0) continue;
                RenderParams renderParams = slot.Params;
                renderParams.worldBounds = slot.Bounds;
                for (int offset = 0; offset < slot.Count; offset += MaxInstancesPerDraw)
                {
                    int count = Mathf.Min(MaxInstancesPerDraw, slot.Count - offset);
                    Graphics.RenderMeshInstanced(renderParams, slot.Mesh, slot.SubMesh, slot.Buffer, count, offset);
                    draws++;
                }
            }
            return draws;
        }

        private static bool Intersects(Plane[] frustum, Vector3 c, Vector3 e)
        {
            for (int p = 0; p < frustum.Length; p++)
            {
                Vector3 n = frustum[p].normal;
                float reach = Mathf.Abs(n.x) * e.x + Mathf.Abs(n.y) * e.y + Mathf.Abs(n.z) * e.z;
                if (n.x * c.x + n.y * c.y + n.z * c.z + frustum[p].distance + reach < 0f) return false;
            }
            return true;
        }

        /// <summary>Gives the renderers back and forgets the instances.</summary>
        public void Clear()
        {
            for (int i = 0; i < switchedOff.Count; i++)
            {
                if (switchedOff[i] != null) switchedOff[i].enabled = true;
            }
            switchedOff.Clear();
            slots.Clear();
            instances = System.Array.Empty<Instance>();
            LastVisibleInstances = 0;
            LastDrawCalls = 0;
            for (int i = 0; i < ownedMaterials.Count; i++)
            {
                if (ownedMaterials[i] == null) continue;
                if (Application.isPlaying) Destroy(ownedMaterials[i]);
                else DestroyImmediate(ownedMaterials[i]);
            }
            ownedMaterials.Clear();
        }

        private void OnDestroy() => Clear();

        private readonly struct SlotKey : System.IEquatable<SlotKey>
        {
            private readonly Mesh mesh;
            private readonly int subMesh;
            private readonly Material material;
            private readonly ShadowCastingMode shadows;
            private readonly bool receiveShadows;
            private readonly int layer;
            private readonly uint renderingLayers;
            private readonly ReflectionProbeUsage reflections;

            public SlotKey(Mesh mesh, int subMesh, Material material, MeshRenderer renderer)
            {
                this.mesh = mesh;
                this.subMesh = subMesh;
                this.material = material;
                shadows = renderer.shadowCastingMode;
                receiveShadows = renderer.receiveShadows;
                layer = renderer.gameObject.layer;
                renderingLayers = renderer.renderingLayerMask;
                reflections = renderer.reflectionProbeUsage;
            }

            public bool Equals(SlotKey other) =>
                mesh == other.mesh && subMesh == other.subMesh && material == other.material &&
                shadows == other.shadows && receiveShadows == other.receiveShadows && layer == other.layer &&
                renderingLayers == other.renderingLayers && reflections == other.reflections;

            public override bool Equals(object obj) => obj is SlotKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = mesh != null ? mesh.GetHashCode() : 0;
                    h = h * 31 + subMesh;
                    h = h * 31 + (material != null ? material.GetHashCode() : 0);
                    h = h * 31 + (int)shadows;
                    h = h * 31 + (receiveShadows ? 1 : 0);
                    h = h * 31 + layer;
                    h = h * 31 + (int)renderingLayers;
                    return h * 31 + (int)reflections;
                }
            }
        }
    }
}
