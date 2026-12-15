using UnityEngine;

namespace ProjectB.LevelUp
{
    /// <summary>
    /// Healing heart on the arena. <see cref="HeartDropService"/> drops it, bobs it, pulls it to the hero and heals on
    /// arrival, so the heart has no Update of its own. Unlike a coin it does not spin: the child model leans back 30° towards
    /// the gameplay camera (author: 59°, straight at the camera, looked unnatural) — upright it showed its thin top edge from above. The shader's pickup motion is
    /// off on its material: that motion turns every pickup by a phase from its position, which left some hearts edge-on.
    /// </summary>
    public class HeartPickup : MonoBehaviour
    {
        internal int ActiveIndex = -1;

        private Transform visual;
        private Vector3 visualBase;
        private float bobPhase;

        public bool IsMagnetized { get; private set; }
        public float MagnetSpeed { get; private set; }

        private void EnsureVisual()
        {
            if (visual != null || transform.childCount == 0) return;
            visual = transform.GetChild(0);
            visualBase = visual.localPosition;
        }

        internal void Place(Vector3 position)
        {
            EnsureVisual();
            transform.position = position;
            IsMagnetized = false;
            MagnetSpeed = 0f;
            bobPhase = position.x * 1.37f + position.z * 0.91f;
            if (visual != null) visual.localPosition = visualBase;
        }

        internal void Magnetize(float speed)
        {
            if (IsMagnetized) return;
            IsMagnetized = true;
            MagnetSpeed = speed;
        }

        /// <summary>Lifts the model 0…<paramref name="amplitude"/> above its base, like the coins' bob.</summary>
        internal void Bob(float time, float speed, float amplitude)
        {
            if (visual == null) return;
            float lift = (Mathf.Sin(time * speed + bobPhase) * 0.5f + 0.5f) * amplitude;
            visual.localPosition = new Vector3(visualBase.x, visualBase.y + lift, visualBase.z);
        }
    }
}
