using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.Meta;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    internal sealed class GameOverDebrief
    {
        private const float ProgressWidth = 420f;
        private const float ProgressHeight = 10f;
        private const int ProgressBottomGap = 14;

        private readonly TMP_Text cause;
        private readonly TMP_Text tip;
        private readonly TMP_Text nearMiss;
        private readonly TMP_Text goal;
        private readonly Image progress;
        private readonly RectTransform block;

        /// <summary>The debrief's own layout block (22.1e: the victory block goes right before it).</summary>
        internal RectTransform Block => block;

        public GameOverDebrief(RectTransform before)
        {
            UiTheme theme = UiTheme.Current;
            var blockObject = new GameObject("Debrief", typeof(RectTransform), typeof(VerticalLayoutGroup));
            block = (RectTransform)blockObject.transform;
            block.SetParent(before.parent, false);
            block.SetSiblingIndex(before.GetSiblingIndex());
            var layout = blockObject.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 4f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            // Texts stretch via flexibleWidth; the progress track keeps its own width and stays centred.
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            layout.padding = new RectOffset(0, 0, 0, ProgressBottomGap);

            cause = AddText(block, "Cause", theme.bodyBoldFont, theme.textPrimary, 36f);
            tip = AddText(block, "Tip", theme.bodyFont, theme.textSecondary, 33f);
            nearMiss = AddText(block, "NearMiss", theme.bodyFont, theme.textPrimary, 33f);
            goal = AddText(block, "UpgradeGoal", theme.bodyFont, theme.gold, 33f);

            var trackObject = new GameObject("UpgradeProgress", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            trackObject.transform.SetParent(block, false);
            var trackLayout = trackObject.GetComponent<LayoutElement>();
            trackLayout.minHeight = ProgressHeight;
            trackLayout.preferredWidth = ProgressWidth;
            trackLayout.flexibleWidth = 0f;
            Image track = trackObject.GetComponent<Image>();
            track.color = theme.surfaceRaised;
            track.raycastTarget = false;

            var fillObject = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillObject.transform.SetParent(track.transform, false);
            progress = fillObject.GetComponent<Image>();
            progress.color = theme.gold;
            progress.raycastTarget = false;
            progress.rectTransform.anchorMin = Vector2.zero;
            progress.rectTransform.offsetMin = Vector2.zero;
        }

        /// <summary>
        /// Cause of death, its tip and the "almost" line (22.1f: by run time — the living boss's health, the time to the
        /// boss, the time to the record; see <see cref="GameOverUI.GetNearMissText"/>). No "almost" line on the first run.
        /// </summary>
        public void SetDeath(DeathTipCatalog catalog, string sourceId, bool firstRun, EnemySpawner waves,
            float runSeconds, float bossSeconds, float recordSeconds, float nearBossSeconds, float nearRecordSeconds)
        {
            var (nameKey, tipKey) = catalog.Resolve(sourceId);
            SetText(cause, Loc.Format("ui.gameover.cause", Loc.Get(nameKey)));
            SetText(tip, string.IsNullOrEmpty(tipKey) ? null : Loc.Get(tipKey));

            BossData boss = null;
            float remaining = 0f;
            if (!firstRun && waves != null)
            {
                foreach (EnemyBase enemy in waves.Registry.Enemies)
                {
                    if (enemy == null || enemy.IsDead || !enemy.IsBoss || enemy.MaxHp <= 0 ||
                        !(enemy.EnemyData is BossData data)) continue;
                    float fraction = (float)enemy.CurrentHp / enemy.MaxHp;
                    if (boss != null && fraction >= remaining) continue;
                    boss = data;
                    remaining = fraction;
                }
            }
            SetText(nearMiss, firstRun ? null : GameOverUI.GetNearMissText(Loc.Name(boss), remaining, runSeconds,
                bossSeconds, recordSeconds, nearBossSeconds, nearRecordSeconds));
        }

        /// <summary>22.1e victory: no cause of death, tip or near miss; the upgrade goal stays.</summary>
        public void ClearDeath()
        {
            SetText(cause, null);
            SetText(tip, null);
            SetText(nearMiss, null);
        }

        /// <summary>Goal line: the cheapest open round star of the Constellation (Sprint 21.6).</summary>
        public void SetGoal(TalentTreeManager talentTree, int coins)
        {
            int cost = -1;
            TalentNodeData upgrade = talentTree?.GetCheapestLeveled(out cost);
            bool showProgress = upgrade != null && coins < cost;
            SetText(goal, upgrade == null ? null : showProgress
                ? Loc.Format("ui.gameover.goal_coins", cost - coins, Loc.Name(upgrade))
                : Loc.Format("ui.gameover.goal_ready", Loc.Name(upgrade)));
            progress.transform.parent.gameObject.SetActive(showProgress);
            if (showProgress)
            {
                progress.rectTransform.anchorMax = new Vector2(Mathf.Clamp01((float)coins / cost), 1f);
                progress.rectTransform.offsetMax = Vector2.zero;
            }
        }

        private static TMP_Text AddText(Transform parent, string name, TMP_FontAsset font, Color color, float size)
        {
            var textObject = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            textObject.transform.SetParent(parent, false);
            var label = textObject.GetComponent<TextMeshProUGUI>();
            if (font != null) label.font = font;
            label.fontSize = size;
            label.color = color;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            var element = textObject.GetComponent<LayoutElement>();
            element.minHeight = size * 1.15f;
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
