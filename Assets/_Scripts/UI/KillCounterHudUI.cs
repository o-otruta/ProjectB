using UnityEngine;
using TMPro;
using VContainer;
using ProjectB.Core;

namespace ProjectB.UI
{
    /// <summary>
    /// Kill counter pill of the top HUD row (Sprint 13 HUD revision). Polls one int per frame and rewrites the text
    /// only when it changes — Zero-GC. In a dense fight the count changes almost every frame, and each rewrite resizes
    /// the pill and re-batches the HUD canvas, so the text follows at most <see cref="MinRewriteInterval"/> apart.
    /// </summary>
    public sealed class KillCounterHudUI : MonoBehaviour
    {
        [SerializeField] private TMP_Text killsText;

        private RunStatistics runStatistics;
        /// <summary>Seconds (unscaled) between text rewrites; the last count always shows once the interval passes.</summary>
        public const float MinRewriteInterval = 0.2f;

        private readonly char[] buffer = new char[16];
        private int lastDisplayed = int.MinValue;
        private float nextRewriteTime;

        [Inject]
        public void Construct(RunStatistics runStatistics)
        {
            this.runStatistics = runStatistics;
        }

        private void Start()
        {
            // Even throttled, the count changes five times a second in a fight: the counters row (kills and coins) gets
            // its own canvas, so a rewrite re-batches two pills instead of the whole HUD.
            UiCanvasIsolation.IsolateRow(gameObject);
        }

        private void LateUpdate()
        {
            int kills = runStatistics != null ? runStatistics.EnemiesKilled : 0;
            if (kills == lastDisplayed || killsText == null) return;
            float now = Time.unscaledTime;
            // The first value and a reset to zero (new run) show at once; a running count catches up every 0.2 s.
            if (lastDisplayed != int.MinValue && kills > lastDisplayed && now < nextRewriteTime) return;
            nextRewriteTime = now + MinRewriteInterval;
            lastDisplayed = kills;
            int len = UiFormat.WriteGrouped(buffer, 0, kills);
            killsText.SetCharArray(buffer, 0, len);
        }

#if UNITY_EDITOR
        public void EditorSetup(TMP_Text text)
        {
            killsText = text;
        }
#endif
    }
}
