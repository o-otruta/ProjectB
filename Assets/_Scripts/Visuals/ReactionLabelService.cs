using System;
using ProjectB.Core;
using ProjectB.Elements;
using TMPro;
using UnityEngine;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Sprint 21.7e: which reaction labels may appear — at most <see cref="ReactionConfig.labelMaxOnScreen"/> on
    /// screen, and the same label not again within <see cref="ReactionConfig.labelRepeatRadius"/> metres for
    /// <see cref="ReactionConfig.labelRepeatInterval"/> seconds. Pure C#, no allocations.
    /// </summary>
    public sealed class ReactionLabelBudget
    {
        private struct Recent
        {
            public ReactionId Reaction;
            public bool Staggered;
            public float X;
            public float Z;
            public float Time;
        }

        private readonly Recent[] recent = new Recent[16];
        private int recentCount;
        private int recentNext;

        public bool TryAccept(ReactionId reaction, bool staggered, Vector3 position, float time, int activeCount,
            ReactionConfig config)
        {
            if (reaction == ReactionId.None || config == null) return false;
            if (activeCount >= Mathf.Max(1, config.labelMaxOnScreen)) return false;

            float radiusSq = config.labelRepeatRadius * config.labelRepeatRadius;
            for (int i = 0; i < recentCount; i++)
            {
                ref readonly Recent r = ref recent[i];
                if (r.Reaction != reaction || r.Staggered != staggered) continue;
                if (time - r.Time >= config.labelRepeatInterval) continue;
                float dx = r.X - position.x;
                float dz = r.Z - position.z;
                if (dx * dx + dz * dz <= radiusSq) return false;
            }

            recent[recentNext] = new Recent
            {
                Reaction = reaction, Staggered = staggered, X = position.x, Z = position.z, Time = time
            };
            recentNext = (recentNext + 1) % recent.Length;
            if (recentCount < recent.Length) recentCount++;
            return true;
        }

        public void Clear()
        {
            recentCount = 0;
            recentNext = 0;
        }
    }

    /// <summary>
    /// Sprint 21.7e: short upper-case words where a reaction happens (EXPLOSION!, STEAM, FREEZE…). Eight pooled TMP
    /// labels on the popup canvas in the <c>Number</c> preset (hard shadow), coloured per reaction: pop in over
    /// <see cref="ReactionConfig.labelScaleInTime"/>, rise <see cref="ReactionConfig.labelRise"/> and fade over
    /// <see cref="ReactionConfig.labelLifetime"/>. Localised strings are cached per language, so a label costs no
    /// allocation. Owned and ticked by <see cref="VfxFeedbackManager"/>, which hides the canvas under modal UI.
    /// </summary>
    public sealed class ReactionLabelService : IDisposable
    {
        public const int POOL_SIZE = 8;

        private sealed class Label
        {
            public RectTransform Rect;
            public TextMeshProUGUI Text;
            public Vector3 Start;
            public float Elapsed;
            public bool Active;
        }

        private readonly Label[] labels = new Label[POOL_SIZE];
        private readonly string[] texts = new string[ReactionIds.Count];
        private readonly ReactionLabelBudget budget = new ReactionLabelBudget();
        private readonly ReactionConfig config;
        private string staggerText;
        private float clock;
        private LocalizationService localization;

        public int ActiveCount { get; private set; }
        public ReactionLabelBudget Budget => budget;

        public ReactionLabelService(Transform canvas, ReactionConfig config)
        {
            this.config = config != null ? config : ReactionConfig.Default;
            for (int i = 0; i < labels.Length; i++) labels[i] = CreateLabel(canvas, i);
            RefreshTexts();
            // Unsubscribe from the same instance later, even if Current is replaced meanwhile (tests do that).
            localization = LocalizationService.Current;
            localization.LanguageChanged += RefreshTexts;
        }

        public void Dispose()
        {
            if (localization != null) localization.LanguageChanged -= RefreshTexts;
            localization = null;
        }

        /// <summary>The text a label of this reaction shows (cached for the current language).</summary>
        public string GetText(ReactionId reaction, bool staggered)
        {
            if (staggered) return staggerText;
            int index = (int)reaction;
            return index > 0 && index < texts.Length ? texts[index] : string.Empty;
        }

        /// <summary>
        /// Shows a label at <paramref name="worldPosition"/> unless the budget refuses it. <paramref name="keepOut"/>
        /// moves the start point out of the hero and HP-bar zone (the damage number zone).
        /// </summary>
        public bool TrySpawn(ReactionId reaction, bool staggered, Vector3 worldPosition, Camera camera,
            DamageNumberDisplayModel keepOut)
        {
            if (!budget.TryAccept(reaction, staggered, worldPosition, clock, ActiveCount, config)) return false;
            Label label = FindFree();
            if (label == null) return false;

            Vector3 start = worldPosition + Vector3.up * config.labelHeight;
            if (keepOut != null)
            {
                start = keepOut.PushOutOfHeroZone(start, Vector3.right);
                start = keepOut.PushOutOfHeroScreenBox(start);
            }

            ReactionLook look = config.GetLook(reaction);
            label.Start = start;
            label.Elapsed = 0f;
            label.Active = true;
            label.Text.text = GetText(reaction, staggered);
            label.Text.color = look.color;
            label.Rect.gameObject.SetActive(true);
            ActiveCount++;
            Place(label, camera);
            return true;
        }

        public void Tick(float deltaTime, Camera camera)
        {
            if (deltaTime <= 0f) return;
            clock += deltaTime;
            if (ActiveCount == 0) return;

            float life = Mathf.Max(0.2f, config.labelLifetime);
            for (int i = 0; i < labels.Length; i++)
            {
                Label label = labels[i];
                if (!label.Active) continue;
                label.Elapsed += deltaTime;
                if (label.Elapsed >= life)
                {
                    Release(label);
                    continue;
                }
                Place(label, camera);
            }
        }

        public void Clear()
        {
            for (int i = 0; i < labels.Length; i++)
            {
                if (labels[i].Active) Release(labels[i]);
            }
            budget.Clear();
        }

        private void Place(Label label, Camera camera)
        {
            float life = Mathf.Max(0.2f, config.labelLifetime);
            float t = Mathf.Clamp01(label.Elapsed / life);
            float rise = 1f - (1f - t) * (1f - t);
            Vector3 world = label.Start + Vector3.up * (config.labelRise * rise);

            float popTime = Mathf.Max(0.01f, config.labelScaleInTime);
            float scale = label.Elapsed < popTime
                ? Mathf.Lerp(0.55f, 1.12f, label.Elapsed / popTime)
                : Mathf.Lerp(1.12f, 1f, Mathf.Clamp01((label.Elapsed - popTime) / popTime));
            label.Rect.localScale = new Vector3(scale, scale, 1f);

            // Renderer alpha, not Text.color: a colour change makes TextMeshPro lay the label out again every frame.
            ProjectB.UI.UiAlpha.SetText(label.Text, t > 0.65f ? Mathf.Lerp(1f, 0f, (t - 0.65f) / 0.35f) : 1f);

            if (camera == null) return;
            Vector3 screen = camera.WorldToScreenPoint(world);
            bool visible = screen.z > 0f;
            if (label.Text.enabled != visible) label.Text.enabled = visible;
            if (visible) label.Rect.position = new Vector3(screen.x, screen.y, 0f);
        }

        private Label FindFree()
        {
            for (int i = 0; i < labels.Length; i++)
            {
                if (!labels[i].Active) return labels[i];
            }
            return null;
        }

        private void Release(Label label)
        {
            label.Active = false;
            label.Rect.gameObject.SetActive(false);
            ActiveCount = Mathf.Max(0, ActiveCount - 1);
        }

        private void RefreshTexts()
        {
            for (int i = 1; i < texts.Length; i++)
            {
                var reaction = (ReactionId)i;
                texts[i] = Loc.Get(ReactionIds.LabelKey(reaction), ReactionIds.Id(reaction).ToUpperInvariant());
            }
            staggerText = Loc.Get("reaction.stagger.label", "STAGGER");
        }

        private Label CreateLabel(Transform canvas, int index)
        {
            var go = new GameObject("ReactionLabel_" + index, typeof(RectTransform));
            go.transform.SetParent(canvas, false);
            go.layer = canvas.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(560f, 80f);

            var text = go.AddComponent<TextMeshProUGUI>();
            text.alignment = TextAlignmentOptions.Center;
            text.fontSize = config.labelFontSize;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            ProjectB.UI.UiTheme theme = ProjectB.UI.UiTheme.Current;
            if (theme.displayFont != null) text.font = theme.displayFont;
            if (theme.numberMaterial != null) text.fontSharedMaterial = theme.numberMaterial;
            text.text = "THERMAL SHOCK!"; // reserve the TMP buffers up front
            go.SetActive(false);
            return new Label { Rect = rect, Text = text };
        }
    }
}
