using System;
using UnityEngine;

namespace ProjectB.Data
{
    /// <summary>What a quest counts (plan 22.7d). The run tracker feeds every kind from the gameplay events.</summary>
    public enum QuestKind
    {
        KillEnemies = 0,
        TriggerReactions = 1,
        KillElites = 2,
        KillMiniBosses = 3,
        /// <summary>Run time, all runs together; counted in seconds, shown in minutes.</summary>
        SurviveMinutes = 4,
        CollectCoins = 5,
        /// <summary>The hero's level within one run.</summary>
        ReachHeroLevel = 6,
        /// <summary>The best combo within one run.</summary>
        ReachCombo = 7,
        ExplodeBarrels = 8
    }

    /// <summary>How a quest writes its progress: "120 / 300", "4 / 10 min" or "x12 / x30".</summary>
    public enum QuestProgressFormat
    {
        Plain = 0,
        Minutes = 1,
        Combo = 2
    }

    /// <summary>
    /// Plan 22.7d: one kind of endless quest — what it counts, its plain title and its first target. Each completion of
    /// this kind makes the next one bigger: +<see cref="growthPercent"/> % rounded to a round number, or
    /// +<see cref="growthStep"/> when that is set (the hero level grows by 2). Built by <c>QuestCatalogBuilder</c> from
    /// <see cref="QuestCatalog.DefaultSpecs"/>; listed in <c>Resources/QuestCatalog.asset</c>.
    /// </summary>
    [CreateAssetMenu(fileName = "Quest", menuName = "ProjectB/Data/Quest")]
    public sealed class QuestDefinition : ScriptableObject
    {
        [Tooltip("Stable id, stored in the save with the quest's progress.")]
        public string id;
        public QuestKind kind;
        [Tooltip("Plain title without the number (\"Kill enemies\"); the target is shown on the progress bar.")]
        public string titleKey;
        public string titleFallback;
        public Sprite icon;
        [Tooltip("The first target, in shown units (minutes for SurviveMinutes).")]
        [Min(1)] public int startTarget = 1;
        [Tooltip("Each completion of this kind raises the target by this percent, rounded to a round number.")]
        [Min(0f)] public float growthPercent = 5f;
        [Tooltip("When above 0, the target grows by this much per completion instead of the percent.")]
        [Min(0)] public int growthStep;
        [Tooltip("When above 0, the target stops growing here (shown units), so a one-run quest stays reachable.")]
        [Min(0)] public int maxTarget;
        [Tooltip("Progress counts within one run and starts over with the next run.")]
        public bool oneRun;
        [Tooltip("A new player starts with the starter quests.")]
        public bool starter;
        public QuestProgressFormat progressFormat;

        /// <summary>Progress units per shown unit: seconds per minute for the minutes quest, 1 otherwise.</summary>
        public int UnitsPerShown => progressFormat == QuestProgressFormat.Minutes ? 60 : 1;

        public void Apply(QuestSpec spec)
        {
            id = spec.id;
            kind = spec.kind;
            titleKey = spec.titleKey;
            titleFallback = spec.titleFallback;
            startTarget = spec.startTarget;
            growthPercent = spec.growthPercent;
            growthStep = spec.growthStep;
            maxTarget = spec.maxTarget;
            oneRun = spec.oneRun;
            starter = spec.starter;
            progressFormat = spec.progressFormat;
        }

        /// <summary>The target in shown units after <paramref name="completions"/> completions of this kind.</summary>
        public int ShownTargetFor(int completions)
        {
            int target = QuestTargets.ShownTarget(startTarget, growthPercent, growthStep, Mathf.Max(0, completions));
            return maxTarget > 0 ? Mathf.Min(target, Mathf.Max(maxTarget, startTarget)) : target;
        }

        /// <summary>The target in progress units (seconds for the minutes quest).</summary>
        public int TargetFor(int completions) => ShownTargetFor(completions) * UnitsPerShown;
    }

    /// <summary>The numbers of one quest kind, shared by the asset builder, the runtime default and the tests.</summary>
    [Serializable]
    public struct QuestSpec
    {
        public string id;
        public QuestKind kind;
        public string titleKey;
        public string titleFallback;
        public string iconName;
        public int startTarget;
        public float growthPercent;
        public int growthStep;
        public int maxTarget;
        public bool oneRun;
        public bool starter;
        public QuestProgressFormat progressFormat;
    }

    /// <summary>
    /// Target growth of the endless quests: +5 % per completion (author 13.12.2026: a quest should fit in a run), rounded
    /// so the numbers read well.
    /// </summary>
    public static class QuestTargets
    {
        /// <summary>
        /// Target after <paramref name="completions"/>: <paramref name="start"/> plus <paramref name="step"/> per completion
        /// when a step is set, otherwise start × (1 + percent)^n, rounded (<see cref="Round"/>). Never below the previous
        /// target; a small target may stay the same for a few completions (5 barrels: 5, 5, 6, 6, 6, 6, 7…).
        /// </summary>
        public static int ShownTarget(int start, float percent, int step, int completions)
        {
            start = Mathf.Max(1, start);
            if (step > 0) return start + step * completions;
            int target = start;
            double raw = start;
            double factor = 1.0 + Math.Max(0f, percent) / 100.0;
            for (int i = 1; i <= completions; i++)
            {
                raw *= factor;
                target = Math.Max(Round(raw), target);
            }
            return target;
        }

        /// <summary>
        /// Round numbers fine enough for a +5 % step: whole numbers below 100, then steps of 5 below 1 000, 50 below
        /// 10 000 and so on (31.5 → 32, 347 → 345, 1 216 → 1 200).
        /// </summary>
        public static int Round(double value)
        {
            if (value < 100.0) return Math.Max(1, (int)Math.Round(value, MidpointRounding.AwayFromZero));
            double step = 5.0;
            while (value >= step * 200.0) step *= 10.0;
            return (int)(Math.Round(value / step, MidpointRounding.AwayFromZero) * step);
        }
    }
}
