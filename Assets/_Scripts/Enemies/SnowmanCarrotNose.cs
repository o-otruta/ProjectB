using UnityEngine;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Hides the Snowman Archer's carrot nose when a shot leaves and regrows it out of the face socket over the
    /// cooldown. Kept separate from <see cref="ShootingEnemy"/>; zero GC allocations in Update and pool reuse.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SnowmanCarrotNose : MonoBehaviour
    {
        [SerializeField] private ShootingEnemy shooter;
        [SerializeField] private Transform nose;

        private Renderer noseRenderer;
        private Vector3 baseLocalScale = Vector3.one;
        private bool baseScaleCaptured;
        private bool isSubscribed;
        private bool isRegrowing;
        private float elapsed;
        private float regrowDuration;
        private System.Action<float> cachedShotHandler;
        private System.Action cachedResetHandler;

        public bool IsRegrowing => isRegrowing;
        public float RegrowProgress => !isRegrowing ? 1f : (regrowDuration > 0f ? Mathf.Clamp01(elapsed / regrowDuration) : 1f);
        public Transform NoseTransform => nose;

        /// <summary>Binds to the sibling <see cref="ShootingEnemy"/> events without allocating.</summary>
        public void Bind()
        {
            EnsureReferences();
            if (!isSubscribed && shooter != null)
            {
                shooter.ShotFired += cachedShotHandler;
                shooter.Initialized += cachedResetHandler;
                isSubscribed = true;
            }
        }

        /// <summary>Unsubscribes from <see cref="ShootingEnemy"/> events.</summary>
        public void Unbind()
        {
            if (isSubscribed && shooter != null)
            {
                shooter.ShotFired -= cachedShotHandler;
                shooter.Initialized -= cachedResetHandler;
                isSubscribed = false;
            }
        }

        private void OnEnable()
        {
            Bind();
            ResetNose();
        }

        private void OnDisable()
        {
            Unbind();
            ResetNose();
        }

        private void Update()
        {
            if (isRegrowing) Advance(Time.deltaTime);
        }

        /// <summary>Restores the nose to full scale and cancels any regrowth in progress (pool return / reinit).</summary>
        public void ResetNose()
        {
            EnsureReferences();
            isRegrowing = false;
            elapsed = 0f;
            regrowDuration = 0f;
            if (nose != null) nose.localScale = baseLocalScale;
            if (noseRenderer != null) noseRenderer.enabled = true;
        }

        /// <summary>Advances regrowth by <paramref name="deltaTime"/> seconds (called by Update and unit tests).</summary>
        public void Advance(float deltaTime)
        {
            if (!isRegrowing || deltaTime <= 0f || nose == null) return;

            elapsed += deltaTime;
            float t = regrowDuration > 0f ? Mathf.Clamp01(elapsed / regrowDuration) : 1f;
            if (t >= 1f)
            {
                isRegrowing = false;
                nose.localScale = baseLocalScale;
                if (noseRenderer != null) noseRenderer.enabled = true;
                return;
            }

            nose.localScale = baseLocalScale * t;
            if (noseRenderer != null && !noseRenderer.enabled && t > 0f)
            {
                noseRenderer.enabled = true;
            }
        }

        private void HandleShotFired(float cooldownSeconds)
        {
            EnsureReferences();
            if (nose == null) return;
            if (cooldownSeconds <= 0f)
            {
                ResetNose();
                return;
            }

            isRegrowing = true;
            elapsed = 0f;
            regrowDuration = cooldownSeconds;
            nose.localScale = Vector3.zero;
            if (noseRenderer != null) noseRenderer.enabled = false;
        }

        private void EnsureReferences()
        {
            if (shooter == null) shooter = GetComponent<ShootingEnemy>();
            if (nose == null) nose = transform.Find("Visuals/Nose");
            if (nose != null)
            {
                if (noseRenderer == null) noseRenderer = nose.GetComponent<Renderer>();
                if (!baseScaleCaptured)
                {
                    baseLocalScale = nose.localScale;
                    baseScaleCaptured = true;
                }
            }
            if (cachedShotHandler == null) cachedShotHandler = HandleShotFired;
            if (cachedResetHandler == null) cachedResetHandler = ResetNose;
        }
    }
}
