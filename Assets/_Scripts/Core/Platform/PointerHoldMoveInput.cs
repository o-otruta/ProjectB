using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using VContainer;
using VContainer.Unity;
using ProjectB.Data.Platform;
using ProjectB.Player;
using ProjectB.UI;

namespace ProjectB.Core
{
    /// <summary>
    /// Mouse-hold movement (21.14): while the left mouse button is held, the hero runs toward the cursor's point on
    /// the ground. One more source of <see cref="MoveInputService"/>, next to keys, gamepad and the touch joystick.
    /// <para>
    /// A hold counts only if it starts while the run is <see cref="GameState.Playing"/>, in
    /// <see cref="InputMode.KeyboardMouse"/> (mobile browsers fake mouse events from touches; the joystick handles
    /// touch) and not on UI or a build slot. Leaving Playing ends the hold, so the click on a LevelUp card or Resume
    /// does not carry over into the run. The hero's body runs toward the cursor as seen on screen: the direction is
    /// taken in the horizontal plane through the body centre, so a cursor beside the chest means sideways, not toward
    /// the ground spot behind the feet. A small circle around the body centre on screen
    /// (<see cref="InputConfig.pointerMoveDeadZone"/>) stops him. Ticked once per frame; the UI check runs only on the
    /// press frame.
    /// </para>
    /// </summary>
    public sealed class PointerHoldMoveInput : ITickable
    {
        private readonly InputModeService inputMode;
        private readonly bool enabled;
        private readonly float deadZoneShare;
        private GameManager gameManager;
        private HeroHealth hero;
        private CameraController cameraController;
        private AbilityHudUI abilityHud;
        private IObjectResolver sceneResolver;
        private Camera cachedCamera;
        private float bodyCentreOffsetY;
        private EventSystem raycastEventSystem;
        private PointerEventData raycastPointer;
        private readonly List<RaycastResult> raycastResults = new List<RaycastResult>(8);

        /// <summary>The current press started in a valid spot and is still held.</summary>
        public bool IsHolding { get; private set; }

        /// <summary>World-plane direction (x = world X, y = world Z), unit length or zero.</summary>
        public Vector2 Direction { get; private set; }

        public PointerHoldMoveInput(
            InputConfig config = null,
            InputModeService inputMode = null,
            GameManager gameManager = null,
            HeroHealth hero = null,
            CameraController cameraController = null,
            AbilityHudUI abilityHud = null)
        {
            this.inputMode = inputMode;
            this.gameManager = gameManager;
            this.hero = hero;
            this.cameraController = cameraController;
            this.abilityHud = abilityHud;
            enabled = config == null || config.pointerHoldMove;
            deadZoneShare = config != null ? Mathf.Max(0f, config.pointerMoveDeadZone) : 0.015f;
            CacheHeroBody();
        }

        /// <summary>
        /// Scene components are resolved on the first tick, not here: EnemySpawner reaches MoveInputService through
        /// the scene (HeroMovement), MoveInputService resolves this source and GameManager resolves EnemySpawner, so
        /// taking GameManager at construction would close a cycle while the container is built.
        /// </summary>
        [Inject]
        public PointerHoldMoveInput(IObjectResolver resolver)
            : this(TryResolve<InputConfig>(resolver), TryResolve<InputModeService>(resolver))
        {
            sceneResolver = resolver;
        }

        private static T TryResolve<T>(IObjectResolver resolver) where T : class
        {
            return resolver != null && resolver.TryResolve(out T value) ? value : null;
        }

        public void Tick()
        {
            ResolveSceneComponents();
            Mouse mouse = Mouse.current;
            Transform heroTransform = hero != null ? hero.transform : null;
            if (mouse == null || heroTransform == null || !CanMove())
            {
                Step(false, false, false, false, Vector2.zero);
                return;
            }

            ButtonControl button = mouse.leftButton;
            bool held = button.isPressed;
            bool pressedThisFrame = button.wasPressedThisFrame;
            Vector2 screen = mouse.position.ReadValue();
            bool pressBlocked = pressedThisFrame && IsPressBlocked(screen);

            Vector2 aim = Vector2.zero;
            if (held && (IsHolding || (pressedThisFrame && !pressBlocked)))
                aim = ResolveAim(screen, heroTransform.position);
            Step(true, held, pressedThisFrame, pressBlocked, aim);
        }

        /// <summary>
        /// One frame of the hold, without devices (Tick feeds it; tests call it directly). A hold starts only on a
        /// press that is not blocked by UI and lasts while the button is held and the hero may move; while it lasts
        /// the hero follows <paramref name="aim"/> (the direction toward the cursor, zero over the hero).
        /// </summary>
        public Vector2 Step(bool canMove, bool held, bool pressedThisFrame, bool pressBlocked, Vector2 aim)
        {
            if (!canMove || !held) IsHolding = false;
            else if (pressedThisFrame) IsHolding = !pressBlocked;

            Direction = IsHolding ? aim : Vector2.zero;
            return Direction;
        }

