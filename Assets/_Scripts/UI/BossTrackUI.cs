using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using VContainer;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;

namespace ProjectB.UI
{
    /// <summary>
    /// The bar to the map's boss under the run timer (plan 22.1f, replaces the wave track): it runs from 0:00 to the boss's
    /// arrival (<see cref="MapBossDirector.BossSeconds"/>), a runner shows the run time (<see cref="RunClock"/>), small
    /// diamonds stand at the schedule's mini-boss moments (<see cref="RunScheduleConfig.miniBossSeconds"/>; author
    /// 16.12.2026) and the skull at the end is the boss. A diamond still ahead is <see cref="UiTheme.warning"/> on the
    /// empty track; a passed one is dark on the gold fill. Outside the horde phase (the boss fight, the victory) the bar steps aside for the boss's HP bar;
    /// a run without a boss shows no bar. The fill and the runner move only when the edge crosses a screen pixel, so the
    /// canvas is not rebuilt every frame; nothing allocates per frame. A sliced fill (<c>kit_bar_fill_round</c>) grows by
    /// width, so its round ends stay inside the frame's round ends; a filled image is cut by <see cref="Image.fillAmount"/>.
    /// Reaching a boss moment plays <see cref="BossTrackPingUI"/> on it.
    /// </summary>
    public class BossTrackUI : MonoBehaviour
    {
        [Tooltip("Everything the bar draws; hidden outside the horde phase.")]
        [SerializeField] private GameObject content;
        [Tooltip("Fill from 0:00 to the boss: a sliced image stretched over the bar and grown by width, or a horizontal filled image.")]
        [SerializeField] private Image fill;
        [SerializeField] private RectTransform runner;
        [Tooltip("Mini-boss diamond on the bar; copies are made for every mini-boss moment of the schedule.")]
        [SerializeField] private Image markTemplate;
        [Tooltip("Ping that closes on a boss moment when the run reaches it (author 16.12.2026).")]
        [SerializeField] private BossTrackPingUI ping;

        private RunClock clock;
        private MapBossDirector director;
        private readonly List<Image> marks = new List<Image>(4);
        private readonly List<float> markSeconds = new List<float>(4);
        private float laidOutForBossSeconds = float.NaN;
        private RunScheduleConfig laidOutForSchedule;
        private float shownFraction = -1f;
        private int passedMarks = -1;
        private bool visible = true;
        private bool wasHorde;

        /// <summary>The bar is shown (the horde phase of a run with a boss).</summary>
        public bool IsShowing => visible && content != null && content.activeSelf;
        /// <summary>Where the runner stands, 0..1 of the way to the boss (in whole screen pixels).</summary>
        public float RunnerFraction => shownFraction < 0f ? 0f : shownFraction;
        public int MarkCount => markSeconds.Count;
        public float GetMarkSeconds(int index) => markSeconds[index];
        public float GetMarkFraction(int index) => marks[index].rectTransform.anchorMin.x;
        public bool IsMarkPassed(int index) => index < passedMarks;

        [Inject]
        public void Construct(RunClock clock, MapBossDirector director)
        {
            this.clock = clock;
            this.director = director;
            laidOutForBossSeconds = float.NaN;
            Refresh();
        }

        private void OnEnable()
        {
            shownFraction = -1f;
            passedMarks = -1;
            Refresh();
        }

        private void LateUpdate()
        {
            if (ping != null) ping.Tick(Time.deltaTime);
            Refresh();
        }

        /// <summary>Share of the way from 0:00 to the boss's arrival (0 without a boss).</summary>
        public static float Progress(float seconds, float bossSeconds)
        {
            return bossSeconds > 0f ? Mathf.Clamp01(seconds / bossSeconds) : 0f;
        }

