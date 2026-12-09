using UnityEngine.Profiling;

namespace ProjectB.Tests.PlayMode
{
    /// <summary>
    /// Counts managed allocations on the main thread through the profiler's <c>GC.Alloc</c> marker — the same
    /// mechanism as <c>Is.Not.AllocatingGCMemory()</c>. <c>GC.GetAllocatedBytesForCurrentThread()</c> cannot prove
    /// zero-GC here: Unity's Mono (Boehm GC) always returns 0 from it, even after allocating 100 KB.
    /// </summary>
    internal static class GcAllocs
    {
        /// <summary>
        /// Allocations of one TMP text change in the editor only: <c>TMP_Text.SetText</c> / <c>SetCharArray</c> mirror the
        /// new text into a string for the inspector under <c>UNITY_EDITOR</c> (<c>m_text = InternalTextBackingArrayToString()</c>:
        /// a char[] and a string). Players skip it, so an editor test of a TMP update expects exactly this many allocations
        /// per text change: anything above is a real allocation, and so is a redundant update with the same text.
        /// </summary>
        public const int EditorAllocationsPerTextSet = 2;

        private static Recorder recorder;
        private static object sink;

        public static void Begin()
        {
            recorder ??= Recorder.Get("GC.Alloc");
            // Disabling flushes what the recorder saw before, so the count starts from zero.
            recorder.enabled = false;
            recorder.FilterToCurrentThread();
            recorder.enabled = true;
        }

        /// <summary>
        /// True when the counter sees one known allocation. Assert it before a zero-GC check, so that a missing
        /// profiler marker fails the test instead of passing it silently.
        /// </summary>
        public static bool CanCount()
        {
            Begin();
            sink = new int[1];
            bool counted = End() > 0;
            sink = null;
            return counted;
        }

        /// <summary>Number of managed allocations since <see cref="Begin"/> (not bytes).</summary>
        public static int End()
        {
            recorder.enabled = false;
            int count = recorder.sampleBlockCount;
            recorder.CollectFromAllThreads();
            return count;
        }
    }
}
