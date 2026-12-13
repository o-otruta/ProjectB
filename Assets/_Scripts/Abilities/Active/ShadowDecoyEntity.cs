using UnityEngine;
using ProjectB.Combat;
using ProjectB.Elements;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Holographic decoy spawned by <see cref="ShadowDecoyAbility"/>. Acts as an attack target for taunted
    /// enemies (absorbs contact damage), pulses taunt and detonates when its lifetime ends.
    /// </summary>
    public class ShadowDecoyEntity : MonoBehaviour, IDamageable
    {
        private const float HOVER_AMPLITUDE = 0.12f;
        private const float HOVER_SPEED = 4f;

        private ShadowDecoyAbility owner;
        private float remaining;
        private float nextTauntTime;
        private bool detonated = true;
        private Vector3 groundPosition;
        private Transform visual;
        private AbilityVisualScale visualSize;

        // Sprint 21.7d: a decoy standing in a puddle glows in its element (it will explode with it).
        private ElementTint tint;

        internal void CacheParts()
        {
            visualSize.Bind(transform);
            if (transform.childCount > 0) visual = transform.GetChild(0);
            tint ??= new ElementTint(gameObject);
        }

        public bool IsDead => detonated;
        public float Remaining => remaining;
        public bool IsActive => !detonated;
        public int AbsorbedHits { get; private set; }
        /// <summary>Element the decoy shows right now (the puddle under it).</summary>
        public Element ShownElement => tint != null ? tint.Shown : Element.None;

        public void Activate(ShadowDecoyAbility owner, Vector3 position, float lifetime, float visualScale = 1f)
        {
            this.owner = owner;
            remaining = lifetime;
            nextTauntTime = 0f;
            detonated = false;
            AbsorbedHits = 0;
            groundPosition = position;
            transform.position = position;
            if (visual == null && transform.childCount > 0) visual = transform.GetChild(0);
            visualSize.Apply(transform, visualScale);
            tint?.Show(Element.None, null);
            gameObject.SetActive(true);
        }

        /// <summary>Tints the decoy in the element of the puddle it stands in (None clears it).</summary>
        public void ShowElement(Element element, ElementConfig config)
        {
            if (tint == null)
            {
                if (element == Element.None) return;
                tint = new ElementTint(gameObject);
            }
            tint.Show(element, config);
        }

        public void TakeDamage(int amount)
        {
            if (!detonated && amount > 0) AbsorbedHits++;
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        public void Step(float dt)
        {
            if (detonated || dt <= 0f) return;

            remaining -= dt;
            if (visual != null)
            {
                visual.localPosition = new Vector3(0f, Mathf.Sin(Time.time * HOVER_SPEED) * HOVER_AMPLITUDE, 0f);
                visual.Rotate(0f, 90f * dt, 0f, Space.Self);
            }

            if (Time.time >= nextTauntTime && owner != null)
            {
                nextTauntTime = Time.time + owner.TauntPulseInterval;
                owner.PulseTaunt(this);
            }

            if (remaining <= 0f)
            {
                Detonate();
            }
        }

        public void Detonate()
        {
            if (detonated) return;
            detonated = true;
            owner?.HandleDecoyDetonated(this, groundPosition);
            gameObject.SetActive(false);
        }

        public void ForceDeactivate()
        {
            detonated = true;
            tint?.Show(Element.None, null);
            gameObject.SetActive(false);
        }
    }
}