        /// <summary>
        /// One step: hides the bar outside the horde phase, else moves the fill and the runner by whole pixels. Reaching a
        /// mini-boss moment pings its mark; the boss's arrival pings the badge, and the bar steps aside once that ping is
        /// over. A bar that first shows past a moment (a restored run) does not ping it.
        /// </summary>
        public void Refresh()
        {
            float bossSeconds = director != null ? director.BossSeconds : -1f;
            bool hasBoss = clock != null && director != null && bossSeconds > 0f;
            bool horde = hasBoss && director.Phase == RunPhase.Horde;
            if (wasHorde && hasBoss && director.Phase == RunPhase.Boss && visible && ping != null)
            {
                ShowFraction(1f);
                ping.Play(1f, true);
            }
            wasHorde = horde;
            bool show = horde || (hasBoss && ping != null && ping.IsPlayingBoss);
            SetVisible(show);
            if (!horde) return;

            RunScheduleConfig schedule = director.Schedule;
            if (bossSeconds != laidOutForBossSeconds || schedule != laidOutForSchedule) LayOutMarks(schedule, bossSeconds);

            float seconds = clock.Seconds;
            float steps = FillSteps();
            ShowFraction(Mathf.Round(Progress(seconds, bossSeconds) * steps) / steps);

            int passed = 0;
            for (int i = 0; i < markSeconds.Count; i++)
            {
                if (seconds >= markSeconds[i]) passed++;
            }
            if (passed != passedMarks)
            {
                if (passedMarks >= 0 && passed > passedMarks && ping != null) ping.Play(GetMarkFraction(passed - 1), false);
                passedMarks = passed;
                UiTheme theme = UiTheme.Current;
                for (int i = 0; i < marks.Count; i++)
                {
                    if (marks[i] != null) marks[i].color = i < passed ? theme.background : theme.warning;
                }
            }
        }

        private void ShowFraction(float fraction)
        {
            if (fraction == shownFraction) return;
            shownFraction = fraction;
            if (fill != null) ShowFill(fraction);
            if (runner != null)
            {
                runner.anchorMin = new Vector2(fraction, runner.anchorMin.y);
                runner.anchorMax = new Vector2(fraction, runner.anchorMax.y);
            }
        }

        private float FillSteps()
        {
            if (fill == null) return 1000f;
            if (fill.type == Image.Type.Filled) return UiFill.PixelSteps(fill);
            var bar = fill.rectTransform.parent as RectTransform;
            return UiFill.PixelSteps(bar != null ? bar.rect.width : fill.rectTransform.rect.width, fill.canvas);
        }

        private void ShowFill(float fraction)
        {
            if (fill.type == Image.Type.Filled)
            {
                fill.fillAmount = fraction;
                return;
            }
            // The fill's rect runs from the bar's start to the runner, which hides its round right end.
            RectTransform rect = fill.rectTransform;
            rect.anchorMax = new Vector2(fraction, rect.anchorMax.y);
            fill.enabled = fraction > 0f;
        }

        private void SetVisible(bool show)
        {
            if (visible == show) return;
            visible = show;
            if (content != null) content.SetActive(show);
            if (!show && ping != null) ping.Stop();
            if (show)
            {
                shownFraction = -1f;
                passedMarks = -1;
            }
        }

        /// <summary>Puts a mark at every mini-boss moment before the boss. Runs once per schedule, not per frame.</summary>
        private void LayOutMarks(RunScheduleConfig schedule, float bossSeconds)
        {
            laidOutForBossSeconds = bossSeconds;
            laidOutForSchedule = schedule;
            markSeconds.Clear();
            float[] moments = schedule != null ? schedule.miniBossSeconds : null;
            if (moments != null)
            {
                for (int i = 0; i < moments.Length; i++)
                {
                    if (moments[i] > 0f && moments[i] < bossSeconds) markSeconds.Add(moments[i]);
                }
            }
            markSeconds.Sort();

            if (markTemplate == null) return;
            if (marks.Count == 0) marks.Add(markTemplate);
            while (marks.Count < markSeconds.Count)
            {
                Image copy = Instantiate(markTemplate, markTemplate.transform.parent);
                copy.name = markTemplate.name;
                marks.Add(copy);
            }
            for (int i = 0; i < marks.Count; i++)
            {
                bool used = i < markSeconds.Count;
                marks[i].gameObject.SetActive(used);
                if (!used) continue;
                float x = Progress(markSeconds[i], bossSeconds);
                RectTransform rect = marks[i].rectTransform;
                rect.anchorMin = new Vector2(x, rect.anchorMin.y);
                rect.anchorMax = new Vector2(x, rect.anchorMax.y);
            }
            if (runner != null) runner.SetAsLastSibling();
            if (ping != null && runner != null && ping.transform.parent == runner.parent) ping.transform.SetAsLastSibling();
            passedMarks = -1;
        }

#if UNITY_EDITOR
        public void EditorSetup(GameObject trackContent, Image trackFill, RectTransform trackRunner, Image mark, BossTrackPingUI trackPing = null)
        {
            content = trackContent;
            fill = trackFill;
            runner = trackRunner;
            markTemplate = mark;
            ping = trackPing;
        }
#endif
    }
}
