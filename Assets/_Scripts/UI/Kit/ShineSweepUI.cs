using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// Shine of a celebratory badge (the Game Over NEW BEST pill, author's mockup 16.12.2026): a light streak sweeps across
    /// it now and then — the streak sits under a <see cref="Mask"/> in the badge's shape — and its glints twinkle in turn.
    /// Unscaled time: it plays on the Game Over screen while the game is paused. Nothing allocates per frame.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShineSweepUI : MonoBehaviour
    {
        [Tooltip("The streak; moved across the badge from beyond its left edge to beyond its right edge.")]
        [SerializeField] private RectTransform streak;
        [Tooltip("Glints round the badge: they grow and fade in turn.")]
        [SerializeField] private RectTransform[] glints;

        [SerializeField, Min(0.05f)] private float sweepTime = 0.75f;
        [Tooltip("Pause between sweeps.")]
        [SerializeField, Min(0f)] private float pause = 1.9f;
        [Tooltip("The first sweep waits this long, so it follows the badge's pop-in.")]
        [SerializeField, Min(0f)] private float firstDelay = 0.55f;
        [SerializeField, Min(0.05f)] private float glintPeriod = 1.6f;
        [SerializeField, Range(0f, 1f)] private float glintMinScale = 0.35f;

        private float time;

        private void OnEnable()
        {
            time = -firstDelay;
            Apply();
        }

        private void Update()
        {
            time += Time.unscaledDeltaTime;
            Apply();
        }

        private void Apply()
        {
            if (streak != null)
            {
                var badge = (RectTransform)transform;
                float half = badge.rect.width * 0.5f + streak.rect.width;
                float cycle = sweepTime + pause;
                float t = time < 0f ? 0f : (time % cycle) / sweepTime;
                bool sweeping = time >= 0f && t < 1f;
                float eased = t * t * (3f - 2f * t);
                Vector2 position = streak.anchoredPosition;
                position.x = sweeping ? Mathf.Lerp(-half, half, eased) : -half;
                streak.anchoredPosition = position;
            }

            if (glints == null) return;
            for (int i = 0; i < glints.Length; i++)
            {
                RectTransform glint = glints[i];
                if (glint == null) continue;
                float phase = (Mathf.Max(0f, time) / glintPeriod + i / (float)glints.Length) % 1f;
                float k = Mathf.Sin(phase * Mathf.PI);
                glint.localScale = Vector3.one * Mathf.Lerp(glintMinScale, 1f, k * k);
                glint.localRotation = Quaternion.Euler(0f, 0f, phase * 90f);
            }
        }

#if UNITY_EDITOR
        public void EditorSetup(RectTransform streakRect, RectTransform[] glintRects)
        {
            streak = streakRect;
            glints = glintRects;
        }
#endif
    }
}
