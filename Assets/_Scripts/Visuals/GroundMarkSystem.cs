using System;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using VContainer.Unity;

namespace ProjectB.Visuals
{
    public sealed class GroundMarkSystem : ILateTickable, IDisposable
    {
        private static readonly ProfilerMarker Marker = new("HitFeel.GroundMarks");
        private static readonly int ColorId = Shader.PropertyToID("_MarkColor");
        private static readonly int DataId = Shader.PropertyToID("_MarkData");

        private struct Mark
        {
            public MeshRenderer Renderer;
            public Transform Transform;
            public GroundMarkKind Kind;
            public Vector3 Position;
            public Color Color;
            public float Radius;
            public float End;
            public long LastTouched;
            public bool Dirty;
        }

        private readonly HitFeelConfig config;
        private readonly HitFeelOptions options;
        private readonly GameObject root;
        private readonly Mesh mesh;
        private readonly MaterialPropertyBlock properties = new();
        private readonly Mark[] marks;
        private float available;
        private float lastRefill;
        private long revision;
        private uint randomState = 1;

        public int Capacity => marks.Length;
        public int ActiveCount { get; private set; }

        public GroundMarkSystem(HitFeelConfig config, HitFeelOptions options)
        {
            this.config = config;
            this.options = options;
            available = config.marksPerSecond;
            marks = new Mark[Mathf.Clamp(config.markCapacity, 1, 64)];
            root = new GameObject("Ground Marks") { hideFlags = HideFlags.DontSave };
            mesh = new Mesh { name = "Ground Mark Quad", hideFlags = HideFlags.DontSave };
            mesh.vertices = new[] { new Vector3(-1f, 0f, -1f), new Vector3(-1f, 0f, 1f),
                new Vector3(1f, 0f, 1f), new Vector3(1f, 0f, -1f) };
            mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.UploadMeshData(true);
            for (int i = 0; i < marks.Length; i++)
            {
                var child = new GameObject("Ground Mark", typeof(MeshFilter), typeof(MeshRenderer));
                child.transform.SetParent(root.transform, false);
                child.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = child.GetComponent<MeshRenderer>();
                renderer.enabled = false;
                renderer.sharedMaterial = config.markMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                marks[i].Renderer = renderer;
                marks[i].Transform = child.transform;
            }
        }

        public void OnDeath(in EnemyDiedEvent death, Camera camera)
        {
            var data = death.EnemyData;
            if (death.WasBoss || data == null || data.deathMark == GroundMarkKind.None) return;
            bool fodder = data.tier == EnemyTier.Fodder && !death.WasElite && !death.WasMiniBoss;
            if (fodder && UnitRandom() >= config.fodderMarkChance) return;
            TrySpawn(death.Position, data.deathMark, death.BodyRadius, data.deathColor, camera);
        }

        public void Scorch(Vector3 position, float radius, Camera camera) =>
            TrySpawn(position, GroundMarkKind.Scorch, radius * config.explosionMarkScale, config.scorchMark, camera);

        internal bool TrySpawn(Vector3 position, GroundMarkKind kind, float radius, Color color, Camera camera)
        {
            using var sample = Marker.Auto();
            if (!options.EffectsEnabled || config.markMaterial == null || kind == GroundMarkKind.None ||
                !HitFeelVisibility.Contains(camera, position, 0f)) return false;

            position.y = config.markFloorOffset;
            float now = Time.time;
            int slot = 0;
            long oldest = long.MaxValue;
            float mergeDistanceSq = config.markMergeDistance * config.markMergeDistance;
            for (int i = 0; i < marks.Length; i++)
            {
                ref Mark entry = ref marks[i];
                if (entry.Kind == kind && entry.End > now &&
                    (entry.Position - position).sqrMagnitude < mergeDistanceSq)
                {
                    entry.Radius = Mathf.Max(entry.Radius, Mathf.Min(radius, config.markRadius.y));
                    RefreshLifetime(ref entry, now);
                    return true;
                }

                long age = entry.Kind == GroundMarkKind.None || entry.End <= now ? 0 : entry.LastTouched;
                if (age >= oldest) continue;
                oldest = age;
                slot = i;
            }

            available = Mathf.Min(config.marksPerSecond, available + (now - lastRefill) * config.marksPerSecond);
            lastRefill = now;
            if (available < 1f) return false;
            available--;

            ref Mark mark = ref marks[slot];
            if (mark.Kind == GroundMarkKind.None) ActiveCount++;
            mark.Kind = kind;
            mark.Position = position;
            mark.Radius = Mathf.Clamp(radius, config.markRadius.x, config.markRadius.y);
            mark.Color = kind switch
            {
                GroundMarkKind.Scorch => config.scorchMark,
                GroundMarkKind.Bones => config.boneMark,
                _ => new Color(color.r * config.slimeMark.r, color.g * config.slimeMark.g, color.b * config.slimeMark.b,
                    config.slimeMark.a)
            };
            mark.Transform.position = position;
            RefreshLifetime(ref mark, now);
            return true;
        }

        private void RefreshLifetime(ref Mark mark, float now)
        {
            mark.LastTouched = ++revision;
            mark.End = now + Mathf.Lerp(config.markLifetime.x, config.markLifetime.y, UnitRandom());
            mark.Dirty = true;
        }

        private void Push(ref Mark mark)
        {
            mark.Transform.localScale = new Vector3(mark.Radius, 1f, mark.Radius);
            properties.SetColor(ColorId, mark.Color);
            properties.SetVector(DataId, new Vector4(mark.End, config.markFade, config.markVoxelSize, (float)mark.Kind));
            mark.Renderer.SetPropertyBlock(properties);
            mark.Renderer.enabled = true;
            mark.Dirty = false;
        }

        public void LateTick()
        {
            if (ActiveCount == 0) return;
            using var sample = Marker.Auto();
            float now = Time.time;
            bool enabled = options.EffectsEnabled;
            for (int i = 0; i < marks.Length; i++)
            {
                ref Mark mark = ref marks[i];
                if (mark.Kind == GroundMarkKind.None) continue;
                if (enabled && mark.End > now)
                {
                    if (mark.Dirty) Push(ref mark);
                    continue;
                }

                mark.Renderer.enabled = false;
                mark.Kind = GroundMarkKind.None;
                ActiveCount--;
            }
        }

        private float UnitRandom()
        {
            randomState = unchecked(randomState * 1664525u + 1013904223u);
            return (randomState >> 8) * (1f / 16777216f);
        }

        public void Dispose()
        {
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(root);
                UnityEngine.Object.Destroy(mesh);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }
    }
}
