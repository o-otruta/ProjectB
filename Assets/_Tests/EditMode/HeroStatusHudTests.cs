using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ProjectB.Data.Platform;
using ProjectB.EditorScripts.UiKit;
using ProjectB.Elements;
using ProjectB.UI;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Plan 22.4d: the hero's status badges next to the health bar (<see cref="HeroStatusHudUI"/>) — they come and go with
    /// the statuses, three at most in the tint priority, Frozen and Stunned bigger, a ring of the time left in whole steps,
    /// no allocations in the frame, the scene wiring and a layout clear of the HUD in landscape and portrait — and the soft
    /// glow of a damaging status at the screen edges (<see cref="HeroStatusGlowUI"/>), shown only in the Quiet feedback.
    /// </summary>
    public class HeroStatusHudTests
    {
        private const string GameplayPath = "Assets/_Scenes/Gameplay.unity";
        /// <summary>The health bar sits this far below the screen centre when the hero stands in the middle.</summary>
        private const float BarBelowCentre = 60f;
        /// <summary>The hero drifts off the centre (look-ahead, zoom): the badges must stay clear even this far off.</summary>
        private const float HeroDrift = 120f;

        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        // ---------------------------------------------------------------- badges

        [Test]
        public void Badges_ComeAndGoWithTheStatuses()
        {
            HeroStatusHudUI hud = NewHud();
            ElementConfig elements = ElementConfig.Default;
            Assert.AreEqual(0, hud.ShownCount);

            hud.Show(State(StatusFlags.Burning, 3f));
            Assert.AreEqual(1, hud.ShownCount);
            Assert.AreEqual(StatusFlags.Burning, hud.ShownAt(0));
            Assert.IsTrue(hud.BadgeAt(0).gameObject.activeSelf);
            Assert.IsFalse(hud.BadgeAt(1).gameObject.activeSelf);
            Assert.AreSame(elements.fireIcon, hud.IconAt(0).sprite, "the element's icon");
            Assert.AreEqual(elements.fireColor, hud.IconAt(0).color, "in the element's colour");
            Assert.AreEqual(elements.fireColor, hud.RingAt(0).color);

            ElementState both = State(StatusFlags.Burning, 2f);
            both.Flags |= StatusFlags.Poisoned;
            both.PoisonedTime = 4f;
            hud.Show(both);
            Assert.AreEqual(2, hud.ShownCount);
            Assert.AreEqual(StatusFlags.Poisoned, hud.ShownAt(1));
            Assert.AreSame(elements.poisonIcon, hud.IconAt(1).sprite);

            hud.Show(State(StatusFlags.Poisoned, 3f));
            Assert.AreEqual(1, hud.ShownCount, "the fire went out: its badge goes");
            Assert.AreEqual(StatusFlags.Poisoned, hud.ShownAt(0), "the next status moves up");

            hud.Show(default);
            Assert.AreEqual(0, hud.ShownCount);
            for (int i = 0; i < HeroStatusHudUI.MaxBadges; i++)
                Assert.IsFalse(hud.BadgeAt(i).gameObject.activeSelf, $"badge {i} hidden");
        }

        [Test]
        public void AtMostThreeBadges_InTintPriority_FrozenAndStunnedBigger()
        {
            HeroStatusHudUI hud = NewHud();
            var state = new ElementState
            {
                Flags = StatusFlags.Wet | StatusFlags.Tarred | StatusFlags.Poisoned | StatusFlags.Burning | StatusFlags.Frozen,
                WetTime = 5f, TarredTime = 4f, PoisonedTime = 4f, BurningTime = 3f, FrozenTime = 0.8f, Active = true
            };
            hud.Show(state);

            Assert.AreEqual(3, hud.ShownCount, "three badges at most");
            Assert.AreEqual(StatusFlags.Frozen, hud.ShownAt(0));
            Assert.AreEqual(StatusFlags.Burning, hud.ShownAt(1));
            Assert.AreEqual(StatusFlags.Poisoned, hud.ShownAt(2));
            Assert.AreEqual(ElementRules.DominantTint(state.Flags), hud.ShownAt(0), "the first badge is the model's tint");

            Assert.AreEqual(hud.BigBadgeSize, hud.BadgeAt(0).sizeDelta.x, 0.01f, "Frozen is bigger");
            Assert.AreEqual(hud.BadgeSize, hud.BadgeAt(1).sizeDelta.x, 0.01f);
            Assert.Greater(hud.BigBadgeSize, hud.BadgeSize);
            for (int i = 1; i < 3; i++)
            {
                float previousRight = hud.BadgeAt(i - 1).anchoredPosition.x + hud.BadgeAt(i - 1).sizeDelta.x * 0.5f;
                float left = hud.BadgeAt(i).anchoredPosition.x - hud.BadgeAt(i).sizeDelta.x * 0.5f;
                Assert.AreEqual(hud.Spacing, left - previousRight, 0.01f, $"badge {i} next to badge {i - 1}");
            }

            state.Flags = StatusFlags.Stunned | StatusFlags.Wet;
            state.StunnedTime = 0.6f;
            hud.Show(state);
            Assert.AreEqual(StatusFlags.Stunned, hud.ShownAt(0));
            Assert.AreEqual(hud.BigBadgeSize, hud.BadgeAt(0).sizeDelta.x, 0.01f, "Stunned is bigger");
            Assert.AreEqual(StatusFlags.Wet, hud.ShownAt(1));
            Assert.AreEqual(hud.BadgeSize, hud.BadgeAt(1).sizeDelta.x, 0.01f);
        }

        [Test]
        public void Ring_ShowsTheTimeLeft_InWholeSteps_AndARefreshFillsIt()
        {
            HeroStatusHudUI hud = NewHud();
            hud.Show(State(StatusFlags.Burning, 3f));
            Assert.AreEqual(1f, hud.RingAt(0).fillAmount, 1e-4f);

            hud.Show(State(StatusFlags.Burning, 1.5f));
            Assert.AreEqual(0.5f, hud.RingAt(0).fillAmount, 0.03f, "half the time left");
            float fill = hud.RingAt(0).fillAmount;
            Assert.AreEqual(Mathf.Round(fill * 48f) / 48f, fill, 1e-5f, "whole steps");

            hud.Show(State(StatusFlags.Burning, 1.49f));
            Assert.AreEqual(fill, hud.RingAt(0).fillAmount, 1e-6f, "a hundredth of a second moves nothing");

            hud.Show(State(StatusFlags.Burning, 3f));
            Assert.AreEqual(1f, hud.RingAt(0).fillAmount, 1e-4f, "still in the fire: full again");
        }

        [Test]
        public void Frame_AllocatesNothingAfterWarmup()
        {
            HeroStatusHudUI hud = NewHud();
            var states = new ElementState[4];
            states[0] = State(StatusFlags.Burning, 3f);
            states[1] = new ElementState
            {
                Flags = StatusFlags.Wet | StatusFlags.Frozen | StatusFlags.Poisoned, WetTime = 5f, FrozenTime = 0.8f,
                PoisonedTime = 4f, Active = true
            };
            states[2] = new ElementState
            {
                Flags = StatusFlags.Shocked | StatusFlags.Tarred, ShockedTime = 2.5f, TarredTime = 4f, Active = true
            };
            states[3] = default;

            void Frame(int frame)
            {
                ElementState s = states[(frame / 20) % states.Length];
                float t = 1f - (frame % 20) / 20f;
                s.BurningTime *= t;
                s.PoisonedTime *= t;
                s.ShockedTime *= t;
                hud.Show(s);
            }

            for (int frame = 0; frame < 160; frame++) Frame(frame);
            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int frame = 160; frame < 640; frame++) Frame(frame);
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, "Badges come, go and count down without allocating");
        }

        // ---------------------------------------------------------------- glow

        [Test]
        public void Glow_OnlyInQuiet_InTheColourOfTheDamagingStatus_FadesInAndOut()
        {
            var heroCfg = Track(ScriptableObject.CreateInstance<HeroStatusConfig>());
            HeroStatusGlowUI glow = NewGlow(heroCfg);
            ElementConfig elements = ElementConfig.Default;

            glow.Tick(StatusFlags.Burning, HeroStatusFeedback.Quiet, heroCfg.glowFadeSeconds * 0.5f);
            Assert.AreEqual(StatusFlags.Burning, glow.GlowStatus);
            Assert.Greater(glow.CurrentAlpha, 0f, "fades in");
            Assert.Less(glow.CurrentAlpha, heroCfg.glowAlpha);
            glow.Tick(StatusFlags.Burning, HeroStatusFeedback.Quiet, heroCfg.glowFadeSeconds);
            Assert.AreEqual(heroCfg.glowAlpha, glow.CurrentAlpha, 1f / 255f, "then holds, quietly");
            Assert.LessOrEqual(heroCfg.glowAlpha, 0.3f, "a soft glow, not a flash");
            var shipped = Resources.Load<HeroStatusConfig>("HeroStatusConfig");
            Assert.IsNotNull(shipped);
            Assert.AreEqual(0.03f, shipped.glowAlpha, 1e-4f, "Author, 12.12.2026: a hint at the edges; 0.1 washed them");
            Color c = glow.GlowImage.color;
            Assert.AreEqual(elements.fireColor.r, c.r, 1e-3f, "orange for Burning");
            Assert.AreEqual(elements.fireColor.g, c.g, 1e-3f);
            Assert.IsTrue(glow.GlowImage.enabled);

            glow.Tick(StatusFlags.Poisoned | StatusFlags.Wet, HeroStatusFeedback.Quiet, 0.016f);
            Assert.AreEqual(StatusFlags.Poisoned, glow.GlowStatus, "green for Poisoned; Wet does not hurt");
            Assert.AreEqual(elements.poisonColor.g, glow.GlowImage.color.g, 1e-3f);

            glow.Tick(StatusFlags.Shocked, HeroStatusFeedback.Quiet, 0.016f);
            Assert.AreEqual(StatusFlags.Shocked, glow.GlowStatus, "blue for current");
            Assert.AreEqual(elements.lightningColor.b, glow.GlowImage.color.b, 1e-3f);

            glow.Tick(StatusFlags.Wet | StatusFlags.Chilled, HeroStatusFeedback.Quiet, heroCfg.glowFadeSeconds * 2f);
            Assert.AreEqual(StatusFlags.None, glow.GlowStatus, "statuses without damage do not glow");
            Assert.AreEqual(0f, glow.CurrentAlpha, 1e-4f, "faded out");
            Assert.IsFalse(glow.GlowImage.enabled);

            glow.Tick(StatusFlags.Burning, HeroStatusFeedback.Full, 1f);
            Assert.AreEqual(0f, glow.CurrentAlpha, "Full: the red flash of each tick instead");
            glow.Tick(StatusFlags.Burning, HeroStatusFeedback.BadgeOnly, 1f);
            Assert.AreEqual(0f, glow.CurrentAlpha, "Badge only: nothing at the screen edges");
        }

        [Test]
        public void Glow_LoweredWhileShown_StillFadesOut()
        {
            var heroCfg = Track(ScriptableObject.CreateInstance<HeroStatusConfig>());
            heroCfg.glowAlpha = 0.1f;
            HeroStatusGlowUI glow = NewGlow(heroCfg);
            glow.Tick(StatusFlags.Burning, HeroStatusFeedback.Quiet, heroCfg.glowFadeSeconds * 2f);
            Assert.AreEqual(0.1f, glow.CurrentAlpha, 1f / 255f);

            heroCfg.glowAlpha = 0f; // the DEV menu or a test turns it off mid-run
            glow.Tick(StatusFlags.None, HeroStatusFeedback.Quiet, heroCfg.glowFadeSeconds + 0.01f);
            Assert.AreEqual(0f, glow.CurrentAlpha, "Fades from where it was, not at the speed of the new strength");
            Assert.IsFalse(glow.GlowImage.enabled);
        }

        [Test]
        public void Glow_HeldAndFading_AllocatesNothing()
        {
            var heroCfg = Track(ScriptableObject.CreateInstance<HeroStatusConfig>());
            HeroStatusGlowUI glow = NewGlow(heroCfg);
            void Frame(int frame)
            {
                StatusFlags flags = (frame / 30 % 3) switch
                {
                    0 => StatusFlags.Burning,
                    1 => StatusFlags.Poisoned,
                    _ => StatusFlags.None
                };
                glow.Tick(flags, HeroStatusFeedback.Quiet, 0.033f);
            }

            for (int frame = 0; frame < 120; frame++) Frame(frame);
            Assert.IsTrue(GcAllocs.CanCount());
            GcAllocs.Begin();
            for (int frame = 120; frame < 480; frame++) Frame(frame);
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, "no allocations in the frame");
        }

        // ---------------------------------------------------------------- scene

        [Test]
        public void GameplayScene_BadgesUnderTheHealthBar_GlowAboveTheVignette()
        {
            WithGameplayScene(hud =>
            {
                Transform hpBar = hud.Find("HpBar");
                Assert.IsNotNull(hpBar);
                Transform badges = hpBar.Find(HeroStatusHudTool.BADGES_NAME);
                Assert.IsNotNull(badges, "StatusBadges is a child of HpBar: it follows the hero");
                var ui = badges.GetComponent<HeroStatusHudUI>();
                Assert.IsNotNull(ui);
                for (int i = 0; i < HeroStatusHudUI.MaxBadges; i++)
                {
                    Assert.IsNotNull(ui.BadgeAt(i), $"badge {i}");
                    Assert.IsNotNull(ui.RingAt(i), $"ring {i}");
                    Assert.IsNotNull(ui.IconAt(i), $"icon {i}");
                    Assert.IsFalse(ui.BadgeAt(i).gameObject.activeSelf, $"badge {i} starts hidden");
                    Assert.AreEqual(Image.Type.Filled, ui.RingAt(i).type);
                    Assert.AreEqual(Image.FillMethod.Radial360, ui.RingAt(i).fillMethod);
                    foreach (Graphic g in ui.BadgeAt(i).GetComponentsInChildren<Graphic>(true))
                        Assert.IsFalse(g.raycastTarget, $"{g.name} must not catch the joystick's touches");
                    Assert.IsEmpty(ui.BadgeAt(i).GetComponentsInChildren<TMPro.TMP_Text>(true), "no text on the badges");
                }

                DamageVignetteUI vignette = hud.root.GetComponentInChildren<DamageVignetteUI>(true);
                Assert.IsNotNull(vignette);
                Transform glow = vignette.transform.parent.Find(HeroStatusHudTool.GLOW_NAME);
                Assert.IsNotNull(glow, "StatusGlow next to the damage vignette");
                Assert.AreEqual(vignette.transform.GetSiblingIndex() + 1, glow.GetSiblingIndex());
                var glowUi = glow.GetComponent<HeroStatusGlowUI>();
                Assert.IsNotNull(glowUi);
                Assert.IsNotNull(glowUi.GlowImage);
                Assert.IsFalse(glowUi.GlowImage.raycastTarget);
                Assert.IsFalse(glowUi.GlowImage.enabled, "hidden until a status burns");
            });
        }

        [Test]
        public void Badges_StayClearOfTheHud_InLandscapeAndPortrait()
        {
            WithGameplayScene(hud =>
            {
                Transform hpBar = hud.Find("HpBar");
                RectTransform badges = (RectTransform)hpBar.Find(HeroStatusHudTool.BADGES_NAME);
                Assert.IsNotNull(badges);
                string[] neighbours =
                {
                    "PauseButton", "XpBar", "RunTimerHud", "RunTimerHud/BossTrack", "Counters", "ComboHud", "AbilityHud",
                    "UltimateButton"
                };
                var sizes = new[]
                {
                    (LayoutMode.Landscape, new Vector2(1920f, 1080f)),
                    (LayoutMode.Portrait, new Vector2(1080f, 1920f)),
                    (LayoutMode.Portrait, new Vector2(1080f, 2340f))
                };

                foreach (var (mode, screen) in sizes)
                {
                    var screenRect = new Rect(Vector2.zero, screen);
                    // Health bar under a hero in the middle of the screen, badges to its right at full width (three
                    // big ones), widened by how far the hero drifts off the centre.
                    Rect bar = RectOf(screenRect, hpBar, mode);
                    Vector2 barCentre = screenRect.center + new Vector2(0f, -BarBelowCentre);
                    bar = new Rect(barCentre - bar.size * 0.5f, bar.size);
                    Rect zone = RectOf(bar, badges, mode);
                    zone = Rect.MinMaxRect(zone.xMin - HeroDrift, zone.yMin - HeroDrift, zone.xMax + HeroDrift, zone.yMax + HeroDrift);
                    Assert.Greater(zone.width, 2f * HeroDrift + 200f, "the zone covers three badges");
                    Assert.IsTrue(screenRect.Contains(zone.min) && screenRect.Contains(zone.max), $"{mode} {screen}: on screen");

                    foreach (string path in neighbours)
                    {
                        Transform t = hud.Find(path);
                        if (t == null) continue;
                        Rect parent = path.Contains("/") ? RectOf(screenRect, t.parent, mode) : screenRect;
                        Rect other = RectOf(parent, t, mode);
                        Assert.IsFalse(zone.Overlaps(other), $"{mode} {screen}: badges overlap {path} ({zone} vs {other})");
                    }
                }
            });
        }

        // ---------------------------------------------------------------- plumbing

        private static ElementState State(StatusFlags flag, float seconds)
        {
            var s = new ElementState { Flags = flag, Active = true };
            switch (flag)
            {
                case StatusFlags.Burning: s.BurningTime = seconds; break;
                case StatusFlags.Poisoned: s.PoisonedTime = seconds; break;
                case StatusFlags.Wet: s.WetTime = seconds; break;
                case StatusFlags.Chilled: s.ChilledTime = seconds; break;
                case StatusFlags.Frozen: s.FrozenTime = seconds; break;
                case StatusFlags.Shocked: s.ShockedTime = seconds; break;
                case StatusFlags.Stunned: s.StunnedTime = seconds; break;
                case StatusFlags.Tarred: s.TarredTime = seconds; break;
            }
            return s;
        }

        /// <summary>A health bar on a canvas with the badges the HUD tool builds.</summary>
        private HeroStatusHudUI NewHud()
        {
            var canvas = Track(new GameObject("Canvas", typeof(RectTransform), typeof(Canvas)));
            var bar = new GameObject("HpBar", typeof(RectTransform));
            bar.transform.SetParent(canvas.transform, false);
            ((RectTransform)bar.transform).sizeDelta = new Vector2(168f, 28f);
            HeroStatusHudUI hud = HeroStatusHudTool.BuildBadges(bar.transform);
            hud.Construct(null, ElementConfig.Default);
            return hud;
        }

        private HeroStatusGlowUI NewGlow(HeroStatusConfig heroCfg)
        {
            var canvas = Track(new GameObject("Canvas", typeof(RectTransform), typeof(Canvas)));
            var vignette = new GameObject("DamageVignette", typeof(RectTransform), typeof(Image), typeof(DamageVignetteUI));
            vignette.transform.SetParent(canvas.transform, false);
            HeroStatusGlowUI glow = HeroStatusHudTool.BuildGlow(vignette.GetComponent<DamageVignetteUI>());
            glow.Construct(null, ElementConfig.Default, heroCfg);
            return glow;
        }

        private static void WithGameplayScene(System.Action<Transform> body)
        {
            Scene loaded = SceneManager.GetSceneByPath(GameplayPath);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(GameplayPath, OpenSceneMode.Additive) : loaded;
            try
            {
                Transform hud = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name == "SafeAreaHUD") hud = t;
                    }
                }
                Assert.IsNotNull(hud, "SafeAreaHUD");
                body(hud);
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>The rect <paramref name="t"/> takes inside <paramref name="parent"/> in <paramref name="mode"/>.</summary>
        private static Rect RectOf(Rect parent, Transform t, LayoutMode mode)
        {
            var rt = (RectTransform)t;
            Vector2 aMin = rt.anchorMin, aMax = rt.anchorMax, pivot = rt.pivot, pos = rt.anchoredPosition, size = rt.sizeDelta;
            if (t.TryGetComponent(out ResponsiveRect rr) && rr.HasPreset(mode))
            {
                RectPreset p = rr.GetPreset(mode);
                aMin = p.anchorMin;
                aMax = p.anchorMax;
                pivot = p.pivot;
                pos = p.anchoredPosition;
                size = p.sizeDelta;
            }

            Vector2 lo = parent.min + Vector2.Scale(parent.size, aMin);
            Vector2 hi = parent.min + Vector2.Scale(parent.size, aMax);
            Vector2 full = hi - lo + size;
            Vector2 pivotPoint = lo + Vector2.Scale(hi - lo, pivot) + pos;
            Vector2 min = pivotPoint - Vector2.Scale(full, pivot);
            return new Rect(min, full);
        }

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }
    }
}
