using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Measures each frame on the main thread: the interval between frame starts and the CPU work from the start of the
    /// frame (first FixedUpdate or Update, so physics counts) to the end of rendering. On WebGL the GL calls run on the
    /// main thread, so the CPU work includes draw submission; the rest of the interval is spent waiting for the GPU or
    /// the browser. Runs first in the frame (execution order) and lives across scenes.
    /// </summary>
    [DefaultExecutionOrder(-32000)]
    public sealed class FrameTimingSampler : MonoBehaviour
    {
        private double frameStart;
        private double lastFrameStart;
        private bool frameOpen;
        private int openFrame;

        /// <summary>Interval since the previous frame start and this frame's CPU work, ms.</summary>
        public event Action<float, float> FrameMeasured;

        public static FrameTimingSampler Create()
        {
            var go = new GameObject("FrameTimingSampler") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            return go.AddComponent<FrameTimingSampler>();
        }

        private void OnEnable()
        {
            RenderPipelineManager.endContextRendering += OnEndContextRendering;
            frameOpen = false;
            lastFrameStart = 0.0;
        }

        private void OnDisable()
        {
            RenderPipelineManager.endContextRendering -= OnEndContextRendering;
        }

        private void FixedUpdate() => BeginFrame();

        private void Update() => BeginFrame();

        private void BeginFrame()
        {
            if (frameOpen)
            {
                if (openFrame == Time.frameCount) return;
                // The last frame rendered nothing (loading, no camera): its start cannot pair with this one.
                lastFrameStart = 0.0;
            }
            frameOpen = true;
            openFrame = Time.frameCount;
            frameStart = Time.realtimeSinceStartupAsDouble;
        }

        private void OnEndContextRendering(ScriptableRenderContext context, List<Camera> cameras)
        {
            // The Scene view and other extra renders in the Editor end later in the same frame: count the first only.
            if (!frameOpen) return;
            frameOpen = false;
            double now = Time.realtimeSinceStartupAsDouble;
            float cpuMs = (float)((now - frameStart) * 1000.0);
            float intervalMs = lastFrameStart > 0.0 ? (float)((frameStart - lastFrameStart) * 1000.0) : 0f;
            lastFrameStart = frameStart;
            if (intervalMs > 0f) FrameMeasured?.Invoke(intervalMs, cpuMs);
        }
    }
}
