using UnityEngine;
using UnityEngine.UI;
using VContainer;
using ProjectB.Core.Events;
using ProjectB.Player;

namespace ProjectB.UI
{
    /// <summary>
    /// Full-screen crimson vignette overlay that flashes on hero hit. A tick of an element status flashes it only in
    /// the Full status feedback (<see cref="HeroDamageFeedback"/>, 22.4d).
    /// Zero GC allocations in Update.
    /// </summary>
    public class DamageVignetteUI : MonoBehaviour
    {
        [SerializeField] private Image vignetteImage;
        [SerializeField] private Color hitFlashColor = new Color(0.95f, 0.08f, 0.08f, 1f);
        [SerializeField] [Range(0f, 1f)] private float maxFlashAlpha = 0.18f;
        [SerializeField] [Min(0.01f)] private float flashDuration = 0.14f;

        private HeroHealth heroHealth;
        private bool isSubscribed;
        private float flashStrength;
        private float flashRemaining;
        private float currentAlpha = -1f;
        private bool isDead;

        public float CurrentAlpha => Mathf.Max(0f, currentAlpha);
        public Image VignetteImage => vignetteImage;

        [Inject]
        public void Construct(HeroHealth heroHealth = null)
        {
            Unsubscribe();
            this.heroHealth = heroHealth;
            Subscribe();
            if (this.heroHealth != null)
            {
                HandleHeroHealthChanged(this.heroHealth.CurrentHp, this.heroHealth.MaxHp);
            }
        }

        private void Awake()
        {
            if (vignetteImage == null)
            {
                vignetteImage = GetComponent<Image>();
            }
            if (vignetteImage != null)
            {
                vignetteImage.raycastTarget = false;
            }
            ApplyAlpha(0f);
        }

        private void OnEnable()
        {
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
        }

        private void Subscribe()
        {
            if (isSubscribed || heroHealth == null) return;
            heroHealth.OnDamageTaken += HandleHeroDamageTaken;
            heroHealth.OnHealthChanged += HandleHeroHealthChanged;
            isSubscribed = true;
        }

        private void Unsubscribe()
        {
            if (!isSubscribed || heroHealth == null) return;
            heroHealth.OnDamageTaken -= HandleHeroDamageTaken;
            heroHealth.OnHealthChanged -= HandleHeroHealthChanged;
            isSubscribed = false;
        }

        private void HandleHeroDamageTaken(int amount, HeroDamageKind kind)
        {
            if (!HeroDamageFeedback.HitFeel(kind, heroHealth.StatusFeedback)) return;
            if (amount > 0 && heroHealth.MaxHp > 0)
            {
                TriggerDamageFlash((float)amount / heroHealth.MaxHp);
            }
        }

        private void HandleHeroHealthChanged(int curHp, int maxHp)
        {
            isDead = curHp <= 0;
            if (isDead)
            {
                flashRemaining = 0f;
                ApplyAlpha(0f);
            }
        }

        public void TriggerDamageFlash(float normalizedStrength = 1f)
        {
            if (isDead) return;
            float strength = Mathf.Clamp01(normalizedStrength);
            if (strength <= 0f) return;
            flashStrength = Mathf.Max(strength, flashStrength * flashRemaining);
            flashRemaining = 1f;
            TickVignette(0f);
        }

        public void TickVignette(float deltaTime)
        {
            if (deltaTime > 0f && flashRemaining > 0f)
            {
                flashRemaining = Mathf.Max(0f, flashRemaining - deltaTime / flashDuration);
            }

            ApplyAlpha(maxFlashAlpha * flashStrength * flashRemaining);
        }

        private void Update()
        {
            TickVignette(Time.unscaledDeltaTime);
        }

        private void ApplyAlpha(float alpha)
        {
            float clamped = Mathf.Clamp01(alpha);
            if (Mathf.Approximately(currentAlpha, clamped)) return;
            currentAlpha = clamped;

            if (vignetteImage != null)
            {
                Color c = hitFlashColor;
                c.a = clamped;
                vignetteImage.color = c;
                bool shouldEnable = clamped > 0.002f;
                if (vignetteImage.enabled != shouldEnable)
                {
                    vignetteImage.enabled = shouldEnable;
                }
            }
        }
    }
}