        /// <summary>
        /// Direction toward the cursor: zero while the cursor is within <paramref name="deadZonePixels"/> of the hero
        /// on screen, otherwise the unit vector from <paramref name="heroAnchor"/> to <paramref name="cursorPoint"/>
        /// (the cursor ray's point on the horizontal plane through the anchor).
        /// </summary>
        public static Vector2 ResolveDirection(
            Vector2 cursorScreen,
            Vector2 heroScreen,
            float deadZonePixels,
            Vector3 heroAnchor,
            Vector3 cursorPoint)
        {
            if ((cursorScreen - heroScreen).sqrMagnitude <= deadZonePixels * deadZonePixels) return Vector2.zero;
            float dx = cursorPoint.x - heroAnchor.x;
            float dz = cursorPoint.z - heroAnchor.z;
            float sqr = dx * dx + dz * dz;
            if (sqr <= 1e-8f) return Vector2.zero;
            float inv = 1f / Mathf.Sqrt(sqr);
            return new Vector2(dx * inv, dz * inv);
        }

        /// <summary>
        /// Direction from the hero's body centre toward the cursor through <paramref name="cam"/>. The cursor ray meets
        /// the horizontal plane through the body centre, so the body moves on screen straight at the cursor (the feet
        /// would aim at the ground spot behind the body: up to ~50° off for a cursor beside the chest). Far from the
        /// hero both agree within a few degrees. ScreenPointToRay honours the gameplay off-axis projection.
        /// </summary>
        public static Vector2 AimFromScreen(Camera cam, Vector2 cursorScreen, Vector3 bodyCentre, float deadZonePixels)
        {
            if (cam == null) return Vector2.zero;
            Vector3 heroScreen = cam.WorldToScreenPoint(bodyCentre);
            if (!IntersectGround(cam.ScreenPointToRay(cursorScreen), bodyCentre.y, out Vector3 cursorPoint)) return Vector2.zero;
            return ResolveDirection(cursorScreen, heroScreen, deadZonePixels, bodyCentre, cursorPoint);
        }

        /// <summary>Dead zone in pixels: a share of the screen's short side, so it scales with the game frame.</summary>
        public static float DeadZonePixels(float share, int screenWidth, int screenHeight)
        {
            return Mathf.Max(0f, share) * Mathf.Min(screenWidth, screenHeight);
        }

        private Vector2 ResolveAim(Vector2 cursorScreen, Vector3 heroPosition)
        {
            Camera cam = ResolveCamera();
            if (cam == null) return Vector2.zero;
            Vector3 bodyCentre = new Vector3(heroPosition.x, heroPosition.y + bodyCentreOffsetY, heroPosition.z);
            return AimFromScreen(cam, cursorScreen, bodyCentre, DeadZonePixels(deadZoneShare, cam.pixelWidth, cam.pixelHeight));
        }

        /// <summary>Where the ray meets the horizontal plane at <paramref name="groundY"/> in front of its origin.</summary>
        public static bool IntersectGround(Ray ray, float groundY, out Vector3 point)
        {
            point = Vector3.zero;
            float dirY = ray.direction.y;
            if (Mathf.Abs(dirY) < 1e-5f) return false;
            float t = (groundY - ray.origin.y) / dirY;
            if (t < 0f) return false;
            point = ray.origin + ray.direction * t;
            return true;
        }

        private void ResolveSceneComponents()
        {
            if (sceneResolver == null) return;
            IObjectResolver resolver = sceneResolver;
            sceneResolver = null;
            gameManager = TryResolve<GameManager>(resolver);
            hero = TryResolve<HeroHealth>(resolver);
            cameraController = TryResolve<CameraController>(resolver);
            abilityHud = TryResolve<AbilityHudUI>(resolver);
            CacheHeroBody();
        }

        /// <summary>Body centre height relative to the hero pivot, from the hero collider (pivot if none).</summary>
        private void CacheHeroBody()
        {
            bodyCentreOffsetY = 0f;
            if (hero == null || !hero.TryGetComponent(out Collider body) || !body.enabled) return;
            bodyCentreOffsetY = body.bounds.center.y - hero.transform.position.y;
        }

        private bool CanMove()
        {
            if (!enabled) return false;
            if (inputMode != null && inputMode.Mode != InputMode.KeyboardMouse) return false;
            if (gameManager != null && gameManager.CurrentState != GameState.Playing) return false;
            return hero == null || !hero.IsDead;
        }

        private bool IsPressBlocked(Vector2 screen)
        {
            return IsOverUi(screen)
                || (abilityHud != null && abilityHud.isActiveAndEnabled && abilityHud.IsPointerOverSlot(screen));
        }

        /// <summary>
        /// Raycasts the UI at the press point itself. EventSystem.IsPointerOverGameObject answers for the pointer
        /// position of the last UI update, and the cursor can land on a button in the very frame it clicks (the first
        /// click after it enters the game frame), which would run the hero instead of pressing the button.
        /// </summary>
        private bool IsOverUi(Vector2 screen)
        {
            EventSystem eventSystem = EventSystem.current;
            if (eventSystem == null) return false;
            if (raycastPointer == null || raycastEventSystem != eventSystem)
            {
                raycastEventSystem = eventSystem;
                raycastPointer = new PointerEventData(eventSystem);
            }
            raycastPointer.Reset();
            raycastPointer.position = screen;
            raycastResults.Clear();
            eventSystem.RaycastAll(raycastPointer, raycastResults);
            bool hit = raycastResults.Count > 0;
            raycastResults.Clear();
            return hit;
        }

        private Camera ResolveCamera()
        {
            if (cachedCamera != null && cachedCamera.isActiveAndEnabled) return cachedCamera;
            cachedCamera = cameraController != null ? cameraController.GetComponent<Camera>() : null;
            if (cachedCamera == null) cachedCamera = Camera.main;
            return cachedCamera;
        }
    }
}
