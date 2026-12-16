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
        /// <summary>The tip's ornament halves (<c>—«</c> and <c>»—</c>, mockup 16.12.2026): preferred and narrowest width, height.</summary>
        private const float OrnamentWidth = 150f;
        private const float OrnamentMinWidth = 84f;
        private const float OrnamentHeight = 32f;
        private const float InfoIconSize = 38f;
        private const float TipRowSpacing = 14f;
        /// <summary>The tip text never gets narrower than this; past it the ornaments shrink.</summary>
        private const float TipMinWidth = 320f;
        /// <summary>Texture pixels per reference unit of the ornament sprites (<c>TipOrnamentSpec.Scale</c>).</summary>
        private const float OrnamentScale = 2f;

        private readonly TMP_Text cause;
        private readonly TMP_Text tip;
        private readonly GameObject tipRow;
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
            // A turn of the phone with the screen open: the wrapped tip is fitted to the new width.
            blockObject.AddComponent<WidthChangeNotifier>().WidthChanged += FitTip;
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
            tip = AddTipRow(block, theme, out tipRow);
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
            SetTip(string.IsNullOrEmpty(tipKey) ? null : Loc.Get(tipKey));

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
            SetTip(null);
            SetText(nearMiss, null);
        }

        /// <summary>
        /// Goal line: how many coins are missing for the cheapest open round star of the Constellation (Sprint 21.6).
        /// Once it is affordable the line is gone: no "Available to buy" (author 16.12.2026).
        /// </summary>
        public void SetGoal(TalentTreeManager talentTree, int coins)
        {
            int cost = -1;
            TalentNodeData upgrade = talentTree?.GetCheapestLeveled(out cost);
            bool showProgress = upgrade != null && coins < cost;
            SetText(goal, showProgress ? Loc.Format("ui.gameover.goal_coins", cost - coins, Loc.Name(upgrade)) : null);
            progress.transform.parent.gameObject.SetActive(showProgress);
            if (showProgress)
            {
                progress.rectTransform.anchorMax = new Vector2(Mathf.Clamp01((float)coins / cost), 1f);
                progress.rectTransform.offsetMax = Vector2.zero;
            }
        }

        /// <summary>
        /// The tip line by the mockup: <c>—« (i) tip »—</c>. The ornaments and the icon hug the text; a long tip wraps,
        /// and past <see cref="TipMinWidth"/> the ornaments give way down to <see cref="OrnamentMinWidth"/>.
        /// </summary>
        private static TMP_Text AddTipRow(Transform parent, UiTheme theme, out GameObject row)
        {
            row = new GameObject("TipRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = TipRowSpacing;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            row.GetComponent<LayoutElement>().flexibleWidth = 1f;

            AddOrnament(row.transform, "OrnamentLeft", theme, true);
            var info = new GameObject("Info", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            info.transform.SetParent(row.transform, false);
            Image infoImage = info.GetComponent<Image>();
            infoImage.sprite = theme.infoSprite;
            infoImage.preserveAspect = true;
            infoImage.color = theme.textSecondary;
            infoImage.raycastTarget = false;
            var infoLayout = info.GetComponent<LayoutElement>();
            infoLayout.minWidth = infoLayout.preferredWidth = InfoIconSize;
            infoLayout.minHeight = infoLayout.preferredHeight = InfoIconSize;

            TMP_Text text = AddText(row.transform, "Tip", theme.bodyFont, theme.textSecondary, 33f);
            var textLayout = text.GetComponent<LayoutElement>();
            textLayout.flexibleWidth = 0f;
            textLayout.minWidth = TipMinWidth;
            AddOrnament(row.transform, "OrnamentRight", theme, false);
            return text;
        }

        private static void AddOrnament(Transform row, string name, UiTheme theme, bool mirrored)
        {
            var ornament = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            ornament.transform.SetParent(row, false);
            // Mirrored in place: the sprite is the right half, chevrons next to the text and the line fading outward.
            if (mirrored) ornament.transform.localScale = new Vector3(-1f, 1f, 1f);
            Image image = ornament.GetComponent<Image>();
            image.sprite = theme.tipOrnamentSprite;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = OrnamentScale;
            image.color = UiTheme.WithAlpha(theme.textSecondary, 0.85f);
            image.raycastTarget = false;
            var element = ornament.GetComponent<LayoutElement>();
            element.minWidth = OrnamentMinWidth;
            element.preferredWidth = OrnamentWidth;
            element.minHeight = element.preferredHeight = OrnamentHeight;
        }

        /// <summary>
        /// Sets the tip; a tip that wraps gets a box as wide as its widest line, so the icon and the ornaments hug the
        /// text instead of standing off at the ends of a wide box (portrait).
        /// </summary>
        private void SetTip(string value)
        {
            SetText(tip, value);
            tip.gameObject.SetActive(true);
            tipRow.SetActive(!string.IsNullOrEmpty(value));
            FitTip();
        }

        private void FitTip()
        {
            var element = tip.GetComponent<LayoutElement>();
            element.preferredWidth = -1f;
            element.minWidth = TipMinWidth;
            if (!tipRow.activeInHierarchy || block.parent == null) return;

            var area = (RectTransform)block.parent;
            LayoutRebuilder.ForceRebuildLayoutImmediate(area);
            tip.ForceMeshUpdate();
            TMP_TextInfo info = tip.textInfo;
            if (info.lineCount <= 1) return;
            float widest = 0f;
            for (int i = 0; i < info.lineCount; i++)
            {
                Extents extents = info.lineInfo[i].lineExtents;
                widest = Mathf.Max(widest, extents.max.x - extents.min.x);
            }
            // Min too: the wrapped lines must keep their box, the ornaments give way instead.
            element.minWidth = element.preferredWidth = Mathf.Max(TipMinWidth, Mathf.Ceil(widest) + 4f);
            LayoutRebuilder.ForceRebuildLayoutImmediate(area);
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
