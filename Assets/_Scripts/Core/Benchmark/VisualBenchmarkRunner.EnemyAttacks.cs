#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.IO;
using ProjectB.Combat;
using ProjectB.Core.BalanceBot;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using UnityEngine;

namespace ProjectB.Core.Benchmark
{
    /// <summary>
    /// 22.3f: the enemy attack motion. The hero stands unarmed and invulnerable in a ring of every biting type of the
    /// first map. In landscape the ring is shot close up, frame by frame, once per lunge variant (distance × duration)
    /// for a side-by-side comparison: there the biters are spread out and held in place (longer reach, almost no
    /// speed, the orc does not charge), so every lunge reads on its own instead of in a pile on the hero. Then, in both orientations, a wider clip with the default motion adds a Goblin
    /// Shooter throwing from range and a goblin shaman casting from a puddle, and the same clip again with the motion
    /// off (reference frames and the draw-call baseline, attacks/draw_calls.txt). The shared
    /// <see cref="AttackMotionConfig"/> is changed only for the scene and restored.
    /// </summary>
    public sealed partial class VisualBenchmarkRunner
    {
        private static readonly float[] AttackLungeDistances = { 0.2f, 0.35f, 0.5f };
        private static readonly float[] AttackLungeDurations = { 0.15f, 0.22f, 0.3f };
        // The brief's default is 0.06 s out of 0.2 s: the same share for every variant.
        private const float AttackOutShare = 0.3f;
        private const float AttackRingRadius = 2.6f;
        private const float AttackSettleSeconds = 2f;
        private const int AttackVariantFrames = 180;
        private const int AttackDefaultFrames = 240;
        // The closest framing the camera allows (CameraController clamps the override to 20).
        private const float AttackCloseFov = 20f;
        // The spread ring of the variant clips: biters stand this far from the hero and bite from there.
        private const float AttackSpreadRadius = 2f;
        private const float AttackSpreadReach = 2.1f;
        private const float AttackHoldSlow = 0.01f;
        private const float AttackShooterDistance = 9f;
        private const float AttackShamanDistance = 6.5f;
        private const float AttackPuddleRadius = 2f;
        private static readonly Vector2Int AttackVariantShotSize = new(1280, 720);
        private float attackClipDrawCalls;
        private float attackClipSetPass;

        private IEnumerator RunEnemyAttacksScene(VisualBenchmarkPass pass)
        {
            AttackMotionConfig motion = AttackMotionConfig.Default;
            float distance = motion.lungeDistance;
            float lungeOut = motion.lungeOut;
            float lungeBack = motion.lungeBack;
            bool motionOn = motion.enabled;
            var reach = new List<float>(settings.AttackBiters.Count);
            var chargeRange = new List<float>(settings.AttackBiters.Count);
            for (int i = 0; i < settings.AttackBiters.Count; i++)
            {
                EnemyData data = settings.AttackBiters[i];
                reach.Add(data.contactRadius);
                chargeRange.Add(data is ChargerEnemyData charger ? charger.chargeTriggerRange : 0f);
            }
            HeroCombat weapon = heroHealth.GetComponent<HeroCombat>();
            bool weaponWasOn = weapon != null && weapon.enabled;
            try
            {
                Refreeze();
                FindAnyObjectByType<BalanceBotBrain>()?.Unbind();
                heroHealth.SetGodMode(true);
                heroAbilities.ClearActiveBuildForBenchmark();
                // No hero weapon: the biters must live through the clip.
                if (weapon != null) weapon.enabled = false;
                Transform announcements = vfx != null ? vfx.transform.Find("TextPopupCanvas") : null;
                if (announcements != null)
                {
                    if (!announcements.TryGetComponent(out CanvasGroup group)) group = announcements.gameObject.AddComponent<CanvasGroup>();
                    group.alpha = 0f;
                }

                Camera cam = cameraController != null ? cameraController.GetComponent<Camera>() : Camera.main;
                string dir = Path.Combine(settings.OutputDirectory, "attacks");
                Directory.CreateDirectory(dir);
                string orientation = pass.IsLandscape ? "land" : "port";

                if (pass.IsLandscape)
                {
                    SpreadAttackRing(true, reach, chargeRange);
                    if (cameraController != null) cameraController.SetLandscapeFovOverride(AttackCloseFov);
                    for (int d = 0; d < AttackLungeDistances.Length; d++)
                    {
                        for (int t = 0; t < AttackLungeDurations.Length; t++)
                        {
                            float total = AttackLungeDurations[t];
                            motion.lungeDistance = AttackLungeDistances[d];
                            motion.lungeOut = total * AttackOutShare;
                            motion.lungeBack = total - motion.lungeOut;
                            string label = $"d{Mathf.RoundToInt(motion.lungeDistance * 100f):000}_t{Mathf.RoundToInt(total * 100f):000}";
                            Status = $"{pass.Label}: attack motion {label}";
                            yield return StageAttackRing(withRanged: false, pass.IsLandscape, spread: true);
                            yield return CaptureAttackClip(cam, AttackVariantShotSize, AttackVariantFrames,
                                Path.Combine(dir, $"{orientation}_{label}_"));
                        }
                    }
                    SpreadAttackRing(false, reach, chargeRange);
                }

                motion.lungeDistance = distance;
                motion.lungeOut = lungeOut;
                motion.lungeBack = lungeBack;
                Status = $"{pass.Label}: attack motion default with ranged";
                if (pass.IsLandscape && cameraController != null) cameraController.SetLandscapeFovOverride(pass.Fovs[0]);
                yield return StageAttackRing(withRanged: true, pass.IsLandscape);
                Vector2Int size = pass.IsLandscape ? HitFlashShotSize : new Vector2Int(HitFlashShotSize.y, HitFlashShotSize.x);
                yield return CaptureAttackClip(cam, size, AttackDefaultFrames, Path.Combine(dir, $"{orientation}_default_"));
                float drawCallsOn = attackClipDrawCalls;
                float setPassOn = attackClipSetPass;

                // The same staging without the motion: the reference clip and the draw-call baseline.
                Status = $"{pass.Label}: attack motion off";
                motion.enabled = false;
                yield return StageAttackRing(withRanged: true, pass.IsLandscape);
                yield return CaptureAttackClip(cam, size, AttackDefaultFrames, Path.Combine(dir, $"{orientation}_off_"));
                motion.enabled = motionOn;
                File.AppendAllText(Path.Combine(dir, "draw_calls.txt"),
                    $"{orientation}: motion on {drawCallsOn:F1} draw calls, {setPassOn:F1} SetPass; " +
                    $"off {attackClipDrawCalls:F1} draw calls, {attackClipSetPass:F1} SetPass ({AttackDefaultFrames} frames each)\n");
            }
            finally
            {
                motion.lungeDistance = distance;
                motion.lungeOut = lungeOut;
                motion.lungeBack = lungeBack;
                motion.enabled = motionOn;
                SpreadAttackRing(false, reach, chargeRange);
                if (weapon != null) weapon.enabled = weaponWasOn;
                if (pass.IsLandscape && cameraController != null) cameraController.SetLandscapeFovOverride(pass.Fovs[0]);
                cheatMenu.ClearAllMobs();
                enemySpawner.Elemental?.Surfaces.Clear();
            }
        }

