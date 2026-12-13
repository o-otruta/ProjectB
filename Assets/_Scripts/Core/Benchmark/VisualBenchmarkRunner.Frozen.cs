#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.IO;
using ProjectB.Core.BalanceBot;
using ProjectB.Elements;
using ProjectB.Enemies;
using UnityEngine;

namespace ProjectB.Core.Benchmark
{
    /// <summary>
    /// Sprint 21.11: the frozen look. A ring of the horde mix stands out of the hero's reach, gets wet and then frozen;
    /// an outer ring stays unfrozen for contrast. Shot wide (the play framing) and close up frame by frame (the ice glint
    /// moves), for before / after frames of the VoxelLit frozen look.
    /// </summary>
    public sealed partial class VisualBenchmarkRunner
    {
        private const int FrozenRingCount = 14;
        private const int FrozenContrastCount = 8;
        private const float FrozenCloseFov = 26f;
        private const int FrozenCloseFrames = 30;
        private static readonly List<EnemyBase> FrozenBuffer = new List<EnemyBase>(64);

        private IEnumerator RunFrozenScene(VisualBenchmarkPass pass)
        {
            Refreeze();
            FindAnyObjectByType<BalanceBotBrain>()?.Unbind();
            heroHealth.SetGodMode(true);
            heroAbilities.ClearActiveBuildForBenchmark();
            Transform announcements = vfx != null ? vfx.transform.Find("TextPopupCanvas") : null;
            if (announcements != null)
            {
                if (!announcements.TryGetComponent(out CanvasGroup group)) group = announcements.gameObject.AddComponent<CanvasGroup>();
                group.alpha = 0f;
            }

            Camera cam = cameraController != null ? cameraController.GetComponent<Camera>() : Camera.main;
            string dir = Path.Combine(settings.OutputDirectory, "frozen");
            Directory.CreateDirectory(dir);
            string orientation = pass.IsLandscape ? "land" : "port";
            Vector2Int size = pass.IsLandscape ? HitFlashShotSize : new Vector2Int(HitFlashShotSize.y, HitFlashShotSize.x);

            // Wide: the play framing.
            if (pass.IsLandscape && cameraController != null) cameraController.SetLandscapeFovOverride(pass.Fovs[0]);
            yield return StageFrozenRing(4.6f, 7.5f);
            yield return new WaitForEndOfFrame();
            if (cam != null) SaveFrozenShot(cam, size, Path.Combine(dir, $"{orientation}_wide.png"));

            // Close up, frame by frame: the glint runs across the ice.
            cheatMenu.ClearAllMobs();
            if (pass.IsLandscape && cameraController != null) cameraController.SetLandscapeFovOverride(FrozenCloseFov);
            yield return WaitGameSeconds(0.6f);
            yield return StageFrozenRing(4.6f, 6.2f);
            for (int f = 0; f < FrozenCloseFrames; f++)
            {
                for (int s = 0; s < 2; s++)
                {
                    Maintain();
                    yield return null;
                }
                yield return new WaitForEndOfFrame();
                if (cam != null) SaveFrozenShot(cam, size, Path.Combine(dir, $"{orientation}_close_{f:000}.png"));
            }

            if (pass.IsLandscape && cameraController != null) cameraController.SetLandscapeFovOverride(pass.Fovs[0]);
            cheatMenu.ClearAllMobs();
        }

        /// <summary>Spawns the ring, freezes it (wet, then frost: an instant Freeze) and adds an unfrozen outer ring.</summary>
        private IEnumerator StageFrozenRing(float rMin, float rMax)
        {
            cheatMenu.ClearAllMobs();
            UnityEngine.Random.InitState(settings.Seed);
            SpawnRing(null, FrozenRingCount, rMin, rMax);
            yield return WaitGameSeconds(0.25f);

            FrozenBuffer.Clear();
            foreach (var enemy in enemySpawner.Registry.Enemies)
            {
                if (enemy != null && !enemy.IsDead) FrozenBuffer.Add(enemy);
            }
            for (int i = 0; i < FrozenBuffer.Count; i++)
            {
                FrozenBuffer[i].ApplyEnvironmentElement(Element.Water, ElementOwner.Hero);
                FrozenBuffer[i].ApplyEnvironmentElement(Element.Frost, ElementOwner.Hero);
            }

            SpawnRing(null, FrozenContrastCount, rMax + 1.5f, rMax + 3f);
            yield return WaitGameSeconds(0.15f);
            yield return WaitCleanFrames();
        }

        private static void SaveFrozenShot(Camera cam, Vector2Int size, string path)
        {
            Texture2D tex = RenderCamera(cam, size.x, size.y);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Destroy(tex);
        }
    }
}
#endif
