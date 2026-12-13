using ProjectB.Data;
using ProjectB.Visuals;
using UnityEngine;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Procedural attack motion of one enemy model (22.3f): a short lunge towards the target when a bite lands, and a
    /// lean back with a kick forward around a ranged windup. Moves only the child model: the enemy root, its collider
    /// and every logic position stay where they are. Attack frames of the model's <see cref="VoxelMeshAnimator"/>, if
    /// it has any, are shown on top. Plain class owned by <see cref="EnemyBase"/>; it costs nothing while idle.
    /// </summary>
    public sealed class EnemyAttackMotion
    {
        public enum Phase : byte
        {
            None,
            LungeOut,
            LungeBack,
            Windup,
            ReleaseOut,
            ReleaseBack,
            Settle
        }

        private const int AnticipationFrame = 0;
        private const int StrikeFrame = 1;
        // A windup that nobody releases or cancels (a missed hook) settles on its own after this extra time.
        private const float WindupHoldLimit = 0.5f;

        private AttackMotionConfig config;
        private Transform visuals;
        private Vector3 visualsBase;
        // A bobbing animator already owns the model's local position: the offset goes through it instead.
        private VoxelMeshAnimator offsetAnimator;
        private VoxelMeshAnimator frameAnimator;
        private bool secondaryAction;

        private Phase phase;
        private float elapsed;
        private float duration;
        private float holdLimit;
        private Vector3 direction;
        private float motionScale;
        private float startOffset;
        private float endOffset;
        private float startStretch;
        private float endStretch;
        private float offset;
        private float stretch;

        public Phase CurrentPhase => phase;
        public bool IsPlaying => phase != Phase.None;
        public bool IsBound => visuals != null;
        /// <summary>Signed offset of the model along the attack direction, in the root's local units.</summary>
        public float Offset => offset;
        /// <summary>Extra model height while winding up (0.06 = +6 %); the enemy folds it into its squash scale.</summary>
        public float HeightStretch => stretch;
        public bool ShowsActionFrames => frameAnimator != null;

        /// <summary>Config from DI; without one the motion reads <see cref="AttackMotionConfig.Default"/>.</summary>
        public void SetConfig(AttackMotionConfig attackMotionConfig) => config = attackMotionConfig;

        private AttackMotionConfig Config => config != null ? config : config = AttackMotionConfig.Default;

        /// <summary>Binds the model; a motion in progress is dropped first so the stored rest position stays clean.</summary>
        public void Bind(Transform model, VoxelMeshAnimator[] animators)
        {
            Stop();
            visuals = model;
            visualsBase = model != null ? model.localPosition : Vector3.zero;
            offsetAnimator = null;
            frameAnimator = null;
            if (model == null || animators == null) return;
            for (int i = 0; i < animators.Length; i++)
            {
                VoxelMeshAnimator animator = animators[i];
                if (animator == null) continue;
                // An unassigned bobbing transform means the animator's own one (VoxelMeshAnimator.Awake).
                Transform bobbing = animator.BobbingTransform != null ? animator.BobbingTransform : animator.transform;
                if (offsetAnimator == null && animator.EnableBobbing && bobbing == model) offsetAnimator = animator;
                if (frameAnimator == null && animator.HasActionFrames) frameAnimator = animator;
            }
        }

        /// <summary>
        /// A bite landed: the model of <paramref name="root"/> lunges towards <paramref name="targetPosition"/> and comes
        /// back. <paramref name="scale"/> is the enemy type's size of the motion (0 = none).
        /// </summary>
        public void Lunge(Transform root, Vector3 targetPosition, float scale)
        {
            if (!CanPlay(scale)) return;
            secondaryAction = false;
            AimAt(root, targetPosition);
            motionScale = scale;
            Begin(Phase.LungeOut, Config.lungeOut, Config.lungeDistance * scale, 0f);
            ShowFrame(AnticipationFrame);
        }

        /// <summary>A ranged attack starts its windup: the model leans back and stretches up over <paramref name="seconds"/>.</summary>
        public void BeginWindup(Transform root, Vector3 targetPosition, float seconds, float scale, bool secondary = false)
        {
            if (!CanPlay(scale)) return;
            secondaryAction = secondary;
            AimAt(root, targetPosition);
            motionScale = scale;
            Begin(Phase.Windup, Mathf.Max(0.01f, seconds), -Config.windupLean * scale, Config.windupStretch);
            holdLimit = duration + WindupHoldLimit;
            ShowFrame(AnticipationFrame);
        }

        /// <summary>
        /// The shot left: the model kicks forward along the windup line and comes back. Without a windup in progress
        /// nothing plays.
        /// </summary>
        public void Release()
        {
            if (phase != Phase.Windup) return;
            Begin(Phase.ReleaseOut, Config.lungeOut, Config.releaseKick * motionScale, 0f);
            ShowFrame(StrikeFrame);
        }

        /// <summary>The attack was called off: the model eases back to rest and the walk frames return at once.</summary>
        public void Cancel()
        {
            if (phase == Phase.None || phase == Phase.Settle) return;
            Begin(Phase.Settle, Config.lungeBack, 0f, 0f);
            EndFrames();
        }

        /// <summary>Drops any motion at once: the model is back at rest (pool return, death, freeze, a pose override).</summary>
        public void Stop()
        {
            bool wasPlaying = phase != Phase.None;
            phase = Phase.None;
            elapsed = 0f;
            offset = 0f;
            stretch = 0f;
            if (!wasPlaying) return;
            ApplyOffset();
            EndFrames();
        }

        public void Tick(float deltaTime)
        {
            if (phase == Phase.None) return;
            elapsed += deltaTime;

            if (phase == Phase.Windup)
            {
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = t * t * (3f - 2f * t);
                offset = startOffset + (endOffset - startOffset) * eased;
                stretch = startStretch + (endStretch - startStretch) * eased;
                ApplyOffset();
                if (elapsed >= holdLimit) Cancel();
                return;
            }

            float progress = duration > 0f ? Mathf.Clamp01(elapsed / duration) : 1f;
            float curve = phase == Phase.LungeOut || phase == Phase.ReleaseOut
                // Fast out: most of the distance in the first frames, so the strike reads as a snap.
                ? 1f - (1f - progress) * (1f - progress)
                // Soft back.
                : progress * progress * (3f - 2f * progress);
            offset = startOffset + (endOffset - startOffset) * curve;
            stretch = startStretch + (endStretch - startStretch) * curve;
            ApplyOffset();
            if (progress < 1f) return;

            switch (phase)
            {
                case Phase.LungeOut:
                    Begin(Phase.LungeBack, Config.lungeBack, 0f, 0f);
                    ShowFrame(StrikeFrame);
                    break;
                case Phase.ReleaseOut:
                    Begin(Phase.ReleaseBack, Config.lungeBack, 0f, 0f);
                    break;
                default:
                    Stop();
                    break;
            }
        }

        private bool CanPlay(float scale) => visuals != null && scale > 0f && Config.enabled;

        // The direction lives in the root's local space: the model is its child, and a root that turns to face the
        // target carries the motion along.
        private void AimAt(Transform root, Vector3 targetPosition)
        {
            Vector3 toTarget = targetPosition - root.position;
            toTarget.y = 0f;
            Vector3 local = root.InverseTransformDirection(toTarget);
            local.y = 0f;
            float length = local.magnitude;
            direction = length > 0.0001f ? local / length : Vector3.forward;
        }

        private void Begin(Phase next, float seconds, float targetOffset, float targetStretch)
        {
            phase = next;
            elapsed = 0f;
            duration = Mathf.Max(0f, seconds);
            startOffset = offset;
            endOffset = targetOffset;
            startStretch = stretch;
            endStretch = targetStretch;
        }

        private void ApplyOffset()
        {
            if (visuals == null) return;
            Vector3 shift = direction * offset;
            if (offsetAnimator != null) offsetAnimator.AdditionalOffset = shift;
            else visuals.localPosition = visualsBase + shift;
        }

        private void ShowFrame(int index)
        {
            if (frameAnimator != null && Config.playActionFrames) frameAnimator.ShowActionFrame(index, secondaryAction);
        }

        private void EndFrames()
        {
            if (frameAnimator != null) frameAnimator.EndAction();
        }
    }
}
