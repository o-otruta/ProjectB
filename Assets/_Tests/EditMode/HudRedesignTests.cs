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
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Data.Platform;
using ProjectB.Enemies;
using ProjectB.UI;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// UI redesign (variant A), gameplay HUD: the bar to the boss (22.1f), the pause's boss chip, compact "current only"
    /// HP label, and the Gameplay.unity wiring (HP under the hero, XP level tag, run timer with the bar to the boss,
    /// no locked-slot chips).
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

        private sealed class TrackRig
        {
            public RunClock Clock;
            public RunScheduleConfig Schedule;
            public MapBossDirector Director;
            public BossTrackUI Track;
            public Image Fill;
            public GameObject Content;
            public BossTrackPingUI Ping;
        }

        /// <summary>A bar 400 units wide on a 1× canvas: the runner moves in 400 pixel steps.</summary>
        private TrackRig CreateTrack(float bossSeconds, params float[] miniBossSeconds)
        {
            var rig = new TrackRig { Clock = new RunClock() };
            rig.Schedule = ScriptableObject.CreateInstance<RunScheduleConfig>();
            created.Add(rig.Schedule);
            rig.Schedule.boss = RunScheduleProvider.LoadDefault().boss;
            rig.Schedule.bossTimeSeconds = bossSeconds;
            rig.Schedule.miniBossSeconds = miniBossSeconds;
            rig.Director = new MapBossDirector(null, new RunScheduleProvider(rig.Schedule), rig.Clock);

            var canvas = new GameObject("TrackCanvas", typeof(RectTransform), typeof(Canvas));
            created.Add(canvas);
            var root = new GameObject("BossTrack", typeof(RectTransform));
            root.transform.SetParent(canvas.transform, false);
            ((RectTransform)root.transform).sizeDelta = new Vector2(400f, 56f);
            rig.Content = new GameObject("Content", typeof(RectTransform));
            rig.Content.transform.SetParent(root.transform, false);
            Stretch((RectTransform)rig.Content.transform);
            var bar = new GameObject("Bar", typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(rig.Content.transform, false);
            Stretch((RectTransform)bar.transform);
            rig.Fill = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            rig.Fill.transform.SetParent(bar.transform, false);
            Stretch(rig.Fill.rectTransform);
            rig.Fill.type = Image.Type.Filled;
            rig.Fill.fillMethod = Image.FillMethod.Horizontal;
            var mark = new GameObject("MiniBossMark", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            mark.transform.SetParent(bar.transform, false);
            var runner = new GameObject("Runner", typeof(RectTransform), typeof(Image));
            runner.transform.SetParent(bar.transform, false);
            var ping = new GameObject("Ping", typeof(RectTransform));
            ping.transform.SetParent(bar.transform, false);
            rig.Ping = ping.AddComponent<BossTrackPingUI>();
            ping.SetActive(false);

            rig.Track = root.AddComponent<BossTrackUI>();
            rig.Track.EditorSetup(rig.Content, rig.Fill, (RectTransform)runner.transform, mark, rig.Ping);
            rig.Track.Construct(rig.Clock, rig.Director);
            return rig;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void SetPhase(MapBossDirector director, RunPhase phase)
        {
            typeof(MapBossDirector).GetField("phase", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(director, phase);
        }

        [Test]
        public void BossTrack_MarksComeFromTheSchedule_AndTheRunnerFollowsTheRunTime()
        {
            TrackRig rig = CreateTrack(600f, 450f, 150f, 300f, 700f);

            Assert.IsTrue(rig.Track.IsShowing, "the horde phase of a run with a boss shows the bar");
            Assert.AreEqual(3, rig.Track.MarkCount, "a mark for every mini-boss moment before the boss; 11:40 is after it");
            Assert.AreEqual(150f, rig.Track.GetMarkSeconds(0), "marks in time order");
            Assert.AreEqual(0.25f, rig.Track.GetMarkFraction(0), 1e-4f);
            Assert.AreEqual(0.5f, rig.Track.GetMarkFraction(1), 1e-4f);
            Assert.AreEqual(0.75f, rig.Track.GetMarkFraction(2), 1e-4f);
            Assert.AreEqual(0f, rig.Track.RunnerFraction, 1e-4f, "0:00 stands at the start");

            rig.Clock.JumpTo(300f);
            rig.Track.Refresh();
            Assert.AreEqual(0.5f, rig.Track.RunnerFraction, 1f / 400f, "the runner shows the run time");
            Assert.AreEqual(rig.Track.RunnerFraction, rig.Fill.fillAmount, 1e-5f, "the fill ends under the runner");
            Assert.IsTrue(rig.Track.IsMarkPassed(0));
            Assert.IsTrue(rig.Track.IsMarkPassed(1), "a mini-boss moment reached is passed");
            Assert.IsFalse(rig.Track.IsMarkPassed(2));

            rig.Clock.JumpTo(1000f);
            rig.Track.Refresh();
            Assert.AreEqual(1f, rig.Track.RunnerFraction, 1e-4f, "past the boss's moment the runner waits at the skull");
            Assert.IsTrue(rig.Track.IsShowing, "until the fight starts");

            Assert.AreEqual(0.25f, BossTrackUI.Progress(150f, 600f), 1e-5f);
            Assert.AreEqual(1f, BossTrackUI.Progress(900f, 600f), 1e-5f);
            Assert.AreEqual(0f, BossTrackUI.Progress(100f, -1f), "no boss, no progress");
        }

        [Test]
        public void BossTrack_ReachingAMiniBossMoment_PingsItsMark_ThenThePingEnds()
        {
            TrackRig rig = CreateTrack(600f, 150f, 300f);
            Assert.IsFalse(rig.Ping.IsPlaying, "nothing to ping at 0:00");

            rig.Clock.JumpTo(149f);
            rig.Track.Refresh();
            Assert.IsFalse(rig.Ping.IsPlaying);

            rig.Clock.JumpTo(151f);
            rig.Track.Refresh();
            Assert.IsTrue(rig.Ping.IsPlaying, "reaching a mini-boss moment pings it (author 16.12.2026)");
            Assert.IsFalse(rig.Ping.IsPlayingBoss);
            Assert.IsTrue(rig.Ping.gameObject.activeSelf);
            Assert.AreEqual(rig.Track.GetMarkFraction(0), ((RectTransform)rig.Ping.transform).anchorMin.x, 1e-5f, "on the mark");

            rig.Ping.Tick(rig.Ping.Duration * 0.5f);
            Assert.IsTrue(rig.Ping.IsPlaying);
            rig.Ping.Tick(rig.Ping.Duration);
            Assert.IsFalse(rig.Ping.IsPlaying, "the ping fades out on its own");
            Assert.IsFalse(rig.Ping.gameObject.activeSelf);
        }

        [Test]
        public void BossTrack_ABarThatFirstShowsPastAMoment_DoesNotPingIt()
        {
            TrackRig rig = CreateTrack(600f, 150f, 300f);
            SetPhase(rig.Director, RunPhase.Boss);
            rig.Track.Refresh();
            rig.Ping.Tick(rig.Ping.Duration); // the boss's ping is over
            rig.Track.Refresh();
            Assert.IsFalse(rig.Track.IsShowing);

            rig.Clock.JumpTo(320f);
            SetPhase(rig.Director, RunPhase.Horde);
            rig.Track.Refresh();
            Assert.IsTrue(rig.Track.IsShowing);
            Assert.IsFalse(rig.Ping.IsPlaying, "a restored run does not ping moments it is already past");
        }

        [Test]
        public void BossTrack_TheBossArrival_PingsTheBadge_AndTheBarStepsAsideAfterThePing()
        {
            TrackRig rig = CreateTrack(600f, 150f);
            rig.Clock.JumpTo(599f);
            rig.Track.Refresh();
            rig.Ping.Tick(rig.Ping.Duration); // the mark's ping is over

            SetPhase(rig.Director, RunPhase.Boss);
            rig.Track.Refresh();
            Assert.IsTrue(rig.Ping.IsPlayingBoss, "the boss's arrival pings its badge");
            Assert.AreEqual(1f, ((RectTransform)rig.Ping.transform).anchorMin.x, 1e-5f);
            Assert.AreEqual(1f, rig.Track.RunnerFraction, 1e-5f, "the bar is full");
            Assert.IsTrue(rig.Track.IsShowing, "the bar stays up while the ping plays");

            rig.Ping.Tick(rig.Ping.Duration * 0.5f);
            rig.Track.Refresh();
            Assert.IsTrue(rig.Track.IsShowing);

            rig.Ping.Tick(rig.Ping.Duration);
            rig.Track.Refresh();
            Assert.IsFalse(rig.Track.IsShowing, "then it steps aside for the boss's HP bar");
            rig.Track.Refresh();
            Assert.IsFalse(rig.Ping.IsPlaying, "the boss is pinged once");
        }

        [Test]
        public void BossTrackPing_Frames_AreZeroGc()
        {
            TrackRig rig = CreateTrack(600f, 150f);
            rig.Clock.JumpTo(151f);
            rig.Track.Refresh();
            Assert.IsTrue(rig.Ping.IsPlaying);
            rig.Ping.Tick(0.01f); // warm-up

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 100; i++) rig.Ping.Tick(rig.Ping.Duration / 120f);
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, $"a frame of the ping allocated {allocations} times");
        }

        [Test]
        public void BossTrack_SlicedFill_GrowsByWidthToTheRunner()
        {
            TrackRig rig = CreateTrack(600f, 450f, 150f, 300f);
            rig.Fill.type = Image.Type.Sliced;
            rig.Fill.rectTransform.anchorMax = new Vector2(0f, 1f);

            rig.Clock.JumpTo(300f);
            rig.Track.Refresh();
            Assert.AreEqual(0.5f, rig.Track.RunnerFraction, 1f / 400f);
            Assert.AreEqual(rig.Track.RunnerFraction, rig.Fill.rectTransform.anchorMax.x, 1e-5f, "the fill ends under the runner");
            Assert.AreEqual(1f, rig.Fill.rectTransform.anchorMax.y);
            Assert.IsTrue(rig.Fill.enabled);

            rig.Clock.JumpTo(0f);
            rig.Track.Refresh();
            Assert.AreEqual(0f, rig.Fill.rectTransform.anchorMax.x, 1e-5f);
            Assert.IsFalse(rig.Fill.enabled, "an empty bar draws no fill");
        }

        [Test]
        public void BossTrack_StepsAsideInTheBossFight_AndWithoutABoss()
        {
            TrackRig rig = CreateTrack(600f, 240f);
            Assert.IsTrue(rig.Track.IsShowing);

            SetPhase(rig.Director, RunPhase.Boss);
            rig.Track.Refresh();
            rig.Ping.Tick(rig.Ping.Duration); // after the boss's ping
            rig.Track.Refresh();
            Assert.IsFalse(rig.Track.IsShowing, "the boss's HP bar takes the place in the fight");
            Assert.IsFalse(rig.Content.activeSelf);

            SetPhase(rig.Director, RunPhase.Victory);
            rig.Track.Refresh();
            Assert.IsFalse(rig.Track.IsShowing, "no bar after the victory");

            SetPhase(rig.Director, RunPhase.Horde);
            rig.Track.Refresh();
            Assert.IsTrue(rig.Track.IsShowing, "a boss gone without dying brings the bar back");

            rig.Schedule.boss = null;
            rig.Track.Refresh();
            Assert.IsFalse(rig.Track.IsShowing, "a run without a boss has no bar");
        }

        [Test]
        public void BossTrack_Frame_IsZeroGc_AndMovesOnlyByWholePixels()
        {
            TrackRig rig = CreateTrack(900f, 240f, 480f, 720f);
            for (int i = 0; i < 60; i++)
            {
                rig.Clock.Tick(0.5f, GameState.Playing);
                rig.Track.Refresh(); // warm-up: the marks are laid out once
            }

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            int fillChanges = 0;
            float lastFill = rig.Fill.fillAmount;
            GcAllocs.Begin();
            for (int i = 0; i < 1200; i++)
            {
                rig.Clock.Tick(0.25f, GameState.Playing);
                rig.Track.Refresh();
                if (rig.Fill.fillAmount != lastFill)
                {
                    fillChanges++;
                    lastFill = rig.Fill.fillAmount;
                }
            }
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, $"a frame of the bar allocated {allocations} times");
            Assert.LessOrEqual(fillChanges, 400, "the edge moves at most once per screen pixel");
            Assert.Greater(fillChanges, 100);
        }

        [Test]
        public void PauseBossChip_ShowsTheTimeToTheBoss_BossInTheFight_AndHidesOtherwise()
        {
            Assert.AreEqual(PauseMenuUI.BossChipState.Countdown, PauseMenuUI.GetBossChipState(RunPhase.Horde, 527.4f, 900f, out int left));
            Assert.AreEqual(373, left, "the countdown rounds up: 0:00 left means the boss is here");
            var buffer = new char[8];
            Assert.AreEqual("06:12", new string(buffer, 0, UiFormat.WriteClock(buffer, 0, 372)));
            Assert.AreEqual(PauseMenuUI.BossChipState.Countdown, PauseMenuUI.GetBossChipState(RunPhase.Horde, 0f, 900f, out left));
            Assert.AreEqual(900, left);

            Assert.AreEqual(PauseMenuUI.BossChipState.Fight, PauseMenuUI.GetBossChipState(RunPhase.Boss, 905f, 900f, out _));
            Assert.AreEqual(PauseMenuUI.BossChipState.Hidden, PauseMenuUI.GetBossChipState(RunPhase.Horde, 901f, 900f, out _),
                "past the boss moment without a fight (DEV jump, boss gone) the chip hides");
            Assert.AreEqual(PauseMenuUI.BossChipState.Hidden, PauseMenuUI.GetBossChipState(RunPhase.Victory, 950f, 900f, out _));
            Assert.AreEqual(PauseMenuUI.BossChipState.Hidden, PauseMenuUI.GetBossChipState(RunPhase.Horde, 10f, -1f, out _),
                "a run without a boss");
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

        /// <summary>A boss bar like the scene's: BarPanel root, name, ProgressBarUI with a filled image.</summary>
        private BossHealthBarUI CreateBossBar(GameEventBus bus)
        {
            var root = new GameObject("BossHealthBar", typeof(RectTransform));
            created.Add(root);
            root.SetActive(false);
            var panel = new GameObject("BarPanel", typeof(RectTransform));
            panel.transform.SetParent(root.transform, false);
            var name = new GameObject("BossNameText", typeof(RectTransform), typeof(TextMeshProUGUI));
            name.transform.SetParent(panel.transform, false);
            var hpBar = new GameObject("HpBar", typeof(RectTransform));
            hpBar.transform.SetParent(panel.transform, false);
            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            fill.transform.SetParent(hpBar.transform, false);
            fill.type = Image.Type.Filled;
            var progress = hpBar.AddComponent<ProgressBarUI>();
            progress.EditorSetup(fill, null, null, ProgressLabelFormat.None, UiColor.White);

            var ui = root.AddComponent<BossHealthBarUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("barRoot").objectReferenceValue = panel;
            so.FindProperty("bossNameText").objectReferenceValue = name.GetComponent<TextMeshProUGUI>();
            so.FindProperty("progressBar").objectReferenceValue = progress;
            so.ApplyModifiedPropertiesWithoutUndo();
            root.SetActive(true);
            ui.Construct(bus);
            // Edit mode runs no Start: subscribe the way the scene does (idempotent).
            typeof(BossHealthBarUI).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ui, null);
            ui.Hide();
            return ui;
        }

        [Test]
        public void BossHealthBar_MiniBossesHaveTheBarAgain_TheMapBossKeepsItWithItsOwnFill()
        {
            var bus = new GameEventBus();
            BossHealthBarUI bar = CreateBossBar(bus);
            Sprite defaultFill = UiTheme.Current.bossHpFillSprite;
            Assert.IsNotNull(defaultFill, "UiTheme.bossHpFillSprite (kit_boss_fill): run GenerateFramesOnly and EnsureThemeAsset");

            bus.Publish(new BossSpawnedEvent("miniboss_orc", "Mini-boss: Orc", 500, 500, isMiniBoss: true));
            Assert.IsTrue(bar.IsShowing, "mini-bosses have the HP bar again (author 16.12.2026)");
            Assert.AreEqual(defaultFill, bar.ActiveFill, "a mini-boss takes the default fill");

            var golemFill = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.zero);
            created.Add(golemFill);
            bar.Show("golem", "Stone Golem", 900, 1000, isMiniBoss: false, fill: golemFill);
            Assert.IsTrue(bar.IsShowingMapBoss);
            Assert.AreEqual(golemFill, bar.ActiveFill, "the map boss takes its own fill");
            Assert.AreEqual(UiTheme.Current.white, bar.GetComponentInChildren<ProgressBarUI>(true).FillImage.color,
                "a boss fill carries its own colours: the image is not tinted");

            bus.Publish(new BossSpawnedEvent("miniboss_bat", "Mini-boss: Bat", 300, 300, isMiniBoss: true));
            Assert.AreEqual("golem", bar.ActiveBossId, "a mini-boss never takes the bar from the map boss");

            bus.Publish(new BossDefeatedEvent("miniboss_orc", true));
            Assert.IsTrue(bar.IsShowing, "a leftover mini-boss dying does not hide the map boss's bar");
            bus.Publish(new BossDefeatedEvent("golem", false));
            Assert.IsFalse(bar.IsShowing);
        }

        [Test]
        public void BossData_EveryMapBossHasItsOwnHpBarFill()
        {
            var fills = new HashSet<Sprite>();
            foreach (string guid in AssetDatabase.FindAssets("t:BossData"))
            {
                var boss = AssetDatabase.LoadAssetAtPath<BossData>(AssetDatabase.GUIDToAssetPath(guid));
                if (boss.isMiniBoss) continue;
                Assert.IsNotNull(boss.hpBarFill, $"{boss.name}: hpBarFill (UiThemeApplier.AssignBossHpFills)");
                Assert.IsTrue(fills.Add(boss.hpBarFill), $"{boss.name}: the fill is unique to the boss");
                Assert.AreNotEqual(UiTheme.Current.bossHpFillSprite, boss.hpBarFill, $"{boss.name}: not the mini-boss fill");
            }
            Assert.GreaterOrEqual(fills.Count, 4, "four map bosses, four fills");
        }

        [Test]
        public void GameplayHud_BossHpBar_FollowsTheMockup_SteelFrameSegmentsNoPanelNoNumber()
        {
            Scene loaded = SceneManager.GetSceneByPath(GameplayPath);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(GameplayPath, OpenSceneMode.Additive) : loaded;
            try
            {
                Transform bossBar = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name == "BossHealthBar") bossBar = t;
                    }
                }
                Assert.IsNotNull(bossBar);
                var ui = bossBar.GetComponent<BossHealthBarUI>();
                Transform panel = bossBar.Find("BarPanel");
                Assert.AreEqual(panel.gameObject, GetPrivate(ui, "barRoot") as GameObject);
                Assert.IsNull(panel.GetComponent<Image>(), "no panel behind the bar: the name reads by its outline");
                Assert.IsNull(GetPrivate(ui, "hpValueText") as Object, "no HP number on the bar, as on the mockup");

                var name = (TMP_Text)GetPrivate(ui, "bossNameText");
                Assert.AreEqual(UiTextStyle.H1, name.GetComponent<ThemedText>().Style, "name in the title font");
                Assert.IsTrue(name.GetComponent<ThemedText>().Outlined, "black outline instead of the hard shadow (author 16.12.2026)");
                Assert.AreEqual(UiTheme.Current.outlinedTitleMaterial, name.fontSharedMaterial);

                Image frame = panel.Find("HpBar/Frame").GetComponent<Image>();
                Assert.AreEqual(UiTheme.Current.bossHpFrameSprite, frame.sprite, "steel frame with pointed ends");
                Assert.AreEqual(Image.Type.Sliced, frame.type);
                Assert.AreEqual(5, panel.Find("HpBar/Segments").childCount, "six segments split by five lines");

                var progress = (ProgressBarUI)GetPrivate(ui, "progressBar");
                Assert.AreEqual(Image.Type.Filled, progress.FillImage.type);
                Assert.AreEqual(UiColor.White, GetPrivate(progress, "fillColor"), "the fill sprite carries its colours");
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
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

                var timer = hud.Find("RunTimerHud").GetComponent<RunTimerHudUI>();
                Assert.IsNotNull(timer, "the run timer leads the top of the HUD (22.1f)");
                Assert.IsNotNull(GetPrivate(timer, "timerText") as Object);
                Assert.IsNull(hud.Find("WaveHud"), "no wave HUD");
                Assert.IsNull(hud.Find("RunTimerHud/WaveText"), "no WAVE n label");
                Assert.IsNull(hud.Find("RunTimerHud/WaveTrack"), "no wave track");
                var track = hud.Find("RunTimerHud/BossTrack").GetComponent<BossTrackUI>();
                Assert.IsNotNull(track, "the bar to the boss replaces the wave track");
                foreach (string field in new[] { "content", "fill", "runner", "markTemplate" })
                {
                    Assert.IsNotNull(GetPrivate(track, field) as Object, $"BossTrackUI.{field}");
                }
                // The fill is the frame's track with round ends, sliced like the frame, and grows by width: a filled
                // rectangle stuck out of the frame's round left end (author 16.12.2026).
                var trackFill = (Image)GetPrivate(track, "fill");
                var trackBar = trackFill.transform.parent.GetComponent<Image>();
                Assert.AreSame(UiTheme.Current.barFillRoundSprite, trackFill.sprite);
                Assert.AreEqual(Image.Type.Sliced, trackFill.type);
                Assert.AreEqual(trackBar.sprite.rect.size, trackFill.sprite.rect.size, "the fill sprite matches the frame's");
                Assert.AreEqual(trackBar.sprite.border, trackFill.sprite.border);
                Assert.AreEqual(trackBar.pixelsPerUnitMultiplier, trackFill.pixelsPerUnitMultiplier, 1e-4f);
                Assert.AreEqual(trackBar.sprite.rect.height * 0.5f / trackBar.pixelsPerUnitMultiplier,
                    trackBar.rectTransform.rect.height * 0.5f, 0.01f, "the ends are half circles");
                Assert.AreEqual(Vector2.zero, trackFill.rectTransform.anchorMin);
                Assert.AreEqual(Vector2.zero, trackFill.rectTransform.offsetMin, "the fill starts at the frame's start");
                Assert.AreEqual(Vector2.zero, trackFill.rectTransform.offsetMax);
                Assert.IsNotNull(hud.Find("RunTimerHud/BossTrack/Content/BossNode/Icon"), "the boss's skull ends the bar");
                Assert.AreSame(UiTheme.Current.bossBadgeSprite, hud.Find("RunTimerHud/BossTrack/Content/BossNode").GetComponent<Image>().sprite,
                    "the boss's spiked badge by the mockup (author 16.12.2026)");
                var trackPing = GetPrivate(track, "ping") as BossTrackPingUI;
                Assert.IsNotNull(trackPing, "the bar pings boss moments");
                Assert.IsFalse(trackPing.gameObject.activeSelf, "the ping waits hidden");
                Transform lane = trackPing.transform.parent;
                Assert.AreEqual(lane.parent.childCount - 1, lane.GetSiblingIndex(), "the ping draws over the runner and the badge");
                foreach (string layer in new[] { "ring", "echo", "flash", "twinkle" })
                {
                    Assert.IsNotNull(GetPrivate(trackPing, layer) as Image, $"BossTrackPingUI.{layer}");
                }
                var trackRr = track.GetComponent<ResponsiveRect>();
                Assert.IsTrue(trackRr.HasPreset(LayoutMode.Portrait) && trackRr.HasPreset(LayoutMode.Landscape));
                var mark = (Image)GetPrivate(track, "markTemplate");
                Assert.AreEqual(mark.rectTransform.sizeDelta.x, mark.rectTransform.sizeDelta.y, 0.01f);
                Assert.AreEqual(45f, mark.rectTransform.localEulerAngles.z, 0.01f,
                    "a mini-boss moment is a small diamond (author 16.12.2026)");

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

                // Top-bar counters have no capsule backdrop.
                foreach (string path in new[] { "Counters/CoinHud", "Counters/KillsHud" })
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

                // The run timer uses the shadowed Number style so it stays crisp over grass.
                var timerTt = hud.Find("RunTimerHud/TimerText").GetComponent<ThemedText>();
                Assert.IsNotNull(timerTt);
                Assert.AreEqual(UiTextStyle.Number, timerTt.Style);

                // Ultimate ring track remains translucent.
                Transform ringTrack = hud.Find("UltimateButton/RingTrack");
                Assert.IsNotNull(ringTrack, "UltimateButton/RingTrack");
                var ringThemed = ringTrack.GetComponent<ThemedGraphic>();
                Assert.IsNotNull(ringThemed);
                float ringAlpha = (float)GetPrivate(ringThemed, "alpha");
                Assert.LessOrEqual(ringAlpha, 0.6f);
                Assert.GreaterOrEqual(ringAlpha, 0.3f);

                // 22.9 layout: full-width top XP bar + hanging gold bookmark ribbon + top row below it.
                var xpRr = hud.Find("XpBar").GetComponent<ResponsiveRect>();
                RectPreset xpLand = xpRr.GetPreset(LayoutMode.Landscape);
                Assert.AreEqual(0f, xpLand.anchorMin.x, 0.001f);
                Assert.AreEqual(1f, xpLand.anchorMax.x, 0.001f);
                var ribbonImg = hud.Find("XpBar/LevelTag").GetComponent<Image>();
                Assert.IsNotNull(ribbonImg);
                Assert.AreSame(UiTheme.Current.levelRibbonSprite, ribbonImg.sprite, "LevelTag uses kit_level_ribbon sprite");

                AssertLandscapeOpticalCenter(hud.Find("PauseButton"), 0f, -68f);
                AssertLandscapeOpticalCenter(hud.Find("Counters"), 0f, -56f);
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
