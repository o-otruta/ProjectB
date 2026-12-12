using UnityEngine;
using TMPro;
using VContainer;
using ProjectB.Core;

namespace ProjectB.UI
{
    /// <summary>
    /// The big run timer at the top of the HUD (plan 22.1f): "07:42" of the run's combat seconds (<see cref="RunClock"/>).
    /// The run has no waves any more, so the timer is the main element; the bar to the boss under it is
    /// <see cref="BossTrackUI"/>. The text is written only when the shown second changes, without allocations.
    /// </summary>
    public class RunTimerHudUI : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI timerText;

        private RunClock runClock;
        private readonly char[] buffer = new char[16];
        private int lastShownSeconds = int.MinValue;

        public int LastShownSeconds => lastShownSeconds;

        [Inject]
        public void Construct(RunClock runClock)
        {
            this.runClock = runClock;
            lastShownSeconds = int.MinValue;
            Refresh();
        }

        private void OnEnable()
        {
            lastShownSeconds = int.MinValue;
            Refresh();
        }

        private void Update()
        {
            Refresh();
        }

        /// <summary>Writes "MM:SS" when the shown second changes. Zero-GC.</summary>
        public void Refresh()
        {
            if (runClock == null || timerText == null) return;
            int seconds = Mathf.FloorToInt(runClock.Seconds);
            if (seconds == lastShownSeconds) return;
            lastShownSeconds = seconds;
            int len = UiFormat.WriteClock(buffer, 0, seconds);
            timerText.SetCharArray(buffer, 0, len);
        }

#if UNITY_EDITOR
        public void EditorSetup(TextMeshProUGUI timer)
        {
            timerText = timer;
        }
#endif
    }
}
