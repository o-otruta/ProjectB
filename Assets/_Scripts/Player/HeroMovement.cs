using UnityEngine;
using ProjectB.Combat;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Meta;
using ProjectB.UI;
using ProjectB.Visuals;
using VContainer;

namespace ProjectB.Player
{
    public class HeroMovement : MonoBehaviour, ISlowable
    {
        [SerializeField] private HeroData heroData;
        private MoveInputService moveInput;
        private VirtualJoystick joystick;
        
        [Tooltip("Модель персонажа (должна быть дочерним объектом), чтобы вращать только визуал, не трогая физику")]
        [SerializeField] private Transform visualModel;

        [Tooltip("Покадровый аниматор воксельной модели героя")]
        [SerializeField] private VoxelMeshAnimator meshAnimator;
        
        private HeroHealth hp;
        private Rigidbody rb;
        private HeroRuntimeStats runtimeStats;
        private SelectedHeroService selectedHeroService;
        private RunLaunchContext launchContext;
        private HeroCrowdContact crowdContact;
        private HeroData activeHeroData;
        private GameObject spawnedVisualModel;
        private float baseSpeed = 5f;
        private float moveSpeed;
        private float slowFactor = 1f;
        private float slowTimer = 0f;
        private float statusSpeedFactor = 1f;

        public float CurrentSlowFactor => slowTimer > 0f ? slowFactor : 1f;
        public bool IsSlowed => slowTimer > 0f;
        /// <summary>Speed multiplier of the hero's element statuses (22.4c, set by HeroElementStatus); 1 = none.</summary>
        public float StatusSpeedFactor => statusSpeedFactor;
        /// <summary>The strongest of the timed slows (bites, frost zones) and the statuses wins; they do not stack.</summary>
        public float EffectiveMoveSpeed => moveSpeed * Mathf.Min(CurrentSlowFactor, statusSpeedFactor);

        /// <summary>Chilled, Tarred, Frozen and Stunned slow the hero for as long as they last (22.4c).</summary>
        public void SetStatusSpeedFactor(float factor) => statusSpeedFactor = Mathf.Clamp(factor, 0.1f, 1f);

        public void Construct(
            MoveInputService moveInput,
            HeroRuntimeStats runtimeStats,
            SelectedHeroService selectedHeroService = null,
            VirtualJoystick joystick = null,
            RunLaunchContext launchContext = null,
            HeroCrowdContact crowdContact = null)
        {
            this.moveInput = moveInput;
            this.runtimeStats = runtimeStats;
            this.selectedHeroService = selectedHeroService;
            this.joystick = joystick;
            this.launchContext = launchContext;
            this.crowdContact = crowdContact;
        }

        [Inject]
        private void InjectFromContainer(IObjectResolver resolver)
        {
            if (resolver == null) return;
            resolver.TryResolve(out MoveInputService resolvedMove);
            resolver.TryResolve(out HeroRuntimeStats resolvedStats);
            resolver.TryResolve(out SelectedHeroService resolvedHeroSvc);
            resolver.TryResolve(out VirtualJoystick resolvedJoystick);
            resolver.TryResolve(out RunLaunchContext resolvedLaunch);
            resolver.TryResolve(out HeroCrowdContact resolvedCrowd);
            Construct(resolvedMove, resolvedStats, resolvedHeroSvc, resolvedJoystick, resolvedLaunch, resolvedCrowd);
        }

        void Start()
        {
            hp = GetComponent<HeroHealth>();
            rb = GetComponent<Rigidbody>();
            activeHeroData = launchContext != null && launchContext.IsAttract
                ? launchContext.ResolveHero(selectedHeroService) ?? heroData
                : (selectedHeroService?.GetSelectedHero() ?? heroData);
            baseSpeed = activeHeroData != null ? activeHeroData.moveSpeed : 5f;

            ApplyVisualModel(activeHeroData);

            if (meshAnimator == null)
            {
                meshAnimator = GetComponentInChildren<VoxelMeshAnimator>();
            }

            if (runtimeStats != null)
            {
                runtimeStats.OnStatsChanged += RefreshMoveSpeed;
            }
            RefreshMoveSpeed();
        }

        private void ApplyVisualModel(HeroData hero)
        {
            if (runtimeStats == null || hero == null || hero.visualModelPrefab == null || visualModel == null)
            {
                return;
            }

            if (spawnedVisualModel != null)
            {
                if (Application.isPlaying) Destroy(spawnedVisualModel);
                else DestroyImmediate(spawnedVisualModel);
                spawnedVisualModel = null;
            }

            for (int i = 0; i < visualModel.childCount; i++)
            {
                Transform child = visualModel.GetChild(i);
                if (child.name != "FirePoint")
                {
                    child.gameObject.SetActive(false);
                }
            }

            spawnedVisualModel = Instantiate(hero.visualModelPrefab, visualModel);
            spawnedVisualModel.transform.localPosition = Vector3.zero;
            spawnedVisualModel.transform.localRotation = Quaternion.identity;
            spawnedVisualModel.transform.localScale = Vector3.one;
            meshAnimator = spawnedVisualModel.GetComponentInChildren<VoxelMeshAnimator>();
            hp?.RefreshRenderers();
        }

