using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.LevelUp
{
    /// <summary>
    /// Draws pooled pickups (XP crystals, coins) instanced instead of one renderer each. A dense fight leaves a few
    /// hundred of them on the ground, and on the weak Web tablet every renderer costs culling and a WebGL draw: about
    /// 1.3 ms of main thread per frame for both kinds in a dense wave. The managers already keep every active pickup
    /// with its position and merge size; this draws them from those values, one call per mesh part. The pooled objects
    /// keep their colliders and scripts; <see cref="TakeOver"/> switches their renderers off when the pool creates
    /// them. Pickups never rotate (they keep the prefab's rotation), only move and grow when merged.
    /// </summary>
    public sealed class PickupInstancer : IDisposable
    {
        private const int MaxInstancesPerDraw = 1023;
        // The camera moves after the managers' LateUpdate on some frames: cull a little wide, pickups are small.
        private const float CullMargin = 1f;

        private struct Part
        {
            public Mesh Mesh;
            public int SubMesh;
            public RenderParams Params;
            public Matrix4x4 Local;
            public bool LocalIsIdentity;
        }

        private readonly Part[] parts;
        private readonly Matrix4x4 rootRotation;
        private readonly Vector3 rootScale;
        private readonly float radius;
        private readonly List<Material> ownedMaterials = new List<Material>();
        private Matrix4x4[][] buffers;
        private Plane[] frustum;
        private int count;
        private Vector3 boundsMin;
        private Vector3 boundsMax;

        /// <summary>DEV probe: stop drawing pickups (their renderers stay off) to measure what they cost.</summary>
        public static bool DebugHidden;

        public int PartCount => parts.Length;
        /// <summary>Pickups gathered since the last <see cref="Begin"/>.</summary>
        public int Count => count;
        public int LastDrawCalls { get; private set; }

        private PickupInstancer(Part[] parts, Quaternion rotation, Vector3 scale, float radius)
        {
            this.parts = parts;
            rootRotation = Matrix4x4.Rotate(rotation);
            rootScale = scale;
            this.radius = radius;
            buffers = new Matrix4x4[parts.Length][];
            for (int p = 0; p < parts.Length; p++) buffers[p] = new Matrix4x4[64];
        }

        /// <summary>The mesh parts of <paramref name="prefab"/>'s renderers; null when it has nothing to draw.</summary>
        public static PickupInstancer FromPrefab(GameObject prefab)
        {
            if (prefab == null) return null;
            var renderers = prefab.GetComponentsInChildren<MeshRenderer>(false);
            Matrix4x4 rootInverse = prefab.transform.worldToLocalMatrix;
            var parts = new List<Part>();
            var owned = new List<Material>();
            float radius = 0f;
            for (int r = 0; r < renderers.Length; r++)
            {
                MeshRenderer mr = renderers[r];
                if (!mr.enabled || !mr.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) continue;
                Mesh mesh = filter.sharedMesh;
                Matrix4x4 local = rootInverse * mr.transform.localToWorldMatrix;
                // Bounding sphere around the prefab root at size 1, whatever the part's offset and rotation.
                Bounds b = mesh.bounds;
                Vector3 centre = local.MultiplyPoint3x4(b.center);
                radius = Mathf.Max(radius, centre.magnitude + b.extents.magnitude * MaxAxisScale(local));

                Material[] materials = mr.sharedMaterials;
                int subMeshes = Mathf.Min(mesh.subMeshCount, materials.Length);
                for (int sub = 0; sub < subMeshes; sub++)
                {
                    Material material = materials[sub];
                    if (material == null) continue;
                    if (!material.enableInstancing)
                    {
                        material = new Material(material) { name = material.name + "_Instanced", enableInstancing = true };
                        owned.Add(material);
                    }
                    parts.Add(new Part
                    {
                        Mesh = mesh,
                        SubMesh = sub,
                        Local = local,
                        LocalIsIdentity = local.isIdentity,
                        Params = new RenderParams(material)
                        {
                            layer = mr.gameObject.layer,
                            renderingLayerMask = mr.renderingLayerMask,
                            shadowCastingMode = mr.shadowCastingMode,
                            receiveShadows = mr.receiveShadows,
                            lightProbeUsage = LightProbeUsage.Off,
                            reflectionProbeUsage = mr.reflectionProbeUsage
                        }
                    });
                }
            }
            if (parts.Count == 0) return null;
            var instancer = new PickupInstancer(parts.ToArray(), prefab.transform.rotation, prefab.transform.localScale, radius);
            instancer.ownedMaterials.AddRange(owned);
            return instancer;
        }

        private static float MaxAxisScale(Matrix4x4 m)
        {
            return Mathf.Max(m.GetColumn(0).magnitude, Mathf.Max(m.GetColumn(1).magnitude, m.GetColumn(2).magnitude));
        }

        /// <summary>Switches off the renderers of a pooled pickup: this instancer draws it from now on.</summary>
        public static void TakeOver(GameObject pooled)
        {
            if (pooled == null) return;
            var renderers = pooled.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = false;
        }

        /// <summary>Starts a frame: pickups added next are culled against <paramref name="cameraFrustum"/>.</summary>
        public void Begin(Plane[] cameraFrustum)
        {
            frustum = cameraFrustum;
            count = 0;
        }

        /// <summary>
        /// Adds a pickup at <paramref name="position"/>, <paramref name="sizeMultiplier"/> times its prefab size (merged
        /// pickups grow). Returns false when it is out of view.
        /// </summary>
        public bool Add(Vector3 position, float sizeMultiplier)
        {
            float reach = radius * sizeMultiplier * MaxComponent(rootScale) + CullMargin;
            if (frustum != null && !InView(frustum, position, reach)) return false;

            if (count == buffers[0].Length) Grow();
            Matrix4x4 root = rootRotation;
            float sx = rootScale.x * sizeMultiplier, sy = rootScale.y * sizeMultiplier, sz = rootScale.z * sizeMultiplier;
            root.m00 *= sx; root.m10 *= sx; root.m20 *= sx;
            root.m01 *= sy; root.m11 *= sy; root.m21 *= sy;
            root.m02 *= sz; root.m12 *= sz; root.m22 *= sz;
            root.m03 = position.x; root.m13 = position.y; root.m23 = position.z;
            for (int p = 0; p < parts.Length; p++)
            {
                buffers[p][count] = parts[p].LocalIsIdentity ? root : root * parts[p].Local;
            }

            Vector3 lo = new Vector3(position.x - reach, position.y - reach, position.z - reach);
            Vector3 hi = new Vector3(position.x + reach, position.y + reach, position.z + reach);
            if (count == 0)
            {
                boundsMin = lo;
                boundsMax = hi;
            }
            else
            {
                boundsMin = Vector3.Min(boundsMin, lo);
                boundsMax = Vector3.Max(boundsMax, hi);
            }
            count++;
            return true;
        }

        /// <summary>Draws the pickups added since <see cref="Begin"/>. Returns the number of instanced draws.</summary>
        public int Submit()
        {
            LastDrawCalls = 0;
            if (count == 0 || DebugHidden) return 0;
            var bounds = new Bounds();
            bounds.SetMinMax(boundsMin, boundsMax);
            for (int p = 0; p < parts.Length; p++)
            {
                RenderParams renderParams = parts[p].Params;
                renderParams.worldBounds = bounds;
                for (int offset = 0; offset < count; offset += MaxInstancesPerDraw)
                {
                    int n = Mathf.Min(MaxInstancesPerDraw, count - offset);
                    Graphics.RenderMeshInstanced(renderParams, parts[p].Mesh, parts[p].SubMesh, buffers[p], n, offset);
                    LastDrawCalls++;
                }
            }
            return LastDrawCalls;
        }

        /// <summary>The matrix the last frame drew pickup <paramref name="index"/>'s part <paramref name="part"/> with.</summary>
        public Matrix4x4 MatrixOf(int part, int index) => buffers[part][index];

        private void Grow()
        {
            for (int p = 0; p < buffers.Length; p++) Array.Resize(ref buffers[p], buffers[p].Length * 2);
        }

        private static float MaxComponent(Vector3 v) => Mathf.Max(Mathf.Abs(v.x), Mathf.Max(Mathf.Abs(v.y), Mathf.Abs(v.z)));

        private static bool InView(Plane[] planes, Vector3 centre, float reach)
        {
            for (int i = 0; i < planes.Length; i++)
            {
                if (planes[i].GetDistanceToPoint(centre) < -reach) return false;
            }
            return true;
        }

        public void Dispose()
        {
            for (int i = 0; i < ownedMaterials.Count; i++)
            {
                if (ownedMaterials[i] == null) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(ownedMaterials[i]);
                else UnityEngine.Object.DestroyImmediate(ownedMaterials[i]);
            }
            ownedMaterials.Clear();
        }
    }
}
