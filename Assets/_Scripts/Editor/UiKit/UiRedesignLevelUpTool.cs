using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using ProjectB.Data.Platform;
using ProjectB.LevelUp;
using ProjectB.UI;
using static ProjectB.EditorScripts.UiKit.UiBuilder;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// The LevelUp screen in <c>Gameplay.unity</c>, restyled in place (the scene stays the source of truth) by the author's
    /// mockup (16.12.2026): cards with a thin rim, a header strip with a slanted label tab ("RARITY · CATEGORY") and the
    /// "Lv a → b" badge, a thin-rimmed icon frame with key and element badges at its corners, rimmed level pips, a glossy
    /// gold LEVEL UP! plate with ribbon wings and sparkles, the subtitle in a dark pill, the "Your build" strip and the
    /// gold reroll button with a green FREE pill. Sprites — <see cref="LevelUpScreenSpec"/>, colours —
    /// <see cref="UiTheme.GetLevelUpCard"/> (applied by <c>CardUI</c> at run time). Idempotent — safe to run again.
    /// </summary>
    public static class UiRedesignLevelUpTool
    {
        public const string GAMEPLAY_SCENE = "Assets/_Scenes/Gameplay.unity";
        public const string HUD_SLOT_PREFAB = "Assets/_Prefabs/UI/AbilityHudSlot.prefab";
        public const int PIP_COUNT = 10;
        public const float PIP_HEIGHT = CardUI.PIP_HEIGHT;
        public const float BUILD_SLOT_SIZE = 72f;
        /// <summary>Portrait card body centre relative to the card centre: slightly lower than the 72 px rarity band.</summary>
        public const float BODY_CENTER_Y = -26f;
        /// <summary>Top of the body block (= top of the 174 px icon) relative to the card centre.</summary>
        public const float BODY_TOP_Y = BODY_CENTER_Y + 88f;
        /// <summary>Card title: H2 (44) × (48/44) = 48 px.</summary>
        public const float TITLE_SCALE = 48f / 44f;
        public const float TITLE_HEIGHT = 60f;
        /// <summary>
        /// Description block (21.7e): it reaches down to the card's bottom padding, so the reactions line fits under the
        /// text at full size. The strip below it was kept for the ad button, but all three cards have been free since UI v3.
        /// </summary>
        public const float DESCRIPTION_PORTRAIT_HEIGHT = 118f;
        public const float DESCRIPTION_LANDSCAPE_BOTTOM = 28f;
        public const float NEW_TAG_TILT = 3f;
        /// <summary>How far in from the card body's edges the legendary shine fades out.</summary>
        private const int SHINE_SOFTNESS = 24;
        private const float NEW_TAG_RADIUS = 21f;
        private const float NEW_TAG_RIM = 3f;
        private const float S = LevelUpScreenSpec.Scale;
        /// <summary>Pixels of the corner radius in kit_lu_face: an image's multiplier = this / the radius it should have.</summary>
        private const float FACE_RADIUS_PX = LevelUpScreenSpec.CardRadius * LevelUpScreenSpec.Scale;

        [MenuItem("ProjectB/UI/Redesign/Apply Level-Up Cards + Build Strip")]
        public static void ApplyMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Scene scene = EditorSceneManager.OpenScene(GAMEPLAY_SCENE, OpenSceneMode.Single);
            int cards = Apply(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[UiRedesignLevelUpTool] Restyled {cards} card(s) and the build strip in {GAMEPLAY_SCENE}.");
        }

        /// <summary>Restyles every LevelUp card of the scene and (re)builds the build strip. Returns the card count.</summary>
        public static int Apply(Scene scene)
        {
            CardSelectionUI selection = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                selection = root.GetComponentInChildren<CardSelectionUI>(true);
                if (selection != null) break;
            }
            if (selection == null)
            {
                Debug.LogError("[UiRedesignLevelUpTool] CardSelectionUI not found.");
                return 0;
            }

            var so = new SerializedObject(selection);
            SerializedProperty slots = so.FindProperty("cardSlots");
            int count = 0;
            for (int i = 0; i < slots.arraySize; i++)
            {
                var card = slots.GetArrayElementAtIndex(i).objectReferenceValue as CardUI;
                if (card == null) continue;
                RestyleCard(card);
                count++;
            }

            var panel = so.FindProperty("selectionPanel").objectReferenceValue as GameObject;
            Transform content = panel != null ? panel.transform.Find("Content") : null;
            if (content != null)
            {
                BuildTitleBanner(content);
                RestyleSubtitle(content);
                RelayoutCardsContainer(content);
                LevelUpBuildBarUI bar = BuildStrip(content);
                Set(selection, "buildBar", bar);
                RestyleReroll(selection, content);
            }

            EditorUtility.SetDirty(selection);
            EditorSceneManager.MarkSceneDirty(scene);
            return count;
        }

        // ------------------------------------------------------------------ festive header

        private static void BuildTitleBanner(Transform content)
        {
            Transform old = content.Find("TitleBanner");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            Transform title = content.Find("Title");
            if (title == null) return;

            var banner = Go("TitleBanner", content).transform;
            banner.SetSiblingIndex(title.GetSiblingIndex());
            Presets(Rt(banner),
                P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -84f), new Vector2(860f, 118f)),
                P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(820f, 94f)));

            // Ribbon wings behind the plate (mockup 16.12.2026): the visible end, the fold under the plate's bottom edge.
            const float wingX = 76f - LevelUpScreenSpec.WingVisible;
            const float wingTop = -(LevelUpScreenSpec.BannerHeight + LevelUpScreenSpec.WingFold - LevelUpScreenSpec.WingHeight);
            var wingSize = new Vector2(LevelUpScreenSpec.WingWidth, LevelUpScreenSpec.WingHeight);
            var leftWing = Img(banner, "LeftWing", UiSprite.LevelUpBannerWing, UiColor.White, 1f, false, true);
            Place(Rt(leftWing), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(wingX, wingTop), wingSize);
            var rightWing = Img(banner, "RightWing", UiSprite.LevelUpBannerWing, UiColor.White, 1f, false, true);
            Place(Rt(rightWing), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(-wingX, wingTop), wingSize);
            Rt(rightWing).localScale = new Vector3(-1f, 1f, 1f);

            var plate = Img(banner, "CenterPlate", UiSprite.LevelUpBanner, UiColor.White, 1f, false, true);
            plate.pixelsPerUnitMultiplier = S;
            Stretch(Rt(plate), 76f, 0f, 76f, 0f);

            // Sparkles on and round the plate (positions from the mockup, relative to the plate's centre).
            (Vector2 pos, float size, UiColor col, float alpha)[] sparkles =
            {
                (new Vector2(-408f, -11f), 34f, UiColor.Gold, 1f),
                (new Vector2(-285f, 17f), 22f, UiColor.White, 0.9f),
                (new Vector2(304f, 46f), 32f, UiColor.White, 0.95f),
                (new Vector2(282f, -6f), 18f, UiColor.White, 0.8f),
                (new Vector2(424f, 27f), 26f, UiColor.Gold, 1f),
                (new Vector2(401f, -9f), 16f, UiColor.Gold, 0.7f)
            };
            for (int i = 0; i < sparkles.Length; i++)
            {
                var sp = Img(banner, $"Sparkle_{i}", UiSprite.LevelUpSparkle, sparkles[i].col, sparkles[i].alpha, false, true);
                Place(Rt(sp), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), sparkles[i].pos, Vector2.one * sparkles[i].size);
                sp.gameObject.AddComponent<PulseUI>().EditorSetup(0.18f, 2.2f + i * 0.37f);
            }

            // Celebratory confetti around the banner: squares and thin strips, gently animated (ConfettiDriftUI).
            (Vector2 pos, Vector2 size, float rot, UiColor col)[] confetti =
            {
                (new Vector2(-430f, 56f), new Vector2(18f, 18f), 18f, UiColor.XpFill),
                (new Vector2(-370f, -50f), new Vector2(10f, 24f), -24f, UiColor.Danger),
                (new Vector2(-250f, 82f), new Vector2(14f, 14f), 40f, UiColor.Gold),
                (new Vector2(-120f, 92f), new Vector2(8f, 22f), 60f, UiColor.Shard),
                (new Vector2(-30f, 80f), new Vector2(16f, 16f), 12f, UiColor.Ad),
                (new Vector2(110f, 96f), new Vector2(10f, 22f), -35f, UiColor.RarityEpic),
                (new Vector2(230f, 76f), new Vector2(14f, 14f), -32f, UiColor.Gold),
                (new Vector2(380f, 58f), new Vector2(18f, 18f), -16f, UiColor.Shard),
                (new Vector2(450f, -42f), new Vector2(10f, 24f), 28f, UiColor.Danger),
                (new Vector2(-460f, -8f), new Vector2(12f, 12f), 50f, UiColor.Ad)
            };
            var pieces = new RectTransform[confetti.Length];
            for (int i = 0; i < confetti.Length; i++)
            {
                var c = Img(banner, $"Confetti_{i}", UiSprite.Solid, confetti[i].col, 0.95f, false, true);
                Place(Rt(c), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), confetti[i].pos, confetti[i].size);
                Rt(c).localRotation = Quaternion.Euler(0f, 0f, confetti[i].rot);
                pieces[i] = Rt(c);
            }
            banner.gameObject.AddComponent<ConfettiDriftUI>().EditorSetup(pieces);

            GetOrAdd<ThemedGraphic>(title.gameObject).Configure(UiColor.White);
            GetOrAdd<ThemedText>(title.gameObject).Configure(UiTextStyle.H1, 1.04f);
            GetOrAdd<ThemedText>(title.gameObject).SetBannerOutline(true);
            if (title.TryGetComponent(out TMP_Text titleTmp))
            {
                // Gold letters, lighter at the top, over the brown outline of the BannerTitle material.
                titleTmp.enableVertexGradient = true;
                titleTmp.colorGradient = new VertexGradient(Theme.levelUpTitleTop, Theme.levelUpTitleTop,
                    Theme.levelUpTitleBottom, Theme.levelUpTitleBottom);
                titleTmp.textWrappingMode = TextWrappingModes.NoWrap;
                titleTmp.enableAutoSizing = true;
                titleTmp.fontSizeMin = 30f;
                titleTmp.fontSizeMax = Theme.h1Size * 1.04f;
            }
            // The letters (outline included) centred on the plate (author 17.12.2026).
            Presets(Rt(title),
                P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -92f), new Vector2(670f, 102f)),
                P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -26f), new Vector2(640f, 88f)));
            title.SetSiblingIndex(banner.GetSiblingIndex() + 1);
        }

        /// <summary>
        /// "Level N · choose an upgrade" in a dark pill that fits the text (mockup 16.12.2026), with a purple diamond and a
        /// gold sparkle left of it and a gold sparkle right of it.
        /// </summary>
        private static void RestyleSubtitle(Transform content)
        {
            Transform oldDecor = content.Find("SubtitleDecor");
            if (oldDecor != null) Object.DestroyImmediate(oldDecor.gameObject);
            Transform pillT = content.Find("SubtitlePill");
            Transform level = pillT != null ? pillT.Find("LevelText") : content.Find("LevelText");
            if (level == null) return;
            int index = pillT != null ? pillT.GetSiblingIndex() : level.GetSiblingIndex();
            level.SetParent(content, false);
            if (pillT != null) Object.DestroyImmediate(pillT.gameObject);

            var pill = RimmedPill(content, "SubtitlePill", 26f, 3f, UiColor.LevelUpPillFill, UiColor.LevelUpPillRim);
            pill.SetSiblingIndex(index);
            // 10 units below the plate's bottom edge (author 17.12.2026).
            Presets(pill,
                P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -212f), new Vector2(0f, 56f)),
                P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -128f), new Vector2(0f, 52f)));
            var layout = GetOrAdd<HorizontalLayoutGroup>(pill.gameObject);
            layout.padding = new RectOffset(34, 34, 2, 4);
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            GetOrAdd<ContentSizeFitter>(pill.gameObject).horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

            if (level.TryGetComponent(out ResponsiveRect levelRect)) Object.DestroyImmediate(levelRect);
            level.SetParent(pill, false);
            GetOrAdd<ThemedGraphic>(level.gameObject).Configure(UiColor.TextPrimary);
            GetOrAdd<ThemedText>(level.gameObject).Configure(UiTextStyle.Body, 0.96f);
            if (level.TryGetComponent(out TMP_Text levelTmp))
            {
                levelTmp.enableAutoSizing = false;
                levelTmp.textWrappingMode = TextWrappingModes.NoWrap;
                levelTmp.alignment = TextAlignmentOptions.Center;
            }

            var diamond = Img(pill, "DiamondL", UiSprite.Solid, UiColor.Accent, 1f, false, true);
            LE(diamond.gameObject, ignore: true);
            Place(Rt(diamond), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-64f, 0f), new Vector2(16f, 16f));
            Rt(diamond).localRotation = Quaternion.Euler(0f, 0f, 45f);
            SubtitleSparkle(pill, "SparkleL", new Vector2(0f, 0.5f), new Vector2(-30f, 0f), 2.6f);
            SubtitleSparkle(pill, "SparkleR", new Vector2(1f, 0.5f), new Vector2(30f, 0f), 3.1f);
        }

        private static void SubtitleSparkle(Transform pill, string name, Vector2 anchor, Vector2 pos, float speed)
        {
            var sp = Img(pill, name, UiSprite.LevelUpSparkle, UiColor.Gold, 1f, false, true);
            LE(sp.gameObject, ignore: true);
            Place(Rt(sp), anchor, new Vector2(0.5f, 0.5f), pos, new Vector2(30f, 30f));
            sp.gameObject.AddComponent<PulseUI>().EditorSetup(0.15f, speed);
        }

        /// <summary>
        /// A dark rounded pill with a thin rim: the rim's colour fills the shape and the fill sits <paramref name="rim"/>
        /// inside it, so any radius and rim width come from the one kit_lu_face sprite.
        /// </summary>
        private static RectTransform RimmedPill(Transform parent, string name, float radius, float rim, UiColor fill, UiColor rimColor)
        {
            var outer = Img(parent, name, UiSprite.LevelUpFace, rimColor, 1f, false, true);
            outer.pixelsPerUnitMultiplier = FACE_RADIUS_PX / radius;
            AddPillFill(outer.transform, radius, rim, fill);
            return Rt(outer);
        }

        private static Image AddPillFill(Transform outer, float radius, float rim, UiColor fill)
        {
            Transform old = outer.Find("Fill");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var inner = Img(outer, "Fill", UiSprite.LevelUpFace, fill, 1f, false, true);
            inner.pixelsPerUnitMultiplier = FACE_RADIUS_PX / Mathf.Max(1f, radius - rim);
            LE(inner.gameObject, ignore: true);
            Stretch(Rt(inner), rim, rim, rim, rim);
            inner.transform.SetAsFirstSibling();
            return inner;
        }

        private static void RelayoutCardsContainer(Transform content)
        {
            Transform container = content.Find("CardsContainer");
            if (container == null) return;
            var r = GetOrAdd<ResponsiveRect>(container.gameObject);
            // Compact punchy card heights (~332 px per card) matching the mockup.
            var portrait = P(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(980f, 1052f));
            r.SetPreset(LayoutMode.Portrait, portrait);
            portrait.ApplyTo(Rt(container));
            EditorUtility.SetDirty(r);
        }

        // ------------------------------------------------------------------ card

        private static void RestyleCard(CardUI ui)
        {
            Transform card = ui.transform;
            const float hh = LevelUpScreenSpec.HeaderHeight, rimW = LevelUpScreenSpec.CardRim;

            // Rarity glow round the rim: a long soft glow with no visible edge, empty inside the face (CardUI colours it).
            float glowReach = Theme.levelUpGlowReach;
            var reach = new Vector4(glowReach, glowReach, glowReach, glowReach); // left, bottom, right, top
            Transform glow = card.Find("Glow");
            if (glow != null)
            {
                GlowImage(glow.GetComponent<Image>());
                Stretch(Rt(glow), -reach.x, -reach.y, -reach.z, -reach.w);
            }

            // Body: one white face tinted top to bottom; CardUI picks the colours by rarity.
            Transform bg = card.Find("Background");
            UiVerticalTint bodyTint = null;
            if (bg != null)
            {
                if (bg.TryGetComponent(out ThemedGraphic themed)) Object.DestroyImmediate(themed);
                var bgImg = bg.GetComponent<Image>();
                KitImage(bgImg, Theme.levelUpFaceSprite);
                bgImg.color = Color.white;
                Stretch(Rt(bg));
                bodyTint = GetOrAdd<UiVerticalTint>(bg.gameObject);
            }
            // Wide stripes under the header, fading out by the card's title (author 17.12.2026); the fade is in the sprite,
            // which repeats only sideways: the image is its height (plus a sliver of its transparent bottom).
            Image bodyStripes = Child(card, "BodyStripes");
            KitImage(bodyStripes, Theme.levelUpWideStripesSprite, Image.Type.Tiled);
            bodyStripes.color = Color.clear;
            if (bodyStripes.TryGetComponent(out UiVerticalTint stripesTint)) Object.DestroyImmediate(stripesTint);
            var stripesPreset = P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -hh),
                new Vector2(-rimW * 2f, LevelUpScreenSpec.WideStripeHeight + 1f));
            Presets(Rt(bodyStripes), stripesPreset, stripesPreset);

            Transform shineMask = card.Find("ShineMask");
            if (shineMask != null)
            {
                // The legendary sweep covers the whole body inside the rim and fades out at its edges, so no hard line
                // shows where the mask cuts it (author 17.12.2026); the soft edge also hides the rect's square corners.
                Stretch(Rt(shineMask), rimW, rimW, rimW, hh);
                var shineClip = GetOrAdd<RectMask2D>(shineMask.gameObject);
                shineClip.softness = new Vector2Int(SHINE_SOFTNESS, SHINE_SOFTNESS);
                Transform shine = shineMask.Find("Shine");
                if (shine != null)
                {
                    var shineImg = shine.GetComponent<Image>();
                    if (shineImg != null)
                    {
                        shineImg.sprite = Theme.shineSprite;
                        shineImg.type = Image.Type.Simple;
                        shineImg.color = new Color(1f, 0.96f, 0.84f, 0.36f);
                    }
                    Rt(shine).sizeDelta = new Vector2(220f, 0f);
                }
            }

            // Card rim: a thin ring drawn over the header strip.
            Transform frame = card.Find("Frame");
            if (frame != null)
            {
                Presets(Rt(frame), Inset(0f, 0f, 0f, 0f), Inset(0f, 0f, 0f, 0f));
                KitImage(frame.GetComponent<Image>(), Theme.levelUpRimSprite);
            }

            // Header strip inside the rim: thin stripes, a line along its bottom, the label tab, the label and the level.
            Transform band = card.Find("Tag");
            if (band == null) return;
            KitImage(band.GetComponent<Image>(), Theme.levelUpHeaderSprite);
            // The strip clips its stripes to its rounded top-right corner.
            GetOrAdd<Mask>(band.gameObject).showMaskGraphic = true;
            var bandPreset = P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -rimW),
                new Vector2(-rimW * 2f, hh - rimW));
            Presets(Rt(band), bandPreset, bandPreset);

            Image headerStripes = Child(band, "Stripes");
            KitImage(headerStripes, Theme.levelUpThinStripesSprite, Image.Type.Tiled);
            headerStripes.color = Color.clear;
            Stretch(Rt(headerStripes), 0f, LevelUpScreenSpec.HeaderLine, 0f, 0f);

            Image headerLine = Child(band, "Line");
            headerLine.sprite = Theme.solidSprite;
            headerLine.type = Image.Type.Simple;
            headerLine.material = null;
            Band(Rt(headerLine), false, 0f, LevelUpScreenSpec.HeaderLine);

            Image tab = Child(band, "Tab");
            KitImage(tab, Theme.levelUpTabSprite);
            Place(Rt(tab), new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(240f, LevelUpScreenSpec.TabHeight));
            Image tabRim = Child(tab.transform, "Rim");
            KitImage(tabRim, Theme.levelUpTabRimSprite);
            Stretch(Rt(tabRim));

            Transform bandTextT = band.Find("Text");
            var bandText = bandTextT != null ? bandTextT.GetComponent<TextMeshProUGUI>() : null;
            if (bandText != null)
            {
                bandText.alignment = TextAlignmentOptions.MidlineLeft;
                // One line while it fits at the text floor; CardUI wraps it to a second line otherwise (21.12).
                bandText.textWrappingMode = TextWrappingModes.NoWrap;
                bandText.overflowMode = TextOverflowModes.Ellipsis;
                bandText.enableAutoSizing = true;
                bandText.fontSizeMin = Theme.minTextSize;
                bandText.fontSizeMax = Theme.captionSize * 1.25f;
                GetOrAdd<ThemedText>(bandText.gameObject).Configure(UiTextStyle.Caption, 1.25f, true, true);
                // Two lines at the text floor still fit (21.12): 61 - 3 = 58 units ≥ 2 × 1.2 × 24. The box reaches the
                // strip's right end: CardUI ends it before the level badge or the NEW sticker, so the tab can grow to them.
                Presets(Rt(bandText), Inset(17f, 0f, 0f, 3f), Inset(15f, 0f, 0f, 3f));
            }

            // Level badge stays inside the band, right-aligned.
            Transform badge = card.Find("LevelBadge") ?? band.Find("LevelBadge");
            if (badge != null)
            {
                badge.SetParent(band, false);
                var badgePortrait = P(new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-21f, 0f), new Vector2(210f, -4f));
                var badgeLandscape = P(new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-15f, 0f), new Vector2(162f, -4f));
                Presets(Rt(badge), badgePortrait, badgeLandscape);
                var badgeText = badge.GetComponentInChildren<TextMeshProUGUI>(true);
                if (badgeText != null)
                {
                    badgeText.alignment = TextAlignmentOptions.MidlineRight;
                    badgeText.textWrappingMode = TextWrappingModes.NoWrap;
                    badgeText.enableAutoSizing = true;
                    badgeText.fontSizeMin = Theme.minTextSize;
                    badgeText.fontSizeMax = Theme.captionSize * 1.25f;
                    GetOrAdd<ThemedText>(badgeText.gameObject).Configure(UiTextStyle.Caption, 1.25f, true, true);
                    Stretch(Rt(badgeText), 0f, 2f, 0f, 0f);
                }
            }
            string[] bandOrder = { "Stripes", "Line", "Tab", "Text", "LevelBadge" };
            for (int i = 0; i < bandOrder.Length; i++)
            {
                Transform child = band.Find(bandOrder[i]);
                if (child != null) child.SetSiblingIndex(i);
            }

            Transform oldBandPips = band.Find("Pips");
            if (oldBandPips != null) Object.DestroyImmediate(oldBandPips.gameObject);
            Image[] pips = BuildPips(card, out Image pipGlow, out Image[] pipRims);

            GameObject newTag = BuildNewTag(card, out TextMeshProUGUI newTagText);

            // Icon frame: a thin bright ring round a dark inside and a soft glow round it (CardUI colours them).
            Image iconGlow = Child(card, "IconGlow");
            GlowImage(iconGlow);
            iconGlow.color = Color.clear;
            Transform iconFrame = card.Find("IconFrame");
            Image innerImg = null;
            if (iconFrame != null)
            {
                KitImage(iconFrame.GetComponent<Image>(), Theme.levelUpIconRimSprite);
                // Portrait: the body (icon + text column) is centred in the area below the band.
                var framePortrait = P(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(24f, BODY_CENTER_Y), new Vector2(174f, 174f));
                var frameLandscape = P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -92f), new Vector2(170f, 170f));
                Presets(Rt(iconFrame), framePortrait, frameLandscape);
                var glowSize = new Vector2(reach.x + reach.z, reach.y + reach.w);
                var glowPortrait = framePortrait;
                glowPortrait.anchoredPosition += new Vector2(-reach.x, (reach.w - reach.y) * 0.5f);
                glowPortrait.sizeDelta += glowSize;
                var glowLandscape = frameLandscape;
                glowLandscape.anchoredPosition += new Vector2(0f, reach.w);
                glowLandscape.sizeDelta += glowSize;
                Presets(Rt(iconGlow), glowPortrait, glowLandscape);

                Transform inner = iconFrame.Find("Inner");
                if (inner != null)
                {
                    innerImg = inner.GetComponent<Image>();
                    KitImage(innerImg, Theme.levelUpFaceSprite);
                    const float innerInset = LevelUpScreenSpec.IconRim - 1f;
                    innerImg.pixelsPerUnitMultiplier = FACE_RADIUS_PX / (LevelUpScreenSpec.IconRadius - innerInset);
                    Stretch(Rt(inner), innerInset, innerInset, innerInset, innerInset);
                    inner.SetAsFirstSibling();
                }
                Transform icon = iconFrame.Find("Icon");
                if (icon != null)
                {
                    Place(Rt(icon), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(118f, 118f));
                }
            }

            // Key badge: a small rimmed square over the frame's top-left corner.
            Transform keyHint = card.Find("KeyHintHost");
            if (keyHint != null)
            {
                Presets(Rt(keyHint),
                    P(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 1f), new Vector2(11f, BODY_TOP_Y + 13f), new Vector2(44f, 32f)),
                    P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(-98f, -79f), new Vector2(44f, 32f)));
                AddKeyHintRim(keyHint);
            }

            Transform title = card.Find("Title");
            if (title != null)
            {
                if (title.TryGetComponent(out TMP_Text titleTmp))
                {
                    titleTmp.enableAutoSizing = true;
                    titleTmp.fontSizeMin = 24f;
                    titleTmp.fontSizeMax = Theme.h2Size * TITLE_SCALE;
                    titleTmp.textWrappingMode = TextWrappingModes.NoWrap;
                }
                GetOrAdd<ThemedText>(title.gameObject).Configure(UiTextStyle.H2, TITLE_SCALE);
                Presets(Rt(title),
                    P(new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 1f), new Vector2(220f, BODY_TOP_Y + 4f), new Vector2(-242f, TITLE_HEIGHT)),
                    P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -270f), new Vector2(-44f, 58f)));
            }

            Transform desc = card.Find("Description");
            if (desc != null)
            {
                GetOrAdd<ThemedText>(desc.gameObject).Configure(UiTextStyle.Body, 0.94f);
                GetOrAdd<ThemedGraphic>(desc.gameObject).Configure(UiColor.TextPrimary, 1f);
                Presets(Rt(desc),
                    P(new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 1f), new Vector2(220f, BODY_TOP_Y - 94f),
                        new Vector2(-242f, DESCRIPTION_PORTRAIT_HEIGHT)),
                    Inset(28f, 28f, 372f, DESCRIPTION_LANDSCAPE_BOTTOM));
            }

            Transform lockOverlay = card.Find("LockOverlay");
            if (lockOverlay != null)
            {
                Stretch(Rt(lockOverlay), 0f, 0f, 0f, 0f);
                var lockImg = lockOverlay.GetComponent<Image>();
                if (lockImg != null)
                {
                    KitImage(lockImg, Theme.levelUpFaceSprite);
                    lockImg.color = UiTheme.WithAlpha(Theme.surfaceSunken, 0.52f);
                }
                Transform lockIcon = lockOverlay.Find("Lock");
                if (lockIcon != null) lockIcon.gameObject.SetActive(false);
            }

            Transform ad = card.Find("AdPlaceholder");
            if (ad != null)
            {
                var adImg = ad.GetComponent<Image>();
                if (adImg != null)
                {
                    adImg.sprite = Theme.buttonSprite;
                    adImg.type = Image.Type.Sliced;
                    GetOrAdd<ThemedGraphic>(ad.gameObject).Configure(UiColor.Ad, 1f, UiSprite.Button);
                }
                Transform adText = ad.Find("Text");
                if (adText != null)
                {
                    GetOrAdd<ThemedText>(adText.gameObject).Configure(UiTextStyle.Button, 0.86f);
                    GetOrAdd<ThemedGraphic>(adText.gameObject).Configure(UiColor.White);
                    Stretch(Rt(adText), 14f, 24f, 14f, 4f);
                }
                Presets(Rt(ad),
                    P(new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-22f, 20f), new Vector2(256f, 78f)),
                    P(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(236f, 78f)));
            }

            // Draw order: body and its stripes, icon, texts, the header strip, the rim over it, then the stickers.
            string[] order =
            {
                "Glow", "Background", "BodyStripes", "ShineMask", "IconGlow", "IconFrame", "Title", "Pips",
                "Description", "LockOverlay", "Tag", "Frame", "KeyHintHost", "NewTag", "AdPlaceholder"
            };
            int siblingIdx = 0;
            foreach (string childName in order)
            {
                Transform child = card.Find(childName);
                if (child != null) child.SetSiblingIndex(siblingIdx++);
            }

            SetBool(ui, "rarityBand", true);
            SetArray(ui, "levelPips", pips);
            SetArray(ui, "levelPipRims", pipRims);
            Set(ui, "activePipGlow", pipGlow);
            Set(ui, "newTag", newTag);
            Set(ui, "newTagText", newTagText);
            Set(ui, "iconInnerImage", innerImg);
            Set(ui, "bodyTint", bodyTint);
            Set(ui, "bodyStripes", bodyStripes);
            Set(ui, "headerStripes", headerStripes);
            Set(ui, "headerLine", headerLine);
            Set(ui, "headerTab", tab);
            Set(ui, "headerTabRim", tabRim);
            Set(ui, "iconGlow", iconGlow);
            EditorUtility.SetDirty(ui);
        }

        /// <summary>A kit_lu_* image: sliced (or tiled) at the spec's texture scale, without the surface material.</summary>
        private static void KitImage(Image image, Sprite sprite, Image.Type type = Image.Type.Sliced)
        {
            if (image == null) return;
            image.sprite = sprite;
            image.type = type;
            image.pixelsPerUnitMultiplier = S;
            image.material = null;
            image.raycastTarget = false;
        }

        private static void GlowImage(Image image)
        {
            if (image == null) return;
            image.sprite = Theme.levelUpGlowSprite;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = Theme.levelUpSpriteScale;
            image.material = null;
            image.raycastTarget = false;
        }

        /// <summary>The image child <paramref name="name"/> of <paramref name="parent"/>, created once.</summary>
        private static Image Child(Transform parent, string name)
        {
            Transform t = parent.Find(name);
            if (t == null) t = Go(name, parent, typeof(Image)).transform;
            var image = GetOrAdd<Image>(t.gameObject);
            image.raycastTarget = false;
            return image;
        }

        /// <summary>A key badge becomes a small rounded square with a rim; KeyHintBadgeUI.SetTint colours it.</summary>
        private static void AddKeyHintRim(Transform keyHint)
        {
            var hint = keyHint.GetComponent<KeyHintBadgeUI>();
            Transform pill = keyHint.Find("Badge");
            if (hint == null || pill == null) return;
            Image rim = Child(pill, "Rim");
            rim.transform.SetAsFirstSibling();
            Stretch(Rt(rim));
            Set(hint, "rimImage", rim);
            hint.ApplyTheme();
            EditorUtility.SetDirty(hint);
        }

        /// <summary>Row of rimmed rounded pips placed on the card directly under the title.</summary>
        private static Image[] BuildPips(Transform card, out Image pipGlow, out Image[] rims)
        {
            Transform old = card.Find("Pips");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            var row = Go("Pips", card);
            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 10f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            row.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            Presets(Rt(row),
                P(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 1f), new Vector2(220f, BODY_TOP_Y - 60f), new Vector2(0f, PIP_HEIGHT)),
                P(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28f, -336f), new Vector2(0f, PIP_HEIGHT)));

            pipGlow = Img(row.transform, "PipGlow", UiSprite.Glow, UiColor.White, 0.55f, false, false);
            LE(pipGlow.gameObject, ignore: true);
            Place(Rt(pipGlow), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(80f, 46f));
            pipGlow.gameObject.SetActive(false);

            var pips = new Image[PIP_COUNT];
            rims = new Image[PIP_COUNT];
            for (int i = 0; i < PIP_COUNT; i++)
            {
                var pip = Go($"Pip_{i + 1}", row.transform, typeof(Image)).GetComponent<Image>();
                KitImage(pip, Theme.levelUpSmallFaceSprite);
                Rt(pip).sizeDelta = new Vector2(CardUI.PIP_WIDTH, CardUI.PIP_HEIGHT);
                Image rim = Child(pip.transform, "Rim");
                KitImage(rim, Theme.levelUpSmallRimSprite);
                Stretch(Rt(rim));
                pips[i] = pip;
                rims[i] = rim;
            }
            return pips;
        }

        private static GameObject BuildNewTag(Transform card, out TextMeshProUGUI text)
        {
            Transform old = card.Find("NewTag");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            // Red capsule with a #EE788D rim (author 17.12.2026) and a soft red glow behind it, in the right end of the
            // header strip: the glow, the rim's colour filling the capsule, the red fill inside it, the text.
            var tag = Go("NewTag", card).transform;
            var tagGlow = Img(tag, "Glow", UiSprite.Glow, UiColor.Danger, 0.45f, false, true);
            Stretch(Rt(tagGlow), -26f, -26f, -26f, -26f);
            var tagRim = Img(tag, "Rim", UiSprite.LevelUpFace, UiColor.LevelUpNewRim, 1f, false, true);
            tagRim.pixelsPerUnitMultiplier = FACE_RADIUS_PX / NEW_TAG_RADIUS;
            Stretch(Rt(tagRim));
            Image tagFill = AddPillFill(tagRim.transform, NEW_TAG_RADIUS, NEW_TAG_RIM, UiColor.Danger);
            tagFill.transform.SetParent(tag, false);
            Stretch(Rt(tagFill), NEW_TAG_RIM, NEW_TAG_RIM, NEW_TAG_RIM, NEW_TAG_RIM);
            var tagPortrait = P(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-104f, -36f), new Vector2(156f, 44f));
            var tagLandscape = P(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-88f, -36f), new Vector2(140f, 42f));
            Presets((RectTransform)tag, tagPortrait, tagLandscape);
            tag.localRotation = Quaternion.Euler(0f, 0f, NEW_TAG_TILT);
            // Centred on the letters' own outline, not the font's line box: caps with no descenders sit in the middle.
            text = Txt(tag, "Text", "NEW!", UiTextStyle.Button, UiColor.White, TextAlignmentOptions.CenterGeoAligned, false, 0.66f);
            Stretch(Rt(text), 10f, 0f, 10f, 0f);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.enableAutoSizing = true;
            text.fontSizeMin = Theme.minTextSize;
            text.fontSizeMax = 26f;
            tag.gameObject.AddComponent<PulseUI>().EditorSetup(0.07f, 4.2f);
            tag.gameObject.SetActive(false);
            return tag.gameObject;
        }

        // ------------------------------------------------------------------ build strip

        private static LevelUpBuildBarUI BuildStrip(Transform content)
        {
            Transform old = content.Find("BuildBar");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            // Dark panel with a thin lighter rim (mockup 16.12.2026): the rim's colour fills the shape, the fill sits inside.
            var bar = Img(content, "BuildBar", UiSprite.LevelUpFace, UiColor.LevelUpPillRim, 1f, false, true);
            bar.pixelsPerUnitMultiplier = FACE_RADIUS_PX / 18f;
            AddPillFill(bar.transform, 18f, 3f, UiColor.LevelUpPillFill);
            Presets(Rt(bar),
                P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -278f), new Vector2(0f, 114f)),
                P(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-210f, 34f), new Vector2(0f, 114f)));

            var barLayout = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            barLayout.padding = new RectOffset(28, 28, 20, 20);
            barLayout.spacing = 16f;
            barLayout.childAlignment = TextAnchor.MiddleCenter;
            barLayout.childControlWidth = true;
            barLayout.childControlHeight = false;
            barLayout.childForceExpandWidth = false;
            barLayout.childForceExpandHeight = false;
            bar.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

            var label = Txt(bar.transform, "Label", "YOUR BUILD", UiTextStyle.Micro, UiColor.TextSecondary, TextAlignmentOptions.MidlineLeft, true, 1f);
            label.textWrappingMode = TextWrappingModes.Normal;
            LE(label.gameObject, prefW: 96f, minW: 84f, prefH: 72f);
            label.gameObject.AddComponent<LocalizedText>().EditorSetup("ui.levelup.your_build", true);

            var slotsRow = Go("Slots", bar.transform);
            Rt(slotsRow).sizeDelta = new Vector2(0f, BUILD_SLOT_SIZE);
            var rowLayout = slotsRow.AddComponent<HorizontalLayoutGroup>();
            // The HUD slot draws its frame from 6 units above its bottom edge (room for its level badge): the row drops
            // the slots by half that, so the frames sit on the strip's middle line with the label and the divider.
            rowLayout.padding = new RectOffset(0, 0, 6, 0);
            rowLayout.spacing = 14f;
            rowLayout.childAlignment = TextAnchor.MiddleLeft;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = false;
            rowLayout.childForceExpandWidth = false;
            rowLayout.childForceExpandHeight = false;
            slotsRow.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

            RectTransform actives = SlotGroup(slotsRow.transform, "Actives");
            var divider = Img(slotsRow.transform, "Divider", UiSprite.Solid, UiColor.Outline, 0.8f, false, true);
            Rt(divider).sizeDelta = new Vector2(3f, 56f);
            LE(divider.gameObject, prefW: 3f, minW: 3f, prefH: 56f);
            RectTransform passives = SlotGroup(slotsRow.transform, "Passives");

            var ui = bar.gameObject.AddComponent<LevelUpBuildBarUI>();
            ui.EditorSetup(AssetDatabase.LoadAssetAtPath<AbilityHudSlotUI>(HUD_SLOT_PREFAB), actives, passives, BUILD_SLOT_SIZE,
                label.gameObject);
            return ui;
        }

        private static RectTransform SlotGroup(Transform parent, string name)
        {
            var go = Go(name, parent);
            Rt(go).sizeDelta = new Vector2(0f, BUILD_SLOT_SIZE);
            var layout = go.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            go.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            return Rt(go);
        }

        /// <summary>Reroll button: icon + "Reroll cards" + bright green "FREE" pill.</summary>
        private static void RestyleReroll(CardSelectionUI selection, Transform content)
        {
            Transform reroll = content.Find("RerollButton");
            if (reroll == null) return;

            var r = GetOrAdd<ResponsiveRect>(reroll.gameObject);
            var portrait = P(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 76f), new Vector2(840f, 124f));
            var landscape = P(new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-40f, 34f), new Vector2(580f, 112f));
            r.SetPreset(LayoutMode.Portrait, portrait);
            r.SetPreset(LayoutMode.Landscape, landscape);
            portrait.ApplyTo(Rt(reroll));
            EditorUtility.SetDirty(r);

            Transform oldRow = reroll.Find("Row");
            if (oldRow != null) Object.DestroyImmediate(oldRow.gameObject);
            Transform oldText = reroll.Find("Text");
            if (oldText != null) Object.DestroyImmediate(oldText.gameObject);

            var row = Go("Row", reroll);
            Stretch(Rt(row), 24f, 28f, 24f, 6f);
            var hl = HL(row, 16f, Pad(0), TextAnchor.MiddleCenter, true, true, false, false);
            hl.childAlignment = TextAnchor.MiddleCenter;

            var icon = Icon(row.transform, "Icon", Theme.restartIconSprite, 46f, Theme.goldButtonText);
            LE(icon.gameObject, prefW: 46f, prefH: 46f);

            var label = Txt(row.transform, "Text", "Reroll cards", UiTextStyle.Button, UiColor.GoldButtonText, TextAlignmentOptions.Center, false, 0.9f);
            label.textWrappingMode = TextWrappingModes.NoWrap;

            // Green FREE pill: lighter at the top, a darker green rim, dark green text (mockup 16.12.2026).
            var badge = Img(row.transform, "FreeBadge", UiSprite.LevelUpFace, UiColor.LevelUpFreeRim, 1f, false, true);
            badge.pixelsPerUnitMultiplier = FACE_RADIUS_PX / 25f;
            var badgeFill = AddPillFill(badge.transform, 25f, 3f, UiColor.White);
            if (badgeFill.TryGetComponent(out ThemedGraphic fillThemed)) Object.DestroyImmediate(fillThemed);
            badgeFill.color = Color.white;
            GetOrAdd<UiVerticalTint>(badgeFill.gameObject).Configure(Theme.levelUpFreeTop, Theme.levelUpFreeBottom);
            HL(badge.gameObject, 0f, Pad(22, 22, 4, 6), TextAnchor.MiddleCenter, true, true, false, false);
            LE(badge.gameObject, prefH: 50f);
            var badgeText = Txt(badge.transform, "Text", "FREE", UiTextStyle.Button, UiColor.LevelUpFreeText, TextAlignmentOptions.Center, true, 0.72f);
            badgeText.textWrappingMode = TextWrappingModes.NoWrap;

            Transform hint = reroll.Find("KeyHintHost");
            if (hint != null)
            {
                hint.SetAsLastSibling();
                AddKeyHintRim(hint);
            }

            // The reroll is gold, as on the mockup: the screen's one main action besides the cards.
            var tb = reroll.GetComponent<ThemedButton>();
            if (tb != null)
            {
                tb.EditorSetup(ButtonStyle.Primary, reroll.GetComponent<Image>(), label, icon, ButtonSound.None);
            }

            Set(selection, "rerollButtonText", label);
            Set(selection, "rerollFreeBadge", badge.gameObject);
            Set(selection, "rerollFreeBadgeText", badgeText);
            Set(selection, "rerollIcon", icon);
        }

        // ------------------------------------------------------------------ presets

        private static void Presets(RectTransform rt, RectPreset portrait, RectPreset landscape)
        {
            portrait.ApplyTo(rt);
            var r = GetOrAdd<ResponsiveRect>(rt.gameObject);
            r.SetPreset(LayoutMode.Portrait, portrait);
            r.SetPreset(LayoutMode.Landscape, landscape);
            EditorUtility.SetDirty(r);
        }

        private static RectPreset P(Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            return new RectPreset { captured = true, anchorMin = aMin, anchorMax = aMax, pivot = pivot, anchoredPosition = pos, sizeDelta = size };
        }

        /// <summary>Stretched preset with insets left / right / top / bottom.</summary>
        private static RectPreset Inset(float left, float right, float top, float bottom)
        {
            return P(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f),
                new Vector2((left - right) * 0.5f, (bottom - top) * 0.5f), new Vector2(-(left + right), -(top + bottom)));
        }
    }
}
