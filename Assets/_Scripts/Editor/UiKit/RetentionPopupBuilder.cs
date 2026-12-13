using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Data.Platform;
using ProjectB.UI;
using static ProjectB.EditorScripts.UiKit.UiBuilder;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// Plan 22.7: builds the retention windows of the hub (<c>MainMenu.unity</c>) under <c>SafeAreaRoot</c> — offline
    /// income and playtime gifts now; wheel and quests next. Only these windows are touched, never the rest of the hub: a
    /// window that already exists is left as it is, so a second run changes nothing. <c>rebuild</c> replaces them (while
    /// their layout is being tuned). <see cref="Sprint21MenuHubTool.RebuildScene"/> calls <see cref="EnsureAll"/> too.
    /// 22.7b also retires the daily bonus: its window goes, and its hub icon becomes the gifts icon.
    /// </summary>
    public static class RetentionPopupBuilder
    {
        public const string OFFLINE_INCOME_POPUP = "OfflineIncomePopup";
        public const string GIFTS_POPUP = "PlaytimeGiftsPopup";
        private const string LEGACY_DAILY_POPUP = "DailyBonusPopup";
        private const string LEGACY_DAILY_BUTTON = "HubRoot/IconRow/DailyBonusButton";

        /// <summary>Window sizes (portrait, landscape): wide enough for two buttons side by side.</summary>
        private static readonly Vector2 OfflineWindowPortrait = new Vector2(920f, 590f);
        private static readonly Vector2 OfflineWindowLandscape = new Vector2(900f, 600f);
        private static readonly Vector2 GiftsWindowPortrait = new Vector2(980f, 1320f);
        private static readonly Vector2 GiftsWindowLandscape = new Vector2(1400f, 900f);
        /// <summary>Gift tiles: two columns in portrait, four in landscape (eight gifts in both).</summary>
        private static readonly GridModeSettings GiftGridPortrait = new GridModeSettings { columns = 2, cellSize = new Vector2(420f, 196f), spacing = new Vector2(20f, 20f) };
        private static readonly GridModeSettings GiftGridLandscape = new GridModeSettings { columns = 4, cellSize = new Vector2(310f, 236f), spacing = new Vector2(20f, 20f) };

        [MenuItem("ProjectB/UI/Ensure Retention Windows (22.7)")]
        public static void EnsureInMainMenu() => Run(rebuild: false);

        [MenuItem("ProjectB/UI/Rebuild Retention Windows (22.7)")]
        public static void RebuildInMainMenu() => Run(rebuild: true);

        private static void Run(bool rebuild)
        {
            Scene scene = EditorSceneManager.OpenScene(Sprint21MenuHubTool.MAIN_MENU_SCENE, OpenSceneMode.Single);
            Transform safe = FindSafeArea(scene);
            if (safe == null)
            {
                Debug.LogError("[RetentionPopupBuilder] Canvas/SafeAreaRoot not found in MainMenu.");
                return;
            }
            int changed = EnsureAll(safe, rebuild);
            if (changed > 0) EditorSceneManager.SaveScene(scene);
            EditorSceneManager.OpenScene(Sprint21MenuHubTool.BOOT_SCENE, OpenSceneMode.Single);
            Debug.Log($"[RetentionPopupBuilder] {changed} window(s) built.");
        }

        public static Transform FindSafeArea(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "Canvas") return root.transform.Find("SafeAreaRoot");
            }
            return null;
        }

        /// <summary>Builds the missing windows (all of them with <paramref name="rebuild"/>); returns how many were built.</summary>
        public static int EnsureAll(Transform safe, bool rebuild = false)
        {
            int built = 0;
            if (RetireDailyBonus(safe)) built++;
            if (EnsureGiftsPopup(safe, rebuild)) built++;
            if (EnsureOfflineIncomePopup(safe, rebuild)) built++;
            PlaceAfter(safe, "HubRoot", GIFTS_POPUP);
            PlaceAfter(safe, GIFTS_POPUP, OFFLINE_INCOME_POPUP);
            return built;
        }

        /// <summary>
        /// 22.7b: the daily bonus window is removed and its hub icon becomes the gifts icon (same place, same picture;
        /// <see cref="Sprint21MenuHubTool"/> builds it under the new name). Returns true when something changed.
        /// </summary>
        private static bool RetireDailyBonus(Transform safe)
        {
            bool changed = false;
            Transform popup = safe.Find(LEGACY_DAILY_POPUP);
            if (popup != null)
            {
                Object.DestroyImmediate(popup.gameObject);
                changed = true;
            }
            Transform button = safe.Find(LEGACY_DAILY_BUTTON);
            if (button != null)
            {
                button.name = Sprint21MenuHubTool.GIFTS_BUTTON;
                var tooltip = button.GetComponent<MenuHoverTooltip>();
                if (tooltip != null)
                {
                    tooltip.Configure("ui.menu.gifts", "Playtime Gifts", new Vector2(0f, 14f));
                    EditorUtility.SetDirty(tooltip);
                }
                changed = true;
            }
            return changed;
        }

        /// <summary>Retention windows sit with the other popups: above the hub, under Settings and the achievement popup.</summary>
        private static void PlaceAfter(Transform safe, string anchorName, string name)
        {
            Transform anchor = safe.Find(anchorName);
            Transform window = safe.Find(name);
            if (anchor == null || window == null) return;
            int anchorIndex = anchor.GetSiblingIndex();
            int windowIndex = window.GetSiblingIndex();
            if (windowIndex == anchorIndex + 1) return;
            // SetSiblingIndex removes the window first: from above the anchor, the anchor's own index is the slot after it.
            window.SetSiblingIndex(windowIndex < anchorIndex ? anchorIndex : anchorIndex + 1);
        }

        // --- Offline income (22.7a) ---

        private static bool EnsureOfflineIncomePopup(Transform safe, bool rebuild)
        {
            Transform existing = safe.Find(OFFLINE_INCOME_POPUP);
            if (existing != null && !rebuild) return false;
            if (existing != null) Object.DestroyImmediate(existing.gameObject);

            Shell shell = BuildShell(safe, OFFLINE_INCOME_POPUP, typeof(OfflineIncomePopupUI),
                "ui.offline.title", "WHILE YOU WERE AWAY", OfflineWindowPortrait, OfflineWindowLandscape);
            Transform window = shell.window;

            TextMeshProUGUI away = Txt(window, "AwayText", "You were away 1 h 25 min", UiTextStyle.Body, UiColor.TextSecondary);
            NoWrap(away);
            LE(away.gameObject, prefH: 52f);

            TextMeshProUGUI amount = Txt(window, "AmountText", "<sprite name=\"coin\"> +240", UiTextStyle.H1, UiColor.Gold,
                TextAlignmentOptions.Center, true, 1.5f);
            NoWrap(amount);
            LE(amount.gameObject, prefH: 132f);

            TextMeshProUGUI rate = Txt(window, "RateText", "<sprite name=\"coin\"> 120 per hour, up to 2 h", UiTextStyle.Body,
                UiColor.TextSecondary, TextAlignmentOptions.Center, true, 0.875f);
            NoWrap(rate);
            LE(rate.gameObject, prefH: 48f);

            LE(Go("Spacer", window), flexH: 1f);

            var row = Go("Buttons", window);
            HL(row, 24f, null, TextAnchor.MiddleCenter, controlW: true, controlH: true, expandW: false, expandH: false);
            LE(row, prefH: Theme.buttonLarge.height);
            ThemedButton claimDouble = ActionButton(row.transform, "ClaimDoubleButton", "ui.common.claim_double",
                "<sprite name=\"ad\"> CLAIM ×2", ButtonStyle.Ad, 380f);
            ThemedButton claim = ActionButton(row.transform, "ClaimButton", "ui.common.claim", "CLAIM", ButtonStyle.Primary, 380f);

            var ui = shell.root.GetComponent<OfflineIncomePopupUI>();
            WireShell(ui, shell);
            Set(ui, "awayText", away);
            Set(ui, "amountText", amount);
            Set(ui, "rateText", rate);
            Set(ui, "claimButton", claim.GetComponent<Button>());
            Set(ui, "claimDoubleButton", claimDouble.GetComponent<Button>());
            EditorUtility.SetDirty(ui);
            shell.panel.SetActive(false); // the scene keeps the window closed, like the other hub popups
            return true;
        }

        // --- Playtime gifts (22.7b) ---

        private static bool EnsureGiftsPopup(Transform safe, bool rebuild)
        {
            Transform existing = safe.Find(GIFTS_POPUP);
            if (existing != null && !rebuild) return false;
            if (existing != null) Object.DestroyImmediate(existing.gameObject);

            Shell shell = BuildShell(safe, GIFTS_POPUP, typeof(PlaytimeGiftsPopupUI),
                "ui.gifts.title", "PLAYTIME GIFTS", GiftsWindowPortrait, GiftsWindowLandscape);
            Transform window = shell.window;

            TextMeshProUGUI today = Txt(window, "TodayText", "Today in the game: 12:05 · next gift in 2:55", UiTextStyle.Body,
                UiColor.TextSecondary);
            today.enableAutoSizing = true;
            today.fontSizeMin = Theme.minTextSize;
            today.fontSizeMax = Theme.GetFontSize(UiTextStyle.Body);
            LE(today.gameObject, prefH: 96f);

            var grid = Go("Tiles", window);
            LE(grid, flexH: 1f);
            var adaptive = GetOrAdd<AdaptiveGridLayout>(grid);
            adaptive.SetSettings(LayoutMode.Portrait, GiftGridPortrait);
            adaptive.SetSettings(LayoutMode.Landscape, GiftGridLandscape);
            adaptive.Grid.childAlignment = TextAnchor.MiddleCenter;
            adaptive.ApplyLayoutMode(LayoutMode.Portrait);
            EditorUtility.SetDirty(adaptive);

            var tiles = new Object[RetentionConfig.DefaultPlaytimeGifts().Length];
            PlaytimeGiftReward[] samples = RetentionConfig.DefaultPlaytimeGifts();
            for (int i = 0; i < tiles.Length; i++) tiles[i] = BuildGiftTile(grid.transform, i, samples[i]);

            var row = Go("Buttons", window);
            HL(row, 24f, null, TextAnchor.MiddleCenter, controlW: true, controlH: true, expandW: false, expandH: false);
            LE(row, prefH: Theme.buttonLarge.height);
            ThemedButton claim = ActionButton(row.transform, "ClaimButton", "ui.common.claim", "CLAIM", ButtonStyle.Primary, 420f);

            var ui = shell.root.GetComponent<PlaytimeGiftsPopupUI>();
            WireShell(ui, shell);
            SetArray(ui, "tiles", tiles);
            Set(ui, "todayText", today);
            Set(ui, "claimButton", claim.GetComponent<Button>());
            EditorUtility.SetDirty(ui);
            shell.panel.SetActive(false);
            return true;
        }

        /// <summary>
        /// One gift: a card (the button) with the minutes, the reward and a progress bar; a gold frame with "Claim" when
        /// the gift is open, a check mark when it is claimed.
        /// </summary>
        private static PlaytimeGiftTileUI BuildGiftTile(Transform parent, int index, PlaytimeGiftReward sample)
        {
            Image card = Img(parent, $"Gift_{index + 1}", UiSprite.Card, UiColor.SurfaceRaised, 1f, raycast: true);
            var button = card.gameObject.AddComponent<Button>();
            button.targetGraphic = card;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = Theme.GetInteractionColors(button.colors);
            var tile = card.gameObject.AddComponent<PlaytimeGiftTileUI>();

            var content = Go("Content", card.transform, typeof(CanvasGroup));
            Stretch(Rt(content));
            var group = content.GetComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            VL(content, 4f, Pad(16, 16, 18, 22), TextAnchor.UpperCenter, true, true, true, false);

            TextMeshProUGUI time = Txt(content.transform, "TimeText", $"{sample.minutes:0} min", UiTextStyle.H2, UiColor.TextPrimary);
            NoWrap(time);
            LE(time.gameObject, prefH: 56f);

            TextMeshProUGUI reward = Txt(content.transform, "RewardText", "<sprite name=\"coin\"> 60", UiTextStyle.Body, UiColor.Gold);
            reward.enableAutoSizing = true;
            reward.fontSizeMin = Theme.minTextSize;
            reward.fontSizeMax = Theme.GetFontSize(UiTextStyle.Body);
            LE(reward.gameObject, prefH: 84f, flexH: 1f);

            var footer = Go("Footer", content.transform);
            LE(footer, prefH: 40f);

            // Progress toward the gift: a bar frame with a fill whose right anchor is the progress.
            Image bar = Img(footer.transform, "Progress", UiSprite.BarFrame, UiColor.SurfaceSunken);
            Place(Rt(bar), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(220f, 24f));
            Image fill = Img(bar.transform, "Fill", UiSprite.BarFill, UiColor.Gold);
            RectTransform fillRt = Rt(fill);
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = new Vector2(0.4f, 1f);
            fillRt.offsetMin = new Vector2(4f, 4f);
            fillRt.offsetMax = new Vector2(-4f, -4f);

            // Claimed: a check mark in place of the bar.
            Image check = Icon(footer.transform, "Claimed", Theme.iconCheck, 44f);
            check.gameObject.AddComponent<ThemedGraphic>().Configure(UiColor.Success);
            Place(Rt(check), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(44f, 44f));
            check.gameObject.SetActive(false);

            // Open: a gold frame around the card and "Claim" in place of the bar.
            var ready = Go("Ready", card.transform);
            Stretch(Rt(ready));
            Image frame = Img(ready.transform, "Frame", UiSprite.Outline, UiColor.Gold);
            Stretch(Rt(frame));
            TextMeshProUGUI readyLabel = Txt(ready.transform, "Label", "CLAIM", UiTextStyle.Button, UiColor.Gold);
            NoWrap(readyLabel);
            Place(Rt(readyLabel), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(260f, 44f));
            readyLabel.gameObject.AddComponent<LocalizedText>().EditorSetup("ui.common.claim");
            ready.SetActive(false);

            Set(tile, "button", button);
            Set(tile, "timeText", time);
            Set(tile, "rewardText", reward);
            Set(tile, "progressRoot", bar.gameObject);
            Set(tile, "progressFill", fillRt);
            Set(tile, "readyMark", ready);
            Set(tile, "claimedMark", check.gameObject);
            Set(tile, "contentGroup", group);
            EditorUtility.SetDirty(tile);
            return tile;
        }

        // --- Shared window shell ---

        private struct Shell
        {
            public GameObject root;
            public GameObject panel;
            public Button dim;
            public Button close;
            public Transform window;
        }

        /// <summary>
        /// Root (the window script) → PopupPanel (fade) → Dim (closes on click) + Window (panel surface, vertical layout:
        /// title first) with the close button in its top-right corner — the same shell as the other hub popups.
        /// </summary>
        private static Shell BuildShell(Transform safe, string name, System.Type script, string titleKey, string titleFallback,
            Vector2 portraitSize, Vector2 landscapeSize)
        {
            var root = Go(name, safe, script);
            Stretch(Rt(root));

            var panel = Go("PopupPanel", root.transform);
            Stretch(Rt(panel));
            Transition(panel, Vector2.zero, pop: true);

            Image dimImage = Img(panel.transform, "Dim", UiSprite.Solid, UiColor.Overlay, 1f, raycast: true);
            Stretch(Rt(dimImage));
            var dim = dimImage.gameObject.AddComponent<Button>();
            dim.transition = Selectable.Transition.None;
            var nav = dim.navigation;
            nav.mode = Navigation.Mode.None;
            dim.navigation = nav;

            Image windowImage = Img(panel.transform, "Window", UiSprite.Panel, UiColor.Surface, 1f, raycast: true);
            Transform window = windowImage.transform;
            Presets(Rt(window), Centered(portraitSize), Centered(landscapeSize));
            VL(window.gameObject, 12f, Pad(48, 48, 36, 44), TextAnchor.UpperCenter, true, true, true, false);

            TextMeshProUGUI title = Txt(window, "Title", titleFallback, UiTextStyle.H1, UiColor.TextPrimary);
            NoWrap(title);
            title.margin = new Vector4(96f, 0f, 96f, 0f);
            title.enableAutoSizing = true;
            title.fontSizeMin = Theme.minTextSize;
            title.fontSizeMax = Theme.h1Size;
            title.gameObject.AddComponent<LocalizedText>().EditorSetup(titleKey);
            LE(title.gameObject, prefH: 84f);

            ThemedButton close = Btn(window, "CloseButton", null, ButtonStyle.Icon, Theme.iconClose, 48f);
            LE(close.gameObject, ignore: true);
            Place(Rt(close), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -24f), new Vector2(96f, 96f));

            return new Shell
            {
                root = root,
                panel = panel,
                dim = dim,
                close = close.GetComponent<Button>(),
                window = window
            };
        }

        private static void WireShell(MenuPopupUI ui, Shell shell)
        {
            Set(ui, "popupPanel", shell.panel);
            Set(ui, "closeButton", shell.close);
            Set(ui, "backgroundButton", shell.dim);
        }

        private static ThemedButton ActionButton(Transform parent, string name, string key, string fallback, ButtonStyle style, float width)
        {
            ThemedButton button = Btn(parent, name, fallback, style, sound: ButtonSound.None);
            LE(button.gameObject, prefH: Theme.buttonLarge.height, prefW: width);
            button.SetSize(UiButtonSize.Large);
            Transform label = button.transform.Find("Text");
            if (label != null) label.gameObject.AddComponent<LocalizedText>().EditorSetup(key);
            return button;
        }

        private static void NoWrap(TMP_Text text)
        {
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
        }

        private static RectPreset Centered(Vector2 size) => new RectPreset
        {
            captured = true,
            anchorMin = new Vector2(0.5f, 0.5f),
            anchorMax = new Vector2(0.5f, 0.5f),
            pivot = new Vector2(0.5f, 0.5f),
            anchoredPosition = Vector2.zero,
            sizeDelta = size
        };

        private static void Presets(RectTransform rt, RectPreset portrait, RectPreset landscape)
        {
            var rr = GetOrAdd<ResponsiveRect>(rt.gameObject);
            rr.SetPreset(LayoutMode.Portrait, portrait);
            rr.SetPreset(LayoutMode.Landscape, landscape);
            rr.ApplyLayoutMode(LayoutMode.Portrait);
            EditorUtility.SetDirty(rr);
        }
    }
}
