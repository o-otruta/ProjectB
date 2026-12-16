using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Platform;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;
using ProjectB.UI;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Sprint 13 — UI/UX redesign (AUDIT 13.7): design system (UiTheme, Cyrillic fonts, kit sprites, inline icons),
    /// scene hygiene (no LiberationSans / builtin UISprite), HUD modal rule, menu preview camera, locked HUD slots,
    /// LevelUp stack ↔ row, Zero-GC HUD updates and the formatting helpers behind the new screens.
    /// </summary>
    public class Sprint13UiTests
    {
        private const string MainMenuPath = "Assets/_Scenes/MainMenu.unity";
        private const string GameplayPath = "Assets/_Scenes/Gameplay.unity";
        private const string LiberationPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        private readonly List<UnityEngine.Object> created = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) UnityEngine.Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            created.Add(obj);
            return obj;
        }

        private static UiTheme LoadTheme()
        {
            var theme = Resources.Load<UiTheme>(UiTheme.RESOURCE_PATH);
            Assert.IsNotNull(theme, "Resources/UiTheme.asset must exist");
            return theme;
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

        private static void WithScene(string path, Action<Scene> action)
        {
            Scene loaded = SceneManager.GetSceneByPath(path);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(path, OpenSceneMode.Additive) : loaded;
            try
            {
                action(scene);
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static List<T> FindInScene<T>(Scene scene) where T : Component
        {
            var result = new List<T>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                result.AddRange(root.GetComponentsInChildren<T>(true));
            }
            return result;
        }

        private static IEnumerable<GameObject> LoadUiPrefabs()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Prefabs/UI" }))
            {
                yield return AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            }
        }

        private static bool IsBuiltinUiSprite(Sprite sprite)
        {
            return sprite != null
                   && AssetDatabase.GetAssetPath(sprite) == "Resources/unity_builtin_extra"
                   && (sprite.name == "UISprite" || sprite.name == "Background" || sprite.name == "Knob" || sprite.name == "InputFieldBackground");
        }

        // ───────────────────────── 13.1 Design system ─────────────────────────

        [Test]
        public void UiTheme_Exists_WithRarityColors_ButtonStyles_Typography_AndKit()
        {
            UiTheme theme = LoadTheme();

            var rarities = new[] { theme.rarityCommon, theme.rarityRare, theme.rarityEpic, theme.rarityLegendary };
            for (int i = 0; i < rarities.Length; i++)
            {
                Assert.Greater(rarities[i].a, 0.99f, $"rarity {i} must be opaque");
                for (int j = i + 1; j < rarities.Length; j++) Assert.AreNotEqual(rarities[i], rarities[j], "rarity colours must differ");
            }
            Assert.AreEqual(theme.rarityLegendary, theme.GetRarityColor(CardRarity.Legendary));

            foreach (ButtonStyle style in Enum.GetValues(typeof(ButtonStyle)))
            {
                ButtonStyleColors colors = theme.GetButtonStyle(style);
                Assert.AreNotEqual(Color.magenta, theme.GetColor(colors.face), $"{style} face colour unresolved");
                Assert.AreNotEqual(Color.magenta, theme.GetColor(colors.label), $"{style} label colour unresolved");
            }
            foreach (UiColor token in Enum.GetValues(typeof(UiColor)))
            {
                Assert.AreNotEqual(Color.magenta, theme.GetColor(token), $"token {token} unresolved");
            }

            Assert.AreEqual(96f, theme.displaySize);
            Assert.AreEqual(64f, theme.h1Size);
            Assert.AreEqual(44f, theme.h2Size);
            Assert.AreEqual(32f, theme.bodySize);
            Assert.AreEqual(24f, theme.captionSize);
            Assert.AreEqual(8f, theme.gridUnit);
            Assert.AreEqual(0.12f, theme.durationFast, 1e-4f);
            Assert.AreEqual(0.2f, theme.durationNormal, 1e-4f);
            Assert.AreEqual(0.35f, theme.durationSlow, 1e-4f);

            foreach (UiSprite s in Enum.GetValues(typeof(UiSprite)))
            {
                if (s == UiSprite.None) continue;
                Assert.IsNotNull(theme.GetSprite(s), $"kit sprite {s} missing");
            }
            Assert.Greater(theme.panelSprite.border.x, 0f, "panel must be 9-slice");
            Assert.Greater(theme.buttonSprite.border.y, theme.buttonSprite.border.w, "button bottom border includes the toy 'step'");

            var icons = new[] { theme.iconCoin, theme.iconShard, theme.iconAd, theme.iconGear, theme.iconPause, theme.iconLock,
                theme.iconCheck, theme.iconChevronLeft, theme.iconChevronRight };
            foreach (Sprite icon in icons) Assert.IsNotNull(icon, "currency / action icon missing");

            Assert.IsNotNull(theme.titleMaterial);
            Assert.IsNotNull(theme.numberMaterial);
            Assert.IsNotNull(theme.bodyMaterial);
            // No SDF outlines anywhere (they go mushy at small iframe sizes); arena text reads through a hard drop shadow.
            foreach (Material preset in new[] { theme.titleMaterial, theme.numberMaterial, theme.bodyMaterial, theme.cardTitleMaterial, theme.heavyFlatMaterial })
            {
                if (preset == null) continue;
                Assert.IsFalse(preset.IsKeywordEnabled(ShaderUtilities.Keyword_Outline), $"{preset.name} has no outline");
                Assert.AreEqual(0f, preset.GetFloat(ShaderUtilities.ID_OutlineWidth), 1e-4f, $"{preset.name} outline width is zero");
            }
            foreach (Material arena in new[] { theme.titleMaterial, theme.numberMaterial })
            {
                Assert.IsTrue(arena.IsKeywordEnabled(ShaderUtilities.Keyword_Underlay), $"{arena.name} keeps a drop shadow");
                Assert.AreEqual(0f, arena.GetFloat(ShaderUtilities.ID_UnderlaySoftness), 1e-4f, $"{arena.name} shadow is hard-edged");
            }
            Assert.IsFalse(theme.bodyMaterial.IsKeywordEnabled(ShaderUtilities.Keyword_Underlay), "Body preset has no effects");
        }

        [Test]
        public void ThemeFonts_AreStaticAtlases_WithEnglishAndRussianGlyphs_AndLiberationOnlyAsFallback()
        {
            UiTheme theme = LoadTheme();
            var liberation = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(LiberationPath);
            var fonts = new[] { theme.displayFont, theme.bodyFont, theme.bodyBoldFont };
            const string english = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789%+×•";
            const string russian = "АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя№";

            foreach (TMP_FontAsset font in fonts)
            {
                Assert.IsNotNull(font, "theme font missing");
                Assert.AreNotEqual(liberation, font, "LiberationSans must not be a theme font");
                Assert.AreEqual(AtlasPopulationMode.Static, font.atlasPopulationMode, $"{font.name} must use a static atlas");
                Assert.IsTrue(font.HasCharacters(english, out List<char> missingEn), $"{font.name} missing EN: {string.Concat(missingEn ?? new List<char>())}");
                Assert.IsTrue(font.HasCharacters(russian, out List<char> missingRu), $"{font.name} missing RU: {string.Concat(missingRu ?? new List<char>())}");
                Assert.IsTrue(font.fallbackFontAssetTable.Contains(liberation), $"{font.name} keeps LiberationSans as fallback");
            }

            var settings = Resources.Load<TMP_Settings>("TMP Settings");
            Assert.IsNotNull(settings);
            Assert.AreEqual(theme.bodyFont, TMP_Settings.defaultFontAsset, "theme body font is the TMP default");
        }

        [Test]
        public void ThemeFonts_ResolveUiSymbolsAndLocalizedText_FromStaticAtlases_WithoutDynamicFallback()
        {
            // AUDIT H2: glyphs missing from Russo One / Rubik (→ in "Lv 1 → 2" and upgrade rows) used to be rendered
            // into the dynamic "LiberationSans SDF - Fallback" atlas at runtime. They must come from a static atlas.
            UiTheme theme = LoadTheme();
            var text = new System.Text.StringBuilder("→←↑↓≈ʼ");
            foreach (string code in new[] { "en", "uk", "ru" })
            {
                TextAsset table = Resources.Load<TextAsset>($"Localization/{code}");
                Assert.IsNotNull(table, $"Localization/{code} missing");
                text.Append(table.text);
            }

            var chars = new HashSet<uint>();
            foreach (char c in text.ToString())
            {
                if (c > 0x7E && !char.IsWhiteSpace(c) && !char.IsControl(c) && !char.IsSurrogate(c)) chars.Add(c);
            }

            foreach (TMP_FontAsset font in new[] { theme.displayFont, theme.bodyFont, theme.bodyBoldFont })
            {
                Assert.IsNotNull(font, "theme font missing");
                var staticChain = new List<HashSet<uint>> { CharacterSet(font) };
                foreach (TMP_FontAsset fallback in font.fallbackFontAssetTable)
                {
                    if (fallback != null && fallback.atlasPopulationMode == AtlasPopulationMode.Static) staticChain.Add(CharacterSet(fallback));
                }

                var missing = new System.Text.StringBuilder();
                foreach (uint c in chars)
                {
                    bool found = false;
                    foreach (HashSet<uint> set in staticChain) { if (set.Contains(c)) { found = true; break; } }
                    if (!found) missing.Append(char.ConvertFromUtf32((int)c)).Append(' ');
                }
                Assert.AreEqual(0, missing.Length, $"{font.name}: glyphs fall through to the dynamic fallback atlas: {missing}");
            }
        }

        private static HashSet<uint> CharacterSet(TMP_FontAsset font)
        {
            var set = new HashSet<uint>();
            foreach (TMP_Character c in font.characterTable) set.Add(c.unicode);
            return set;
        }

        [Test]
        public void InlineIconSpriteAsset_ContainsCurrencyAndActionIcons()
        {
            UiTheme theme = LoadTheme();
            Assert.IsNotNull(theme.iconSpriteAsset, "TMP sprite asset for <sprite name=coin> missing");
            foreach (string name in new[] { "coin", "shard", "ad", "lock", "check" })
            {
                Assert.GreaterOrEqual(theme.iconSpriteAsset.GetSpriteIndexFromName(name), 0, $"<sprite name={name}> missing");
            }
        }

        [Test]
        public void KitSprites_ArePackedInOneSpriteAtlas()
        {
            Assert.IsNotNull(AssetDatabase.LoadMainAssetAtPath("Assets/_UI/Kit/UiKit.spriteatlasv2"), "UI kit SpriteAtlas missing");
            Assert.AreEqual(SpritePackerMode.SpriteAtlasV2, EditorSettings.spritePackerMode);
        }

        // ───────────────────────── Scene hygiene ─────────────────────────

        [Test]
        public void ScenesAndUiPrefabs_DoNotUseLiberationSansAsPrimaryFont()
        {
            var liberation = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(LiberationPath);
            var offenders = new List<string>();

            foreach (string path in new[] { MainMenuPath, GameplayPath })
            {
                WithScene(path, scene =>
                {
                    foreach (TMP_Text text in FindInScene<TMP_Text>(scene))
                    {
                        if (text.font == null || text.font == liberation) offenders.Add($"{scene.name}/{text.name}");
                    }
                });
            }
            foreach (GameObject prefab in LoadUiPrefabs())
            {
                foreach (TMP_Text text in prefab.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (text.font == null || text.font == liberation) offenders.Add($"{prefab.name}/{text.name}");
                }
            }

            Assert.IsEmpty(offenders, "Texts still on LiberationSans: " + string.Join(", ", offenders));
        }

        [Test]
        public void Scenes_DoNotUseBuiltinUISprite()
        {
            var offenders = new List<string>();
            foreach (string path in new[] { MainMenuPath, GameplayPath })
            {
                WithScene(path, scene =>
                {
                    foreach (Image image in FindInScene<Image>(scene))
                    {
                        if (IsBuiltinUiSprite(image.sprite)) offenders.Add($"{scene.name}/{image.name}");
                    }
                });
            }
            Assert.IsEmpty(offenders, "Images still on builtin UI sprites: " + string.Join(", ", offenders));
        }

        [Test]
        public void MainMenuHub_UsesKitIcons_AndResponsiveHubWidgets()
        {
            UiTheme theme = LoadTheme();
            WithScene(MainMenuPath, scene =>
            {
                MainMenuUI menu = FindInScene<MainMenuUI>(scene)[0];
                Transform safe = menu.transform.Find("SafeAreaRoot");
                Transform hub = safe.Find("HubRoot");
                Assert.IsNotNull(hub, "MainMenu needs SafeAreaRoot/HubRoot");
                Assert.IsNull(hub.Find("UpgradesButton"), "Sprint 21.6: one meta button");
                Assert.AreSame(theme.tabConstellations, hub.Find("ConstellationButton/Icon").GetComponent<Image>().sprite);
                Assert.AreSame(theme.tabAbilities, hub.Find("IconRow/AbilitiesButton/Icon").GetComponent<Image>().sprite);
                Assert.AreSame(theme.tabAchievements, hub.Find("IconRow/AchievementsButton/Icon").GetComponent<Image>().sprite);
                Assert.AreSame(theme.tabWheel, hub.Find("RetentionRow/WheelButton/Icon").GetComponent<Image>().sprite);
                Assert.AreSame(theme.tabBonus, hub.Find("RetentionRow/GiftsButton/Icon").GetComponent<Image>().sprite);
                Assert.AreSame(theme.tabQuests, hub.Find("RetentionRow/QuestsButton/Icon").GetComponent<Image>().sprite);
                Assert.AreSame(theme.iconGear, hub.Find("IconRow/SettingsButton/Icon").GetComponent<Image>().sprite);
            });
        }

        // ───────────────────────── 13.2 Menu ─────────────────────────

        [Test]
        public void MainMenu_Overlays_HideHub_WhileGiftsKeepHubVisible()
        {
            var menuGo = Track(new GameObject("Menu", typeof(RectTransform)));
            var hubGo = Track(new GameObject("HubRoot", typeof(RectTransform)));
            hubGo.transform.SetParent(menuGo.transform, false);
            var backdropGo = Track(new GameObject("OverlayDimBackdrop", typeof(RectTransform)));
            backdropGo.transform.SetParent(menuGo.transform, false);
            backdropGo.SetActive(false);

            var menu = menuGo.AddComponent<MainMenuUI>();
            SetPrivate(menu, "hubRoot", hubGo);
            SetPrivate(menu, "overlayDimBackdrop", backdropGo);

            menu.OnAbilitiesClicked();
            Assert.IsFalse(hubGo.activeSelf, "Abilities hides HubRoot");
            Assert.IsTrue(backdropGo.activeSelf, "Abilities shows dimmed overlay backdrop");

            menu.OnPlayClicked();
            Assert.IsTrue(hubGo.activeSelf, "Returning to hub shows HubRoot");
            Assert.IsFalse(backdropGo.activeSelf);

            // Playtime gifts are a popup: opening them on Hub keeps Hub visible and SelectedTab == TAB_PLAY.
            LogAssert.Expect(LogType.Warning, "[MainMenuUI] PlaytimeGiftsPopupUI is missing under the menu canvas!");
            menu.OnGiftsClicked();
            Assert.AreEqual(MainMenuUI.TAB_PLAY, menu.SelectedTab);
            Assert.IsTrue(hubGo.activeSelf);

            WithScene(MainMenuPath, scene =>
            {
                MainMenuUI sceneMenu = FindInScene<MainMenuUI>(scene)[0];
                Assert.IsNotNull(GetPrivate(sceneMenu, "coinsLabel"), "hub coin label");
                Assert.IsNotNull(GetPrivate(sceneMenu, "shardsLabel"), "hub Boss Shard label");

                GameObject dimBackdrop = null;
                foreach (RectTransform rt in FindInScene<RectTransform>(scene)) if (rt.name == "OverlayDimBackdrop") dimBackdrop = rt.gameObject;
                Assert.IsNotNull(dimBackdrop, "OverlayDimBackdrop");
                var dimImg = dimBackdrop.GetComponent<Image>();
                Assert.IsNotNull(dimImg);
                Assert.GreaterOrEqual(dimImg.color.a, 0.7f);
            });
        }

        [Test]
        public void PlayScreen_Landscape_UsesLeftNavColumn_TopRightCurrency_BottomRightHeroCard()
        {
            WithScene(MainMenuPath, scene =>
            {
                MainMenuUI menu = FindInScene<MainMenuUI>(scene)[0];
                Transform hub = menu.transform.Find("SafeAreaRoot/HubRoot");
                RectPreset Land(string child) => hub.Find(child).GetComponent<ResponsiveRect>().GetPreset(LayoutMode.Landscape);

                RectPreset logo = Land("LogoBlock");
                RectPreset play = Land("PlayButton");
                RectPreset upg = Land("ConstellationButton");
                RectPreset icons = Land("IconRow");
                RectPreset currency = Land("CurrencyPill");
                RectPreset hero = Land("HeroCard");
                Assert.IsTrue(logo.captured && play.captured && upg.captured && icons.captured && currency.captured && hero.captured);

                Assert.LessOrEqual(play.anchorMax.x, 0.5f, "PLAY in left column");
                Assert.LessOrEqual(upg.anchorMax.x, 0.5f, "Constellation in left column");
                Assert.AreEqual(play.sizeDelta.x, upg.sizeDelta.x, 0.01f, "Constellation as wide as PLAY");
                Assert.LessOrEqual(icons.anchorMax.x, 0.5f, "IconRow in bottom-left");
                // 22.7c: the retention icons are a second row right above the nav icons, on the same column edge.
                RectPreset retention = Land("RetentionRow");
                Assert.IsTrue(retention.captured);
                Assert.AreEqual(icons.anchorMin, retention.anchorMin, "Both rows hang from the bottom-left corner");
                Assert.AreEqual(icons.anchoredPosition.x, retention.anchoredPosition.x, 0.01f, "Same column edge");
                Assert.AreEqual(icons.anchoredPosition.y + icons.sizeDelta.y, retention.anchoredPosition.y, 32f, "Right above the nav row");
                Assert.Greater(retention.anchoredPosition.y, icons.anchoredPosition.y + icons.sizeDelta.y - 0.01f, "Not overlapping the nav row");
                Assert.GreaterOrEqual(currency.anchorMin.x, 0.5f, "CurrencyPill in top-right");
                Assert.GreaterOrEqual(hero.anchorMin.x, 0.5f, "HeroCard in bottom-right");
            });
        }

        // ───────────────────────── 13.3 HUD ─────────────────────────

        [Test]
        public void HudVisibility_HidesHudInPausedLevelUpAndGameOver()
        {
            Assert.IsTrue(HudVisibilityController.ShouldShowHud(GameState.Playing));
            Assert.IsFalse(HudVisibilityController.ShouldShowHud(GameState.Paused));
            Assert.IsFalse(HudVisibilityController.ShouldShowHud(GameState.LevelUp));
            Assert.IsFalse(HudVisibilityController.ShouldShowHud(GameState.GameOver));

            var go = Track(new GameObject("Hud", typeof(RectTransform), typeof(CanvasGroup)));
            var group = go.GetComponent<CanvasGroup>();
            var controller = go.AddComponent<HudVisibilityController>();
            controller.EditorSetup(new[] { group });

            foreach (GameState state in new[] { GameState.Paused, GameState.LevelUp, GameState.GameOver })
            {
                controller.ForceState(state);
                Assert.AreEqual(0f, group.alpha, $"HUD alpha in {state}");
                Assert.IsFalse(group.blocksRaycasts, $"HUD must not catch taps in {state}");
            }
            controller.ForceState(GameState.Playing);
            Assert.AreEqual(1f, group.alpha);
            Assert.IsTrue(group.blocksRaycasts);

            WithScene(GameplayPath, scene =>
            {
                HudVisibilityController sceneController = FindInScene<HudVisibilityController>(scene)[0];
                var groups = (CanvasGroup[])GetPrivate(sceneController, "groups");
                var names = new List<string>();
                foreach (CanvasGroup g in groups) names.Add(g.name);
                CollectionAssert.Contains(names, "SafeAreaHUD", "bars, slots, combo, compass, ultimate");
                CollectionAssert.Contains(names, "JoystickBg", "joystick");

                // Toasts / dev menu live outside the faded HUD.
                Transform hud = groups[0].transform;
                Assert.IsNull(hud.Find("AchievementPopup"), "achievement toast must not fade with the HUD");
            });
        }

        [Test]
        public void AbilityHudUI_HidesLockedSlots_AndCollapsesThemIntoALockChip()
        {
            var stats = new HeroRuntimeStats();
            var bus = new GameEventBus();
            var heroGo = Track(new GameObject("TestHero"));
            var heroAbilities = heroGo.AddComponent<HeroAbilities>();
            heroAbilities.Construct(stats, bus, null, null);

            var passive = Track(ScriptableObject.CreateInstance<StatPassiveAbilityData>());
            passive.id = "IronSkin";
            passive.abilityName = "Iron Skin";
            passive.type = AbilityType.Passive;
            passive.effectType = PassiveEffectType.ArmorFlat;
            passive.baseValue = 20f;
            Assert.IsTrue(heroAbilities.AddAbility(passive));

            var prefabGo = Track(new GameObject("SlotPrefab", typeof(RectTransform), typeof(Image), typeof(AbilityHudSlotUI)));
            var slotPrefab = prefabGo.GetComponent<AbilityHudSlotUI>();
            SetPrivate(slotPrefab, "borderImage", prefabGo.GetComponent<Image>());

            var hudGo = Track(new GameObject("AbilityHud", typeof(RectTransform), typeof(AbilityHudUI)));
            var activeRow = new GameObject("ActiveSlots", typeof(RectTransform));
            activeRow.transform.SetParent(hudGo.transform, false);
            var passiveRow = new GameObject("PassiveSlots", typeof(RectTransform));
            passiveRow.transform.SetParent(hudGo.transform, false);
            var chip = new GameObject("LockedChip", typeof(RectTransform));
            chip.transform.SetParent(passiveRow.transform, false);
            var chipText = new GameObject("Count", typeof(RectTransform), typeof(TextMeshProUGUI));
            chipText.transform.SetParent(chip.transform, false);

            var hud = hudGo.GetComponent<AbilityHudUI>();
            SetPrivate(hud, "activeSlotsContainer", activeRow.transform);
            SetPrivate(hud, "passiveSlotsContainer", passiveRow.transform);
            SetPrivate(hud, "slotPrefab", slotPrefab);
            SetPrivate(hud, "hideLockedSlots", true);
            SetPrivate(hud, "passiveLockedChip", chip);
            SetPrivate(hud, "passiveLockedChipText", chipText.GetComponent<TextMeshProUGUI>());
            hud.Construct(heroAbilities);
            hud.Refresh();

            int unlocked = heroAbilities.UnlockedPassiveSlots;
            Assert.Greater(HeroAbilities.MAX_PASSIVE_SLOTS, unlocked, "test needs locked passive slots");
            for (int i = 0; i < hud.PassiveSlots.Count; i++)
            {
                AbilityHudSlotUI slot = hud.PassiveSlots[i];
                if (slot.IsLocked) Assert.IsFalse(slot.gameObject.activeSelf, $"locked slot {i} must be hidden");
                else Assert.IsTrue(slot.gameObject.activeSelf, $"open slot {i} stays visible");
            }
            Assert.AreSame(passive, hud.PassiveSlots[0].CurrentData);
            Assert.IsTrue(chip.activeSelf, "locked slots collapse into one chip");
            Assert.AreEqual($"+{HeroAbilities.MAX_PASSIVE_SLOTS - unlocked}", chipText.GetComponent<TextMeshProUGUI>().text);
            Assert.AreEqual(chip.transform.parent.childCount - 1, chip.transform.GetSiblingIndex(), "chip sits after the slots");

            WithScene(GameplayPath, scene =>
            {
                AbilityHudUI sceneHud = FindInScene<AbilityHudUI>(scene)[0];
                Assert.IsTrue(sceneHud.HidesLockedSlots, "Gameplay HUD must hide locked slots");
            });
        }

        [Test]
        public void HudSlot_OverdriveTiers_ColorTheFrame()
        {
            UiTheme theme = LoadTheme();
            var go = Track(new GameObject("Slot", typeof(RectTransform), typeof(AbilityHudSlotUI)));
            var border = new GameObject("Border", typeof(RectTransform), typeof(Image));
            border.transform.SetParent(go.transform, false);
            var slot = go.GetComponent<AbilityHudSlotUI>();
            SetPrivate(slot, "borderImage", border.GetComponent<Image>());

            var data = Track(ScriptableObject.CreateInstance<OrbitalCompanionAbilityData>());
            data.type = AbilityType.Active;
            data.rarity = CardRarity.Rare;

            slot.SetAbility(data, 3);
            Assert.AreEqual(theme.rarityRare, border.GetComponent<Image>().color, "below Lv 10 the frame shows rarity");
            slot.SetAbility(data, 10);
            Assert.AreEqual(1, slot.OverdriveTier);
            Assert.AreEqual(theme.overdriveTier1, border.GetComponent<Image>().color, "Lv 10 — golden frame");
            slot.SetAbility(data, 20);
            Assert.AreEqual(2, slot.OverdriveTier);
            Assert.AreEqual(theme.overdriveTier2, border.GetComponent<Image>().color);
            slot.SetAbility(data, 35);
            Assert.AreEqual(3, slot.OverdriveTier);
        }

        // ───────────────────────── 13.4 Modals ─────────────────────────

        [Test]
        public void LevelUp_StacksCardsInPortrait_AndRowsThemInLandscape()
        {
            WithScene(GameplayPath, scene =>
            {
                CardSelectionUI selection = FindInScene<CardSelectionUI>(scene)[0];
                var cards = (CardUI[])GetPrivate(selection, "cardSlots");
                Assert.AreEqual(3, cards.Length, "3 free cards");
                Transform container = cards[0].transform.parent;
                Assert.AreSame(container, cards[2].transform.parent, "all 3 cards live in the same stack");

                var stack = container.GetComponent<AdaptiveLayoutGroup>();
                Assert.IsNotNull(stack, "cards container uses AdaptiveLayoutGroup");
                var presets = container.GetComponent<ResponsiveRect>();
                Assert.IsNotNull(presets);
                Assert.IsTrue(presets.HasPreset(LayoutMode.Portrait) && presets.HasPreset(LayoutMode.Landscape));

                try
                {
                    stack.ApplyLayoutMode(LayoutMode.Portrait);
                    presets.ApplyLayoutMode(LayoutMode.Portrait);
                    Assert.IsTrue(stack.IsVertical, "portrait: vertical stack");
                    Vector2 portraitSize = ((RectTransform)container).sizeDelta;
                    Assert.Greater(portraitSize.y, portraitSize.x * 0.6f, "portrait stack is tall");

                    stack.ApplyLayoutMode(LayoutMode.Landscape);
                    presets.ApplyLayoutMode(LayoutMode.Landscape);
                    Assert.IsFalse(stack.IsVertical, "landscape: row of cards");
                    Vector2 landscapeSize = ((RectTransform)container).sizeDelta;
                    Assert.Greater(landscapeSize.x, landscapeSize.y * 2f, "landscape row is wide");

                    var titlePresets = cards[0].transform.Find("Title").GetComponent<ResponsiveRect>();
                    Assert.IsNotNull(titlePresets, "card children carry two layouts");
                }
                finally
                {
                    stack.ApplyLayoutMode(LayoutMode.Portrait);
                    presets.ApplyLayoutMode(LayoutMode.Portrait);
                }

                Assert.IsNotNull(GetPrivate(selection, "titleText"), "LEVEL UP! title");
                Assert.IsNotNull(GetPrivate(cards[0], "frameImage"), "rarity lives in the frame");
                Assert.AreEqual(3, selection.FreeSlotsCount, "all 3 LevelUp cards are free");
                Assert.IsNull(GetPrivate(cards[2], "lockOverlay"), "3rd card is free and has no lock overlay");
                Assert.IsNull(GetPrivate(cards[2], "adBadgeObject"), "3rd card is free and has no ad badge");
            });
        }

        [Test]
        public void CardUI_TintsFrameNotBody_HidesDuplicateBadges_AndTagsCategories()
        {
            UiTheme theme = LoadTheme();
            var go = Track(new GameObject("Card", typeof(RectTransform), typeof(Image), typeof(Button), typeof(CardUI)));
            var card = go.GetComponent<CardUI>();
            var frame = new GameObject("Frame", typeof(RectTransform), typeof(Image));
            frame.transform.SetParent(go.transform, false);
            var badge = new GameObject("Badge", typeof(RectTransform), typeof(Image));
            badge.transform.SetParent(go.transform, false);
            var badgeText = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            badgeText.transform.SetParent(badge.transform, false);
            var tag = new GameObject("Tag", typeof(RectTransform), typeof(TextMeshProUGUI));
            tag.transform.SetParent(go.transform, false);

            SetPrivate(card, "bgImage", go.GetComponent<Image>());
            SetPrivate(card, "frameImage", frame.GetComponent<Image>());
            SetPrivate(card, "levelBadgeObject", badge);
            SetPrivate(card, "levelBadgeText", badgeText.GetComponent<TextMeshProUGUI>());
            SetPrivate(card, "tagText", tag.GetComponent<TextMeshProUGUI>());

            var data = Track(ScriptableObject.CreateInstance<StatUpgradeCardData>());
            data.cardName = "Max HP";
            data.rarity = CardRarity.Epic;

            card.Setup(data, _ => { }, false, true, "STAT BOOST");
            Assert.AreEqual(theme.rarityEpic, frame.GetComponent<Image>().color, "rarity colour goes to the frame");
            Assert.AreEqual(theme.surfaceRaised, go.GetComponent<Image>().color, "card body stays neutral");
            Assert.IsFalse(badge.activeSelf, "category badge is replaced by the tag");
            Assert.AreEqual("STAT", tag.GetComponent<TextMeshProUGUI>().text);

            card.Setup(data, _ => { }, false, true, "Lv 2 -> Lv 3");
            Assert.IsTrue(badge.activeSelf, "level progress stays visible");
            Assert.AreEqual("Lv 2 → Lv 3", badgeText.GetComponent<TextMeshProUGUI>().text);
        }

        [Test]
        public void GameplayModals_AreWired_ForPauseSummaryBuildAndGameOver()
        {
            WithScene(GameplayPath, scene =>
            {
                PauseMenuUI pause = FindInScene<PauseMenuUI>(scene)[0];
                foreach (string field in new[] { "bossValueText", "bossCaption", "bossChip", "timeValueText", "killsValueText", "coinsValueText", "buildContainer", "buildSlotPrefab", "settingsPopup" })
                {
                    Assert.IsNotNull(GetPrivate(pause, field), $"PauseMenuUI.{field}");
                }
                Assert.IsNull(GetPrivate(pause, "musicSlider"), "Pause no longer duplicates the volume sliders");

                GameOverUI gameOver = FindInScene<GameOverUI>(scene)[0];
                foreach (string field in new[] { "titleText", "runTimeText", "runTimeBadge", "newBestBadge", "coinsLabel", "shardsLabel", "damageBreakdown", "breakdownBody", "killsValueText", "levelValueText", "levelChipIcon", "levelChipCaption" })
                {
                    Assert.IsNotNull(GetPrivate(gameOver, field), $"GameOverUI.{field}");
                }

                foreach (SettingsPopupUI settings in FindInScene<SettingsPopupUI>(scene))
                {
                    Assert.IsNotNull(GetPrivate(settings, "languageRow"), "Settings reserves the language row (Sprint 12.3)");
                }
            });
        }

        [Test]
        public void GameOverPanel_ClearsToySurfaceBottomLedges_AndEnablesRewardPulse()
        {
            WithScene(GameplayPath, scene =>
            {
                GameOverUI gameOver = FindInScene<GameOverUI>(scene)[0];
                Transform panel = gameOver.transform;

                // Run stats panel by the mockup (16.12.2026): a tinted row per stat under a titled tab.
                Transform stats = panel.Find("Content/Layout/Columns/LeftColumn/RunStats");
                Assert.IsNotNull(stats, "RunStats panel");
                Assert.IsNull(panel.Find("Content/Layout/Columns/LeftColumn/StatChips"), "the stat cards are gone");
                Assert.IsNull(panel.Find("Content/Layout/Columns/LeftColumn/Rewards"), "the reward pills are gone");
                Assert.AreEqual("ui.gameover.run_stats", stats.Find("Tab/Title").GetComponent<LocalizedText>().Key);
                Assert.IsNotNull(stats.Find("BandMask").GetComponent<Mask>(), "the stripes stay inside the panel");
                foreach (string rowName in new[] { "KillsRow", "LevelRow", "ComboRow", "CoinsRow", "ShardsRow" })
                {
                    Transform row = stats.Find("Body/Content/" + rowName);
                    Assert.IsNotNull(row, rowName);
                    Assert.IsNotNull(row.Find("Caption").GetComponent<LocalizedText>(), $"{rowName} caption is localized");
                }
                Assert.AreSame(stats.Find("Body/Content/KillsRow/Value").GetComponent<TMP_Text>(), GetPrivate(gameOver, "killsValueText"));
                Assert.AreSame(stats.Find("Body/Content/ComboRow").gameObject, GetPrivate(gameOver, "comboChip"));
                Assert.AreSame(stats.Find("Body/Content/ShardsRow").gameObject, GetPrivate(gameOver, "shardsChip"));

                // Run time badge by the mockup (16.12.2026): the time pill and the gold NEW BEST pill beside it.
                Transform badge = panel.Find("Content/Layout/TimeBadge");
                Assert.IsNotNull(badge, "TimeBadge");
                Assert.IsNotNull(badge.Find("TimePill/RunTimeText"), "the run time sits on the time pill");
                Transform bestPill = badge.Find("BestPill");
                Assert.IsNotNull(bestPill, "NEW BEST pill");
                Assert.AreSame(bestPill.gameObject, GetPrivate(gameOver, "newBestBadge"));
                Assert.IsNotNull(bestPill.GetComponent<ShineSweepUI>(), "the NEW BEST pill shines");
                Assert.IsNotNull(bestPill.Find("ShineMask").GetComponent<Mask>(), "the streak stays inside the pill");
                Assert.AreEqual("ui.gameover.new_best", bestPill.Find("Text").GetComponent<LocalizedText>().Key);
                Assert.IsNull(panel.Find("Content/Layout/BestRow"), "NEW BEST has no row of its own");

                foreach (string rowName in new[] { "CoinsRow", "ShardsRow" })
                {
                    var cl = stats.Find("Body/Content/" + rowName).GetComponent<CurrencyLabel>();
                    Assert.IsNotNull(cl, rowName);
                    Assert.AreSame(cl, GetPrivate(gameOver, rowName == "CoinsRow" ? "coinsLabel" : "shardsLabel"));
                    Assert.IsTrue((bool)GetPrivate(cl, "pulseWhileCounting"), $"{rowName} pulses while counting up");
                }

                // Damage breakdown by the mockup (16.12.2026): halftone sides, a rim tinted corner to corner, a scrolling body.
                Transform breakdown = panel.Find("Content/Layout/Columns/RightColumn/DamageBreakdownSection");
                Assert.IsNotNull(breakdown, "DamageBreakdownSection");
                Assert.AreEqual(Image.Type.Tiled, breakdown.Find("Halftone").GetComponent<Image>().type, "halftone repeats down the panel");
                var rimGradient = breakdown.Find("Rim").GetComponent<UiCornerGradient>();
                Assert.IsNotNull(rimGradient, "the rim runs corner to corner");
                Assert.AreEqual(UiColor.BreakdownRimLight, rimGradient.TopLeft);
                Assert.AreEqual(UiColor.BreakdownRimDark, rimGradient.TopRight);
                Assert.AreEqual("ui.gameover.breakdown_header", breakdown.Find("Header/Title").GetComponent<LocalizedText>().Key);
                Assert.AreSame(breakdown.Find("Header/Reactions").GetComponent<TMP_Text>(),
                    GetPrivate(breakdown.GetComponent<DamageBreakdownList>(), "summaryText"), "the reactions count sits in the header");
                Assert.AreSame(breakdown.GetComponent<DamageBreakdownList>(), GetPrivate(gameOver, "damageBreakdown"));
                Assert.AreSame(breakdown.Find("Body").GetComponent<AdaptiveScrollHeight>(), GetPrivate(gameOver, "breakdownBody"));
                Assert.AreSame(breakdown.Find("Body/Content"), (Transform)GetPrivate(breakdown.GetComponent<DamageBreakdownList>(), "container"));

                // Achievements unlocked this run are the panel's last section, not a card of their own.
                Assert.IsNull(panel.Find("Content/Layout/Columns/LeftColumn/RunAchievementsSection"), "no separate achievements card");
                var body = stats.Find("Body").GetComponent<AdaptiveScrollHeight>();
                Assert.IsNotNull(body, "rows and achievements scroll as one block");
                Assert.AreSame(body, GetPrivate(gameOver, "runStatsBody"));
                Assert.IsNotNull(stats.Find("Body").GetComponent<ScrollRect>().verticalScrollbar, "the body has a scroll bar");
                Transform achievements = stats.Find("Body/Content/Achievements");
                Assert.IsNotNull(achievements, "achievements section in the RUN STATS panel");
                Assert.AreSame(achievements.GetComponent<RunAchievementsList>(), GetPrivate(gameOver, "runAchievements"));
                Assert.AreEqual("ui.gameover.achievements_header", achievements.Find("Header/Title").GetComponent<LocalizedText>().Key);
                Assert.IsFalse(achievements.gameObject.activeSelf, "hidden until the run unlocks one");
                foreach (string flat in new[] { "Tab/Title", "Body/Content/KillsRow/Value", "Body/Content/CoinsRow/Value" })
                {
                    Assert.IsTrue((bool)GetPrivate(stats.Find(flat).GetComponent<ThemedText>(), "useHeavyFlat"), $"{flat} is flat, without a shadow");
                }

                foreach (string relPath in new[]
                {
                    "Content/Layout/AdButtons/ReviveButton/Text",
                    "Content/Layout/AdButtons/DoubleCoinsButton/Text",
                    "Content/Layout/NavButtons/MenuButton/Text"
                })
                {
                    // Gradient look (author's mockup 16.12.2026): a flat face, no lip to clear — the label is centred.
                    var rt = panel.Find(relPath) as RectTransform;
                    Assert.IsNotNull(rt, relPath);
                    Assert.IsTrue(rt.parent.GetComponent<GradientButtonSkin>().IsApplied, $"{relPath}: gradient look");
                    Assert.AreEqual(rt.offsetMin.y, -rt.offsetMax.y, 0.01f, $"{relPath} is centred");
                }

                // RESTART in the gradient look by the mockup (16.12.2026): flat face, rim and glow, the label in the middle.
                Transform restart = panel.Find("Content/Layout/NavButtons/RestartButton");
                var skin = restart.GetComponent<GradientButtonSkin>();
                Assert.IsNotNull(skin, "RESTART has the gradient look");
                Assert.IsTrue(skin.IsApplied);
                Assert.AreSame(UiTheme.Current.gradientButtonFaceSprite, restart.GetComponent<Image>().sprite, "flat face, not the toy kit_button");
                GradientButtonColors gold = UiTheme.Current.GetGradientButton(ButtonStyle.Primary);
                Assert.AreEqual(gold.faceTop, skin.FaceTint.Top);
                Assert.AreEqual(gold.faceBottom, skin.FaceTint.Bottom);
                Assert.AreSame(restart.GetChild(0).GetComponent<Image>(), skin.Glow, "the glow lies under the rim and the label");
                Assert.AreSame(restart.GetChild(1).GetComponent<Image>(), skin.Rim);
                var restartContent = (RectTransform)restart.Find("Content");
                Assert.AreEqual(restartContent.offsetMin.y, -restartContent.offsetMax.y, 0.01f, "no lip to clear: the label is centred");
                Assert.AreSame(UiTheme.Current.restartIconSprite, restartContent.Find("Icon").GetComponent<Image>().sprite, "smooth arrow, not the pixel icon");
            });
        }

        // ───────────────────────── 13.6 Zero-GC ─────────────────────────

        [Test]
        public void XpBar_SplitLabel_IsDarkOverTheFill_AndLightOverTheEmptyPart()
        {
            var barGo = Track(new GameObject("Xp", typeof(RectTransform)));
            ((RectTransform)barGo.transform).sizeDelta = new Vector2(208f, 38f);
            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fill.transform.SetParent(barGo.transform, false);
            var normalMask = new GameObject("LabelMask", typeof(RectTransform), typeof(RectMask2D));
            normalMask.transform.SetParent(barGo.transform, false);
            var label = new GameObject("Level", typeof(RectTransform), typeof(TextMeshProUGUI));
            label.transform.SetParent(normalMask.transform, false);
            var inverseMask = new GameObject("InvertedMask", typeof(RectTransform), typeof(RectMask2D));
            inverseMask.transform.SetParent(barGo.transform, false);
            var inverted = new GameObject("LevelInverted", typeof(RectTransform), typeof(TextMeshProUGUI));
            inverted.transform.SetParent(inverseMask.transform, false);

            var bar = barGo.AddComponent<ProgressBarUI>();
            bar.EditorSetup(fill.GetComponent<Image>(), null, label.GetComponent<TextMeshProUGUI>(), ProgressLabelFormat.None, UiColor.XpFill);
            bar.EditorSetupSplitLabel((RectTransform)barGo.transform, normalMask.GetComponent<RectMask2D>(),
                inverted.GetComponent<TextMeshProUGUI>(), inverseMask.GetComponent<RectMask2D>(), 4f);

            bar.SetNormalized(0.5f, instant: true);
            // Fill edge = inset + 0.5 * (208 - 2 * 4) = 104 px from the left.
            Assert.AreEqual(104f, inverseMask.GetComponent<RectMask2D>().padding.z, 0.01f, "dark copy clipped at the fill edge");
            Assert.AreEqual(104f, normalMask.GetComponent<RectMask2D>().padding.x, 0.01f, "light copy starts at the fill edge");

            bar.SetNormalized(0f, instant: true);
            Assert.AreEqual(204f, inverseMask.GetComponent<RectMask2D>().padding.z, 0.01f, "empty bar: no dark text");

            var chars = "LV 7".ToCharArray();
            bar.SetLabel(chars, chars.Length);
            Assert.AreEqual("LV 7", label.GetComponent<TextMeshProUGUI>().text);
            Assert.AreEqual("LV 7", inverted.GetComponent<TextMeshProUGUI>().text, "both copies show the same text");
            Assert.AreEqual(LoadTheme().background, inverted.GetComponent<TextMeshProUGUI>().color, "inverted copy is dark");
        }

        [Test]
        public void HudUpdates_HpXpCoins_AreZeroGc()
        {
            var barGo = Track(new GameObject("Bar", typeof(RectTransform)));
            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fill.transform.SetParent(barGo.transform, false);
            var ghost = new GameObject("Ghost", typeof(RectTransform), typeof(Image));
            ghost.transform.SetParent(barGo.transform, false);
            var label = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            label.transform.SetParent(barGo.transform, false);
            var bar = barGo.AddComponent<ProgressBarUI>();
            bar.EditorSetup(fill.GetComponent<Image>(), ghost.GetComponent<Image>(), label.GetComponent<TextMeshProUGUI>(), ProgressLabelFormat.Ratio, UiColor.HpFill);

            var coinGo = Track(new GameObject("Coins", typeof(RectTransform)));
            var coinText = new GameObject("Amount", typeof(RectTransform), typeof(TextMeshProUGUI));
            coinText.transform.SetParent(coinGo.transform, false);
            var coins = coinGo.AddComponent<CurrencyLabel>();
            coins.EditorSetup(CurrencyType.Coins, coinText.GetComponent<TextMeshProUGUI>(), null);

            var buffer = new char[32];

            // Warm-up (TMP grows its internal buffers once).
            for (int i = 0; i < 5; i++)
            {
                bar.SetValue(200 - i, 200);
                coins.SetValue(1000 + i, animate: false);
                UiFormat.WriteGrouped(buffer, 0, 14702 + i);
            }

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            var barText = label.GetComponent<TextMeshProUGUI>();
            var amountText = coinText.GetComponent<TextMeshProUGUI>();
            string lastBar = barText.text, lastAmount = amountText.text;
            int allocated = 0, textChanges = 0;
            for (int i = 0; i < 200; i++)
            {
                GcAllocs.Begin();
                bar.SetValue(180 - (i % 90), 200);
                coins.SetValue(2000 + i * 7, animate: false);
                UiFormat.WriteGrouped(buffer, 0, 10000 + i);
                UiFormat.WriteClock(buffer, 0, i);
                allocated += GcAllocs.End(); // read before anything else: the text reads below allocate in the editor

                if (barText.text != lastBar) { textChanges++; lastBar = barText.text; }
                if (amountText.text != lastAmount) { textChanges++; lastAmount = amountText.text; }
            }

            // Only TMP's editor-only inspector copy of each new text; players allocate nothing here.
            int expected = textChanges * GcAllocs.EditorAllocationsPerTextSet;
            Assert.AreEqual(expected, allocated, $"HP / XP / coin HUD updates must not allocate (allocated {allocated} times, {expected} of them TMP's editor copy of {textChanges} new texts)");
            Assert.AreEqual(161f / 200f, bar.Normalized, 1e-4f, "last SetValue(161, 200) drives the fill");
        }

        // ───────────────────────── Formatting helpers ─────────────────────────

        [Test]
        public void Formatting_GroupsThousands_ClocksDeltasAndWeapons()
        {
            var buffer = new char[32];
            int len = UiFormat.WriteGrouped(buffer, 0, 14702);
            Assert.AreEqual("14 702", new string(buffer, 0, len));
            Assert.AreEqual("1 000 000", UiFormat.Grouped(1000000));
            Assert.AreEqual("0", UiFormat.Grouped(0));
            len = UiFormat.WriteClock(buffer, 0, 221);
            Assert.AreEqual("03:41", new string(buffer, 0, len));


            Assert.AreEqual("0:42", PlaytimeGiftsPopupUI.FormatClock(42));
            Assert.AreEqual("12:05", PlaytimeGiftsPopupUI.FormatClock(725));
            Assert.AreEqual("1:02:05", PlaytimeGiftsPopupUI.FormatClock(3725));

            HeroSelectionUI.SplitPassiveDescription("+100% Max HP\n<b>Weapon:</b> Steady Bolt (10 dmg, 2/s, 8m range)", out string passive, out string weapon);
            Assert.AreEqual("+100% Max HP", passive);
            HeroSelectionUI.SplitWeapon(weapon, out string weaponName, out string details);
            Assert.AreEqual("Steady Bolt", weaponName);
            Assert.AreEqual("10 dmg, 2/s, 8m range", details);
        }

        [Test]
        public void Achievements_SortClosestToCompletionFirst_CompletedLast()
        {
            AchievementData Make(string id, int target)
            {
                var a = Track(ScriptableObject.CreateInstance<AchievementData>());
                a.id = id;
                a.targetValue = target;
                return a;
            }

            var done = Make("done", 5);
            var almost = Make("almost", 10);
            var started = Make("started", 10);
            var fresh = Make("fresh", 10);
            var data = new SaveData();
            data.completedAchievements.Add("done");
            data.achievementProgress["almost"] = 9;
            data.achievementProgress["started"] = 2;

            var list = new List<AchievementData> { done, fresh, started, almost };
            AchievementScreenUI.SortByCompletion(list, data);

            CollectionAssert.AreEqual(new[] { almost, started, fresh, done }, list);
        }

        [Test]
        public void UiTween_RunsOnUnscaledTime_AndSnapsOutsidePlayMode()
        {
            var go = Track(new GameObject("Tweened", typeof(RectTransform), typeof(CanvasGroup)));
            var group = go.GetComponent<CanvasGroup>();
            UiTween.Fade(group, 0f, 0.5f, 0.2f);
            Assert.AreEqual(0.5f, group.alpha, 1e-4f, "edit mode: tweens snap to their end value");
            UiTween.Scale(go.transform, Vector3.zero, Vector3.one * 2f, 0.3f);
            Assert.AreEqual(Vector3.one * 2f, go.transform.localScale);

            Assert.AreEqual(1f, UiTween.Evaluate(UiEase.OutBack, 1f), 1e-4f);
            Assert.AreEqual(0f, UiTween.Evaluate(UiEase.OutCubic, 0f), 1e-4f);
            Assert.Greater(UiTween.Evaluate(UiEase.OutBack, 0.7f), 1f, "OutBack overshoots");
        }

        [Test]
        public void UiTween_CountPulseScale_StartsAndEndsAtOne_AndPulsesUpward()
        {
            Assert.AreEqual(1f, UiTween.EvaluateCountPulseScale(0f, 0.16f, 3f), 1e-4f);
            Assert.AreEqual(1f, UiTween.EvaluateCountPulseScale(1f, 0.16f, 3f), 1e-4f);
            Assert.AreEqual(1.16f, UiTween.EvaluateCountPulseScale(0.5f, 0.16f, 3f), 1e-3f);
            Assert.AreEqual(1f, UiTween.EvaluateCountPulseScale(0.5f, 0f, 3f), 1e-4f);

            for (int i = 0; i <= 20; i++)
            {
                float s = UiTween.EvaluateCountPulseScale(i / 20f, 0.15f, 3f);
                Assert.GreaterOrEqual(s, 1f - 1e-5f, $"pulse never shrinks below 1 at step {i}");
            }
        }

        [Test]
        public void GameOverUI_CountUp_CountsFromZero_PulsesAndLandsAtTarget_ZeroGc()
        {
            var root = Track(new GameObject("GameOverRoot", typeof(RectTransform), typeof(GameOverUI)));
            var ui = root.GetComponent<GameOverUI>();
            var title = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            var wave = new GameObject("RunTime", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            var kills = new GameObject("Kills", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            var time = new GameObject("Level", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            var combo = new GameObject("Combo", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            foreach (var t in new[] { title, wave, kills, time, combo }) t.transform.SetParent(root.transform, false);

            SetPrivate(ui, "panel", root);
            SetPrivate(ui, "titleText", title);
            SetPrivate(ui, "runTimeText", wave);
            SetPrivate(ui, "killsValueText", kills);
            SetPrivate(ui, "levelValueText", time);
            SetPrivate(ui, "comboValueText", combo);

            var stats = new RunStatistics();
            for (int i = 0; i < 1234; i++) stats.AddKill();
            stats.Clock.Tick(125f, GameState.Playing);
            stats.UpdateBestCombo(18);
            SetPrivate(ui, "runStatistics", stats);

            // EditMode Show() snaps immediately to final values.
            ui.Show(500);
            Assert.IsFalse(ui.IsCounting, "EditMode Show snaps without leaving active counters");
            Assert.AreEqual("1\u00A0234", kills.text);
            Assert.AreEqual(Loc.Format("ui.gameover.time_upper", "02:05"), wave.text, "22.1f: the run time under the title");

            Assert.AreEqual("1", time.text, "22.1f: the middle tile shows the hero's level (1 without the hero)");
            Assert.AreEqual("x18", combo.text);
            Assert.AreEqual(Vector3.one, kills.transform.localScale);

            // Variant B: the run time stays in the tile, the line under the title hides.
            SetPrivate(ui, "runTimeInTile", true);
            ui.Show(500);
            Assert.IsFalse(wave.gameObject.activeSelf);
            Assert.AreEqual("02:05", time.text);
            SetPrivate(ui, "runTimeInTile", false);
            ui.Show(500);
            Assert.IsTrue(wave.gameObject.activeSelf);

            // Deterministic animated count-up stepping + Zero-GC check.
            MethodInfo startMethod = typeof(GameOverUI).GetMethod("StartCounter", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo tickMethod = typeof(GameOverUI).GetMethod("TickCounters", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(startMethod);
            Assert.IsNotNull(tickMethod);
            Type formatType = typeof(GameOverUI).GetNestedType("StatFormat", BindingFlags.NonPublic);
            var tick = (Action<float>)Delegate.CreateDelegate(typeof(Action<float>), ui, tickMethod);

            // Warm-up TMP char buffers once.
            startMethod.Invoke(ui, new object[] { 0, wave, Enum.ToObject(formatType, 4), 125, 0f, 0.5f, 0.12f, "TIME ", "", true });
            startMethod.Invoke(ui, new object[] { 1, kills, Enum.ToObject(formatType, 0), 1234, 0f, 0.5f, 0.15f, null, null, true });
            startMethod.Invoke(ui, new object[] { 2, time, Enum.ToObject(formatType, 1), 125, 0f, 0.5f, 0.15f, null, null, true });
            startMethod.Invoke(ui, new object[] { 3, combo, Enum.ToObject(formatType, 2), 18, 0f, 0.5f, 0.15f, null, null, true });
            Assert.IsTrue(ui.IsCounting);
            Assert.AreEqual("TIME 00:00", wave.text);
            Assert.AreEqual("0", kills.text);
            Assert.AreEqual("00:00", time.text);
            Assert.AreEqual("x0", combo.text);

            tick(0.01f);
            // Re-start cleanly after TMP warm-up.
            startMethod.Invoke(ui, new object[] { 0, wave, Enum.ToObject(formatType, 4), 125, 0f, 0.5f, 0.12f, "TIME ", "", true });
            startMethod.Invoke(ui, new object[] { 1, kills, Enum.ToObject(formatType, 0), 1234, 0f, 0.5f, 0.15f, null, null, true });
            startMethod.Invoke(ui, new object[] { 2, time, Enum.ToObject(formatType, 1), 125, 0f, 0.5f, 0.15f, null, null, true });
            startMethod.Invoke(ui, new object[] { 3, combo, Enum.ToObject(formatType, 2), 18, 0f, 0.5f, 0.15f, null, null, true });

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            var counters = new TMP_Text[] { wave, kills, time, combo };
            var lastTexts = new string[counters.Length];
            for (int c = 0; c < counters.Length; c++) lastTexts[c] = counters[c].text;
            int allocated = 0, textChanges = 0;
            for (int i = 0; i < 12; i++) // t = 0.24 / 0.50 = 0.48
            {
                GcAllocs.Begin();
                tick(0.02f);
                allocated += GcAllocs.End(); // read before anything else: the text reads below allocate in the editor
                for (int c = 0; c < counters.Length; c++)
                {
                    if (counters[c].text == lastTexts[c]) continue;
                    textChanges++;
                    lastTexts[c] = counters[c].text;
                }
            }

            // Only TMP's editor-only inspector copy of each new text; players allocate nothing here.
            int expected = textChanges * GcAllocs.EditorAllocationsPerTextSet;
            Assert.AreEqual(expected, allocated, $"GameOverUI counter tick must be Zero-GC (allocated {allocated} times, {expected} of them TMP's editor copy of {textChanges} new texts)");
            Assert.IsTrue(ui.IsCounting);
            Assert.AreNotEqual("0", kills.text);
            Assert.AreNotEqual("1\u00A0234", kills.text);
            Assert.Greater(kills.transform.localScale.x, 1.0f, "number pulses upward while counting");

            for (int i = 0; i < 20; i++) tick(0.02f);
            Assert.IsFalse(ui.IsCounting);
            Assert.AreEqual("TIME 02:05", wave.text);
            Assert.AreEqual("1\u00A0234", kills.text);
            Assert.AreEqual("02:05", time.text);
            Assert.AreEqual("x18", combo.text);
            Assert.AreEqual(Vector3.one, kills.transform.localScale);
            Assert.AreEqual(Vector3.one, wave.transform.localScale);
        }
    }
}
