using System.Collections.Generic;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// Achievements unlocked this run, as the last section of the Game Over "RUN STATS" panel (author 16.12.2026): their
    /// number by the header, then a row per achievement in the panel's row style — medal, title on the left, reward on
    /// the right. The panel's body scrolls as a whole (<see cref="AdaptiveScrollHeight"/>). Rows are built when the
    /// screen opens, not per frame.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RunAchievementsList : MonoBehaviour
    {
        [SerializeField] private RectTransform container;
        [SerializeField] private TMP_Text countText;
        [SerializeField, Min(1f)] private float rowHeight = 44f;
        [Tooltip("Pixels per unit multiplier of the row sprite (its art is drawn at 2 px per unit).")]
        [SerializeField, Min(0.01f)] private float rowSpriteScale = 2f;
        [SerializeField, Min(1f)] private float iconSize = 30f;
        [SerializeField, Min(0.1f)] private float textScale = 0.82f;

        private readonly List<GameObject> rows = new List<GameObject>();

        public int Count => rows.Count;

        /// <summary>Rebuilds the rows; the section hides itself when nothing was unlocked.</summary>
        public void Show(IReadOnlyList<AchievementData> unlocks, AbilityCatalog abilityCatalog, HeroCatalog heroCatalog)
        {
            Clear();
            if (unlocks != null && container != null)
            {
                for (int i = 0; i < unlocks.Count; i++)
                {
                    if (unlocks[i] == null) continue;
                    GameObject row = CreateRow(unlocks[i], abilityCatalog, heroCatalog, rowHeight, iconSize, textScale, rowSpriteScale);
                    row.transform.SetParent(container, false);
                    rows.Add(row);
                }
            }
            if (countText != null) countText.SetText("{0}", rows.Count);
            gameObject.SetActive(rows.Count > 0);
        }

        public void Clear()
        {
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i] == null) continue;
                // Destroy waits for the frame's end: hide now, so the panel's height counts only the new rows.
                rows[i].SetActive(false);
                Destroy(rows[i]);
            }
            rows.Clear();
        }

        /// <summary>A row in the run stats style: the medal, the achievement's title and its reward in gold.</summary>
        public static GameObject CreateRow(AchievementData ach, AbilityCatalog abilityCatalog, HeroCatalog heroCatalog,
            float height = 44f, float iconSize = 30f, float textScale = 0.82f, float spriteScale = 2f)
        {
            UiTheme theme = UiTheme.Current;
            var row = new GameObject($"Unlocked_{ach.id}", typeof(RectTransform), typeof(Image), typeof(LayoutElement),
                typeof(HorizontalLayoutGroup));
            var le = row.GetComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;

            var plate = row.GetComponent<Image>();
            plate.sprite = theme.statRowSprite;
            plate.type = theme.statRowSprite != null ? Image.Type.Sliced : Image.Type.Simple;
            plate.pixelsPerUnitMultiplier = spriteScale;
            plate.color = theme.statRowAchievement;
            plate.raycastTarget = false;

            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(16, 22, 0, 0);
            layout.spacing = 12f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            iconGo.transform.SetParent(row.transform, false);
            var icon = iconGo.GetComponent<Image>();
            icon.sprite = theme.medalSprite;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            var iconLe = iconGo.GetComponent<LayoutElement>();
            iconLe.minWidth = iconLe.preferredWidth = iconSize;
            iconLe.minHeight = iconLe.preferredHeight = iconSize;

            TMP_Text title = Label(row.transform, "Title", Loc.Title(ach), theme.textPrimary, TextAlignmentOptions.MidlineLeft, textScale);
            title.overflowMode = TextOverflowModes.Ellipsis;
            title.GetComponent<LayoutElement>().flexibleWidth = 1f;

            string reward = RewardDisplayFormatter.FormatReward(ach, abilityCatalog, heroCatalog);
            if (!string.IsNullOrEmpty(reward))
            {
                Label(row.transform, "Reward", reward, theme.gold, TextAlignmentOptions.MidlineRight, textScale);
            }
            return row;
        }

        private static TMP_Text Label(Transform parent, string name, string text, Color color, TextAlignmentOptions align, float scale)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.alignment = align;
            tmp.color = color;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.raycastTarget = false;
            go.AddComponent<ThemedText>().Configure(UiTextStyle.Body, scale);
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = tmp.fontSize * 1.25f;
            return tmp;
        }
    }
}
