using System;
using UnityEngine;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Tunables of the Web shader warmup (<see cref="WebShaderWarmup"/>): the browser compiles a shader program the first
    /// time it is drawn, and a new program costs 20-370 ms of the main thread on a weak tablet. The warmup draws the
    /// recorded variants once, off screen: the ones the first seconds need behind the loading screen, the rest
    /// (<see cref="ShaderWarmupVariant.later"/>, and the quality ladder's other state) in quiet moments of play (21.17).
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectB/Rendering/Shader Warmup Config", fileName = "ShaderWarmupConfig")]
    public sealed class ShaderWarmupConfig : ScriptableObject
    {
        public const string RESOURCE_PATH = "Rendering/ShaderWarmupConfig";

        [Tooltip("Warm the recorded Web shader variants behind the HTML loader (WebGL player only).")]
        public bool warmOnWeb = true;

        [Tooltip("Shader variants the Web build first compiles after the loader is gone, recorded on a device. Written by " +
                 "ProjectB/Rendering/Rebuild Web Shader Warmup from tools/webcheck/shader_variants_web.txt; do not edit by hand.")]
        public ShaderWarmupVariant[] variants = Array.Empty<ShaderWarmupVariant>();

        [Tooltip("Behind the loading screen a frame keeps drawing variants until it has spent this many ms on them (at " +
                 "least one per frame). A variant costs 20-370 ms on a weak tablet (first visit): the budget keeps the " +
                 "loading screen moving without stretching the wait with near-empty frames.")]
        [Min(0f)] public float bootFrameBudgetMs = 50f;

        [Tooltip("In a quiet moment (LevelUp, pause, Game Over panel, menu) a frame keeps drawing later variants until it " +
                 "has spent this many ms on them (at least one per frame).")]
        [Min(0f)] public float quietFrameBudgetMs = 20f;

        [Tooltip("A quiet moment must have lasted this long (unscaled seconds) before later variants are drawn, so the " +
                 "opening animation of the LevelUp cards or the menu plays smoothly first.")]
        [Min(0f)] public float quietSettleSeconds = 0.6f;

        [Tooltip("The loading screen waits at most this long (seconds in the Boot scene) for the boot variants before the " +
                 "start scene loads. Whatever is left keeps warming behind it. CrazyGames allows 20 s to gameplay.")]
        [Min(0f)] public float maxLoaderWaitSeconds = 5f;

        [Tooltip("Development builds only: log every shader variant upload (\"Uploaded shader variant to the GPU " +
                 "driver: …\") so the variant list can be recorded on a device. Off in normal measurements.")]
        public bool logCompilesInDevelopmentBuilds;
    }

    /// <summary>One exact program to compile: a pass of a shader with a keyword set (INSTANCING_ON = instanced draw).</summary>
    [Serializable]
    public sealed class ShaderWarmupVariant
    {
        public Shader shader;
        [Tooltip("Pass name, or \"<Unnamed Pass N>\" for the N-th pass without a name.")]
        public string pass;
        public string[] keywords = Array.Empty<string>();
        [Tooltip("Not drawn in the first seconds of the start scene (ability and element content, rare events): warmed in a " +
                 "quiet moment instead of behind the loading screen (\"| later\" in the list file).")]
        public bool later;
    }
}
