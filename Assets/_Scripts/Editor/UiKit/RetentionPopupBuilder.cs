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
    /// income, playtime gifts, the lucky wheel and the endless quests — and their icon row on the hub
    /// (<see cref="Sprint21MenuHubTool.EnsureRetentionRow"/>). Only these are touched, never the rest of the hub: a
    /// window that already exists is left as it is, so a second run changes nothing. <c>rebuild</c> replaces them (while
    /// their layout is being tuned). <see cref="Sprint21MenuHubTool.RebuildScene"/> calls <see cref="EnsureAll"/> too.
    /// 22.7b also retires the daily bonus: its window goes, and its hub icon becomes the gifts icon.
    /// </summary>
    public static class RetentionPopupBuilder
    {
        public const string OFFLINE_INCOME_POPUP = "OfflineIncomePopup";
        public const string GIFTS_POPUP = "PlaytimeGiftsPopup";
        public const string WHEEL_POPUP = "LuckyWheelPopup";
        public const string QUESTS_POPUP = "QuestsPopup";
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
        /// <summary>Wheel window: the wheel above the tickets and "Spin" in portrait, beside them in landscape.</summary>
        private static readonly Vector2 WheelWindowPortrait = new Vector2(940f, 1320f);
        private static readonly Vector2 WheelWindowLandscape = new Vector2(1360f, 860f);
        private const float WHEEL_AREA = 620f;
        private const float WHEEL_RIM = 20f;
        /// <summary>Sector labels sit at this share of the wheel radius.</summary>
        private const float WHEEL_LABEL_RADIUS = 0.6f;
        /// <summary>Quests window: three quest rows under the line "Completed: N" (with the wheel: "· quests to the next ticket: M").</summary>
        private static readonly Vector2 QuestsWindowPortrait = new Vector2(940f, 900f);
        private static readonly Vector2 QuestsWindowLandscape = new Vector2(1240f, 900f);
        private const float QUEST_ROW_HEIGHT = 196f;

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

        /// <summary>
        /// Builds the missing windows (all of them with <paramref name="rebuild"/>) and the hub's retention icon row;
        /// returns how many things were built or changed. The offline income window stays last: it opens by itself over the others.
        /// </summary>
        public static int EnsureAll(Transform safe, bool rebuild = false)
        {
            int built = 0;
            if (RetireDailyBonus(safe)) built++;
            if (Sprint21MenuHubTool.EnsureRetentionRow(safe.Find("HubRoot"))) built++;
            if (EnsureGiftsPopup(safe, rebuild)) built++;
            if (EnsureWheelPopup(safe, rebuild)) built++;
            if (EnsureQuestsPopup(safe, rebuild)) built++;
            if (EnsureOfflineIncomePopup(safe, rebuild)) built++;
            PlaceAfter(safe, "HubRoot", GIFTS_POPUP);
            PlaceAfter(safe, GIFTS_POPUP, WHEEL_POPUP);
            PlaceAfter(safe, WHEEL_POPUP, QUESTS_POPUP);
            PlaceAfter(safe, QUESTS_POPUP, OFFLINE_INCOME_POPUP);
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

        // --- Lucky wheel (22.7c) ---

        private static bool EnsureWheelPopup(Transform safe, bool rebuild)
        {
            Transform existing = safe.Find(WHEEL_POPUP);
            if (existing != null && !rebuild) return false;
            if (existing != null) Object.DestroyImmediate(existing.gameObject);

            Shell shell = BuildShell(safe, WHEEL_POPUP, typeof(LuckyWheelPopupUI),
                "ui.wheel.title", "LUCKY WHEEL", WheelWindowPortrait, WheelWindowLandscape);
            Transform window = shell.window;

            var body = Go("Body", window, typeof(AdaptiveLayoutGroup));
            LE(body, flexH: 1f);
            var stack = body.GetComponent<AdaptiveLayoutGroup>();
            stack.childControlWidth = true;
            stack.childControlHeight = true;
            stack.childForceExpandWidth = false;
            stack.childForceExpandHeight = false;
            stack.SetSettings(LayoutMode.Portrait, new StackModeSettings
            {
                axis = LayoutAxis.Vertical, spacing = 28f, childAlignment = TextAnchor.MiddleCenter
            });
            stack.SetSettings(LayoutMode.Landscape, new StackModeSettings
            {
                axis = LayoutAxis.Horizontal, spacing = 56f, childAlignment = TextAnchor.MiddleCenter
            });
            stack.ApplyLayoutMode(LayoutMode.Portrait);
            EditorUtility.SetDirty(stack);

            WheelParts parts = BuildWheel(body.transform);

            var info = Go("Info", body.transform);
            LE(info, prefW: 540f);
            VL(info, 16f, null, TextAnchor.MiddleCenter, controlW: true, controlH: true, expandW: true, expandH: false);

            TextMeshProUGUI tickets = Txt(info.transform, "TicketsText", "<sprite name=\"ticket\"> Tickets: 3", UiTextStyle.H2,
                UiColor.TextPrimary);
            NoWrap(tickets);
            LE(tickets.gameObject, prefH: 64f);

            // Fixed slots: showing the result or the hint never moves the button.
            var resultSlot = Go("ResultSlot", info.transform);
            LE(resultSlot, prefH: 112f);
            TextMeshProUGUI result = Txt(resultSlot.transform, "ResultText", "+120 <sprite name=\"coin\">", UiTextStyle.H1, UiColor.Gold);
            Stretch(Rt(result));
            NoWrap(result);
            result.enableAutoSizing = true;
            result.fontSizeMin = Theme.minTextSize;
            result.fontSizeMax = Theme.h1Size;
            result.gameObject.SetActive(false);

            var row = Go("Buttons", info.transform);
            HL(row, 24f, null, TextAnchor.MiddleCenter, controlW: true, controlH: true, expandW: false, expandH: false);
            LE(row, prefH: Theme.buttonLarge.height);
            ThemedButton spin = ActionButton(row.transform, "SpinButton", "ui.wheel.spin", "SPIN", ButtonStyle.Primary, 420f);

            var hintSlot = Go("HintSlot", info.transform);
            LE(hintSlot, prefH: 84f);
            TextMeshProUGUI hint = Txt(hintSlot.transform, "HintText", "Get tickets from playtime gifts and quests", UiTextStyle.Body,
                UiColor.TextSecondary);
            Stretch(Rt(hint));
            hint.enableAutoSizing = true;
            hint.fontSizeMin = Theme.minTextSize;
            hint.fontSizeMax = Theme.GetFontSize(UiTextStyle.Body);
            hint.gameObject.AddComponent<LocalizedText>().EditorSetup("ui.wheel.hint");

            var ui = shell.root.GetComponent<LuckyWheelPopupUI>();
            WireShell(ui, shell);
            Set(ui, "wheel", parts.wheel);
            SetArray(ui, "sectorSlices", parts.slices);
            SetArray(ui, "sectorDividers", parts.dividers);
            SetArray(ui, "sectorLabels", parts.labels);
            Set(ui, "ticketsText", tickets);
            Set(ui, "resultText", result);
            Set(ui, "hintText", hint);
            Set(ui, "spinButton", spin.GetComponent<Button>());
            Set(ui, "wheelButton", parts.press);
            EditorUtility.SetDirty(ui);
            shell.panel.SetActive(false);
            return true;
        }

        private struct WheelParts
        {
            public RectTransform wheel;
            public Object[] slices;
            public Object[] dividers;
            public Object[] labels;
            public Button press;
        }

        /// <summary>
        /// The wheel: a gold rim, the turning disc (slices, dividers, labels — laid out again from the config when the
        /// window opens), a gold hub, the pointer over the top, and a clear press area that skips a spin.
        /// </summary>
        private static WheelParts BuildWheel(Transform parent)
        {
            var area = Go("WheelArea", parent);
            LE(area, prefW: WHEEL_AREA, prefH: WHEEL_AREA);

            Image rim = Img(area.transform, "Rim", UiSprite.Disc, UiColor.Gold);
            Place(Rt(rim), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(WHEEL_AREA, WHEEL_AREA));

            float size = WHEEL_AREA - 2f * WHEEL_RIM;
            float radius = size * 0.5f;
            var wheelGo = Go("Wheel", area.transform);
            RectTransform wheel = Rt(wheelGo);
            Place(wheel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size));

            WheelSector[] samples = RetentionConfig.DefaultWheelSectors();
            int count = samples.Length;
            float step = 360f / count;
            var slices = new Object[count];
            var dividers = new Object[count];
            var labels = new Object[count];

            var sliceRoot = Go("Slices", wheel);
            Stretch(Rt(sliceRoot));
            for (int i = 0; i < count; i++)
            {
                Image slice = Img(sliceRoot.transform, $"Slice_{i + 1}", UiSprite.Disc, LuckyWheelPopupUI.SectorColor(samples[i]));
                Stretch(Rt(slice));
                slice.type = Image.Type.Filled;
                slice.fillMethod = Image.FillMethod.Radial360;
                slice.fillOrigin = (int)Image.Origin360.Top;
                slice.fillClockwise = true;
                slice.fillAmount = 1f / count;
                Rt(slice).localEulerAngles = new Vector3(0f, 0f, step * 0.5f - i * step);
                slices[i] = slice;
            }

            var dividerRoot = Go("Dividers", wheel);
            Stretch(Rt(dividerRoot));
            for (int i = 0; i < count; i++)
            {
                Image line = Img(dividerRoot.transform, $"Divider_{i + 1}", UiSprite.Solid, UiColor.Background, 0.55f);
                RectTransform lineRt = Rt(line);
                Place(lineRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(6f, radius));
                lineRt.localEulerAngles = new Vector3(0f, 0f, -(i + 0.5f) * step);
                dividers[i] = lineRt;
            }

            const float labelSize = 34f;
            var labelRoot = Go("Labels", wheel);
            Stretch(Rt(labelRoot));
            for (int i = 0; i < count; i++)
            {
                var holder = Go($"Sector_{i + 1}", labelRoot.transform);
                Place(Rt(holder), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                Rt(holder).localEulerAngles = new Vector3(0f, 0f, -i * step);
                TextMeshProUGUI label = Txt(holder.transform, "Label", "<size=140%><sprite name=\"coin\"></size>\n120\n<size=80%>25 %</size>",
                    UiTextStyle.Number, UiColor.White, TextAlignmentOptions.Center, true, labelSize / Theme.numberSize);
                Place(Rt(label), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, radius * WHEEL_LABEL_RADIUS),
                    new Vector2(170f, 168f));
                NoWrap(label);
                label.lineSpacing = -12f;
                // The chance line is 80 % of the label: its floor keeps that line at the minimum size.
                label.enableAutoSizing = true;
                label.fontSizeMin = Theme.minTextSize / 0.8f;
                label.fontSizeMax = labelSize;
                labels[i] = label;
            }

            Image hub = Img(area.transform, "Hub", UiSprite.Disc, UiColor.Gold);
            Place(Rt(hub), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(112f, 112f));
            Image hubCentre = Img(hub.transform, "Centre", UiSprite.Disc, UiColor.SurfaceRaised);
            Place(Rt(hubCentre), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(56f, 56f));

            Image pointer = Icon(area.transform, "Pointer", Theme.iconPointer, 84f);
            pointer.gameObject.AddComponent<ThemedGraphic>().Configure(UiColor.White);
            Place(Rt(pointer), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 30f), new Vector2(84f, 84f));

            // Last child: catches presses over the whole wheel (the labels keep their shadow — they are not inside a button).
            Image pressImage = Img(area.transform, "PressArea", UiSprite.Solid, UiColor.White, 0f, raycast: true, themed: false);
            Stretch(Rt(pressImage));
            var press = pressImage.gameObject.AddComponent<Button>();
            press.targetGraphic = pressImage;
            press.transition = Selectable.Transition.None;
            var nav = press.navigation;
            nav.mode = Navigation.Mode.None;
            press.navigation = nav;

            return new WheelParts { wheel = wheel, slices = slices, dividers = dividers, labels = labels, press = press };
        }

        // --- Endless quests (22.7d) ---

        private static bool EnsureQuestsPopup(Transform safe, bool rebuild)
        {
            Transform existing = safe.Find(QUESTS_POPUP);
            if (existing != null && !rebuild) return false;
            if (existing != null) Object.DestroyImmediate(existing.gameObject);

            Shell shell = BuildShell(safe, QUESTS_POPUP, typeof(QuestsPopupUI),
                "ui.quests.title", "QUESTS", QuestsWindowPortrait, QuestsWindowLandscape);
            Transform window = shell.window;

            TextMeshProUGUI header = Txt(window, "HeaderText", "Completed: 0", UiTextStyle.Body,
                UiColor.TextSecondary);
            header.enableAutoSizing = true;
            header.fontSizeMin = Theme.minTextSize;
            header.fontSizeMax = Theme.GetFontSize(UiTextStyle.Body);
            LE(header.gameObject, prefH: 72f);

            var list = Go("Rows", window);
            LE(list, flexH: 1f);
            VL(list, 20f, Pad(0, 0, 8, 0), TextAnchor.UpperCenter, controlW: true, controlH: true, expandW: true, expandH: false);

            QuestSpec[] samples = QuestCatalog.DefaultSpecs();
            var rows = new Object[RetentionConfig.DefaultActiveQuests];
            for (int i = 0; i < rows.Length; i++) rows[i] = BuildQuestRow(list.transform, i, samples[i % samples.Length]);

            var ui = shell.root.GetComponent<QuestsPopupUI>();
            WireShell(ui, shell);
            SetArray(ui, "rows", rows);
            Set(ui, "headerText", header);
            EditorUtility.SetDirty(ui);
            shell.panel.SetActive(false);
            return true;
        }

        /// <summary>
        /// One quest: a row card with the quest's icon, its title and progress ("120 / 300") over a gold bar, "In one run"
        /// under the title for one-run quests, and the coins it pays on the right. A done quest gets a gold frame and a
        /// "Claim" button under its coins (author 13.12.2026); green (<see cref="ButtonStyle.Success"/>) as in the author's
        /// example, since up to three rows can wait at once and the gold Primary is one per screen.
        /// </summary>
        private static QuestRowUI BuildQuestRow(Transform parent, int index, QuestSpec sample)
        {
            Image card = Img(parent, $"Quest_{index + 1}", UiSprite.Card, UiColor.SurfaceRaised, 1f);
            LE(card.gameObject, prefH: QUEST_ROW_HEIGHT);
            var rowUi = card.gameObject.AddComponent<QuestRowUI>();
            HL(card.gameObject, 24f, Pad(28, 32, 20, 24), TextAnchor.MiddleLeft, controlW: true, controlH: true, expandW: false, expandH: false);

            Image iconFrame = Img(card.transform, "IconFrame", UiSprite.Squircle, UiColor.SurfaceSunken, 1f);
            LE(iconFrame.gameObject, prefW: 112f, prefH: 112f, minW: 112f);
            Image icon = Icon(iconFrame.transform, "Icon", UiKitGenerator.LoadIcon(sample.iconName), 80f);
            Place(Rt(icon), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(80f, 80f));

            // The middle takes all the width left by the icon and the reward column, whatever the title's length:
            // a zero preferred width keeps the row out of the shrink regime, where widths would follow the text.
            var middle = Go("Middle", card.transform);
            LE(middle, prefW: 0f, flexW: 1f);
            VL(middle, 6f, null, TextAnchor.MiddleLeft, controlW: true, controlH: true, expandW: true, expandH: false);

            TextMeshProUGUI title = Txt(middle.transform, "TitleText", sample.titleFallback, UiTextStyle.H2, UiColor.TextPrimary,
                TextAlignmentOptions.Left);
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.overflowMode = TextOverflowModes.Ellipsis;
            title.enableAutoSizing = true;
            title.fontSizeMin = Theme.minTextSize;
            title.fontSizeMax = Theme.GetFontSize(UiTextStyle.H2);
            LE(title.gameObject, prefH: 52f);

            TextMeshProUGUI caption = Txt(middle.transform, "CaptionText", "In one run", UiTextStyle.Caption, UiColor.TextSecondary,
                TextAlignmentOptions.Left);
            NoWrap(caption);
            LE(caption.gameObject, prefH: 36f);
            caption.gameObject.AddComponent<LocalizedText>().EditorSetup("ui.quests.one_run");
            caption.gameObject.SetActive(sample.oneRun);

            // The bar with the numbers beside it: the title keeps the whole width, the bar fills up to the numbers.
            var barLine = Go("ProgressLine", middle.transform);
            LE(barLine, prefH: 44f);
            HL(barLine, 16f, null, TextAnchor.MiddleLeft, controlW: true, controlH: true, expandW: false, expandH: false);
            Image bar = Img(barLine.transform, "Progress", UiSprite.BarFrame, UiColor.SurfaceSunken);
            LE(bar.gameObject, prefH: 28f, flexW: 1f);
            Image fill = Img(bar.transform, "Fill", UiSprite.BarFill, UiColor.Gold);
            RectTransform fillRt = Rt(fill);
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = new Vector2(0.4f, 1f);
            fillRt.offsetMin = new Vector2(4f, 4f);
            fillRt.offsetMax = new Vector2(-4f, -4f);
            TextMeshProUGUI progress = Txt(barLine.transform, "ProgressText", "0 / " + sample.startTarget, UiTextStyle.Body,
                UiColor.TextSecondary, TextAlignmentOptions.Right);
            NoWrap(progress);
            LE(progress.gameObject, prefH: 44f);

            // The coins against the card's right edge, and under them "Claim" once the quest is done. A fixed width
            // (no flex: the force-expanding column would report 1) so every row splits its width the same way.
            var rewardColumn = Go("RewardColumn", card.transform);
            LE(rewardColumn, prefW: 240f, minW: 200f, flexW: 0f);
            VL(rewardColumn, 6f, null, TextAnchor.MiddleRight, controlW: true, controlH: true, expandW: true, expandH: false);
            TextMeshProUGUI reward = Txt(rewardColumn.transform, "RewardText", "+60 <sprite name=\"coin\">", UiTextStyle.H2,
                UiColor.Gold, TextAlignmentOptions.Right);
            NoWrap(reward);
            LE(reward.gameObject, prefH: 48f);
            ThemedButton claim = Btn(rewardColumn.transform, "ClaimButton", "CLAIM", ButtonStyle.Success, sound: ButtonSound.None);
            LE(claim.gameObject, prefH: Theme.buttonSmall.height);
            claim.SetSize(UiButtonSize.Small);
            Transform claimLabel = claim.transform.Find("Text");
            if (claimLabel != null) claimLabel.gameObject.AddComponent<LocalizedText>().EditorSetup("ui.common.claim");
            claim.gameObject.SetActive(false);

            // Done: a gold frame around the card, outside the row's layout.
            var ready = Go("Ready", card.transform, typeof(LayoutElement));
            ready.GetComponent<LayoutElement>().ignoreLayout = true;
            Stretch(Rt(ready));
            Image frame = Img(ready.transform, "Frame", UiSprite.Outline, UiColor.Gold);
            Stretch(Rt(frame));
            ready.SetActive(false);

            Set(rowUi, "icon", icon);
            Set(rowUi, "titleText", title);
            Set(rowUi, "captionText", caption);
            Set(rowUi, "progressFill", fillRt);
            Set(rowUi, "progressText", progress);
            Set(rowUi, "rewardText", reward);
            Set(rowUi, "claimButton", claim.GetComponent<Button>());
            Set(rowUi, "readyMark", ready);
            EditorUtility.SetDirty(rowUi);
            return rowUi;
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
