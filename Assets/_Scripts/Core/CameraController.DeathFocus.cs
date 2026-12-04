using UnityEngine;

namespace ProjectB.Core
{
    /// <summary>Sprint 20.10e: the camera leans in on the hero during the death beat (screen shake Off keeps it at 0).</summary>
    public partial class CameraController
    {
        private float deathFocus;

        /// <summary>Share by which the camera is closer to the hero than the run framing (0 = no death focus).</summary>
        public float DeathFocus => deathFocus;

        internal void SetDeathFocus(float amount)
        {
            float next = Mathf.Clamp(amount, 0f, 0.6f);
            if (Mathf.Approximately(next, deathFocus)) return;
            deathFocus = next;
            if (cam != null && cam.orthographic) ApplyOrthoSize();
        }
    }
}