        /// <summary>
        /// Every biter of the map in an even ring around the hero, the same layout each time; with
        /// <paramref name="withRanged"/> also the thrower and the shaman on its puddle, on the long axis of the screen.
        /// </summary>
        private IEnumerator StageAttackRing(bool withRanged, bool landscape, bool spread = false)
        {
            cheatMenu.ClearAllMobs();
            enemySpawner.Elemental?.Surfaces.Clear();
            Random.InitState(settings.Seed);
            Vector3 hero = heroHealth.transform.position;
            int count = settings.AttackBiters.Count;
            float radius = spread ? AttackSpreadRadius : AttackRingRadius;
            for (int i = 0; i < count; i++)
            {
                float angle = (90f + i * 360f / count) * Mathf.Deg2Rad;
                Vector3 at = hero + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                EnemyBase enemy = enemySpawner.SpawnEventEnemy(settings.AttackBiters[i], at);
                if (spread && enemy != null) enemy.ApplySlow(AttackHoldSlow, 600f);
            }

            if (withRanged)
            {
                Vector3 axis = landscape ? Vector3.right : Vector3.forward;
                if (settings.AttackShooter != null)
                    enemySpawner.SpawnEventEnemy(settings.AttackShooter, hero + axis * AttackShooterDistance);
                if (settings.AttackShaman != null)
                {
                    Vector3 puddle = hero - axis * AttackShamanDistance;
                    enemySpawner.Elemental?.Surfaces.Create(SurfaceType.Water, puddle, AttackPuddleRadius, 60f, ElementOwner.Enemy);
                    enemySpawner.SpawnEventEnemy(settings.AttackShaman, puddle);
                }
            }

            yield return WaitGameSeconds(AttackSettleSeconds);
            yield return WaitCleanFrames();
        }

        /// <summary>
        /// Longer reach for the spread ring (and no charge: a held orc would crawl through its dash for the whole clip),
        /// or the data's own values back. Changes the shared enemy data in memory only.
        /// </summary>
        private void SpreadAttackRing(bool spread, List<float> reach, List<float> chargeRange)
        {
            for (int i = 0; i < settings.AttackBiters.Count && i < reach.Count; i++)
            {
                EnemyData data = settings.AttackBiters[i];
                data.contactRadius = spread ? Mathf.Max(reach[i], AttackSpreadReach) : reach[i];
                if (data is ChargerEnemyData charger) charger.chargeTriggerRange = spread ? 0f : chargeRange[i];
            }
        }

        /// <summary>
        /// One JPG per game frame (the bot's fixed step), so the clip plays at game speed at the bot's frame rate. Leaves
        /// the clip's mean draw calls and SetPass calls in <see cref="attackClipDrawCalls"/> / <see cref="attackClipSetPass"/>.
        /// </summary>
        private IEnumerator CaptureAttackClip(Camera cam, Vector2Int size, int frames, string pathPrefix)
        {
            double drawCalls = 0d;
            double setPass = 0d;
            for (int f = 0; f < frames; f++)
            {
                Maintain();
                yield return null;
                // Counters of the last game frame, before the capture render adds its own.
                drawCalls += SumRecorders(drawCallRecorders);
                setPass += setPassRecorder.Valid ? setPassRecorder.LastValue : 0;
                yield return new WaitForEndOfFrame();
                if (cam == null) continue;
                Texture2D tex = RenderCamera(cam, size.x, size.y);
                File.WriteAllBytes($"{pathPrefix}{f:000}.jpg", tex.EncodeToJPG(88));
                Destroy(tex);
            }
            attackClipDrawCalls = (float)(drawCalls / Mathf.Max(1, frames));
            attackClipSetPass = (float)(setPass / Mathf.Max(1, frames));
        }
    }
}
#endif
