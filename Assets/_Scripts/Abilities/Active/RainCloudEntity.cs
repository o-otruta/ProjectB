using UnityEngine;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Sprint 21.7d: one cloud of <see cref="RainCloudAbility"/> — a low voxel storm cloud (child "Visuals") with rain
    /// streaks from its own particle system (child "Rain"). The ability drives the timing and the damage; the entity
    /// only places, animates and shows the cloud. Pooled by the ability, nothing is created while it rains.
    /// </summary>
    public class RainCloudEntity : MonoBehaviour
    {
        private const float BOB_AMPLITUDE = 0.12f;
        private const float BOB_SPEED = 1.6f;
        private const float SPIN_SPEED = 6f;
        private const float REFERENCE_RADIUS = 2.6f;

        private Transform visual;
        private ParticleSystem rain;
        private AbilityVisualScale visualSize;

        // Touches the transforms while the pool is built (see AbilityVisualScale.Bind).
        private void Awake() => visualSize.Bind(transform);

        private float height;
        private float baseRate = -1f;
        private float phase;

        public bool IsActive { get; private set; }
        /// <summary>Point on the ground under the cloud: the centre of the rain and of its puddle.</summary>
        public Vector3 GroundPosition { get; private set; }
        public float Remaining { get; set; }
        public float NextTickTime { get; set; }
        /// <summary>Overdrive: where the cloud drifts (the middle of its group).</summary>
        public Vector3 FollowTarget { get; set; }
        public ParticleSystem Rain => rain;
        /// <summary>Sprint 21.18: every tick of this cloud spills the same uneven blot (<see cref="ProjectB.Elements.SurfaceSystem.CreateSeeded"/>).</summary>
        public uint ShapeSeed { get; private set; }

        public void Activate(Vector3 ground, float duration, float radius, float height, float visualScale)
        {
            CacheParts();
            ShapeSeed = (uint)UnityEngine.Random.Range(1, int.MaxValue);
            this.height = height;
            Remaining = duration;
            NextTickTime = 0f;
            IsActive = true;
            phase = Random.value * 6.2831855f;
            visualSize.Apply(transform, Mathf.Max(0.5f, visualScale));
            Place(ground);
            FollowTarget = GroundPosition;
            gameObject.SetActive(true);
            SetRadius(radius);
            if (rain != null)
            {
                // Streaks live exactly as long as they take to reach the ground from the cloud's height.
                ParticleSystem.MainModule main = rain.main;
                main.startLifetimeMultiplier = Mathf.Max(0.5f, rain.transform.position.y) / Mathf.Max(1f, main.startSpeedMultiplier);
                rain.Clear(true);
                rain.Play(true);
            }
        }

        public void Place(Vector3 ground)
        {
            ground.y = 0f;
            GroundPosition = ground;
            transform.position = ground + Vector3.up * height;
        }

        /// <summary>Spreads the rain over <paramref name="radius"/> and keeps its density per square metre.</summary>
        public void SetRadius(float radius)
        {
            if (rain == null) return;
            ParticleSystem.ShapeModule shape = rain.shape;
            shape.radius = Mathf.Max(0.3f, radius * 0.9f);
            ParticleSystem.EmissionModule emission = rain.emission;
            if (baseRate < 0f) baseRate = emission.rateOverTimeMultiplier;
            float areaRatio = radius * radius / (REFERENCE_RADIUS * REFERENCE_RADIUS);
            emission.rateOverTimeMultiplier = baseRate * Mathf.Clamp(areaRatio, 0.5f, 3f);
        }

        public void Step(float dt)
        {
            if (!IsActive || visual == null) return;
            phase += dt * BOB_SPEED;
            visual.localPosition = new Vector3(0f, Mathf.Sin(phase) * BOB_AMPLITUDE, 0f);
            visual.Rotate(0f, SPIN_SPEED * dt, 0f, Space.Self);
        }

        public void Deactivate()
        {
            IsActive = false;
            Remaining = 0f;
            CacheParts();
            if (rain != null) rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            gameObject.SetActive(false);
        }

        private void CacheParts()
        {
            if (visual == null)
            {
                visual = transform.Find("Visuals");
                if (visual == null && transform.childCount > 0) visual = transform.GetChild(0);
            }
            if (rain == null) rain = GetComponentInChildren<ParticleSystem>(true);
        }
    }
}