        /// <summary>Live hero swap while running an Attract battle in the main menu.</summary>
        public void SetAttractHero(HeroData hero)
        {
            if (hero == null) return;
            activeHeroData = hero;
            baseSpeed = hero.moveSpeed;
            ApplyVisualModel(hero);
            if (meshAnimator == null)
            {
                meshAnimator = GetComponentInChildren<VoxelMeshAnimator>();
            }
            RefreshMoveSpeed();
        }

        private void OnDestroy()
        {
            if (runtimeStats != null)
            {
                runtimeStats.OnStatsChanged -= RefreshMoveSpeed;
            }
        }

        private void RefreshMoveSpeed()
        {
            moveSpeed = runtimeStats != null ? runtimeStats.GetMoveSpeed(baseSpeed) : baseSpeed;
        }

        private Vector2 ReadInputDirection()
        {
            if (moveInput != null) return moveInput.Direction;
            return joystick != null ? joystick.Direction : Vector2.zero;
        }

        void FixedUpdate()
        {
            if (rb == null || (moveInput == null && joystick == null)) return;
            if (hp != null && hp.IsDead) 
            {
                crowdContact?.Reset();
                rb.linearVelocity = Vector3.zero;
                return;
            }

            // Перемещение по XZ (ввод X это мирской X, ввод Y это мирской Z)
            Vector2 input = ReadInputDirection();
            Vector3 moveDir = new Vector3(input.x, 0f, input.y);
            Vector3 velocity = moveDir * EffectiveMoveSpeed;
            if (crowdContact != null)
            {
                velocity = crowdContact.Resolve(rb.position, velocity, Time.fixedDeltaTime);
            }

            // Устанавливаем скорость напрямую.
            // Это жестко контролирует движение и сбрасывает любые силы (импульсы).
            rb.linearVelocity = velocity;
        }

        void Update()
        {
            if (slowTimer > 0f && Time.deltaTime > 0f)
            {
                slowTimer -= Time.deltaTime;
                if (slowTimer <= 0f)
                {
                    slowTimer = 0f;
                    slowFactor = 1f;
                }
            }

            HeroData data = activeHeroData != null ? activeHeroData : heroData;
            if (data == null || (moveInput == null && joystick == null) || Time.deltaTime <= 0f) return;
            if (hp != null && hp.IsDead)
            {
                ClearSlow();
                if (meshAnimator != null && meshAnimator.IsPlaying)
                {
                    meshAnimator.Stop();
                }
                return;
            }

            Vector2 input = ReadInputDirection();
            Vector3 moveDir = new Vector3(input.x, 0f, input.y);
            bool isMoving = moveDir.sqrMagnitude > 0.01f;
            
            // Плавный поворот визуальной модели в сторону движения (framerate-independent)
            if (isMoving && visualModel != null)
            {
                Quaternion targetRotation = Quaternion.LookRotation(moveDir);
                float t = 1f - Mathf.Exp(-data.rotationSpeed * Time.deltaTime);
                visualModel.rotation = Quaternion.Slerp(visualModel.rotation, targetRotation, t);
            }

            if (meshAnimator != null)
            {
                if (isMoving)
                {
                    meshAnimator.Play();
                }
                else if (meshAnimator.IsPlaying)
                {
                    meshAnimator.Stop();
                }
            }
        }

        public float MoveSpeed => moveSpeed;

        /// <summary>Visual model that turns toward the movement direction (hero facing for melee sweeps).</summary>
        public Transform VisualModel => visualModel;

        public void ApplySlow(float factor, float duration)
        {
            if (duration <= 0f) return;
            float clampedFactor = Mathf.Clamp(factor, 0.25f, 1f);
            if (slowTimer <= 0f || clampedFactor < slowFactor)
            {
                slowFactor = clampedFactor;
            }
            if (duration > slowTimer)
            {
                slowTimer = duration;
            }
        }

        public void ClearSlow()
        {
            slowFactor = 1f;
            slowTimer = 0f;
        }

        public void IncreaseMoveSpeed(float amount)
        {
            if (runtimeStats != null)
            {
                runtimeStats.AddMoveSpeed(amount);
            }
            else
            {
                moveSpeed += amount;
            }
        }
    }
}
