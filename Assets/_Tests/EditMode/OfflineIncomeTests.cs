using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using ProjectB.Data;
using ProjectB.Meta;
using ProjectB.UI;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Plan 22.7a: coins earned while the player is away. The rate is a share of the best run's coins with a floor, the
    /// pile is capped by hours, the "Offline Income" star adds hours and rate, and only a closed game earns: the time is
    /// counted on start from the last moment the game was open — never for a hidden or unfocused tab, never backwards.
    /// </summary>
    public class OfflineIncomeTests
    {
        private const string TREE_PATH = "Assets/Resources/TalentTree.asset";
        private const string MAIN_MENU_PATH = "Assets/_Scenes/MainMenu.unity";
        private static readonly DateTime Start = new DateTime(2026, 12, 13, 9, 0, 0, DateTimeKind.Utc);

        private sealed class FakeClock : IClock
        {
            public DateTime UtcNow { get; set; } = Start;
            public DateTime LocalNow => UtcNow;
            public void Advance(double hours) => UtcNow = UtcNow.AddHours(hours);
        }

        private readonly List<IDisposable> disposables = new List<IDisposable>();
        private readonly List<Object> created = new List<Object>();
        private FakeClock clock;
        private SaveManager save;
        private RetentionConfig config;

        [SetUp]
        public void SetUp()
        {
            clock = new FakeClock();
            save = new SaveManager(new InMemorySaveStorage());
            disposables.Add(save);
            config = RetentionConfig.CreateRuntimeDefault();
            created.Add(config);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = disposables.Count - 1; i >= 0; i--) disposables[i]?.Dispose();
            disposables.Clear();
            foreach (Object o in created)
            {
                if (o != null) Object.DestroyImmediate(o);
            }
            created.Clear();
        }

        private OfflineIncomeService Service(AppPresenceService presence = null, TalentTreeManager talents = null)
        {
            var service = new OfflineIncomeService(save, config, clock, presence, talents);
            disposables.Add(service);
            return service;
        }

        /// <summary>The player was last here <paramref name="hoursAgo"/> hours before the fake clock's now.</summary>
        private void LastSeen(double hoursAgo) => save.Data.lastSeenUtc = clock.UtcUnixSeconds() - (long)(hoursAgo * 3600.0);

        // ---------------------------------------------------------------- Rate and cap

        [Test]
        public void ShippedConfig_HoldsTheStartingNumbers()
        {
            var shipped = Resources.Load<RetentionConfig>(RetentionConfig.RESOURCE_PATH);
            Assert.IsNotNull(shipped, "Resources/RetentionConfig.asset");
            Assert.AreEqual(10f, shipped.offlineRatePercentPerHour, 1e-4f, "10 % of the best run per hour (author 13.12.2026)");
            Assert.AreEqual(50, shipped.offlineMinCoinsPerHour);
            Assert.AreEqual(2f, shipped.offlineBaseCapHours, 1e-4f, "2 h without the star");
            Assert.AreEqual(30f, shipped.offlineMinAwayMinutes, 1e-4f, "30 min (author 16.12.2026)");
        }

        [Test]
        public void Rate_IsAShareOfTheBestRun_WithAFloor()
        {
            OfflineIncomeService service = Service();
            Assert.AreEqual(0, service.CoinsPerHour, "No best run yet — nothing to base the rate on");

            save.Data.bestRunCoins = 2400;
            Assert.AreEqual(240, service.CoinsPerHour, "10 % of 2 400");
            Assert.AreEqual(480, service.CapCoins, "2 h × 240");

            save.Data.bestRunCoins = 10;
            Assert.AreEqual(50, service.CoinsPerHour, "1 a hour is below the floor of 50");
        }

        [Test]
        public void Absence_AddsIncomeForTheTimeAway()
        {
            save.Data.bestRunCoins = 2400;
            OfflineIncomeService service = Service();
            LastSeen(1.5);

            Assert.AreEqual(360, service.CountAbsence(), "1.5 h × 240");
            Assert.AreEqual(360, service.PendingCoins);
            Assert.AreEqual(5400, service.PendingAwaySeconds);
            Assert.IsFalse(service.PendingIsCapped);
            Assert.AreEqual(clock.UtcUnixSeconds(), save.Data.lastSeenUtc, "The stamp moves to now");
        }

        [Test]
        public void Absence_StopsAtTheCap_AndAnotherAbsenceAddsNothing()
        {
            save.Data.bestRunCoins = 2400;
            OfflineIncomeService service = Service();
            LastSeen(10);
            Assert.AreEqual(480, service.CountAbsence(), "10 h away pays 2 h");
            Assert.IsTrue(service.PendingIsCapped, "The window says \"(maximum)\"");

            clock.Advance(3);
            Assert.AreEqual(0, service.CountAbsence(), "The pile is full until the player claims");
            Assert.AreEqual(480, service.PendingCoins);
            Assert.IsTrue(service.PendingIsCapped);
        }

        [Test]
        public void TwoShortAbsences_AddUpToTheCapTogether()
        {
            save.Data.bestRunCoins = 2400;
            OfflineIncomeService service = Service();
            LastSeen(1.5);
            service.CountAbsence();
            clock.Advance(1.5);
            Assert.AreEqual(120, service.CountAbsence(), "Only the room left under the 480 cap");
            Assert.AreEqual(480, service.PendingCoins);
            Assert.AreEqual(3 * 3600, service.PendingAwaySeconds, "The window shows the whole time away");
        }

        // ---------------------------------------------------------------- What earns nothing

        [Test]
        public void ShortAbsence_FirstLaunch_ClockSetBack_AndNoBestRun_EarnNothing()
        {
            save.Data.bestRunCoins = 2400;
            OfflineIncomeService service = Service();

            LastSeen(29.0 / 60.0);
            Assert.AreEqual(0, service.CountAbsence(), "29 min is below the 30 min minimum");

            save.Data.lastSeenUtc = 0;
            Assert.AreEqual(0, service.CountAbsence(), "First launch: there is no last visit");
            Assert.AreEqual(clock.UtcUnixSeconds(), save.Data.lastSeenUtc, "…but now there is");

            clock.Advance(-5);
            Assert.AreEqual(0, service.CountAbsence(), "The clock went back 5 h");
            Assert.AreEqual(clock.UtcUnixSeconds(), save.Data.lastSeenUtc, "The stamp follows the clock back, so the hours are not paid twice");

            save.Data.bestRunCoins = 0;
            LastSeen(2);
            Assert.AreEqual(0, service.CountAbsence(), "No best run — no income");
            Assert.IsFalse(service.HasPending);
            Assert.AreEqual(0, service.PendingAwaySeconds, "No window opens for zero coins");
        }

        // ---------------------------------------------------------------- Claim

        [Test]
        public void Claim_CreditsThePile_AndEmptiesIt()
        {
            save.Data.bestRunCoins = 2400;
            save.Data.coins = 100;
            OfflineIncomeService service = Service();
            int changes = 0;
            service.PendingChanged += () => changes++;
            LastSeen(1);
            service.CountAbsence();
            Assert.AreEqual(1, changes);

            Assert.AreEqual(240, service.Claim());
            Assert.AreEqual(340, save.Data.coins);
            Assert.IsFalse(service.HasPending);
            Assert.AreEqual(0, service.PendingAwaySeconds);
            Assert.AreEqual(2, changes);
            Assert.AreEqual(0, service.Claim(), "Nothing left to claim");
        }

        [Test]
        public void ClaimDouble_CreditsTwiceThePile()
        {
            save.Data.bestRunCoins = 2400;
            OfflineIncomeService service = Service();
            LastSeen(1);
            service.CountAbsence();
            Assert.AreEqual(480, service.Claim(multiplier: 2));
            Assert.AreEqual(480, save.Data.coins);
        }

        [Test]
        public void Pending_SurvivesAReload()
        {
            var storage = new InMemorySaveStorage();
            save.SetStorage(storage, reload: true);
            save.Data.bestRunCoins = 2400;
            OfflineIncomeService service = Service();
            LastSeen(1);
            service.CountAbsence();

            var reloaded = new SaveManager(storage);
            disposables.Add(reloaded);
            Assert.AreEqual(240, reloaded.Data.offlinePendingCoins, "The pile waits in the save if the game closes before the claim");
            Assert.AreEqual(3600, reloaded.Data.offlinePendingSeconds);
        }

        // ---------------------------------------------------------------- Presence

        [Test]
        public void EverySave_AndEveryTabChange_StampTheGameAsOpen()
        {
            save.Data.bestRunCoins = 2400;
            var presence = new AppPresenceService(followApplicationFocus: false);
            disposables.Add(presence);
            OfflineIncomeService service = Service(presence);
            service.Initialize();
            Assert.AreEqual(clock.UtcUnixSeconds(), save.Data.lastSeenUtc);

            clock.Advance(0.5);
            save.Save();
            Assert.AreEqual(clock.UtcUnixSeconds(), save.Data.lastSeenUtc, "Playing: the stamp follows every save");

            clock.Advance(0.25);
            presence.SetPresent(false);
            Assert.AreEqual(clock.UtcUnixSeconds(), save.Data.lastSeenUtc, "Hiding the tab stamps and writes: the page may be closing");

            clock.Advance(0.25);
            save.Save();
            Assert.AreEqual(clock.UtcUnixSeconds(), save.Data.lastSeenUtc, "A save in a hidden tab stamps too: the game is still open");
        }

        [Test]
        public void HiddenOrUnfocusedTab_EarnsNothing_OnlyAClosedGameDoes()
        {
            save.Data.bestRunCoins = 2400;
            var presence = new AppPresenceService(followApplicationFocus: false);
            disposables.Add(presence);
            OfflineIncomeService service = Service(presence);
            service.Initialize();

            presence.SetPresent(false);
            clock.Advance(1.5);
            presence.SetPresent(true);
            Assert.AreEqual(0, service.PendingCoins, "1.5 h in another window with the game open is not an absence");
            Assert.AreEqual(clock.UtcUnixSeconds(), save.Data.lastSeenUtc, "Coming back stamps the game as open");

            // The page closes; the next launch an hour later counts the hour.
            presence.SetPresent(false);
            service.Dispose();
            clock.Advance(1);
            OfflineIncomeService relaunched = Service(presence);
            relaunched.Initialize();
            Assert.AreEqual(240, relaunched.PendingCoins, "The window opens on the hub after a launch");
        }

        [Test]
        public void Dispose_Unsubscribes()
        {
            save.Data.bestRunCoins = 2400;
            var presence = new AppPresenceService(followApplicationFocus: false);
            disposables.Add(presence);
            OfflineIncomeService service = Service(presence);
            service.Initialize();
            long stamped = save.Data.lastSeenUtc;

            service.Dispose();
            clock.Advance(1);
            save.Save();
            presence.SetPresent(false);
            Assert.AreEqual(stamped, save.Data.lastSeenUtc, "A disposed service no longer stamps");
        }

        // ---------------------------------------------------------------- Star

        [Test]
        public void Star_AddsAnHourAndTwentyPercentPerLevel()
        {
            var tree = AssetDatabase.LoadAssetAtPath<TalentTreeData>(TREE_PATH);
            Assert.IsNotNull(tree, TREE_PATH);
            save.Data.bestRunCoins = 2400;
            save.SetTalentLevel("loot_coins", 1, saveImmediately: false);
            save.SetTalentLevel("loot_offline", 2, saveImmediately: false);
            var talents = new TalentTreeManager(save, tree, null);
            disposables.Add(talents);
            OfflineIncomeService service = Service(talents: talents);

            Assert.AreEqual(4f, service.CapHours, 1e-4f, "2 h + 2 × 1 h");
            Assert.AreEqual(336, service.CoinsPerHour, "240 × 1.4");
            LastSeen(10);
            Assert.AreEqual(1344, service.CountAbsence(), "4 h × 336");
        }

        [Test]
        public void ShippedStar_IsARoundLootStarUnderCoins()
        {
            var tree = AssetDatabase.LoadAssetAtPath<TalentTreeData>(TREE_PATH);
            TalentNodeData star = tree.GetById("loot_offline");
            Assert.IsNotNull(star, "loot_offline is in the tree");
            Assert.IsTrue(star.IsLeveled, "Round star bought with coins");
            Assert.AreEqual(TalentBranch.Loot, star.branch);
            CollectionAssert.AreEqual(new[] { "loot_coins" }, star.prerequisiteIds);
            Assert.AreEqual(5, star.MaxLevel);
            Assert.AreEqual(1f, star.GetEffectValue(TalentEffectType.OfflineIncomeHours), 1e-5f, "+1 h a level");
            Assert.AreEqual(20f, star.GetEffectValue(TalentEffectType.OfflineIncomePercent), 1e-5f, "+20 % a level");
            Assert.AreEqual(30, (int)TalentEffectType.OfflineIncomeHours, "Enum values are never reused");
            Assert.AreEqual(31, (int)TalentEffectType.OfflineIncomePercent, "Enum values are never reused");
            Assert.AreEqual("offline_income", star.icon.name);
        }

        // ---------------------------------------------------------------- Best run

        [Test]
        public void BestRunCoins_KeepsTheBestFromResultsAndCheckpoints()
        {
            save.RecordRunResult(new RunResult { runCoins = 300, coinsEarned = 300 });
            Assert.AreEqual(300, save.Data.bestRunCoins);
            save.RecordRunResult(new RunResult { runCoins = 120, coinsEarned = 120 });
            Assert.AreEqual(300, save.Data.bestRunCoins, "A weaker run does not lower the rate");

            save.ApplyRunProgressDelta(50, 0, 0, 0f, runCoins: 450);
            Assert.AreEqual(450, save.Data.bestRunCoins, "A checkpoint of a long run raises it before the run ends");
        }
        // ---------------------------------------------------------------- Window

        private static object GetField(object target, string name)
        {
            for (Type t = target.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
                if (f != null) return f.GetValue(target);
            }
            Assert.Fail($"No field {name} on {target.GetType().Name}");
            return null;
        }

        private static void SetField(object target, string name, object value)
        {
            for (Type t = target.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
                if (f == null) continue;
                f.SetValue(target, value);
                return;
            }
            Assert.Fail($"No field {name} on {target.GetType().Name}");
        }

        [Test]
        public void Window_OpensOnlyWithIncome_AndClosingItAnyWayCreditsThePile()
        {
            save.Data.bestRunCoins = 2400;
            save.Data.coins = 10;
            OfflineIncomeService service = Service();

            var root = new GameObject("OfflineIncomePopup");
            created.Add(root);
            var panel = new GameObject("PopupPanel");
            panel.transform.SetParent(root.transform, false);
            panel.SetActive(false);
            var popup = root.AddComponent<OfflineIncomePopupUI>();
            SetField(popup, "popupPanel", panel);
            popup.Construct(service, save);

            Assert.IsFalse(popup.ShouldOpen(), "Nothing piled up — no window");
            LastSeen(1);
            service.CountAbsence();
            Assert.IsTrue(popup.ShouldOpen());

            popup.Show();
            Assert.IsTrue(popup.IsOpen);
            popup.Hide();
            Assert.IsFalse(popup.IsOpen);
            Assert.AreEqual(250, save.Data.coins, "Closed without Claim — the 240 coins still arrive");
            Assert.IsFalse(service.HasPending);
            Assert.IsFalse(popup.ShouldOpen());
        }

        [Test]
        public void MainMenuScene_HasTheWindow_WiredAndClosed_BelowTheAchievementToasts()
        {
            Scene loaded = SceneManager.GetSceneByPath(MAIN_MENU_PATH);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(MAIN_MENU_PATH, OpenSceneMode.Additive) : loaded;
            try
            {
                Transform safe = null;
                foreach (GameObject r in scene.GetRootGameObjects())
                {
                    if (r.name == "Canvas") safe = r.transform.Find("SafeAreaRoot");
                }
                Assert.IsNotNull(safe, "Canvas/SafeAreaRoot");
                Transform window = safe.Find("OfflineIncomePopup");
                Assert.IsNotNull(window, "SafeAreaRoot/OfflineIncomePopup");
                var popup = window.GetComponent<OfflineIncomePopupUI>();
                Assert.IsNotNull(popup);
                var panel = (GameObject)GetField(popup, "popupPanel");
                Assert.IsNotNull(panel);
                Assert.IsFalse(panel.activeSelf, "Starts closed");
                Assert.IsNotNull(GetField(popup, "closeButton") as Button);
                Assert.IsNotNull(GetField(popup, "backgroundButton") as Button);
                Assert.IsNotNull(GetField(popup, "claimButton") as Button);
                Assert.IsNotNull(GetField(popup, "claimDoubleButton") as Button);
                Assert.IsNotNull(GetField(popup, "awayText") as TMP_Text);
                Assert.IsNotNull(GetField(popup, "amountText") as TMP_Text);
                Assert.IsNotNull(GetField(popup, "rateText") as TMP_Text);

                var claim = (Button)GetField(popup, "claimButton");
                Assert.AreEqual(ButtonStyle.Primary, claim.GetComponent<ThemedButton>().Style, "The one Primary button of the window");
                var claimDouble = (Button)GetField(popup, "claimDoubleButton");
                Assert.AreEqual(ButtonStyle.Ad, claimDouble.GetComponent<ThemedButton>().Style);

                Transform achievements = safe.Find("AchievementPopup");
                Assert.IsNotNull(achievements);
                Assert.Less(window.GetSiblingIndex(), achievements.GetSiblingIndex(), "Achievement toasts render above the window");
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
