using System;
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
using ProjectB.Data;
using ProjectB.Data.Platform;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.UI;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Top-level Constellations tab, the hub's retention windows (gifts, lucky wheel) and the hub badges.
    /// </summary>
    public class MainMenuNavigationTests
    {
        private const string MainMenuPath = "Assets/_Scenes/MainMenu.unity";
        private const string AbilityCatalogPath = "Assets/_ScriptableObjects/Abilities/AbilityCatalog.asset";
        private const string AbilityItemPrefabPath = "Assets/_Prefabs/UI/AbilityCollectionItem.prefab";

        private readonly List<UnityEngine.Object> created = new List<UnityEngine.Object>();
        private readonly List<IDisposable> disposables = new List<IDisposable>();

        [TearDown]
        public void TearDown()
        {
            for (int i = disposables.Count - 1; i >= 0; i--) disposables[i]?.Dispose();
            disposables.Clear();

            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) UnityEngine.Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null) created.Add(obj);
            return obj;
        }

        private static void SetPrivate(object target, string field, object value)
        {
            FieldInfo f = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(f, $"{target.GetType().Name}.{field} missing");
            f.SetValue(target, value);
        }

        private static object GetPrivate(object target, string field)
        {
            FieldInfo f = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(f, $"{target.GetType().Name}.{field} missing");
            return f.GetValue(target);
        }

        private TalentTreeData BuildTestTree()
        {
            var objs = new List<UnityEngine.Object>();
            var rootA = ConstellationTestUtil.Leveled(objs, "root_a", TalentEffectType.GlobalDamagePercent, 5f, maxLevel: 3, coinBase: 150, coinMult: 2f);
            var keyA = ConstellationTestUtil.Key(objs, "key_a", TalentEffectType.BonusPassiveSlots, 1f, 2, "root_a");
            var keyB = ConstellationTestUtil.Key(objs, "key_b", TalentEffectType.BonusActiveSlots, 1f, 5, "root_a");
            var tree = ConstellationTestUtil.Tree(objs, rootA, keyA, keyB);
            foreach (var o in objs) Track(o);
            return tree;
        }

        private static BadgeUI CreateTestBadge(Transform parent, string name)
        {
            var badgeGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(BadgeUI));
            badgeGo.transform.SetParent(parent, false);
            var countGo = new GameObject("Count", typeof(RectTransform), typeof(TextMeshProUGUI));
            countGo.transform.SetParent(badgeGo.transform, false);
            var badge = badgeGo.GetComponent<BadgeUI>();
            badge.EditorSetup(badgeGo.GetComponent<Image>(), countGo.GetComponent<TMP_Text>());
            badgeGo.SetActive(false);
            return badge;
        }

        [Test]
        public void TalentTreeManager_GetAffordableCount_CountsOpenStarsPayableWithTheirOwnCurrency()
        {
            var save = new SaveManager(new InMemorySaveStorage());
            disposables.Add(save);
            var tree = BuildTestTree();
            var mgr = new TalentTreeManager(save, tree, null);
            disposables.Add(mgr);

            Assert.AreEqual(0, mgr.GetAffordableCount());
            save.AddBossShards(10, saveImmediately: false);
            Assert.AreEqual(0, mgr.GetAffordableCount(), "Shards alone cannot buy the only open (round) star");

            save.AddCoins(150, saveImmediately: false);
            Assert.AreEqual(1, mgr.GetAffordableCount(), "Only root_a is open and payable");

            Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("root_a"));
            Assert.AreEqual(2, mgr.GetAffordableCount(), "key_a and key_b open; root_a level 2 (300) not payable");

            save.AddCoins(300, saveImmediately: false);
            Assert.AreEqual(3, mgr.GetAffordableCount());
        }

        [Test]
        public void MainMenuUI_HidesTheWheelIcon_WhileTheWheelIsHidden()
        {
            var save = new SaveManager(new InMemorySaveStorage());
            disposables.Add(save);
            var gifts = new PlaytimeGiftService(save, null, null);
            gifts.Initialize();
            disposables.Add(gifts);
            var retention = Track(RetentionConfig.CreateRuntimeDefault());

            var rootGo = Track(new GameObject("Canvas", typeof(RectTransform), typeof(MainMenuUI)));
            var wheelGo = new GameObject("WheelButton", typeof(RectTransform), typeof(Image), typeof(Button));
            wheelGo.transform.SetParent(rootGo.transform, false);
            var menu = rootGo.GetComponent<MainMenuUI>();
            SetPrivate(menu, "wheelButton", wheelGo.GetComponent<Button>());

            menu.Construct(save, gifts, retention: retention);
            Assert.IsTrue(wheelGo.activeSelf, "The wheel shown -> its icon stays");

            retention.luckyWheelEnabled = false;
            menu.Construct(save, gifts, retention: retention);
            Assert.IsFalse(wheelGo.activeSelf, "The wheel hidden -> no icon on the hub");
        }

        [Test]
        public void MainMenuUI_DrivesConstellationsNumericBadge_AndRetentionCountBadges()
        {
            var save = new SaveManager(new InMemorySaveStorage());
            disposables.Add(save);
            var gifts = new PlaytimeGiftService(save, null, null);
            gifts.Initialize();
            disposables.Add(gifts);
            var tree = BuildTestTree();
            var talentMgr = new TalentTreeManager(save, tree, null);
            disposables.Add(talentMgr);
            var questConfig = RetentionConfig.CreateRuntimeDefault();
            var questCatalog = QuestCatalog.CreateRuntimeDefault();
            Track(questConfig);
            Track(questCatalog);
            foreach (QuestDefinition quest in questCatalog.quests) Track(quest);
            var quests = new QuestService(save, questConfig, questCatalog, new System.Random(3));
            quests.Initialize();

            var rootGo = Track(new GameObject("Canvas", typeof(RectTransform), typeof(MainMenuUI)));
            BadgeUI constBadge = CreateTestBadge(rootGo.transform, "ConstellationBadge");
            BadgeUI giftsBadge = CreateTestBadge(rootGo.transform, "GiftsBadge");
            BadgeUI wheelBadge = CreateTestBadge(rootGo.transform, "WheelBadge");
            BadgeUI questsBadge = CreateTestBadge(rootGo.transform, "QuestsBadge");

            var menu = rootGo.GetComponent<MainMenuUI>();
            SetPrivate(menu, "constellationShardBadge", constBadge);
            SetPrivate(menu, "giftsBadge", giftsBadge);
            SetPrivate(menu, "wheelBadge", wheelBadge);
            SetPrivate(menu, "questsBadge", questsBadge);

            menu.Construct(save, gifts, talentTreeManager: talentMgr, quests: quests);

            Assert.IsFalse(constBadge.IsVisible, "Nothing affordable -> no Constellation badge");
            Assert.IsFalse(giftsBadge.IsVisible, "No gift open yet -> no gifts badge");
            Assert.IsFalse(wheelBadge.IsVisible, "No tickets -> no wheel badge");
            Assert.IsFalse(questsBadge.IsVisible, "No quest done -> no quests badge");

            save.AddCoins(150, saveImmediately: false);
            Assert.IsTrue(constBadge.IsVisible);
            Assert.AreEqual(1, constBadge.Count);

            Assert.AreEqual(TalentUnlockResult.Success, talentMgr.TryBuy("root_a"));
            Assert.IsFalse(constBadge.IsVisible, "Coins spent, the next stars need shards");

            gifts.AddPlaytime(gifts.GiftSeconds(0));
            Assert.IsTrue(giftsBadge.IsVisible, "The first gift opened -> gifts badge visible");
            Assert.AreEqual(1, giftsBadge.Count, "The gifts badge counts the open gifts");

            Assert.AreEqual(1, gifts.ClaimAllReady());
            Assert.IsFalse(giftsBadge.IsVisible, "Claiming the open gifts hides the badge");

            save.AddWheelTickets(2, saveImmediately: false);
            Assert.IsTrue(wheelBadge.IsVisible, "Tickets -> wheel badge");
            Assert.AreEqual(2, wheelBadge.Count, "The wheel badge counts the tickets");

            quests.DevCompleteFirst();
            quests.DevCompleteFirst();
            Assert.IsTrue(questsBadge.IsVisible, "Quests done -> quests badge");
            Assert.AreEqual(2, questsBadge.Count, "The quests badge counts the quests waiting for the claim");
            quests.Claim(0);
            Assert.AreEqual(1, questsBadge.Count);
            quests.Claim(1);
            Assert.IsFalse(questsBadge.IsVisible, "Claiming every done quest hides the badge");
        }

        [Test]
        public void MainMenuScene_HasPortalHubNavigation_AndRetentionPopupsBelowAchievementPopup()
        {
            UiTheme theme = UiTheme.Current;
            Assert.IsNotNull(theme.tabConstellations, "UiTheme.tabConstellations must be assigned");
            Assert.IsNotNull(theme.tabBonus, "UiTheme.tabBonus must remain assigned for GiftsButton");

            Scene loaded = SceneManager.GetSceneByPath(MainMenuPath);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(MainMenuPath, OpenSceneMode.Additive) : loaded;
            try
            {
                Transform safe = null;
                MainMenuUI menu = null;
                MenuAttractHost attractHost = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (root.name == "Canvas")
                    {
                        safe = root.transform.Find("SafeAreaRoot");
                        menu = root.GetComponent<MainMenuUI>();
                        attractHost = root.GetComponent<MenuAttractHost>();
                        break;
                    }
                }
                Assert.IsNotNull(safe);
                Assert.IsNotNull(menu);
                Assert.IsNotNull(attractHost, "Canvas needs MenuAttractHost");

                Transform hub = safe.Find("HubRoot");
                Assert.IsNotNull(hub, "SafeAreaRoot/HubRoot must exist");
                Assert.IsNotNull(hub.Find("LogoBlock"));
                Assert.IsNotNull(hub.Find("PlayButton")?.GetComponent<Button>());
                Assert.IsNull(hub.Find("UpgradesButton"), "Sprint 21.6: coin Upgrades merged into the Constellation map");

                Transform constBtn = hub.Find("ConstellationButton");
                Assert.IsNotNull(constBtn?.GetComponent<Button>());
                Assert.AreSame(theme.tabConstellations, constBtn.Find("Icon").GetComponent<Image>().sprite);
                Assert.AreEqual("ui.menu.constellation", constBtn.Find("Label").GetComponent<LocalizedText>().Key);

                // 22.7c: nav icons in one row, retention icons (wheel, gifts, quests 22.7d) in their own row.
                Transform iconRow = hub.Find("IconRow");
                Assert.IsNotNull(iconRow, "HubRoot/IconRow");
                Assert.AreEqual(3, iconRow.childCount, "Abilities, Achievements, Settings");
                Assert.IsNull(iconRow.Find("GiftsButton"), "22.7c: the gifts icon moved to the retention row");
                Assert.IsNull(iconRow.Find("DailyBonusButton"), "22.7b: the daily bonus became playtime gifts");
                Transform retentionRow = hub.Find("RetentionRow");
                Assert.IsNotNull(retentionRow, "HubRoot/RetentionRow");
                Transform wheelBtnT = retentionRow.Find("WheelButton");
                Transform giftsBtnT = retentionRow.Find("GiftsButton");
                Assert.IsNotNull(wheelBtnT, "RetentionRow/WheelButton must exist");
                Assert.IsNotNull(giftsBtnT, "RetentionRow/GiftsButton must exist");
                Assert.AreEqual(0, wheelBtnT.GetSiblingIndex(), "Wheel first");
                Assert.AreEqual(1, giftsBtnT.GetSiblingIndex(), "Gifts second");
                Transform questsBtnT = retentionRow.Find("QuestsButton");
                Assert.IsNotNull(questsBtnT, "RetentionRow/QuestsButton must exist");
                Assert.AreEqual(2, questsBtnT.GetSiblingIndex(), "Quests third");
                Assert.AreEqual(3, retentionRow.childCount, "Wheel, Gifts, Quests");
                Assert.IsNotNull(theme.tabQuests, "UiTheme.tabQuests must be assigned");
                Assert.AreSame(theme.tabQuests, questsBtnT.Find("Icon").GetComponent<Image>().sprite);
                Assert.AreSame(questsBtnT.GetComponent<Button>(), GetPrivate(menu, "questsButton"));
                Assert.AreSame(questsBtnT.Find("Badge").GetComponent<BadgeUI>(), GetPrivate(menu, "questsBadge"));
                Assert.AreSame(theme.tabWheel, wheelBtnT.Find("Icon").GetComponent<Image>().sprite);
                Assert.AreSame(theme.tabBonus, giftsBtnT.Find("Icon").GetComponent<Image>().sprite);
                Assert.IsNotNull(wheelBtnT.Find("Badge")?.GetComponent<BadgeUI>());
                Assert.IsNotNull(giftsBtnT.Find("Badge")?.GetComponent<BadgeUI>());
                Assert.AreSame(wheelBtnT.GetComponent<Button>(), GetPrivate(menu, "wheelButton"));
                Assert.AreSame(wheelBtnT.Find("Badge").GetComponent<BadgeUI>(), GetPrivate(menu, "wheelBadge"));
                Assert.AreSame(giftsBtnT.GetComponent<Button>(), GetPrivate(menu, "giftsButton"));
                Assert.AreSame(giftsBtnT.Find("Badge").GetComponent<BadgeUI>(), GetPrivate(menu, "giftsBadge"));

                Assert.IsNull(safe.Find("DailyBonusPopup"), "22.7b: the daily bonus window is gone");
                Transform giftsPopup = safe.Find("PlaytimeGiftsPopup");
                Transform achPopup = safe.Find("AchievementPopup");
                Assert.IsNotNull(giftsPopup);
                Assert.IsNotNull(achPopup);
                Assert.Less(giftsPopup.GetSiblingIndex(), achPopup.GetSiblingIndex(), "Achievement toasts must render above the gifts window");

                var giftsUi = giftsPopup.GetComponent<PlaytimeGiftsPopupUI>();
                Assert.IsNotNull(giftsUi);
                Assert.AreSame(giftsUi, menu.FindMenuPopup<PlaytimeGiftsPopupUI>());
                var popupPanel = (GameObject)GetPrivate(giftsUi, "popupPanel");
                Assert.IsNotNull(popupPanel);
                Assert.IsFalse(popupPanel.activeSelf, "The gifts window starts closed");
                Assert.IsNotNull(GetPrivate(giftsUi, "closeButton"));
                Assert.IsNotNull(GetPrivate(giftsUi, "backgroundButton"));
                Assert.IsNotNull(GetPrivate(giftsUi, "claimButton"));
                var tiles = (PlaytimeGiftTileUI[])GetPrivate(giftsUi, "tiles");
                Assert.AreEqual(RetentionConfig.DefaultPlaytimeGifts().Length, tiles.Length, "One tile per gift");
                foreach (PlaytimeGiftTileUI tile in tiles) Assert.IsNotNull(tile);

                // 22.7c: the lucky wheel window, between the gifts and the offline income window.
                Transform wheelPopup = safe.Find("LuckyWheelPopup");
                Transform offlinePopup = safe.Find("OfflineIncomePopup");
                Assert.IsNotNull(wheelPopup);
                Assert.IsNotNull(offlinePopup);
                Assert.Less(giftsPopup.GetSiblingIndex(), wheelPopup.GetSiblingIndex());
                Assert.Less(wheelPopup.GetSiblingIndex(), offlinePopup.GetSiblingIndex(), "Offline income opens by itself over the others");
                // 22.7d: the quests window, between the wheel and the offline income window.
                Transform questsPopup = safe.Find("QuestsPopup");
                Assert.IsNotNull(questsPopup);
                Assert.Less(wheelPopup.GetSiblingIndex(), questsPopup.GetSiblingIndex());
                Assert.Less(questsPopup.GetSiblingIndex(), offlinePopup.GetSiblingIndex());
                var questsUi = questsPopup.GetComponent<QuestsPopupUI>();
                Assert.IsNotNull(questsUi);
                Assert.AreSame(questsUi, menu.FindMenuPopup<QuestsPopupUI>());
                Assert.IsFalse(((GameObject)GetPrivate(questsUi, "popupPanel")).activeSelf, "The quests window starts closed");
                foreach (string field in new[] { "closeButton", "backgroundButton", "headerText" })
                    Assert.IsNotNull(GetPrivate(questsUi, field), field);
                var questRows = (QuestRowUI[])GetPrivate(questsUi, "rows");
                Assert.AreEqual(RetentionConfig.DefaultActiveQuests, questRows.Length, "One row per quest on the board");
                foreach (QuestRowUI row in questRows)
                {
                    Assert.IsNotNull(row);
                    foreach (string field in new[] { "icon", "titleText", "captionText", "progressFill", "progressText", "rewardText" })
                        Assert.IsNotNull(GetPrivate(row, field), $"{row.name}.{field}");
                }
                Assert.Less(offlinePopup.GetSiblingIndex(), achPopup.GetSiblingIndex());
                var wheelUi = wheelPopup.GetComponent<LuckyWheelPopupUI>();
                Assert.IsNotNull(wheelUi);
                Assert.AreSame(wheelUi, menu.FindMenuPopup<LuckyWheelPopupUI>());
                Assert.IsFalse(((GameObject)GetPrivate(wheelUi, "popupPanel")).activeSelf, "The wheel window starts closed");
                foreach (string field in new[] { "closeButton", "backgroundButton", "wheel", "ticketsText", "resultText", "hintText", "spinButton", "wheelButton" })
                    Assert.IsNotNull(GetPrivate(wheelUi, field), field);
                int sectors = RetentionConfig.DefaultWheelSectors().Length;
                Assert.AreEqual(sectors, ((Image[])GetPrivate(wheelUi, "sectorSlices")).Length, "One slice per sector");
                Assert.AreEqual(sectors, ((TMP_Text[])GetPrivate(wheelUi, "sectorLabels")).Length, "One label per sector");
                Assert.AreEqual(sectors, ((RectTransform[])GetPrivate(wheelUi, "sectorDividers")).Length, "One divider per sector");

                // 4. Obsolete navigation removed
                Assert.IsNull(safe.Find("UpgradesPanel"), "UpgradesPanel removed (Sprint 21.6)");
                Assert.IsNull(safe.Find("ConstellationScreen/ConstellationPanel/Header/BackButton"), "BackButton removed from ConstellationPanel");
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void MainMenuScene_AbilitiesHeaderChips_AreFramelessNonClickableReadouts()
        {
            Scene loaded = SceneManager.GetSceneByPath(MainMenuPath);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(MainMenuPath, OpenSceneMode.Additive) : loaded;
            try
            {
                Transform safe = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (root.name == "Canvas")
                    {
                        safe = root.transform.Find("SafeAreaRoot");
                        break;
                    }
                }
                Assert.IsNotNull(safe, "Canvas/SafeAreaRoot");

                Transform abilitiesPanel = safe.Find("AbilitiesPanel");
                Assert.IsNotNull(abilitiesPanel, "AbilitiesPanel");
                var abilitiesUi = abilitiesPanel.GetComponent<AbilitiesScreenUI>();
                Assert.IsNotNull(abilitiesUi, "AbilitiesScreenUI");

                Transform headerChips = abilitiesPanel.Find("HeaderChips");
                Assert.IsNotNull(headerChips, "AbilitiesPanel/HeaderChips");

                var expectedFields = new (string chipName, string fieldName)[]
                {
                    ("CollectedChip", "collectedChipText"),
                    ("SlotsChip", "slotsChipText")
                };

                foreach (var (chipName, fieldName) in expectedFields)
                {
                    Transform chip = headerChips.Find(chipName);
                    Assert.IsNotNull(chip, $"HeaderChips/{chipName}");
                    Assert.IsNull(chip.GetComponent<Button>(), $"{chipName} must not have a Button");
                    Assert.IsNull(chip.GetComponent<ThemedButton>(), $"{chipName} must not have a ThemedButton");
                    Assert.IsNotNull(chip.Find("Icon"), $"{chipName}/Icon");
                    Transform textT = chip.Find("Text");
                    Assert.IsNotNull(textT, $"{chipName}/Text");
                    var textTmp = textT.GetComponent<TMP_Text>();
                    Assert.AreSame(textTmp, GetPrivate(abilitiesUi, fieldName),
                        $"AbilitiesScreenUI.{fieldName} must remain wired to {chipName}/Text");
                    var textTg = textT.GetComponent<ThemedGraphic>();
                    Assert.IsNotNull(textTg, $"{chipName}/Text ThemedGraphic");
                    Assert.AreEqual(UiColor.TextSecondary, textTg.Color, $"{chipName}/Text must use UiColor.TextSecondary");
                    Assert.AreEqual(UiTheme.Current.textSecondary, textTmp.color, $"{chipName}/Text color must match TextSecondary");

                    var chipImg = chip.GetComponent<Image>();
                    Assert.IsNotNull(chipImg, $"{chipName} Image");
                    Assert.IsFalse(chipImg.raycastTarget, $"{chipName} must not capture raycasts");
                    Assert.LessOrEqual(chipImg.color.a, 0.01f, $"{chipName} must have no button-like frame");
                    Assert.AreNotSame(UiTheme.Current.surfaceMaterial, chipImg.material, $"{chipName} must not use ToySurface material");

                    var tg = chip.GetComponent<ThemedGraphic>();
                    Assert.IsNotNull(tg, $"{chipName} ThemedGraphic");
                    tg.ApplyTheme(UiTheme.Current);
                    Assert.LessOrEqual(chipImg.color.a, 0.01f, $"{chipName} stays frameless after ThemedGraphic.ApplyTheme");
                    Assert.AreNotSame(UiTheme.Current.surfaceMaterial, chipImg.material, $"{chipName} keeps ToySurface cleared after ApplyTheme");
                }
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void MainMenuScene_AbilitiesAndAchievements_ShareUnifiedHeaderFilterAndCardStyle()
        {
            UiTheme theme = UiTheme.Current;

            // 1. Card prefabs share clean surface + 116x116 icon frame (no harsh full-card frame or stripe).
            GameObject abilityPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AbilityItemPrefabPath);
            GameObject achievementPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/UI/AchievementItem.prefab");
            Assert.IsNotNull(abilityPrefab);
            Assert.IsNotNull(achievementPrefab);

            Transform abilityFrame = abilityPrefab.transform.Find("Frame");
            Transform abilityStripe = abilityPrefab.transform.Find("RarityStripe");
            Assert.IsNotNull(abilityFrame);
            Assert.IsNotNull(abilityStripe);
            Assert.IsFalse(abilityFrame.gameObject.activeSelf, "AbilityCollectionItem Frame must be inactive to match AchievementItem");
            Assert.IsFalse(abilityStripe.gameObject.activeSelf, "AbilityCollectionItem RarityStripe must be inactive to match AchievementItem");

            var abilityIconLe = abilityPrefab.transform.Find("IconBg")?.GetComponent<LayoutElement>();
            var achIconLe = achievementPrefab.transform.Find("TopRow/IconFrame")?.GetComponent<LayoutElement>();
            Assert.IsNotNull(abilityIconLe);
            Assert.IsNotNull(achIconLe);
            Assert.AreEqual(achIconLe.preferredWidth, abilityIconLe.preferredWidth, 0.01f);
            Assert.AreEqual(achIconLe.preferredHeight, abilityIconLe.preferredHeight, 0.01f);

            // 2. MainMenu scene alignment & filter pill styling.
            Scene loaded = SceneManager.GetSceneByPath(MainMenuPath);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(MainMenuPath, OpenSceneMode.Additive) : loaded;
            try
            {
                Transform safe = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (root.name == "Canvas")
                    {
                        safe = root.transform.Find("SafeAreaRoot");
                        break;
                    }
                }
                Assert.IsNotNull(safe, "Canvas/SafeAreaRoot");

                Transform abPanel = safe.Find("AbilitiesPanel");
                Transform achPanel = safe.Find("AchievementsPanel");
                Assert.IsNotNull(abPanel);
                Assert.IsNotNull(achPanel);

                foreach (LayoutMode mode in new[] { LayoutMode.Portrait, LayoutMode.Landscape })
                {
                    RectPreset abTitle = abPanel.Find("Title").GetComponent<ResponsiveRect>().GetPreset(mode);
                    RectPreset achTitle = achPanel.Find("Title").GetComponent<ResponsiveRect>().GetPreset(mode);
                    Assert.AreEqual(achTitle.anchoredPosition, abTitle.anchoredPosition, $"Title position must match in {mode}");
                    Assert.AreEqual(achTitle.sizeDelta, abTitle.sizeDelta, $"Title size must match in {mode}");

                    RectPreset abSub = abPanel.Find("HeaderChips").GetComponent<ResponsiveRect>().GetPreset(mode);
                    RectPreset achSub = achPanel.Find("Summary").GetComponent<ResponsiveRect>().GetPreset(mode);
                    Assert.AreEqual(achSub.anchoredPosition, abSub.anchoredPosition, $"Subtitle band position must match in {mode}");
                    Assert.AreEqual(achSub.sizeDelta, abSub.sizeDelta, $"Subtitle band size must match in {mode}");
                }

                Transform filter = abPanel.Find("Filter");
                Assert.IsNotNull(filter);
                var filterImg = filter.GetComponent<Image>();
                Assert.IsNotNull(filterImg);
                Assert.LessOrEqual(filterImg.color.a, 0.01f, "Filter container must be frameless");
                Assert.AreNotSame(theme.surfaceMaterial, filterImg.material, "Filter container must not use ToySurface material");

                RectPreset filterPortrait = filter.GetComponent<ResponsiveRect>().GetPreset(LayoutMode.Portrait);
                RectPreset achScrollPortrait = achPanel.Find("ScrollView").GetComponent<ResponsiveRect>().GetPreset(LayoutMode.Portrait);
                float achCategoryTop = achScrollPortrait.anchoredPosition.y + achScrollPortrait.sizeDelta.y * 0.5f;
                Assert.AreEqual(achCategoryTop, filterPortrait.anchoredPosition.y, 0.01f, "Filter top aligns with Achievements CategoryBar top in Portrait");

                Assert.IsNull(filter.Find("FilterSynergies"), "21.7: the synergy filter is gone");
                foreach (string chipName in new[] { "FilterActive", "FilterPassive" })
                {
                    Transform chip = filter.Find(chipName);
                    Assert.IsNotNull(chip, chipName);
                    var chipImg = chip.GetComponent<Image>();
                    Assert.IsNotNull(chipImg);
                    Assert.AreSame(theme.pillSprite, chipImg.sprite, $"{chipName} must use pillSprite");
                    Assert.AreNotSame(theme.surfaceMaterial, chipImg.material, $"{chipName} must not use ToySurface material");
                    var chipLe = chip.GetComponent<LayoutElement>();
                    Assert.IsNotNull(chipLe);
                    Assert.AreEqual(72f, chipLe.minHeight, 0.01f, $"{chipName} height matches AchievementScreenUI chips");

                    Transform labelT = chip.Find("Label");
                    Assert.IsNotNull(labelT);
                    Assert.IsNull(labelT.GetComponent<LocalizedText>(), $"{chipName}/Label must not keep LocalizedText over dynamic counts");
                }
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }

            // 3. Runtime AbilitiesScreenUI populates filter chip counts and applies pill colors (on isolated test objects).
            AbilityCatalog abilityCatalog = AssetDatabase.LoadAssetAtPath<AbilityCatalog>(AbilityCatalogPath);
            var save = new SaveManager(new InMemorySaveStorage());
            disposables.Add(save);

            var rootGo = Track(new GameObject("TestCanvas", typeof(RectTransform), typeof(Canvas)));
            var testPanelGo = new GameObject("AbilitiesPanel", typeof(RectTransform), typeof(CanvasGroup), typeof(AbilitiesScreenUI));
            testPanelGo.transform.SetParent(rootGo.transform, false);
            testPanelGo.SetActive(false);
            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(testPanelGo.transform, false);

            var filterBtns = new Button[2];
            var filterBgs = new Image[2];
            var filterTxts = new TMP_Text[2];
            for (int i = 0; i < 2; i++)
            {
                var chipGo = new GameObject($"Filter_{i}", typeof(RectTransform), typeof(Image), typeof(Button));
                chipGo.transform.SetParent(testPanelGo.transform, false);
                var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                txtGo.transform.SetParent(chipGo.transform, false);
                filterBtns[i] = chipGo.GetComponent<Button>();
                filterBgs[i] = chipGo.GetComponent<Image>();
                filterTxts[i] = txtGo.GetComponent<TMP_Text>();
            }

            var abUi = testPanelGo.GetComponent<AbilitiesScreenUI>();
            SetPrivate(abUi, "abilityCatalog", abilityCatalog);
            SetPrivate(abUi, "contentContainer", contentGo.transform);
            SetPrivate(abUi, "itemPrefab", abilityPrefab.GetComponent<AbilityCollectionItemUI>());
            SetPrivate(abUi, "filterButtons", filterBtns);
            SetPrivate(abUi, "filterBackgrounds", filterBgs);
            SetPrivate(abUi, "filterLabels", filterTxts);
            abUi.Construct(save, null, null);
            abUi.Show();

            Assert.AreEqual(theme.accent, filterBgs[0].color);
            Assert.AreEqual(theme.surfaceRaised, filterBgs[1].color);
            StringAssert.Contains($"/{abilityCatalog.abilities.FindAll(a => a != null && a.type != AbilityType.Passive).Count}", filterTxts[0].text);
            StringAssert.Contains($"/{abilityCatalog.abilities.FindAll(a => a != null && a.type == AbilityType.Passive).Count}", filterTxts[1].text);

            abUi.SetFilter(AbilityCollectionFilter.Passive);
            Assert.AreEqual(theme.surfaceRaised, filterBgs[0].color);
            Assert.AreEqual(theme.accent, filterBgs[1].color);
        }

        [Test]
        public void ScreenTransition_StopAndReset_WhenIdle_DoesNotClobberResponsivePosition()
        {
            var go = Track(new GameObject("Panel", typeof(RectTransform), typeof(CanvasGroup), typeof(ScreenTransition)));
            var rt = go.GetComponent<RectTransform>();
            var transition = go.GetComponent<ScreenTransition>();
            transition.EditorSetup(rt, new Vector2(0f, -48f));

            // Simulate prior Portrait PlayIn capturing restPosition, followed by Landscape ResponsiveRect repositioning while idle.
            SetPrivate(transition, "restPosition", new Vector2(0f, 25f));
            SetPrivate(transition, "hasRestPosition", true);
            rt.anchoredPosition = new Vector2(100f, -60f);

            transition.StopAndReset();

            Assert.AreEqual(new Vector2(100f, -60f), rt.anchoredPosition);
            Assert.IsFalse((bool)GetPrivate(transition, "hasRestPosition"));
        }
    }
}
