using System;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Sprint 20.2: feeds authored light pools to <c>ProjectBLocalLights.hlsl</c> (VoxelLit, ArenaGround) as
    /// shader globals once per frame. Slot 0 is the hero light of the current <see cref="LightingPreset"/>;
    /// arena lanterns join in 20.6. Not URP lights: same look on Forward and Forward+, no per-object limit.
    /// </summary>
    public sealed class LocalLightService : ILateTickable, IDisposable
    {
        public const int MaxLights = 8;

        private static readonly int PositionsId = Shader.PropertyToID("_PBLocalLightPos");
        private static readonly int ColorsId = Shader.PropertyToID("_PBLocalLightColor");
        private static readonly int CountId = Shader.PropertyToID("_PBLocalLightCount");

        private readonly Vector4[] positions = new Vector4[MaxLights];
        private readonly Vector4[] colors = new Vector4[MaxLights];
        private readonly Func<LightingPreset> currentPreset;
        private readonly Transform hero;

        /// <summary>Lights written to the shader globals on the last refresh.</summary>
        public int ActiveCount { get; private set; }

        [Inject]
        public LocalLightService(LightingPresetService lighting = null, ProjectB.Player.HeroMovement hero = null)
            : this(lighting != null ? () => lighting.Current : null, hero != null ? hero.transform : null)
        {
        }

        /// <param name="currentPreset">Returns the active preset (null = no lights).</param>
        public LocalLightService(Func<LightingPreset> currentPreset, Transform hero)
        {
            this.currentPreset = currentPreset;
            this.hero = hero;
        }

        public void LateTick() => Refresh();

        public void Refresh()
        {
            int count = 0;
            LightingPreset preset = currentPreset != null ? currentPreset() : null;
            if (preset != null && hero != null && preset.heroLightIntensity > 0f)
            {
                WriteLight(count++, hero.position + new Vector3(0f, preset.heroLightHeight, 0f),
                    preset.heroLightRange, preset.heroLightColor, preset.heroLightIntensity);
            }

            ActiveCount = count;
            Shader.SetGlobalVectorArray(PositionsId, positions);
            Shader.SetGlobalVectorArray(ColorsId, colors);
            Shader.SetGlobalFloat(CountId, count);
        }

        private void WriteLight(int index, Vector3 position, float radius, Color color, float intensity)
        {
            float r = Mathf.Max(0.5f, radius);
            positions[index] = new Vector4(position.x, position.y, position.z, 1f / (r * r));
            // SetGlobalVectorArray passes values through unconverted; the shaders work in linear space.
            Color linear = QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
            colors[index] = new Vector4(linear.r * intensity, linear.g * intensity, linear.b * intensity, 0f);
        }

        public void Dispose()
        {
            ActiveCount = 0;
            Shader.SetGlobalFloat(CountId, 0f);
        }
    }
}
