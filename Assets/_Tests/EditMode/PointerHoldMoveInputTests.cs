using NUnit.Framework;
using UnityEngine;
using ProjectB.Core;
using ProjectB.Data.Platform;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Mouse-hold movement (21.14): the hero's body runs toward the cursor as seen on screen while the left button
    /// is held. The frame logic (<see cref="PointerHoldMoveInput.Step"/>) and the aim are tested without devices.
    /// </summary>
    public class PointerHoldMoveInputTests
    {
        private static readonly Vector3 HeroFeet = new Vector3(10f, 0f, -4f);
        private static readonly Vector3 HeroCentre = HeroFeet + new Vector3(0f, 0.9f, 0f);
        private static readonly Vector2 East = new Vector2(1f, 0f);
        private static readonly Vector2 West = new Vector2(-1f, 0f);

        private InputConfig config;

        [SetUp]
        public void SetUp()
        {
            config = ScriptableObject.CreateInstance<InputConfig>();
        }

        [TearDown]
        public void TearDown()
        {
            if (config != null) Object.DestroyImmediate(config);
        }

        private PointerHoldMoveInput Create() => new PointerHoldMoveInput(config);

        /// <summary>One frame with the run playing (unless <paramref name="canMove"/> is false).</summary>
        private static Vector2 Frame(PointerHoldMoveInput input, bool held, bool pressed, Vector2 aim,
            bool blocked = false, bool canMove = true)
        {
            return input.Step(canMove, held, pressed, blocked, aim);
        }

        [Test]
        public void ResolveDirection_PointsFromTheHeroToTheCursorPoint()
        {
            Vector2 heroScreen = new Vector2(640f, 360f);
            Vector2 east = PointerHoldMoveInput.ResolveDirection(new Vector2(900f, 360f), heroScreen, 30f,
                HeroCentre, HeroCentre + new Vector3(5f, 0f, 0f));
            Assert.AreEqual(1f, east.x, 1e-4f);
            Assert.AreEqual(0f, east.y, 1e-4f);

            Vector2 diagonal = PointerHoldMoveInput.ResolveDirection(new Vector2(500f, 200f), heroScreen, 30f,
                HeroCentre, HeroCentre + new Vector3(-2f, 0f, -2f));
            Assert.AreEqual(1f, diagonal.magnitude, 1e-4f, "Full speed: always a unit vector");
            Assert.AreEqual(diagonal.x, diagonal.y, 1e-4f);
            Assert.Less(diagonal.x, 0f);
        }

        [Test]
        public void ResolveDirection_CursorOverTheHero_StopsHim()
        {
            Vector2 heroScreen = new Vector2(640f, 360f);
            Vector3 beside = HeroCentre + new Vector3(0.2f, 0f, 0f);
            Assert.AreEqual(Vector2.zero, PointerHoldMoveInput.ResolveDirection(new Vector2(646f, 364f), heroScreen, 10.8f, HeroCentre, beside));
            Assert.AreNotEqual(Vector2.zero, PointerHoldMoveInput.ResolveDirection(new Vector2(652f, 360f), heroScreen, 10.8f, HeroCentre, beside));

            Assert.AreEqual(10.8f, PointerHoldMoveInput.DeadZonePixels(0.015f, 1280, 720), 1e-3f, "Share of the short side");
            Assert.AreEqual(7.65f, PointerHoldMoveInput.DeadZonePixels(0.015f, 907, 510), 1e-3f);
        }

        [Test]
        public void AimFromScreen_TheBodyRunsStraightAtTheCursor_EvenRightBesideIt()
        {
            var camGo = new GameObject("PointerAimTestCamera", typeof(Camera));
            try
            {
                Camera cam = GameplayCamera(camGo);
                Vector2 heroScreen = cam.WorldToScreenPoint(HeroCentre);
                float deadZone = PointerHoldMoveInput.DeadZonePixels(0.015f, cam.pixelWidth, cam.pixelHeight);

                // Beside the chest, just outside the dead zone: sideways. From the feet this aimed ~50° up the screen.
                Vector2 beside = PointerHoldMoveInput.AimFromScreen(cam, heroScreen + new Vector2(deadZone + 4f, 0f), HeroCentre, deadZone);
                Assert.AreEqual(1f, beside.x, 1e-3f, "Cursor right of the chest: east");
                Assert.AreEqual(0f, beside.y, 1e-3f);
                Vector2 below = PointerHoldMoveInput.AimFromScreen(cam, heroScreen - new Vector2(0f, deadZone + 4f), HeroCentre, deadZone);
                Assert.AreEqual(-1f, below.y, 1e-3f, "Cursor on the legs: toward the camera, not away");

                Vector2 diagonal = PointerHoldMoveInput.AimFromScreen(cam, cam.WorldToScreenPoint(HeroCentre + new Vector3(4f, 0f, 4f)), HeroCentre, deadZone);
                Assert.AreEqual(45f, Mathf.Atan2(diagonal.y, diagonal.x) * Mathf.Rad2Deg, 0.1f);

                Assert.AreEqual(Vector2.zero, PointerHoldMoveInput.AimFromScreen(cam, heroScreen + new Vector2(deadZone - 1f, 0f), HeroCentre, deadZone),
                    "Inside the small circle on the body: stop");
            }
            finally
            {
                Object.DestroyImmediate(camGo);
            }
        }

        /// <summary>Gameplay camera: offset (0; 20; -12) behind the hero, narrow lens.</summary>
        private static Camera GameplayCamera(GameObject camGo)
        {
            Camera cam = camGo.GetComponent<Camera>();
            cam.fieldOfView = 32f;
            camGo.transform.position = HeroFeet + new Vector3(0f, 20f, -12f);
            camGo.transform.rotation = Quaternion.LookRotation(new Vector3(0f, -20f, 12f));
            return cam;
        }

        [Test]
        public void IntersectGround_FindsTheGroundSpotUnderTheCursor_ThroughTheGameCamera()
        {
            var camGo = new GameObject("PointerTestCamera", typeof(Camera));
            try
            {
                Camera cam = GameplayCamera(camGo);

                Vector3 target = HeroFeet + new Vector3(3f, 0f, 2f);
                Vector3 screen = cam.WorldToScreenPoint(target);
                Assert.IsTrue(PointerHoldMoveInput.IntersectGround(cam.ScreenPointToRay(screen), HeroFeet.y, out Vector3 ground));
                Assert.AreEqual(target.x, ground.x, 0.01f);
                Assert.AreEqual(target.z, ground.z, 0.01f);
            }
            finally
            {
                Object.DestroyImmediate(camGo);
            }

            Assert.IsFalse(PointerHoldMoveInput.IntersectGround(new Ray(Vector3.up, Vector3.forward), 0f, out _), "Parallel ray");
            Assert.IsFalse(PointerHoldMoveInput.IntersectGround(new Ray(Vector3.up, Vector3.up), 0f, out _), "Ground behind the ray");
        }

        [Test]
        public void Hold_RunsWhileHeld_FollowsTheCursor_AndStopsOnRelease()
        {
            PointerHoldMoveInput input = Create();

            Assert.AreEqual(Vector2.zero, Frame(input, held: false, pressed: false, East), "No button, no movement");

            Assert.AreEqual(East, Frame(input, held: true, pressed: true, East));
            Assert.IsTrue(input.IsHolding);
            Assert.AreEqual(West, Frame(input, held: true, pressed: false, West), "The hero follows the cursor while held");
            Assert.AreEqual(Vector2.zero, Frame(input, held: true, pressed: false, Vector2.zero), "Cursor over the hero");
            Assert.IsTrue(input.IsHolding, "Pausing over the hero does not end the hold");

            Assert.AreEqual(Vector2.zero, Frame(input, held: false, pressed: false, East), "Released: the hero stops");
            Assert.IsFalse(input.IsHolding);
        }

        [Test]
        public void PressOnUiOrBuildSlot_NeverMovesTheHero_UntilANewPress()
        {
            PointerHoldMoveInput input = Create();

            Assert.AreEqual(Vector2.zero, Frame(input, held: true, pressed: true, East, blocked: true), "Click on UI");
            Assert.AreEqual(Vector2.zero, Frame(input, held: true, pressed: false, East),
                "Dragging off the button keeps the hero still");
            Frame(input, held: false, pressed: false, East);

            Assert.AreEqual(East, Frame(input, held: true, pressed: true, East), "A new press on the arena runs");
        }

        [Test]
        public void LeavingPlaying_EndsTheHold_AndAButtonHeldFromAModalDoesNotRun()
        {
            PointerHoldMoveInput input = Create();

            Frame(input, held: true, pressed: true, East);
            Assert.AreEqual(Vector2.zero, Frame(input, held: true, pressed: false, East, canMove: false), "LevelUp opens");
            Assert.AreEqual(Vector2.zero, Frame(input, held: true, pressed: false, East),
                "Back in Playing with the button still held: no run without a new press");

            Frame(input, held: false, pressed: false, East);
            // Pressed while not Playing (a modal button), still held when the run resumes.
            Frame(input, held: true, pressed: true, East, canMove: false);
            Assert.AreEqual(Vector2.zero, Frame(input, held: true, pressed: false, East));

            Assert.AreEqual(East, Frame(input, held: true, pressed: true, East));
        }

        [Test]
        public void MoveInputService_AddsTheMouseHold_ToOtherSources()
        {
            PointerHoldMoveInput pointer = Create();
            var move = new MoveInputService(null, null, config, null, pointer);
            Assert.AreEqual(Vector2.zero, move.Direction);

            Frame(pointer, held: true, pressed: true, East);
            Assert.AreEqual(East, move.Direction, "Mouse hold alone passes through");

            Vector2 sum = MoveInputService.Aggregate(new Vector2(0f, 1f), Vector2.zero, East, 0.15f);
            Assert.AreEqual(1f, sum.magnitude, 1e-4f, "Keys plus mouse stay within the unit circle");
            Assert.AreEqual(sum.x, sum.y, 1e-4f);

            Assert.Less(MoveInputService.Aggregate(West, Vector2.zero, East, 0.15f).magnitude, 1e-4f, "Opposite sources cancel");

            move.SetOverride(new Vector2(0f, -1f));
            Assert.AreEqual(new Vector2(0f, -1f), move.Direction, "Bots and tests still override every source");
        }

        [Test]
        public void StepAimAndDirection_AllocateNothing()
        {
            PointerHoldMoveInput pointer = Create();
            var move = new MoveInputService(null, null, config, null, pointer);
            Frame(pointer, held: true, pressed: true, East);
            Vector2 sum = move.Direction;
            Vector2 heroScreen = new Vector2(640f, 360f);

            Assert.IsTrue(GcAllocs.CanCount());
            GcAllocs.Begin();
            for (int i = 0; i < 200; i++)
            {
                Vector2 aim = PointerHoldMoveInput.ResolveDirection(new Vector2(900f, 360f), heroScreen, 36f,
                    HeroCentre, HeroCentre + Vector3.right * 5f);
                Frame(pointer, held: true, pressed: false, aim);
                sum += move.Direction;
            }
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations);
            Assert.Greater(sum.x, 0f);
        }

        [Test]
        public void InputConfig_EnablesMouseHold_WithASmallScreenDeadZone()
        {
            var asset = Resources.Load<InputConfig>(InputConfig.RESOURCE_PATH);
            Assert.IsNotNull(asset);
            Assert.IsTrue(asset.pointerHoldMove);
            Assert.Greater(asset.pointerMoveDeadZone, 0f);
            Assert.LessOrEqual(asset.pointerMoveDeadZone, 0.03f,
                "A small circle on the body: a cursor swept across the hero should only flip the direction (author, 09.12.2026)");
        }
    }
}
