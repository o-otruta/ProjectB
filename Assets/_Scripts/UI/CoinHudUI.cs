using UnityEngine;
using TMPro;
using VContainer;
using ProjectB.Core;

namespace ProjectB.UI
{
    /// <summary>
    /// Coin counter pill of the top HUD row, next to the kill counter and paced like it: polls one int per frame, and a
    /// running count is rewritten at most <see cref="MinRewriteInterval"/> apart. The magnet pulls coins in bursts of
    /// several a frame; each rewrite lays the text out again and re-batches the counters row. Zero-GC.
    /// </summary>
    public class CoinHudUI : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI coinsText;

        /// <summary>Seconds (unscaled) between text rewrites; the last count always shows once the interval passes.</summary>
        public const float MinRewriteInterval = KillCounterHudUI.MinRewriteInterval;

        private RunStatistics runStatistics;
        private UiCountPacer pacer;
        private readonly char[] buffer = new char[16];

        [Inject]
        public void Construct(RunStatistics runStatistics)
        {
            this.runStatistics = runStatistics;
        }

        private void Start()
        {
            // The counters row (kills and coins) shares one nested canvas: a rewrite re-batches two pills, not the HUD.
            UiCanvasIsolation.IsolateRow(gameObject);
        }

        private void LateUpdate()
        {
            int coins = runStatistics != null ? runStatistics.CoinsEarned : 0;
            // The first value and a drop (new run) show at once; a running count catches up every interval.
            if (coinsText == null || !pacer.ShouldWrite(coins, Time.unscaledTime, MinRewriteInterval)) return;
            // Same digit grouping as the kill counter next to it ("1 912").
            int len = UiFormat.WriteGrouped(buffer, 0, coins);
            coinsText.SetCharArray(buffer, 0, len);
        }

#if UNITY_EDITOR
        public void EditorSetup(TextMeshProUGUI text)
        {
            coinsText = text;
        }
#endif
    }
}
