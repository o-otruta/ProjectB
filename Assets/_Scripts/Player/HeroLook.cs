using ProjectB.Elements;
using UnityEngine;

namespace ProjectB.Player
{
    /// <summary>
    /// Plan 22.4d: the one owner of the hero's <see cref="MaterialPropertyBlock"/>. The hit flash (<c>_HitFlash</c>), the
    /// element status tint (<c>_StatusTint</c>) and the ice of a Frozen hero (<c>_StatusIce</c>) share one block, so the
    /// end of a flash never wipes a running tint. When nothing is shown the block is removed and the hero goes back to
    /// the SRP Batcher. Rim and outline come from the material and the rendering layers: the block never sets them.
    /// No allocations after the first write.
    /// </summary>
    public sealed class HeroLook
    {
        private static readonly int HitFlashId = Shader.PropertyToID("_HitFlash");
        private static readonly int StatusTintId = Shader.PropertyToID("_StatusTint");
        private static readonly int StatusIceId = Shader.PropertyToID("_StatusIce");
        private const float Epsilon = 0.001f;

        // Created on the first write: a property block may not be built in a MonoBehaviour field initializer, and the
        // look lives in one (HeroHealth).
        private MaterialPropertyBlock block;
        private Renderer[] renderers;
        private float hitFlash;
        private Color statusTint;
        private float statusIce;

        /// <summary>The status shown on the model (<see cref="StatusFlags.None"/> when none).</summary>
        public StatusFlags Status { get; private set; }

        public float HitFlash => hitFlash;

        public Color StatusTint => statusTint;

        public float StatusIce => statusIce;

        /// <summary>True while the block is on the renderers (a flash, a tint or ice is shown).</summary>
        public bool HasBlock { get; private set; }

        /// <summary>The body renderers of the hero (a new model, a swapped hero): what is shown carries over.</summary>
        public void Bind(Renderer[] bodyRenderers)
        {
            renderers = bodyRenderers;
            HasBlock = false;
            Write(force: true);
        }

        /// <summary>Hit flash 0..1.</summary>
        public void SetHitFlash(float amount)
        {
            float clamped = Mathf.Clamp01(amount);
            if (clamped <= Epsilon) clamped = 0f;
            if (Mathf.Approximately(clamped, hitFlash)) return;
            hitFlash = clamped;
            Write(force: false);
        }

        /// <summary>The status that colours the hero, its tint (alpha = strength) and ice (0..1).</summary>
        public void SetStatus(StatusFlags status, Color tint, float ice)
        {
            float clampedIce = Mathf.Clamp01(ice);
            if (status == Status && tint == statusTint && Mathf.Approximately(clampedIce, statusIce)) return;
            Status = status;
            statusTint = tint;
            statusIce = clampedIce;
            Write(force: false);
        }

        /// <summary>Death and revive: no flash, no tint, no ice.</summary>
        public void Clear()
        {
            hitFlash = 0f;
            Status = StatusFlags.None;
            statusTint = Color.clear;
            statusIce = 0f;
            Write(force: false);
        }

        private void Write(bool force)
        {
            if (renderers == null) return;
            bool show = hitFlash > Epsilon || statusTint.a > Epsilon || statusIce > Epsilon;
            if (!show)
            {
                if (!HasBlock && !force) return;
                HasBlock = false;
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] != null) renderers[i].SetPropertyBlock(null);
                }
                return;
            }

            HasBlock = true;
            block ??= new MaterialPropertyBlock();
            block.Clear();
            block.SetFloat(HitFlashId, hitFlash);
            block.SetColor(StatusTintId, statusTint);
            block.SetFloat(StatusIceId, statusIce);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null) renderers[i].SetPropertyBlock(block);
            }
        }
    }
}
