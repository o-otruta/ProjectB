#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.IO;
using ProjectB.Core.BalanceBot;
using ProjectB.Data;
using ProjectB.LevelUp;
using UnityEngine;

namespace ProjectB.Core.Benchmark
{
    /// <summary>
    /// Sprint 21.11: the hit-flash scene. One staged fight — the hero stands still with a weapon, orbiting swords and an
    /// ice aura in a ring of the horde mix — shot frame by frame once per hit-flash style, so the styles can be compared
    /// side by side as animations. The shared <see cref="HitFeelConfig"/> is changed only for the scene and restored.
    /// </summary>
    public sealed partial class VisualBenchmarkRunner
    {
        private struct HitFlashVariant
        {
            public string Label;
            public HitFlashStyle Style;
            public float MinInterval;
        }

        private static readonly HitFlashVariant[] HitFlashVariants =
        {
            new HitFlashVariant { Label = "full", Style = HitFlashStyle.Full, MinInterval = 0f },
            new HitFlashVariant { Label = "soft", Style = HitFlashStyle.Soft, MinInterval = 0f },
            new HitFlashVariant { Label = "rim", Style = HitFlashStyle.Rim, MinInterval = 0f },
            new HitFlashVariant { Label = "rim_gap", Style = HitFlashStyle.Rim, MinInterval = 0.25f },
            new HitFlashVariant { Label = "off", Style = HitFlashStyle.Off, MinInterval = 0f },
        };

        private const int HitFlashRingCount = 40;
        private const float HitFlashSettleSeconds = 1.2f;
        private const int HitFlashFrames = 48;
        private const int HitFlashFrameStep = 2;
        private static readonly Vector2Int HitFlashShotSize = new(1280, 720);

        private IEnumerator RunHitFlashScene(VisualBenchmarkPass pass)
        {
            HitFeelConfig feel = HitFeelConfig.Default;
            HitFlashStyle style = feel.hitFlashStyle;
            float interval = feel.hitFlashMinInterval;
            try
            {
                Refreeze();
                FindAnyObjectByType<BalanceBotBrain>()?.Unbind();
                if (pass.IsLandscape && cameraController != null) cameraController.SetLandscapeFovOverride(pass.Fovs[0]);
                Transform announcements = vfx != null ? vfx.transform.Find("TextPopupCanvas") : null;
                if (announcements != null)
                {
                    if (!announcements.TryGetComponent(out CanvasGroup group)) group = announcements.gameObject.AddComponent<CanvasGroup>();
                    group.alpha = 0f;
                }

                heroAbilities.ClearActiveBuildForBenchmark();
                GrantUpTo("orbital_small_sword", 4);
                GrantUpTo("IceAura", 3);
                cheatMenu.ClearAllMobs();
                SpawnRing(null, HitFlashRingCount, 4f, 8f);
                SetTopUp(null, HitFlashRingCount, 5f, 9f, 0.4f, 12);

                Camera cam = cameraController != null ? cameraController.GetComponent<Camera>() : Camera.main;
                string dir = Path.Combine(settings.OutputDirectory, "hitflash");
                Directory.CreateDirectory(dir);
                string orientation = pass.IsLandscape ? "land" : "port";
                Vector2Int size = pass.IsLandscape ? HitFlashShotSize : new Vector2Int(HitFlashShotSize.y, HitFlashShotSize.x);

                for (int v = 0; v < HitFlashVariants.Length; v++)
                {
                    HitFlashVariant variant = HitFlashVariants[v];
                    Status = $"{pass.Label}: hit flash {variant.Label}";
                    feel.hitFlashStyle = variant.Style;
                    feel.hitFlashMinInterval = variant.MinInterval;
                    float settleEnd = Time.time + HitFlashSettleSeconds;
                    while (Time.time < settleEnd || !HitFlashFightLive())
                    {
                        Maintain();
                        PickQuietestCard();
                        yield return null;
                    }

                    for (int f = 0; f < HitFlashFrames; f++)
                    {
                        int stepped = 0;
                        while (stepped < HitFlashFrameStep || !HitFlashFightLive())
                        {
                            Maintain();
                            PickQuietestCard();
                            if (HitFlashFightLive()) stepped++;
                            yield return null;
                        }
                        yield return new WaitForEndOfFrame();
                        if (cam == null) continue;
                        Texture2D tex = RenderCamera(cam, size.x, size.y);
                        File.WriteAllBytes(Path.Combine(dir, $"{orientation}_{variant.Label}_{f:000}.jpg"), tex.EncodeToJPG(90));
                        Destroy(tex);
                    }
                }
            }
            finally
            {
                feel.hitFlashStyle = style;
                feel.hitFlashMinInterval = interval;
                SetTopUp(null, 0, 0f, 0f);
            }
        }

        private bool HitFlashFightLive() =>
            gameManager.CurrentState == GameState.Playing && (cardSelection == null || !cardSelection.IsActive);

        // The bot is unbound for the scene, so nobody would close a LevelUp and the fight would freeze mid-variant.
        // A stat card changes the build least, so the variants stay comparable.
        private void PickQuietestCard()
        {
            if (cardSelection == null || !cardSelection.IsActive || cardSelection.IsInputLocked) return;
            IReadOnlyList<CardData> cards = cardSelection.CurrentOfferedCards;
            if (cards == null || cards.Count == 0) return;
            int pick = 0;
            int free = Mathf.Min(cards.Count, cardSelection.FreeSlotsCount);
            for (int i = 0; i < free; i++)
            {
                if (cards[i] is StatUpgradeCardData) { pick = i; break; }
            }
            cardSelection.GetCardSlot(pick)?.Activate();
        }
    }
}
#endif
