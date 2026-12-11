using ProjectB.Core;
using ProjectB.Data.Enemies;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// Plan 22.1e: what the Game Over screen shows differently after a victory. The title says VICTORY in the theme's
    /// gold instead of the danger red DEFEATED, and a block under the stats names the defeated boss, the fight time and
    /// the victory reward («Victory: +N coins»). <see cref="GameOverUI"/> hides the cause of death and the revive button
    /// itself; everything else (coins, shards, Damage Breakdown, achievements, buttons) is the same screen.
    /// The block is built in code next to the death debrief and hidden on a defeat.
    /// </summary>
    public sealed class VictoryPresenter
    {
        public const float LineSize = 33f;
        public const float HeadlineSize = 36f;

        private readonly GameObject block;
        private readonly TMP_Text boss;
        private readonly TMP_Text fight;
        private readonly TMP_Text reward;

        /// <param name="before">The block goes right before this element of the panel's layout.</param>
        internal VictoryPresenter(RectTransform before)
        {
            UiTheme theme = UiTheme.Current;
            block = new GameObject("Victory", typeof(RectTransform), typeof(VerticalLayoutGroup));
            block.transform.SetParent(before.parent, false);
            block.transform.SetSiblingIndex(before.GetSiblingIndex());
            var layout = block.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 4f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            layout.padding = new RectOffset(0, 0, 0, 10);

            boss = AddText(block.transform, "DefeatedBoss", UiTextStyle.H2, theme.textPrimary, HeadlineSize);
            fight = AddText(block.transform, "BossFight", UiTextStyle.Body, theme.textSecondary, LineSize);
            reward = AddText(block.transform, "VictoryReward", UiTextStyle.H2, theme.gold, HeadlineSize);
            block.SetActive(false);
        }

        public bool IsVisible => block != null && block.activeSelf;
        public string BossLine => boss.text;
        public string FightLine => fight.text;
        public string RewardLine => reward.text;
        public RectTransform Block => block.transform as RectTransform;

        /// <summary>Title of the screen: VICTORY in gold, or DEFEATED in the danger colour.</summary>
        public static void ApplyTitle(TMP_Text title, UiTheme theme, bool victory)
        {
            if (title == null || theme == null) return;
            title.text = victory
                ? Loc.Get("ui.gameover.victory", "VICTORY")
                : Loc.Get("ui.gameover.defeated", "DEFEATED");
            title.color = victory ? theme.gold : theme.danger;
        }

        /// <summary>Fills the block from the run's victory (<see cref="RunStatistics.RecordVictory"/>) and shows it.</summary>
        public void Show(RunStatistics statistics)
        {
            BossData defeated = statistics?.DefeatedBoss;
            int fightSeconds = statistics != null ? Mathf.FloorToInt(statistics.BossFightSeconds) : 0;
            int bonus = statistics != null ? statistics.VictoryBonusCoins : 0;

            SetText(boss, defeated != null ? Loc.Format("ui.gameover.victory_boss", Loc.Name(defeated)) : null);
            SetText(fight, fightSeconds > 0 ? Loc.Format("ui.gameover.boss_fight_time", FormatClock(fightSeconds)) : null);
            SetText(reward, bonus > 0 ? Loc.Format("ui.gameover.victory_reward", bonus) : null);
            block.SetActive(true);
        }

        public void Hide()
        {
            if (block != null) block.SetActive(false);
        }

        internal static string FormatClock(int totalSeconds)
        {
            totalSeconds = Mathf.Max(0, totalSeconds);
            return $"{totalSeconds / 60}:{totalSeconds % 60:00}";
        }

        private static TMP_Text AddText(Transform parent, string name, UiTextStyle style, Color color, float size)
        {
            var textObject = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            textObject.transform.SetParent(parent, false);
            var label = textObject.GetComponent<TextMeshProUGUI>();
            textObject.AddComponent<ThemedText>().Configure(style, setSize: false);
            label.fontSize = size;
            label.color = color;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.raycastTarget = false;
            var element = textObject.GetComponent<LayoutElement>();
            element.minHeight = size * 1.2f;
            element.flexibleWidth = 1f;
            return label;
        }

        private static void SetText(TMP_Text label, string value)
        {
            label.text = value ?? string.Empty;
            label.gameObject.SetActive(!string.IsNullOrEmpty(value));
        }
    }
}
