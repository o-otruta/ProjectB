using System;
using System.Collections.Generic;
using ProjectB.Data.Enemies;
using UnityEngine;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Sprint 19.6: part rig of a boss model (one transform per voxel part, pivoted at its joint).
    /// Lives on the boss's <c>Visuals</c> child. Built by <c>BossRigBuilder</c>.
    /// 19.6.4: procedural animation driven by a <see cref="BossRigProfile"/>. The boss ticks it (no own Update) and sets
    /// locomotion and attack poses; the rig breathes, walks, winds up, strikes, casts, rushes, orbits floating parts,
    /// counts heavy footsteps and computes a glow pulse. Zero allocations after the first tick.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BossRig : MonoBehaviour
    {
        [Serializable]
        public struct PartRef
        {
            public string name;
            public Transform transform;
        }

        private const float TwoPi = Mathf.PI * 2f;

        [SerializeField] private PartRef[] parts = Array.Empty<PartRef>();
        [SerializeField] private BossRigProfile profile;

        // Runtime state.
        private bool initialized;
        private Transform[] animated = Array.Empty<Transform>();
        private int[] motionIndex = Array.Empty<int>();
        private Vector3[] restPosition = Array.Empty<Vector3>();
        private Quaternion[] restRotation = Array.Empty<Quaternion>();

        private float time;
        private float walkPhase;
        private float locomotion;
        private float locomotionTarget;
        private float windup;
        private bool windupHeld;
        private float strike;
        private float cast;
        private float castHoldTimer;
        private float rush;
        private bool rushHeld;
        private int pendingSteps;
        private float glowScale = 1f;

        public int PartCount => parts.Length;
        public BossRigProfile Profile => profile;
        public float Locomotion => locomotion;
        public float WindupWeight => windup;
        public float StrikeWeight => strike;
        public float CastWeight => cast;
        public float RushWeight => rush;

        /// <summary>Emission multiplier for the glow material: slow pulse plus flashes at strike and cast peaks.</summary>
        public float GlowMultiplier { get; private set; } = 1f;

        public Transform GetPart(string partName)
        {
            for (int i = 0; i < parts.Length; i++)
            {
                if (string.Equals(parts[i].name, partName, StringComparison.Ordinal)) return parts[i].transform;
            }
            return null;
        }

        // --- Inputs from the boss -------------------------------------------------------------------------------------

        /// <summary>0 = standing, 1 = walking at full speed.</summary>
        public void SetLocomotion(float amount) => locomotionTarget = Mathf.Clamp01(amount);

        /// <summary>Holds the windup pose (telegraph) until <see cref="PlayStrike"/> or <c>SetWindup(false)</c>.</summary>
        public void SetWindup(bool held) => windupHeld = held;

        /// <summary>Snaps from the windup into the strike pose, which then decays back to rest.</summary>
        public void PlayStrike()
        {
            windupHeld = false;
            windup = 0f;
            strike = 1f;
        }

        /// <summary>Cast pose: blends in, holds for <see cref="BossRigProfile.castHold"/>, decays.</summary>
        public void PlayCast()
        {
            castHoldTimer = profile != null ? profile.castHold : 0.4f;
        }

        /// <summary>Holds the rush pose (charge, leap in the air).</summary>
        public void SetRush(bool held) => rushHeld = held;

        /// <summary>Scales the glow pulse depth and flashes (phase 2 burns hotter).</summary>
        public void SetGlowScale(float scale) => glowScale = Mathf.Max(0f, scale);

        /// <summary>Heavy footsteps since the last call.</summary>
        public int ConsumeSteps()
        {
            int steps = pendingSteps;
            pendingSteps = 0;
            return steps;
        }

        /// <summary>Back to the rest pose with every channel cleared (pool reuse, death).</summary>
        public void ResetPose()
        {
            EnsureInitialized();
            time = walkPhase = 0f;
            locomotion = locomotionTarget = windup = strike = cast = castHoldTimer = rush = 0f;
            windupHeld = rushHeld = false;
            pendingSteps = 0;
            glowScale = 1f;
            GlowMultiplier = 1f;
            for (int i = 0; i < animated.Length; i++)
            {
                if (animated[i] == null) continue;
                animated[i].localPosition = restPosition[i];
                animated[i].localRotation = restRotation[i];
            }
        }

        // --- Tick -----------------------------------------------------------------------------------------------------

        public void Tick(float deltaTime)
        {
            if (profile == null || deltaTime <= 0f) return;
            EnsureInitialized();
            BossRigProfile p = profile;

            time += deltaTime;
            locomotion = MoveTowardsExp(locomotion, locomotionTarget, p.locomotionBlend, deltaTime);
            windup = MoveTowardsExp(windup, windupHeld ? 1f : 0f, p.windupBlend, deltaTime);
            strike = Mathf.Max(0f, strike - strike * Mathf.Min(1f, p.strikeDecay * deltaTime) - 0.05f * deltaTime);
            if (castHoldTimer > 0f)
            {
                castHoldTimer -= deltaTime;
                cast = MoveTowardsExp(cast, 1f, p.castBlend, deltaTime);
            }
            else
            {
                cast = MoveTowardsExp(cast, 0f, p.castDecay, deltaTime);
            }
            rush = MoveTowardsExp(rush, rushHeld ? 1f : 0f, p.rushBlend, deltaTime);

            // Walk phase advances with locomotion; a step lands each time the swing crosses zero (twice per cycle).
            float previousWalk = walkPhase;
            walkPhase += TwoPi * p.walkRate * locomotion * deltaTime;
            if (walkPhase > TwoPi * 64f) { walkPhase -= TwoPi * 64f; previousWalk -= TwoPi * 64f; }
            int crossedSteps = Mathf.FloorToInt(walkPhase / Mathf.PI) - Mathf.FloorToInt(previousWalk / Mathf.PI);
            if (crossedSteps > 0 && p.stepTrauma > 0f && locomotion >= p.stepLocomotionThreshold && rush < 0.5f)
                pendingSteps += crossedSteps;

            float breathAngle = TwoPi * p.breathRate * time;
            float pose = Mathf.Max(windup, Mathf.Max(strike, Mathf.Max(cast, rush)));
            float walkWeight = locomotion * (1f - 0.7f * pose);

            var motions = p.parts;
            for (int i = 0; i < animated.Length; i++)
            {
                Transform t = animated[i];
                if (t == null) continue;
                ref readonly BossRigProfile.PartMotion m = ref motions[motionIndex[i]];

                float b = Mathf.Sin(breathAngle + m.breathPhase * TwoPi);
                float swing = Mathf.Sin(walkPhase + m.walkPhase * TwoPi);
                float w = swing * walkWeight;

                Vector3 euler = m.breathEuler * b + m.walkEuler * w + m.moveEuler * walkWeight
                                + m.windupEuler * windup + m.strikeEuler * strike
                                + m.castEuler * cast + m.rushEuler * rush;
                Vector3 offset = m.breathOffset * b + m.walkOffset * w + m.moveOffset * walkWeight
                                 + m.windupOffset * windup + m.strikeOffset * strike
                                 + m.castOffset * cast + m.rushOffset * rush;
                if (m.walkBob != 0f)
                    offset.y -= m.walkBob * walkWeight * Mathf.Abs(Mathf.Sin(walkPhase + m.walkPhase * TwoPi + Mathf.PI * 0.5f));
                if (m.hoverAmplitude != 0f)
                    offset.y += m.hoverAmplitude * Mathf.Sin(TwoPi * (m.hoverRate * time + m.hoverPhase));

                Vector3 basePos = restPosition[i];
                Quaternion baseRot = restRotation[i];
                if (m.orbitDegPerSec != 0f)
                {
                    Quaternion orbit = Quaternion.AngleAxis(m.orbitDegPerSec * time, Vector3.up);
                    basePos = orbit * basePos;
                    baseRot = orbit * baseRot;
                }
                t.localPosition = basePos + offset;
                t.localRotation = baseRot * Quaternion.Euler(euler);
            }

            float pulse = p.glowPulseDepth * Mathf.Sin(TwoPi * p.glowPulseRate * time);
            GlowMultiplier = Mathf.Max(0f, 1f + glowScale * (pulse + p.glowStrikeBoost * strike + p.glowCastBoost * cast));
        }

        private static float MoveTowardsExp(float current, float target, float rate, float dt)
        {
            return current + (target - current) * (1f - Mathf.Exp(-rate * dt));
        }

        private void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;
            if (profile == null || profile.parts == null) return;

            // One-off: map profile entries to part transforms and capture their rest pose.
            var list = new List<int>();
            var transforms = new List<Transform>();
            for (int m = 0; m < profile.parts.Length; m++)
            {
                Transform t = GetPart(profile.parts[m].part);
                if (t == null) continue;
                transforms.Add(t);
                list.Add(m);
            }
            animated = transforms.ToArray();
            motionIndex = list.ToArray();
            restPosition = new Vector3[animated.Length];
            restRotation = new Quaternion[animated.Length];
            for (int i = 0; i < animated.Length; i++)
            {
                restPosition[i] = animated[i].localPosition;
                restRotation[i] = animated[i].localRotation;
            }
        }

#if UNITY_EDITOR
        public void EditorAssignParts(IReadOnlyDictionary<string, Transform> map)
        {
            var list = new List<PartRef>(map.Count);
            foreach (var pair in map) list.Add(new PartRef { name = pair.Key, transform = pair.Value });
            list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            parts = list.ToArray();
        }

        public void EditorAssignProfile(BossRigProfile rigProfile) => profile = rigProfile;
#endif
    }
}
