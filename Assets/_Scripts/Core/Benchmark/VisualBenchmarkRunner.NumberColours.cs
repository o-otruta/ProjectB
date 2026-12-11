#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.IO;
using ProjectB.Core.BalanceBot;
using ProjectB.Player;
using ProjectB.Visuals;
using UnityEngine;

namespace ProjectB.Core.Benchmark
{
    /// <summary>
    /// Sprint 21.11: damage numbers in the hit's element colour. One ability per element plus swords (physical) fight a
    /// ring of the horde mix with a raised crit chance, shot frame by frame once per colour / crit style. The shared
    /// <see cref="DamageNumberConfig"/> and the hero's crit chance are changed only for the scene and restored.
    /// </summary>
    public sealed partial class VisualBenchmarkRunner
    {
        private struct NumberColourVariant
        {
            public string Label;
            public DamageNumberColorStyle Colour;
            public DamageNumberCritStyle Crit;
        }

        private static readonly NumberColourVariant[] NumberColourVariants =
        {
            new NumberColourVariant { Label = "now", Colour = DamageNumberColorStyle.Neutral, Crit = DamageNumberCritStyle.Orange },
            new NumberColourVariant { Label = "element_size", Colour = DamageNumberColorStyle.Element, Crit = DamageNumberCritStyle.Size },
            new NumberColourVariant { Label = "element_outline", Colour = DamageNumberColorStyle.Element, Crit = DamageNumberCritStyle.LightOutline },
            new NumberColourVariant { Label = "element_white", Colour = DamageNumberColorStyle.Element, Crit = DamageNumberCritStyle.WhiteFace },
        };

        // One source per element, without the rain cloud: its steam would hide the numbers being compared.
        private static readonly string[] NumberColourAbilityIds =
            { "Fireball", "ChainLightning", "PoisonAlchemist", "GlacialShatter", "orbital_small_sword" };
        private const int NumberColourAbilityLevel = 10;
        private const int NumberColourRing = 60;
        private const float NumberColourCritPercent = 35f;

        private HeroRuntimeStats heroStats;
        private const float NumberColourSettleSeconds = 2f;
        private const int NumberColourMoments = 10;
        private const int NumberColourMomentStep = 15;

        private IEnumerator RunNumberColourScene(VisualBenchmarkPass pass)
        {
            DamageNumberConfig config = vfx != null ? vfx.DamageNumberDisplay?.Config : null;
            if (config == null)
            {
                Abort("Damage number colours: no damage number config.");
                yield break;
            }

            DamageNumberColorStyle colour = config.colorStyle;
            DamageNumberCritStyle crit = config.critStyle;
            HeroRuntimeStats stats = heroStats;
            bool critRaised = false;
            try
            {
                Refreeze();
                FindAnyObjectByType<BalanceBotBrain>()?.Unbind();
                if (pass.IsLandscape && cameraController != null) cameraController.SetLandscapeFovOverride(pass.Fovs[0]);

                heroHealth.SetGodMode(true);
                heroAbilities.ClearActiveBuildForBenchmark();
                for (int i = 0; i < NumberColourAbilityIds.Length; i++) GrantUpTo(NumberColourAbilityIds[i], NumberColourAbilityLevel);
                if (stats != null)
                {
                    stats.AddCritChancePercent(NumberColourCritPercent);
                    critRaised = true;
                }
                cheatMenu.ClearAllMobs();
                SpawnRing(null, NumberColourRing, 6f, 12f);
                SetTopUp(null, NumberColourRing, 6f, 12f, 0.2f, 30);

                Camera cam = cameraController != null ? cameraController.GetComponent<Camera>() : Camera.main;
                string dir = Path.Combine(settings.OutputDirectory, "numbers");
                Directory.CreateDirectory(dir);
                string orientation = pass.IsLandscape ? "land" : "port";
                Vector2Int size = pass.IsLandscape ? HitFlashShotSize : new Vector2Int(HitFlashShotSize.y, HitFlashShotSize.x);

                // Let the fight build up, then shoot each moment once per style: the numbers on screen are restyled
                // in place, so the variants compare the very same frame.
                float settleEnd = Time.time + NumberColourSettleSeconds;
                while (Time.time < settleEnd || !HitFlashFightLive())
                {
                    Maintain();
                    PickQuietestCard();
                    yield return null;
                }

                for (int f = 0; f < NumberColourMoments; f++)
                {
                    int stepped = 0;
                    while (stepped < NumberColourMomentStep || !HitFlashFightLive())
                    {
                        Maintain();
                        PickQuietestCard();
                        if (HitFlashFightLive()) stepped++;
                        yield return null;
                    }
                    yield return new WaitForEndOfFrame();
                    if (cam == null) continue;
                    for (int v = 0; v < NumberColourVariants.Length; v++)
                    {
                        NumberColourVariant variant = NumberColourVariants[v];
                        Status = $"{pass.Label}: numbers moment {f + 1}/{NumberColourMoments}";
                        config.colorStyle = variant.Colour;
                        config.critStyle = variant.Crit;
                        vfx.RestyleDamageNumbers();
                        Texture2D tex = RenderCamera(cam, size.x, size.y);
                        File.WriteAllBytes(Path.Combine(dir, $"{orientation}_{variant.Label}_{f:000}.png"), tex.EncodeToPNG());
                        Destroy(tex);
                    }
                    config.colorStyle = colour;
                    config.critStyle = crit;
                    vfx.RestyleDamageNumbers();
                }
            }
            finally
            {
                config.colorStyle = colour;
                config.critStyle = crit;
                vfx.RestyleDamageNumbers();
                if (critRaised) stats.AddCritChancePercent(-NumberColourCritPercent);
                SetTopUp(null, 0, 0f, 0f);
            }
        }
    }
}
#endif
