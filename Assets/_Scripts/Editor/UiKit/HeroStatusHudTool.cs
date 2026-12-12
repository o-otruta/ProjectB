using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ProjectB.Elements;
using ProjectB.UI;
using static ProjectB.EditorScripts.UiKit.UiBuilder;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// Plan 22.4d: the hero's element statuses in <c>Gameplay.unity</c>, in place and idempotent (both are rebuilt from
    /// scratch):
    /// <list type="bullet">
    /// <item><see cref="HeroStatusHudUI"/> — three badges right of the health bar under the hero, a child of <c>HpBar</c>:
    /// it follows the hero in both orientations, so it stays in the middle of the screen, clear of the run timer, the bar
    /// to the boss, the counters, the combo and the ability rows at the edges, and shares the bar's nested canvas;</item>
    /// <item><see cref="HeroStatusGlowUI"/> — the soft glow of a damaging status at the screen edges, right above the red
    /// damage vignette and with its sprite.</item>
    /// </list>
    /// </summary>
    public static class HeroStatusHudTool
    {
        public const string BADGES_NAME = "StatusBadges";
        public const string GLOW_NAME = "StatusGlow";
        public const float BADGE_SIZE = 52f;
        public const float BIG_BADGE_SIZE = 64f;
        public const float BADGE_SPACING = 6f;
        /// <summary>Gap between the right end of the health bar and the first badge.</summary>
        public const float BAR_GAP = 10f;
        /// <summary>The icon inside the badge, as a share of the badge.</summary>
        public const float ICON_SHARE = 0.62f;
        public const float PLATE_ALPHA = 0.8f;

        public static float BadgesWidth => BIG_BADGE_SIZE * HeroStatusHudUI.MaxBadges +
                                           BADGE_SPACING * (HeroStatusHudUI.MaxBadges - 1);

        [MenuItem("ProjectB/UI/Hero Status HUD (Badges, Glow)")]
        public static void ApplyMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Scene scene = EditorSceneManager.OpenScene(UiRedesignHudTool.GAMEPLAY_SCENE, OpenSceneMode.Single);
            Apply(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[HeroStatusHudTool] Hero status badges and glow built.");
        }

        public static void Apply(Scene scene)
        {
            Transform hpBar = null;
            DamageVignetteUI vignette = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "SafeAreaHUD" && hpBar == null) hpBar = t.Find("HpBar");
                }
                if (vignette == null) vignette = root.GetComponentInChildren<DamageVignetteUI>(true);
            }

            if (hpBar == null) Debug.LogError("[HeroStatusHudTool] SafeAreaHUD/HpBar not found.");
            else BuildBadges(hpBar);

            if (vignette == null) Debug.LogError("[HeroStatusHudTool] DamageVignetteUI not found.");
            else BuildGlow(vignette);

            EditorSceneManager.MarkSceneDirty(scene);
        }

        /// <summary>Three hidden badges right of <paramref name="hpBar"/>; returns the HUD component.</summary>
        public static HeroStatusHudUI BuildBadges(Transform hpBar)
        {
            Transform old = hpBar.Find(BADGES_NAME);
            if (old != null) Object.DestroyImmediate(old.gameObject);

            GameObject root = Go(BADGES_NAME, hpBar);
            root.transform.SetAsLastSibling();
            Place(Rt(root), new Vector2(1f, 0.5f), new Vector2(0f, 0.5f), new Vector2(BAR_GAP, 0f),
                new Vector2(BadgesWidth, BIG_BADGE_SIZE));

            var badges = new RectTransform[HeroStatusHudUI.MaxBadges];
            var rings = new Image[HeroStatusHudUI.MaxBadges];
            var icons = new Image[HeroStatusHudUI.MaxBadges];
            ElementConfig elements = ElementConfig.Default;
            float inset = (1f - ICON_SHARE) * 0.5f;
            for (int i = 0; i < HeroStatusHudUI.MaxBadges; i++)
            {
                GameObject badge = Go("Badge" + i, root.transform);
                Place(Rt(badge), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(BADGE_SIZE * 0.5f + i * (BADGE_SIZE + BADGE_SPACING), 0f), new Vector2(BADGE_SIZE, BADGE_SIZE));

                Image plate = Img(badge.transform, "Plate", UiSprite.Circle, UiColor.SurfaceSunken, PLATE_ALPHA);
                plate.material = null;
                Stretch(Rt(plate));

                // Ring and icon take the element's colour at run time (ElementConfig), so they are not theme-bound.
                Image ring = Img(badge.transform, "Ring", UiSprite.RingThin, UiColor.White, 1f, false, false);
                ring.material = null;
                ring.type = Image.Type.Filled;
                ring.fillMethod = Image.FillMethod.Radial360;
                ring.fillOrigin = (int)Image.Origin360.Top;
                ring.fillClockwise = false;
                ring.fillAmount = 1f;
                Stretch(Rt(ring));

                Image icon = Icon(badge.transform, "Icon", elements.fireIcon, BADGE_SIZE * ICON_SHARE, elements.fireColor);
                RectTransform iconRect = Rt(icon);
                iconRect.anchorMin = new Vector2(inset, inset);
                iconRect.anchorMax = new Vector2(1f - inset, 1f - inset);
                iconRect.offsetMin = Vector2.zero;
                iconRect.offsetMax = Vector2.zero;

                badge.SetActive(false);
                badges[i] = Rt(badge);
                rings[i] = ring;
                icons[i] = icon;
            }

            var ui = root.AddComponent<HeroStatusHudUI>();
            ui.EditorSetup(badges, rings, icons, BADGE_SIZE, BIG_BADGE_SIZE, BADGE_SPACING);
            EditorUtility.SetDirty(ui);
            return ui;
        }

        /// <summary>A full-screen glow right above the damage vignette, with its sprite and anchors; hidden.</summary>
        public static HeroStatusGlowUI BuildGlow(DamageVignetteUI vignette)
        {
            Transform parent = vignette.transform.parent;
            Transform old = parent.Find(GLOW_NAME);
            if (old != null) Object.DestroyImmediate(old.gameObject);

            GameObject go = Go(GLOW_NAME, parent, typeof(Image));
            go.layer = vignette.gameObject.layer;
            go.transform.SetSiblingIndex(vignette.transform.GetSiblingIndex() + 1);
            Stretch(Rt(go));

            Image image = go.GetComponent<Image>();
            Image source = vignette.VignetteImage;
            image.sprite = source != null && source.sprite != null ? source.sprite : Theme.vignetteSprite;
            image.type = Image.Type.Simple;
            image.material = null;
            image.raycastTarget = false;
            image.color = Color.clear;
            image.enabled = false;

            var ui = go.AddComponent<HeroStatusGlowUI>();
            ui.EditorSetup(image);
            EditorUtility.SetDirty(ui);
            return ui;
        }
    }
}
