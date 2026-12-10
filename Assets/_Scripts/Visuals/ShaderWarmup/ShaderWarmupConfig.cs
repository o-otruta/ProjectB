using System;
using UnityEngine;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Tunables of the Web shader warmup (<see cref="WebShaderWarmup"/>): the browser compiles a shader program the first
    /// time it is drawn, and a new program costs 20-370 ms of the main thread on a weak tablet. The warmup draws the
    /// recorded variants once, off screen, behind the HTML loader instead of mid-run.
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

        [Tooltip("Variants drawn per frame. A variant costs 20-370 ms on a weak tablet (first visit), so a few per frame " +
                 "keep the page and the loader animation alive.")]
        [Min(1)] public int variantsPerFrame = 2;

        [Tooltip("The HTML loader stays up at most this long (seconds in the Boot scene) waiting for the warmup before " +
                 "the start scene loads. Whatever is left keeps warming behind it. CrazyGames allows 20 s to gameplay.")]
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
    }
}
