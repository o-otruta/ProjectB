using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VContainer;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Enemies;

namespace ProjectB.UI
{
    /// <summary>
    /// HUD wave track (UI redesign, variant A): "WAVE ① ② ③ ④ ☠" — the current block of waves, so the player sees
    /// how far the next big fight is. Done waves green, current gold and slightly bigger, upcoming dark. The last node
    /// shows the skull when the block holds the map boss's moment (red, 22.1d2) or a mini-boss moment (orange, 22.1d1)
    /// of the run schedule; the block's waves are mapped to run time by <see cref="LegacyWaveCounter"/>;
    /// otherwise it is a plain node. Replaced by the boss track in 22.1f.
    /// Updates only on <see cref="WaveCompletedEvent"/>; Zero-GC (preallocated nodes, char buffers).
    /// </summary>
    public class WaveTrackUI : MonoBehaviour
    {
        public enum NodeState
        {
            Done = 0,
            Current = 1,
            Upcoming = 2
        }

        [SerializeField] private Image[] nodes = new Image[0];
        [Tooltip("Number labels of nodes[0..n-2]; the last node shows the boss icon instead.")]
        [SerializeField] private TMP_Text[] nodeLabels = new TMP_Text[0];
        [SerializeField] private Image[] connectors = new Image[0];
        [SerializeField] private Image bossIcon;
        [SerializeField, Range(1f, 1.5f)] private float currentScale = 1.22f;

        private WaveManager waveManager;
        private GameEventBus eventBus;
        private RunTimeline timeline;
        private bool isSubscribed;
        private int lastWave = int.MinValue;
        private readonly char[] buffer = new char[8];

        [Inject]
        public void Construct(WaveManager waveManager, GameEventBus eventBus, RunTimeline timeline = null)
        {
            Unsubscribe();
            this.waveManager = waveManager;
            this.eventBus = eventBus;
            this.timeline = timeline;
            if (isActiveAndEnabled) Subscribe();
        }

        private void OnEnable() => Subscribe();
        private void OnDisable() => Unsubscribe();

        private void Subscribe()
        {
            if (eventBus != null && !isSubscribed)
            {
                eventBus.Subscribe<WaveCompletedEvent>(OnWaveCompleted);
                isSubscribed = true;
            }
            lastWave = int.MinValue;
            Refresh(waveManager != null ? waveManager.CurrentWave : 1);
        }

        private void Unsubscribe()
        {
            if (eventBus != null && isSubscribed)
            {
                eventBus.Unsubscribe<WaveCompletedEvent>(OnWaveCompleted);
                isSubscribed = false;
            }
        }

        private void OnWaveCompleted(WaveCompletedEvent evt) => Refresh(evt.NextWave);

        /// <summary>First wave of the block that ends with the next mini-boss / boss wave.</summary>
        public static int GetBlockStart(int wave, int blockSize)
        {
            blockSize = Mathf.Max(1, blockSize);
            wave = Mathf.Max(1, wave);
            return (wave - 1) / blockSize * blockSize + 1;
        }

        public static NodeState GetNodeState(int nodeWave, int currentWave)
        {
            if (nodeWave < currentWave) return NodeState.Done;
            return nodeWave == currentWave ? NodeState.Current : NodeState.Upcoming;
        }

        public void Refresh(int wave)
        {
            if (wave == lastWave || nodes == null || nodes.Length == 0) return;
            lastWave = wave;

            int blockSize = Mathf.Max(1, nodes.Length);
            int start = GetBlockStart(wave, blockSize);
            int blockEnd = start + blockSize - 1;
            // The map's boss by run time (22.1d2): the block whose waves hold its moment ends with the boss mark.
            float blockFrom = WaveStartSeconds(start);
            float blockTo = WaveStartSeconds(blockEnd + 1);
            float bossSeconds = BossSeconds();
            bool blockHasBoss = bossSeconds >= 0f && bossSeconds >= blockFrom && bossSeconds < blockTo;
            bool blockHasMiniBoss = !blockHasBoss && timeline != null
                && timeline.HasBeatBetween(RunBeatKind.MiniBoss, blockFrom, blockTo);
            bool marked = blockHasBoss || blockHasMiniBoss;
            UiTheme theme = UiTheme.Current;

            for (int i = 0; i < nodes.Length; i++)
            {
                Image node = nodes[i];
                if (node == null) continue;
                bool last = i == nodes.Length - 1;
                // The last node always stands for the block's final (mini-)boss wave, even if the block is longer.
                int nodeWave = last ? start + blockSize - 1 : start + i;
                bool visible = last || i < blockSize - 1;
                node.gameObject.SetActive(visible);
                if (!visible) continue;

                NodeState state = GetNodeState(nodeWave, wave);
                Color fill;
                if (last && marked) fill = state == NodeState.Upcoming ? (blockHasBoss ? theme.danger : theme.warning) : (state == NodeState.Current ? theme.gold : theme.xpFill);
                else fill = state == NodeState.Done ? theme.xpFill : state == NodeState.Current ? theme.gold : theme.surfaceRaised;
                node.color = fill;
                float s = state == NodeState.Current ? currentScale : 1f;
                node.rectTransform.localScale = new Vector3(s, s, 1f);

                if (!last && i < nodeLabels.Length && nodeLabels[i] != null)
                {
                    int len = UiFormat.WriteInt(buffer, 0, nodeWave);
                    nodeLabels[i].SetCharArray(buffer, 0, len);
                    nodeLabels[i].color = state == NodeState.Upcoming ? theme.textSecondary : theme.background;
                }
                if (last && bossIcon != null)
                {
                    bossIcon.enabled = marked;
                    bossIcon.color = state == NodeState.Upcoming ? theme.white : theme.background;
                }
            }

            for (int i = 0; i < connectors.Length; i++)
            {
                if (connectors[i] == null) continue;
                bool visible = i < Mathf.Min(blockSize, nodes.Length) - 1;
                connectors[i].gameObject.SetActive(visible);
                connectors[i].color = start + i < wave ? theme.xpFill : theme.outline;
            }

            if (Application.isPlaying && wave > 1) UiTween.Punch(transform, 0.08f, 0.3f);
        }

        private float WaveStartSeconds(int wave)
        {
            if (waveManager != null) return waveManager.WaveCounter.WaveStartSeconds(wave);
            return Mathf.Max(0, wave - 1) * LegacyWaveCounter.FallbackWaveSeconds;
        }

        private float BossSeconds()
        {
            ProjectB.Data.Enemies.RunScheduleConfig schedule = timeline != null ? timeline.Schedule
                : waveManager != null ? waveManager.Scaling.Schedule : null;
            return schedule != null && schedule.boss != null ? Mathf.Max(0f, schedule.bossTimeSeconds) : -1f;
        }

#if UNITY_EDITOR
        public void EditorSetup(Image[] trackNodes, TMP_Text[] labels, Image[] links, Image boss)
        {
            nodes = trackNodes;
            nodeLabels = labels;
            connectors = links;
            bossIcon = boss;
        }
#endif
    }
}
