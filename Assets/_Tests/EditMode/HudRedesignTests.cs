using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ProjectB.Abilities;
using ProjectB.Data.Platform;
using ProjectB.UI;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// UI redesign (variant A), gameplay HUD: wave track blocks, compact "current only" HP label, and the
    /// Gameplay.unity wiring (HP under the hero, XP level tag, wave track, no locked-slot chips).
    /// </summary>
    public class HudRedesignTests
    {
        private const string GameplayPath = "Assets/_Scenes/Gameplay.unity";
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

        private static object GetPrivate(object target, string field)
        {
            FieldInfo f = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(f, $"{target.GetType().Name}.{field} missing");
            return f.GetValue(target);
        }

        [Test]
        public void WaveTrack_BlockEndsOnTheMiniBossWave()
        {
            Assert.AreEqual(1, WaveTrackUI.GetBlockStart(1, 5));
            Assert.AreEqual(1, WaveTrackUI.GetBlockStart(5, 5), "the mini-boss wave closes its block");
            Assert.AreEqual(6, WaveTrackUI.GetBlockStart(6, 5));
            Assert.AreEqual(21, WaveTrackUI.GetBlockStart(25, 5), "boss wave 25 closes block 21..25");
            Assert.AreEqual(1, WaveTrackUI.GetBlockStart(0, 5), "pre-run wave clamps to the first block");
            Assert.AreEqual(4, WaveTrackUI.GetBlockStart(4, 1), "degenerate interval → one wave per block");

            Assert.AreEqual(WaveTrackUI.NodeState.Done, WaveTrackUI.GetNodeState(2, 3));
            Assert.AreEqual(WaveTrackUI.NodeState.Current, WaveTrackUI.GetNodeState(3, 3));
            Assert.AreEqual(WaveTrackUI.NodeState.Upcoming, WaveTrackUI.GetNodeState(4, 3));
        }

        [Test]
        public void ProgressBar_CurrentFormat_ShowsOnlyTheValue()
        {
            var go = new GameObject("Bar", typeof(RectTransform), typeof(ProgressBarUI));
            created.Add(go);
            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            fill.transform.SetParent(go.transform, false);
            var label = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            label.transform.SetParent(go.transform, false);

            var bar = go.GetComponent<ProgressBarUI>();
            bar.EditorSetup(fill, null, label, ProgressLabelFormat.Current, UiColor.HpFill);
            bar.SetValue(176, 200, true);
            Assert.AreEqual("176", label.text);
        }

        [Test]
        public void AbilityHudSlot_RevealsActiveIconAsCooldownRunsDown()
        {
            const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
            var prefab = AssetDatabase.LoadAssetAtPath<AbilityHudSlotUI>("Assets/_Prefabs/UI/AbilityHudSlot.prefab");
            var data = AssetDatabase.LoadAssetAtPath<FireballAbilityData>("Assets/_ScriptableObjects/Abilities/FireballData.asset");
            var slot = Object.Instantiate(prefab);
            created.Add(slot.gameObject);
            var ability = new GameObject("Fireball").AddComponent<FireballAbility>();
            created.Add(ability.gameObject);
            var overlay = (Image)GetPrivate(slot, "cooldownOverlay");
            // Authored as a radial fill from the top, counterclockwise: the shrinking overlay reveals the icon clockwise.
            Assert.IsNotNull(overlay.sprite);
            Assert.AreEqual(Image.Type.Filled, overlay.type);
            Assert.AreEqual(Image.FillMethod.Radial360, overlay.fillMethod);
            Assert.AreEqual((int)Image.Origin360.Top, overlay.fillOrigin);
            Assert.IsFalse(overlay.fillClockwise, "A shrinking overlay reveals the icon clockwise");
            Assert.IsFalse(overlay.raycastTarget);
            Assert.IsFalse(overlay.enabled);

            var startCooldown = typeof(ActiveAbility).GetMethod("StartCooldown", privateInstance);
            var nextActivationTime = typeof(ActiveAbility).GetField("nextActivationTime", privateInstance);
            var lateUpdate = typeof(AbilityHudSlotUI).GetMethod("LateUpdate", privateInstance);
            int channelsBefore = UiChannels.InUse;
            startCooldown.Invoke(ability, new object[] { 4f });
            slot.SetAbility(data, 1, ability);
            Assert.IsTrue(overlay.enabled);
            var fill = overlay.GetComponent<UiChannelImage>();
            Assert.IsNotNull(fill);
            Assert.IsTrue(fill.IsRadial, "a running cooldown is cut by the Channel shader, not by rebuilding the mesh");
            Assert.AreEqual(channelsBefore + 1, UiChannels.InUse, "level 1: only the cooldown holds a channel");
            Assert.AreSame(UiTheme.Current.channelMaterial, overlay.material, "one shared material, so the slot still batches");
            Assert.AreEqual(Image.Type.Simple, overlay.type);
            Assert.AreEqual(1f, slot.CooldownOverlayFraction, 0.001f);

            nextActivationTime.SetValue(ability, Time.time + 2f);
            lateUpdate.Invoke(slot, null);
            Assert.AreEqual(0.5f, slot.CooldownOverlayFraction, 0.001f);
            Assert.AreEqual(0.5f, UiChannels.GetFill(fill.Channel), 0.001f);

            nextActivationTime.SetValue(ability, Time.time);
            lateUpdate.Invoke(slot, null);
            Assert.AreEqual(0f, slot.CooldownOverlayFraction, 0.001f);
            Assert.IsTrue(overlay.enabled, "the shader draws nothing at 0; toggling the image would re-batch the canvas");

            startCooldown.Invoke(ability, new object[] { 4f });
            lateUpdate.Invoke(slot, null);
            Assert.AreEqual(1f, slot.CooldownOverlayFraction, 0.001f);
            slot.SetEmpty(AbilityType.Active);
            Assert.IsFalse(overlay.enabled);
            Assert.IsFalse(fill.IsBound);
            Assert.AreEqual(channelsBefore, UiChannels.InUse, "an empty slot gives its channel back");
            Assert.AreEqual(Image.Type.Filled, overlay.type, "unbinding restores the authored fill");
            Assert.AreEqual((int)Image.Origin360.Top, overlay.fillOrigin);
            Assert.IsFalse(overlay.fillClockwise);
        }

        private static void AssertColor(Color expected, Color actual, string message = null)
        {
            Assert.AreEqual(expected.r, actual.r, 1e-4f, message);
            Assert.AreEqual(expected.g, actual.g, 1e-4f, message);
            Assert.AreEqual(expected.b, actual.b, 1e-4f, message);
            Assert.AreEqual(expected.a, actual.a, 1e-4f, message);
        }

        [Test]
        public void AbilityHudSlot_OverdriveGlowAndIridescentFrame_AnimateThroughChannelTints()
        {
            const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
            var prefab = AssetDatabase.LoadAssetAtPath<AbilityHudSlotUI>("Assets/_Prefabs/UI/AbilityHudSlot.prefab");
            var data = AssetDatabase.LoadAssetAtPath<FireballAbilityData>("Assets/_ScriptableObjects/Abilities/FireballData.asset");
            var slot = Object.Instantiate(prefab);
            created.Add(slot.gameObject);
            var glow = (Image)GetPrivate(slot, "glowImage");
            var border = (Image)GetPrivate(slot, "borderImage");
            var lateUpdate = typeof(AbilityHudSlotUI).GetMethod("LateUpdate", privateInstance);
            var animTime = typeof(AbilityHudSlotUI).GetField("animTime", privateInstance);
            UiTheme theme = UiTheme.Current;
            Color rarity = theme.GetRarityColor(data.rarity);
            int before = UiChannels.InUse;

            slot.SetAbility(data, 20);
            Assert.AreEqual(2, slot.OverdriveTier);
            Assert.IsTrue(glow.gameObject.activeSelf);
            Assert.AreEqual(before + 1, UiChannels.InUse, "tier 2: the glow holds a channel, the gold frame does not");
            Assert.AreSame(theme.channelMaterial, glow.material);
            Assert.AreEqual(1f, glow.color.a, "the glow image stays opaque; its pulse lives in the channel tint");
            Assert.AreEqual(0.6f, slot.GlowAlpha, 1e-4f);
            AssertColor(theme.GetOverdriveColor(2, rarity), slot.FrameColor);

            lateUpdate.Invoke(slot, null);
            float t = (float)animTime.GetValue(slot);
            Assert.AreEqual(0.35f + 0.35f * (Mathf.Sin(t * 4f) + 1f) * 0.5f, slot.GlowAlpha, 1e-4f);
            Assert.AreEqual(1f, glow.color.a, "the pulse never rewrites the vertex colour");

            slot.SetAbility(data, 30);
            Assert.AreEqual(3, slot.OverdriveTier);
            Assert.AreEqual(before + 2, UiChannels.InUse, "tier 3: the iridescent frame takes a channel too");
            Assert.AreSame(theme.channelMaterial, border.material);
            AssertColor(Color.white, border.color, "the frame colour lives in the channel tint");
            AssertColor(theme.GetOverdriveColor(3, rarity), slot.FrameColor);

            animTime.SetValue(slot, 1f);
            lateUpdate.Invoke(slot, null);
            t = (float)animTime.GetValue(slot);
            Color.RGBToHSV(theme.overdriveTier3, out float h, out float s, out float v);
            AssertColor(Color.HSVToRGB(Mathf.Repeat(h + t * 0.25f, 1f), s, v), slot.FrameColor);
            AssertColor(Color.white, border.color, "the hue cycle never rewrites the vertex colour");

            slot.SetAbility(data, 1);
            Assert.AreEqual(0, slot.OverdriveTier);
            Assert.IsFalse(glow.gameObject.activeSelf);
            Assert.AreEqual(before, UiChannels.InUse, "below tier 2 both channels go back");
            AssertColor(theme.GetOverdriveColor(0, rarity), border.color);
        }

        [Test]
        public void GameplayHud_HpUnderHero_XpLevelTag_WaveTrack_NoLockedChips()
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
                Assert.IsNotNull(hud);

                var hp = hud.Find("HpBar").GetComponent<HpBarUI>();
                Assert.IsTrue(hp.FollowsHero, "HP bar pinned under the hero");
                Assert.IsNull(GetPrivate(hp, "hpText") as Object, "no 'cur / max' writer on the compact bar");
                Assert.AreEqual(ProgressLabelFormat.Current, GetPrivate(hud.Find("HpBar").GetComponent<ProgressBarUI>(), "labelFormat"));

                var xp = hud.Find("XpBar").GetComponent<XpBarUI>();
                var badge = GetPrivate(xp, "levelBadgeText") as TMP_Text;
                Assert.IsNotNull(badge);
                Assert.AreEqual("LevelTag", badge.transform.parent.name, "level shown in the gold tag");

                var track = hud.Find("WaveHud/WaveTrack").GetComponent<WaveTrackUI>();
                Assert.IsNotNull(track, "wave track replaces the WAVE n label");
                Assert.AreEqual(5, ((Image[])GetPrivate(track, "nodes")).Length);
                Assert.AreEqual(4, ((TMP_Text[])GetPrivate(track, "nodeLabels")).Length);
                Assert.IsNotNull(GetPrivate(track, "bossIcon") as Object);
                Assert.IsFalse(hud.Find("WaveHud/WaveText").gameObject.activeSelf);

                Assert.IsNull(hud.Find("AbilityHud/ActiveSlots/LockedChip"), "no '🔒 +N' chip");
                Assert.IsNull(hud.Find("AbilityHud/PassiveSlots/LockedChip"));
                var abilities = hud.Find("AbilityHud").GetComponent<AbilityHudUI>();
                Assert.IsNull(GetPrivate(abilities, "activeLockedChip") as Object);
                Assert.IsNull(GetPrivate(abilities, "passiveLockedChip") as Object);
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void UiVerticalGradient_FadesTopToZeroAtBottom_AndRespectsSolidTopPadding()
        {
            var go = new GameObject("TopScrim", typeof(RectTransform), typeof(Image), typeof(UiVerticalGradient));
            created.Add(go);

            var grad = go.GetComponent<UiVerticalGradient>();
            grad.Configure(1f, 0f, 1.5f, 96f, 4);

            const float yMin = -248f;
            const float yMax = 0f;
            Assert.AreEqual(1f, grad.EvaluateAlphaFactor(yMax, yMin, yMax), 0.001f);
            Assert.AreEqual(1f, grad.EvaluateAlphaFactor(yMax - 96f, yMin, yMax), 0.001f);
            float mid = grad.EvaluateAlphaFactor(-172f, yMin, yMax);
            Assert.Greater(mid, 0f);
            Assert.Less(mid, 1f);
            Assert.AreEqual(0f, grad.EvaluateAlphaFactor(yMin, yMin, yMax), 0.001f);

            using (var vh = new VertexHelper())
            {
                Color32 white = new Color32(255, 255, 255, 255);
                vh.AddVert(new Vector3(-100f, yMin, 0f), white, new Vector4(0f, 0f, 0f, 0f));
                vh.AddVert(new Vector3(-100f, yMax, 0f), white, new Vector4(0f, 1f, 0f, 0f));
                vh.AddVert(new Vector3(100f, yMax, 0f), white, new Vector4(1f, 1f, 0f, 0f));
                vh.AddVert(new Vector3(100f, yMin, 0f), white, new Vector4(1f, 0f, 0f, 0f));
                vh.AddTriangle(0, 1, 2);
                vh.AddTriangle(2, 3, 0);

                grad.ModifyMesh(vh);

                Assert.AreEqual(12, vh.currentVertCount, "4 fade strips + 1 solid band = 6 rows (12 vertices)");
                UIVertex v = default;
                vh.PopulateUIVertex(ref v, 0);
                Assert.AreEqual(255, v.color.a, "top edge stays full alpha");
                vh.PopulateUIVertex(ref v, vh.currentVertCount - 1);
                Assert.AreEqual(0, v.color.a, "bottom edge fades cleanly to zero");
            }
        }

        [Test]
        public void GameplayHud_TopBarIsFrameless_OverTopGradientScrim_AndAlignedInLandscape()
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
                Assert.IsNotNull(hud);

                // Top gradient scrim sits behind all HUD widgets, shares the HUD Canvas, and fades to zero.
                Transform scrim = hud.Find("TopGradientScrim");
                Assert.IsNotNull(scrim, "TopGradientScrim missing");
                Assert.AreEqual(0, scrim.GetSiblingIndex(), "TopGradientScrim must stay at sibling 0 behind HUD controls");
                Assert.IsNull(scrim.GetComponent<Canvas>(), "TopGradientScrim must share SafeAreaHUD's consolidated Canvas");
                var scrimImg = scrim.GetComponent<Image>();
                Assert.IsNotNull(scrimImg);
                Assert.IsTrue(scrimImg.enabled);
                Assert.AreEqual(Image.Type.Simple, scrimImg.type, "TopGradientScrim must stay Simple so UiVerticalGradient subdivides a quad");
                Assert.IsFalse(scrimImg.raycastTarget);
                var scrimThemed = scrim.GetComponent<ThemedGraphic>();
                Assert.IsNotNull(scrimThemed);
                float scrimAlpha = (float)GetPrivate(scrimThemed, "alpha");
                Assert.GreaterOrEqual(scrimAlpha, 0.3f);
                Assert.LessOrEqual(scrimAlpha, 0.65f);
                var grad = scrim.GetComponent<UiVerticalGradient>();
                Assert.IsNotNull(grad);
                Assert.Greater(grad.TopAlpha, 0f);
                Assert.AreEqual(0f, grad.BottomAlpha, 0.001f);
                var bleed = scrim.GetComponent<SafeAreaTopBleed>();
                Assert.IsNotNull(bleed, "SafeAreaTopBleed missing on TopGradientScrim");
                Assert.IsTrue(bleed.BleedTop && bleed.BleedLeft && bleed.BleedRight);
                var scrimRr = scrim.GetComponent<ResponsiveRect>();
                Assert.IsNotNull(scrimRr);
                Assert.IsTrue(scrimRr.HasPreset(LayoutMode.Portrait));
                Assert.IsTrue(scrimRr.HasPreset(LayoutMode.Landscape));

                // Top-bar counters and wave track have no capsule backdrop.
                foreach (string path in new[] { "Counters/CoinHud", "Counters/KillsHud", "WaveHud/WaveTrack" })
                {
                    Transform t = hud.Find(path);
                    Assert.IsNotNull(t, path);
                    var themed = t.GetComponent<ThemedGraphic>();
                    Assert.IsNotNull(themed, $"{path} keeps its theme binding");
                    Assert.AreEqual(0f, (float)GetPrivate(themed, "alpha"), 0.001f, $"{path} must be frameless (no pill)");
                    var img = t.GetComponent<Image>();
                    Assert.IsNotNull(img, path);
                    Assert.IsFalse(img.enabled, $"{path} Image should be disabled when frameless");
                    Assert.IsFalse(img.raycastTarget, $"{path} must not block raycasts");

                    var hl = t.GetComponent<HorizontalLayoutGroup>();
                    Assert.IsNotNull(hl, path);
                    Assert.AreEqual(0, hl.padding.top, $"{path} top padding removed with pill");
                    Assert.AreEqual(0, hl.padding.bottom, $"{path} bottom padding removed with pill");
                }

                // Coin/Kill values sit snugly beside icons without flexible spacer expansion.
                foreach (string valuePath in new[] { "Counters/CoinHud/Value", "Counters/KillsHud/Value" })
                {
                    var le = hud.Find(valuePath).GetComponent<LayoutElement>();
                    Assert.IsNotNull(le, valuePath);
                    Assert.LessOrEqual(le.flexibleWidth, 0f, $"{valuePath} should stay snug beside its icon");
                }

                // Wave track caption uses the shadowed H2 style so it stays crisp over grass.
                var captionTt = hud.Find("WaveHud/WaveTrack/Caption").GetComponent<ThemedText>();
                Assert.IsNotNull(captionTt);
                Assert.AreEqual(UiTextStyle.H2, captionTt.Style);

                // Ultimate ring track remains translucent.
                Transform ringTrack = hud.Find("UltimateButton/RingTrack");
                Assert.IsNotNull(ringTrack, "UltimateButton/RingTrack");
                var ringThemed = ringTrack.GetComponent<ThemedGraphic>();
                Assert.IsNotNull(ringThemed);
                float ringAlpha = (float)GetPrivate(ringThemed, "alpha");
                Assert.LessOrEqual(ringAlpha, 0.6f);
                Assert.GreaterOrEqual(ringAlpha, 0.3f);

                // Landscape top-bar optical centers align closely around Y = -51 px.
                const float targetOpticalY = -51f;
                AssertLandscapeOpticalCenter(hud.Find("PauseButton"), 4.5f, targetOpticalY);
                AssertLandscapeOpticalCenter(hud.Find("XpBar"), 0f, targetOpticalY);
                AssertLandscapeOpticalCenter(hud.Find("WaveHud"), 0f, targetOpticalY);
                AssertLandscapeOpticalCenter(hud.Find("Counters"), 0f, targetOpticalY);
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void HudCounters_LargeValues_DoNotOverlap_InLandscapeRow_OrPortraitColumn()
        {
            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
            created.Add(canvasGo);
            var hud = new GameObject("SafeAreaHUD", typeof(RectTransform)).transform as RectTransform;
            hud.SetParent(canvasGo.transform, false);
            hud.sizeDelta = new Vector2(1920f, 1080f);

            TMP_Text MakeCounter(string name)
            {
                var counter = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup));
                counter.transform.SetParent(hud, false);
                var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                icon.transform.SetParent(counter.transform, false);
                var value = new GameObject("Value", typeof(RectTransform), typeof(TextMeshProUGUI));
                value.transform.SetParent(counter.transform, false);
                return value.GetComponent<TMP_Text>();
            }

            TMP_Text coins = MakeCounter("CoinHud");
            TMP_Text kills = MakeCounter("KillsHud");
            ProjectB.EditorScripts.UiKit.UiRedesignHudTool.ApplyFramelessCounters(hud);

            Transform counters = hud.Find("Counters");
            Assert.IsNotNull(counters);
            Assert.AreSame(counters, coins.transform.parent.parent, "CoinHud moves under Counters");
            Assert.AreSame(counters, kills.transform.parent.parent, "KillsHud moves under Counters");
            Assert.IsNull(coins.transform.parent.GetComponent<ResponsiveRect>(), "The group sizes counters; no per-counter presets");

            coins.text = "999 999";
            kills.text = "22 194";
            var stack = counters.GetComponent<AdaptiveLayoutGroup>();
            var presets = counters.GetComponent<ResponsiveRect>();

            presets.ApplyLayoutMode(LayoutMode.Landscape);
            stack.ApplyLayoutMode(LayoutMode.Landscape);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)counters);
            Rect coinRect = WorldRect(coins.transform.parent);
            Rect killRect = WorldRect(kills.transform.parent);
            Assert.LessOrEqual(coinRect.xMax, killRect.xMin - 8f, "Landscape: coins sit left of kills with a gap");
            Assert.Greater(coinRect.width, 36f + 8f + coins.preferredWidth - 1f, "Counter grows with its number");
            Assert.AreEqual(coinRect.center.y, killRect.center.y, 0.5f, "Landscape: one row");

            presets.ApplyLayoutMode(LayoutMode.Portrait);
            stack.ApplyLayoutMode(LayoutMode.Portrait);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)counters);
            coinRect = WorldRect(coins.transform.parent);
            killRect = WorldRect(kills.transform.parent);
            Assert.GreaterOrEqual(coinRect.yMin, killRect.yMax, "Portrait: coins above kills");
            Assert.AreEqual(coinRect.xMax, killRect.xMax, 0.5f, "Portrait: right edges aligned");
        }

        private static Rect WorldRect(Transform t)
        {
            var corners = new Vector3[4];
            ((RectTransform)t).GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }

        private static void AssertLandscapeOpticalCenter(Transform t, float opticalOffsetY, float targetY)
        {
            Assert.IsNotNull(t);
            var rr = t.GetComponent<ResponsiveRect>();
            Assert.IsNotNull(rr, t.name);
            RectPreset p = rr.GetPreset(LayoutMode.Landscape);
            Assert.IsTrue(p.captured, $"{t.name} missing Landscape preset");
            float rectCenterY = p.anchoredPosition.y + (0.5f - p.pivot.y) * p.sizeDelta.y;
            float opticalCenterY = rectCenterY + opticalOffsetY;
            Assert.That(opticalCenterY, Is.EqualTo(targetY).Within(3f), $"{t.name} Landscape optical center Y");
        }

        [Test]
        public void SafeAreaTopBleed_ExtendsScrimPastTallPortraitCutout_AndSyncsSolidTopPadding()
        {
            var outerGo = new GameObject("OuterCanvas", typeof(RectTransform));
            created.Add(outerGo);
            var outerRt = (RectTransform)outerGo.transform;
            outerRt.sizeDelta = new Vector2(1080f, 2400f);

            var safeGo = new GameObject("SafeAreaHUD", typeof(RectTransform));
            safeGo.transform.SetParent(outerRt, false);
            var safeRt = (RectTransform)safeGo.transform;
            safeRt.anchorMin = new Vector2(0f, 60f / 2400f);
            safeRt.anchorMax = new Vector2(1f, (2400f - 140f) / 2400f);
            safeRt.offsetMin = Vector2.zero;
            safeRt.offsetMax = Vector2.zero;

            var scrimGo = new GameObject("TopGradientScrim", typeof(RectTransform), typeof(Image), typeof(UiVerticalGradient), typeof(ResponsiveRect), typeof(SafeAreaTopBleed));
            scrimGo.transform.SetParent(safeRt, false);
            var scrimRt = (RectTransform)scrimGo.transform;

            var grad = scrimGo.GetComponent<UiVerticalGradient>();
            grad.Configure(1f, 0f, 1.5f, 0f, 4);

            var rr = scrimGo.GetComponent<ResponsiveRect>();
            rr.SetPreset(LayoutMode.Portrait, new RectPreset
            {
                captured = true,
                anchorMin = new Vector2(0f, 1f),
                anchorMax = new Vector2(1f, 1f),
                pivot = new Vector2(0.5f, 1f),
                anchoredPosition = Vector2.zero,
                sizeDelta = new Vector2(0f, 300f)
            });
            rr.SetPreset(LayoutMode.Landscape, new RectPreset
            {
                captured = true,
                anchorMin = new Vector2(0f, 1f),
                anchorMax = new Vector2(1f, 1f),
                pivot = new Vector2(0.5f, 1f),
                anchoredPosition = Vector2.zero,
                sizeDelta = new Vector2(0f, 152f)
            });
            rr.ApplyLayoutMode(LayoutMode.Portrait);

            var bleed = scrimGo.GetComponent<SafeAreaTopBleed>();
            bleed.Configure(true, true, true, 4f, 300f);
            bleed.ApplyNow();

            Assert.AreEqual(144f, scrimRt.offsetMax.y, 0.1f, "top edge extends past 140 px cutout + 4 px overbleed");
            Assert.AreEqual(-300f, scrimRt.offsetMin.y, 0.1f, "bottom fade edge stays 300 px below safe top");
            Assert.LessOrEqual(scrimRt.offsetMin.x, -4f);
            Assert.GreaterOrEqual(scrimRt.offsetMax.x, 4f);
            Assert.AreEqual(144f, grad.SolidTopPadding, 0.1f, "gradient keeps cutout band uniformly shaded");
        }

        [Test]
        public void SafeAreaTopBleed_ExtendsAsymmetricLandscapeSideCutout_AndUsesLandscapeHeight()
        {
            var outerGo = new GameObject("OuterCanvas", typeof(RectTransform));
            created.Add(outerGo);
            var outerRt = (RectTransform)outerGo.transform;
            outerRt.sizeDelta = new Vector2(2400f, 1080f);

            var safeGo = new GameObject("SafeAreaHUD", typeof(RectTransform));
            safeGo.transform.SetParent(outerRt, false);
            var safeRt = (RectTransform)safeGo.transform;
            safeRt.anchorMin = new Vector2(150f / 2400f, 40f / 1080f);
            safeRt.anchorMax = Vector2.one;
            safeRt.offsetMin = Vector2.zero;
            safeRt.offsetMax = Vector2.zero;

            var scrimGo = new GameObject("TopGradientScrim", typeof(RectTransform), typeof(Image), typeof(UiVerticalGradient), typeof(ResponsiveRect), typeof(SafeAreaTopBleed));
            scrimGo.transform.SetParent(safeRt, false);
            var scrimRt = (RectTransform)scrimGo.transform;

            var grad = scrimGo.GetComponent<UiVerticalGradient>();
            grad.Configure(1f, 0f, 1.5f, 0f, 4);

            var rr = scrimGo.GetComponent<ResponsiveRect>();
            rr.SetPreset(LayoutMode.Portrait, new RectPreset
            {
                captured = true,
                anchorMin = new Vector2(0f, 1f),
                anchorMax = new Vector2(1f, 1f),
                pivot = new Vector2(0.5f, 1f),
                anchoredPosition = Vector2.zero,
                sizeDelta = new Vector2(0f, 300f)
            });
            rr.SetPreset(LayoutMode.Landscape, new RectPreset
            {
                captured = true,
                anchorMin = new Vector2(0f, 1f),
                anchorMax = new Vector2(1f, 1f),
                pivot = new Vector2(0.5f, 1f),
                anchoredPosition = Vector2.zero,
                sizeDelta = new Vector2(0f, 152f)
            });
            rr.ApplyLayoutMode(LayoutMode.Landscape);

            var bleed = scrimGo.GetComponent<SafeAreaTopBleed>();
            bleed.Configure(true, true, true, 4f, 300f);
            bleed.ApplyNow();

            Assert.AreEqual(-154f, scrimRt.offsetMin.x, 0.1f, "left edge extends past 150 px landscape cutout + 4 px overbleed");
            Assert.AreEqual(4f, scrimRt.offsetMax.x, 0.1f);
            Assert.AreEqual(4f, scrimRt.offsetMax.y, 0.1f);
            Assert.AreEqual(-152f, scrimRt.offsetMin.y, 0.1f, "landscape preset height preserved");
            Assert.AreEqual(4f, grad.SolidTopPadding, 0.1f);
        }

        [Test]
        public void ThemedGraphic_KeepsSimpleTypeForUiVerticalGradient_EvenWithBorderedSolidSprite()
        {
            UiTheme theme = UiTheme.Current;
            Assert.IsNotNull(theme.solidSprite, "UiTheme.solidSprite expected in Resources/UiTheme");

            var go = new GameObject("Scrim", typeof(RectTransform), typeof(Image), typeof(UiVerticalGradient), typeof(ThemedGraphic));
            created.Add(go);

            var img = go.GetComponent<Image>();
            var tg = go.GetComponent<ThemedGraphic>();
            tg.Configure(UiColor.Background, 0.52f, UiSprite.Solid);

            Assert.AreEqual(Image.Type.Simple, img.type);
        }
    }
}
