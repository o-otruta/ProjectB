using System;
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
    /// The bar to the map's boss under the run timer (plan 22.1f, replaces the wave track): a gold fill runs from 0:00 to
    /// the boss's arrival (<see cref="MapBossDirector.BossSeconds"/>) with the run time (<see cref="RunClock"/>). Small
    /// diamonds stand at the mini-boss moments (<see cref="RunScheduleConfig.miniBossSeconds"/>) and the skull at the
    /// boss's, the end of the bar (author 16.12.2026). A diamond still ahead is <see cref="UiTheme.warning"/> on the empty
    /// track; a passed one is dark on the fill. Reaching a moment lands the boss badge there (<see cref="BossTrackPingUI"/>:
    /// the skull on the boss, a diamond on a mini-boss), and the badge stays while a boss or mini-boss is alive
    /// (<see cref="BossSpawnedEvent"/> / <see cref="BossDefeatedEvent"/>). The bar stays up through the boss fight, with
    /// the boss's HP bar under it, and goes after the victory; a run without a boss shows no bar. The fill has the track's
    /// round ends and grows by width; it moves only when its edge crosses a screen pixel, so the canvas is not rebuilt
    /// every frame; nothing allocates per frame.
    /// </summary>
    public class BossTrackUI : MonoBehaviour
    {
        [Tooltip("Everything the bar draws; hidden without a boss and after the victory.")]
        [SerializeField] private GameObject content;
        [Tooltip("Sliced fill with the track's round ends, inside the bar's outline; its width runs from 0:00 to the boss.")]
        [SerializeField] private Image fill;
        [Tooltip("Diamond at a mini-boss moment; copies are made for every moment of the schedule.")]
        [SerializeField] private Image markTemplate;
        [Tooltip("The skull at the boss's moment, the end of the bar; always shown (author 16.12.2026).")]
        [SerializeField] private RectTransform bossMark;
        [Tooltip("The boss badge that lands on a moment when the run reaches it (author 16.12.2026).")]
        [SerializeField] private BossTrackPingUI ping;

        private RunClock clock;
        private MapBossDirector director;
        private GameEventBus eventBus;
        private Action<BossSpawnedEvent> onBossSpawned;
        private Action<BossDefeatedEvent> onBossDefeated;
        private Action<RunEndedEvent> onRunEnded;
        private readonly List<Image> marks = new List<Image>(5);
        private readonly List<float> markSeconds = new List<float>(5);
        private readonly List<float> markFractions = new List<float>(5);
        private float laidOutForBossSeconds = float.NaN;
        private RunScheduleConfig laidOutForSchedule;
        private float shownFraction = -1f;
        private int passedMarks = -1;
        private float landedFraction = -1f;
        private int aliveBosses;
        private int seenJumpCount = -1;
        private bool visible = true;

        /// <summary>The bar is shown (a run with a boss, until the victory).</summary>
        public bool IsShowing => visible && content != null && content.activeSelf;
        /// <summary>Where the fill ends, 0..1 of the way to the boss (in whole screen pixels).</summary>
        public float FillFraction => shownFraction < 0f ? 0f : shownFraction;
        /// <summary>Boss moments on the bar: the mini-bosses in time order (diamonds), then the boss (the skull).</summary>
        public int MarkCount => markSeconds.Count;
        public float GetMarkSeconds(int index) => markSeconds[index];
        public float GetMarkFraction(int index) => markFractions[index];
        public bool IsMarkPassed(int index) => index < passedMarks;
        /// <summary>Bosses and mini-bosses alive now, as the event bus told.</summary>
        public int AliveBosses => aliveBosses;

        [Inject]
        public void Construct(RunClock clock, MapBossDirector director, GameEventBus eventBus = null)
        {
            this.clock = clock;
            this.director = director;
            Unsubscribe();
            this.eventBus = eventBus;
            if (eventBus != null)
            {
                onBossSpawned ??= HandleBossSpawned;
                onBossDefeated ??= HandleBossDefeated;
                onRunEnded ??= HandleRunEnded;
                eventBus.Subscribe(onBossSpawned);
                eventBus.Subscribe(onBossDefeated);
                eventBus.Subscribe(onRunEnded);
            }
            laidOutForBossSeconds = float.NaN;
            Refresh();
        }

        private void OnDestroy()
        {
            Unsubscribe();
        }

        private void Unsubscribe()
        {
            if (eventBus == null) return;
            eventBus.Unsubscribe(onBossSpawned);
            eventBus.Unsubscribe(onBossDefeated);
            eventBus.Unsubscribe(onRunEnded);
            eventBus = null;
        }

        private void HandleBossSpawned(BossSpawnedEvent _) => aliveBosses++;
        private void HandleBossDefeated(BossDefeatedEvent _) => aliveBosses = Mathf.Max(0, aliveBosses - 1);
        private void HandleRunEnded(RunEndedEvent _) => aliveBosses = 0;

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
        /// One step: hides the bar without a boss and after the victory, else moves the fill by whole pixels, lands the
        /// badge on a moment just reached and keeps it while a boss lives. A bar that first shows past a moment (a restored
        /// run) does not land on it, unless a boss is alive there.
        /// </summary>
        public void Refresh()
        {
            float bossSeconds = director != null ? director.BossSeconds : -1f;
            bool show = clock != null && director != null && bossSeconds > 0f && director.Phase != RunPhase.Victory;
            SetVisible(show);
            if (!show) return;

            // A clock jump clears the arena without deaths: nobody is alive any more.
            if (clock.JumpCount != seenJumpCount)
            {
                seenJumpCount = clock.JumpCount;
                aliveBosses = 0;
            }

            RunScheduleConfig schedule = director.Schedule;
            if (bossSeconds != laidOutForBossSeconds || schedule != laidOutForSchedule) LayOutMarks(schedule, bossSeconds);

            float seconds = clock.Seconds;
            float steps = FillSteps();
            float fraction = Mathf.Round(Progress(seconds, bossSeconds) * steps) / steps;
            if (fraction != shownFraction)
            {
                shownFraction = fraction;
                ShowFill(fraction);
            }

            int passed = 0;
            for (int i = 0; i < markSeconds.Count; i++)
            {
                if (seconds >= markSeconds[i]) passed++;
            }
            if (passed != passedMarks)
            {
                bool reached = passedMarks >= 0 && passed > passedMarks;
                passedMarks = passed;
                landedFraction = passed > 0 ? GetMarkFraction(passed - 1) : -1f;
                if (reached && ping != null && landedFraction >= 0f) ping.Play(landedFraction, LandedOnBoss);
                UiTheme theme = UiTheme.Current;
                for (int i = 0; i < marks.Count; i++)
                {
                    if (marks[i] != null) marks[i].color = i < passed ? theme.background : theme.warning;
                }
            }

            if (ping != null)
            {
                bool alive = aliveBosses > 0;
                ping.SetHeld(alive);
                // A boss alive without its badge (it came after the badge faded, or the run was restored): land it now.
                if (alive && !ping.IsPlaying && landedFraction >= 0f) ping.Play(landedFraction, LandedOnBoss);
            }
        }

        /// <summary>The last moment reached is the boss's (the last mark).</summary>
        private bool LandedOnBoss => passedMarks > 0 && passedMarks == markSeconds.Count;

        /// <summary>How many screen pixels the fill's edge travels along the bar.</summary>
        private float FillSteps()
        {
            if (fill == null) return 1000f;
            var bar = fill.rectTransform.parent as RectTransform;
            return UiFill.PixelSteps(bar != null ? bar.rect.width : fill.rectTransform.rect.width, fill.canvas);
        }

        /// <summary>Stretches the fill from the bar's start to <paramref name="fraction"/> of it (its round right end
        /// reaches the mark there); an empty bar hides it.</summary>
        private void ShowFill(float fraction)
        {
            if (fill == null) return;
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

        /// <summary>Puts a diamond at every mini-boss moment before the boss and the skull at the boss. Runs once per
        /// schedule.</summary>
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
            markSeconds.Add(bossSeconds);
            markFractions.Clear();
            for (int i = 0; i < markSeconds.Count; i++) markFractions.Add(Progress(markSeconds[i], bossSeconds));
            if (bossMark != null)
            {
                bossMark.anchorMin = new Vector2(1f, bossMark.anchorMin.y);
                bossMark.anchorMax = new Vector2(1f, bossMark.anchorMax.y);
            }

            passedMarks = -1;
            if (markTemplate == null) return;
            int diamonds = markSeconds.Count - 1;
            if (marks.Count == 0) marks.Add(markTemplate);
            while (marks.Count < diamonds)
            {
                Image copy = Instantiate(markTemplate, markTemplate.transform.parent);
                copy.name = markTemplate.name;
                marks.Add(copy);
            }
            for (int i = 0; i < marks.Count; i++)
            {
                bool used = i < diamonds;
                marks[i].gameObject.SetActive(used);
                if (!used) continue;
                float x = markFractions[i];
                RectTransform rect = marks[i].rectTransform;
                rect.anchorMin = new Vector2(x, rect.anchorMin.y);
                rect.anchorMax = new Vector2(x, rect.anchorMax.y);
            }
        }

#if UNITY_EDITOR
        public void EditorSetup(GameObject trackContent, Image trackFill, Image mark, RectTransform skull = null,
            BossTrackPingUI trackPing = null)
        {
            content = trackContent;
            fill = trackFill;
            markTemplate = mark;
            bossMark = skull;
            ping = trackPing;
        }
#endif
    }
}
