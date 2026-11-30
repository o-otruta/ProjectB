using System;
using UnityEngine;

namespace ProjectB.Data.Enemies
{
    /// <summary>
    /// Sprint 19.6.4: procedural motion of a boss part rig (one entry per animated part).
    /// Each channel adds a local rotation (degrees) and a local offset (metres, parent space) on top of the rest pose:
    /// breath and walk are periodic, windup / strike / cast / rush are attack poses blended in by the boss.
    /// </summary>
    [CreateAssetMenu(fileName = "BossRigProfile", menuName = "ProjectB/Enemies/Boss Rig Profile")]
    public sealed class BossRigProfile : ScriptableObject
    {
        [Serializable]
        public struct PartMotion
        {
            [Tooltip("Part name in the BossRig (Body, Head, ArmL, ...).")]
            public string part;

            [Header("Breath (always)")]
            public Vector3 breathEuler;
            public Vector3 breathOffset;
            [Range(0f, 1f)] public float breathPhase;

            [Header("Walk (scaled by locomotion)")]
            public Vector3 walkEuler;
            public Vector3 walkOffset;
            [Range(0f, 1f)] public float walkPhase;
            [Tooltip("Vertical dip on every step, metres (|sin| at twice the swing rate).")]
            public float walkBob;
            [Tooltip("Constant lean / offset while moving (scaled by locomotion, not periodic).")]
            public Vector3 moveEuler;
            public Vector3 moveOffset;

            [Header("Attack poses (weights 0..1 from the boss)")]
            public Vector3 windupEuler;
            public Vector3 windupOffset;
            public Vector3 strikeEuler;
            public Vector3 strikeOffset;
            public Vector3 castEuler;
            public Vector3 castOffset;
            public Vector3 rushEuler;
            public Vector3 rushOffset;

            [Header("Floating parts")]
            [Tooltip("Orbit around the model's vertical axis, degrees per second (floating skulls).")]
            public float orbitDegPerSec;
            [Tooltip("Vertical hover, metres.")]
            public float hoverAmplitude;
            public float hoverRate;
            [Range(0f, 1f)] public float hoverPhase;
        }

        [Header("Rates")]
        [Tooltip("Breaths per second.")]
        [Min(0f)] public float breathRate = 0.35f;
        [Tooltip("Walk cycles (two steps) per second at full locomotion.")]
        [Min(0f)] public float walkRate = 0.9f;
        [Tooltip("How fast locomotion blends in and out, 1/s.")]
        [Min(0.1f)] public float locomotionBlend = 5f;
        [Tooltip("How fast the windup pose blends in, 1/s.")]
        [Min(0.1f)] public float windupBlend = 6f;
        [Tooltip("How fast the strike pose decays back to rest, 1/s.")]
        [Min(0.1f)] public float strikeDecay = 4.5f;
        [Tooltip("How long the cast pose is held before it decays, seconds.")]
        [Min(0f)] public float castHold = 0.4f;
        [Min(0.1f)] public float castBlend = 10f;
        [Min(0.1f)] public float castDecay = 4f;
        [Min(0.1f)] public float rushBlend = 8f;

        [Header("Footsteps")]
        [Tooltip("Camera trauma per heavy step at the hero (0 = no steps).")]
        [Range(0f, 0.3f)] public float stepTrauma;
        [Tooltip("Steps fade out with distance from the body edge, metres.")]
        [Min(1f)] public float stepTraumaRange = 14f;
        [Tooltip("Locomotion needed before steps shake the camera.")]
        [Range(0f, 1f)] public float stepLocomotionThreshold = 0.35f;

        [Header("Glow pulse (multiplies the glow material's emission)")]
        [Min(0f)] public float glowPulseRate = 0.6f;
        [Range(0f, 1f)] public float glowPulseDepth = 0.18f;
        [Tooltip("Extra glow at the strike / cast peak.")]
        [Min(0f)] public float glowStrikeBoost = 0.6f;
        [Min(0f)] public float glowCastBoost = 0.4f;

        public PartMotion[] parts = Array.Empty<PartMotion>();
    }
}
