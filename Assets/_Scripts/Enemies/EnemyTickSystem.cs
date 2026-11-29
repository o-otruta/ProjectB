using System;
using System.Collections.Generic;
using ProjectB.Arena;
using ProjectB.Data;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using VContainer.Unity;

namespace ProjectB.Enemies
{
    public sealed class EnemyTickSystem : IInitializable, ITickable, ILateTickable, IDisposable
    {
        private const int ShadowBatchSize = 1023;
        private static readonly ProfilerMarker TickMarker = new ProfilerMarker("EnemyTickSystem.Tick");
        private readonly WaveManager waves;
        private readonly ArenaGenerator arena;
        private readonly List<(EnemyBase Enemy, uint Generation)> snapshot = new(512);
        private readonly Matrix4x4[] shadowMatrices;
        private readonly Mesh shadowQuad;
        private readonly RenderParams shadowRenderParams;

        public EnemyTickSystem(WaveManager waves, ArenaGenerator arena = null)
        {
            this.waves = waves;
            this.arena = arena;
            ArenaConfig config = arena != null ? arena.Config : null;
            Material material = config != null ? config.EnemyBlobShadowMaterial : null;
            if (!Application.isPlaying || !SystemInfo.supportsInstancing || material == null || !material.enableInstancing) return;

            shadowMatrices = new Matrix4x4[ShadowBatchSize];
            shadowQuad = new Mesh
            {
                name = "Enemy blob shadow quad",
                vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f),
                    new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) },
                uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right },
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
                hideFlags = HideFlags.DontSave
            };
            shadowQuad.UploadMeshData(true);
            shadowRenderParams = new RenderParams(material)
            {
                layer = LayerMask.NameToLayer("Enemy"),
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                lightProbeUsage = LightProbeUsage.Off,
                reflectionProbeUsage = ReflectionProbeUsage.Off
            };
        }

        void IInitializable.Initialize() => waves.UseScopedEnemyTick();

        public void Tick()
        {
            if (waves == null || !waves.isActiveAndEnabled) return;
            float deltaTime = Time.deltaTime;
            using (TickMarker.Auto())
            {
                var enemies = waves.GetActiveEnemyEnumerator();
                while (enemies.MoveNext())
                {
                    var enemy = enemies.Current;
                    if (enemy != null) snapshot.Add((enemy, enemy.SpawnGeneration));
                }

                try
                {
                    for (int i = 0; i < snapshot.Count; i++)
                    {
                        var (enemy, generation) = snapshot[i];
                        if (enemy != null && !enemy.IsDead && enemy.isActiveAndEnabled && enemy.SpawnGeneration == generation)
                        {
                            enemy.Tick(deltaTime);
                        }
                    }
                }
                finally
                {
                    snapshot.Clear();
                }
            }
            waves.TickSeparation(deltaTime);
        }

        public void LateTick()
        {
            if (shadowQuad == null || waves == null || !waves.isActiveAndEnabled) return;
            var config = arena.Config;
            int count = 0;
            var enemies = waves.GetActiveEnemyEnumerator();
            while (enemies.MoveNext())
            {
                var enemy = enemies.Current;
                if (enemy == null || enemy.IsDead || !enemy.isActiveAndEnabled || enemy.CastsRealShadow) continue;
                float diameter = 2f * config.EnemyBlobRadiusMultiplier * enemy.BodyRadius;
                if (diameter <= 0f) continue;

                Vector3 position = enemy.transform.position;
                position.y = config.EnemyBlobGroundOffset;
                shadowMatrices[count++] = Matrix4x4.TRS(position, Quaternion.identity, Vector3.one * diameter);
                if (count == shadowMatrices.Length)
                {
                    Graphics.RenderMeshInstanced(shadowRenderParams, shadowQuad, 0, shadowMatrices, count);
                    count = 0;
                }
            }
            if (count > 0)
                Graphics.RenderMeshInstanced(shadowRenderParams, shadowQuad, 0, shadowMatrices, count);
        }

        public void Dispose()
        {
            snapshot.Clear();
            if (shadowQuad == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(shadowQuad);
            else UnityEngine.Object.DestroyImmediate(shadowQuad);
        }
    }
}
