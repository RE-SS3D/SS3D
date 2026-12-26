using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Body network state Phase 4, P4.1: the owner's root is drawn eased between its last two movement steps, each step starts
    /// from the stepped pose, never the drawn one, and another mover's write to the root wins over the easing
    /// (<see cref="BodyRootSmoother"/>).
    /// </summary>
    public class BodyRootSmootherTests
    {
        private GameObject _body;
        private Transform Root => _body.transform;

        [SetUp]
        public void SetUp() => _body = new GameObject("BodyRootSmootherTests");

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_body);

        /// <summary>One step that moves the root from where it stands by <paramref name="step"/>.</summary>
        private static void Step(BodyRootSmoother smoother, Transform root, Vector3 step)
        {
            smoother.BeginStep(root);
            root.position += step;
            smoother.EndStep(root);
        }

        [Test]
        public void Frames_DrawBetweenTheLastTwoSteps_AndTheNextStepStartsFromTheStepped()
        {
            BodyRootSmoother smoother = new();
            Step(smoother, Root, Vector3.forward);
            smoother.Draw(Root, 0.25f);
            Assert.AreEqual(new Vector3(0f, 0f, 0.25f), Root.position, "A quarter through the tick, a quarter of the way.");

            smoother.Draw(Root, 0.75f);
            Assert.AreEqual(new Vector3(0f, 0f, 0.75f), Root.position);

            smoother.BeginStep(Root);
            Assert.AreEqual(Vector3.forward, Root.position, "The step starts where the last one ended, not at the drawn pose.");
            Root.position += Vector3.forward;
            smoother.EndStep(Root);
            smoother.Draw(Root, 0.5f);
            Assert.AreEqual(new Vector3(0f, 0f, 1.5f), Root.position);
        }

        [Test]
        public void AnotherMoversPush_StopsTheEasing_AndTheNextStepStartsThere()
        {
            BodyRootSmoother smoother = new();
            Step(smoother, Root, Vector3.forward);
            smoother.Draw(Root, 0.5f);

            Root.position = new Vector3(5f, 0f, 0f);
            smoother.Draw(Root, 0.9f);
            Assert.AreEqual(new Vector3(5f, 0f, 0f), Root.position, "The easing doesn't undo a drag, wind or teleport.");
            Assert.IsFalse(smoother.IsEasing);

            smoother.BeginStep(Root);
            Assert.AreEqual(new Vector3(5f, 0f, 0f), Root.position, "The next step starts from the push.");
        }

        [Test]
        public void AFacingWrittenAlone_IsKept_AndThePositionEasesOn()
        {
            BodyRootSmoother smoother = new();
            Step(smoother, Root, Vector3.forward);
            smoother.Draw(Root, 0.5f);

            Quaternion held = Quaternion.Euler(0f, 90f, 0f);
            Root.rotation = held;
            smoother.Draw(Root, 0.75f);
            Assert.AreEqual(new Vector3(0f, 0f, 0.75f), Root.position, "The position eases on.");
            Assert.IsTrue(Root.rotation == held, "A held facing isn't eased away.");

            smoother.BeginStep(Root);
            Assert.AreEqual(Vector3.forward, Root.position);
            Assert.IsTrue(Root.rotation == held, "The step starts with the held facing.");
        }

        /// <summary>P4.6: a reconcile bringing a server teleport inside the tick, between the restore and the step.</summary>
        [Test]
        public void ATeleportBeforeTheStep_EasesFromTheNewSpot_NotAcross()
        {
            BodyRootSmoother smoother = new();
            Step(smoother, Root, Vector3.forward);
            smoother.Draw(Root, 0.5f);

            smoother.BeginStep(Root);
            Root.position = new Vector3(20f, 0f, 0f);
            smoother.Restart(Root);
            Root.position += Vector3.forward;
            smoother.EndStep(Root);
            smoother.Draw(Root, 0.5f);
            Assert.AreEqual(new Vector3(20f, 0f, 0.5f), Root.position, "Half a step past the teleport, not halfway across 20 m.");
        }

        /// <summary>P4.6: a reconcile bringing a server teleport after the step: no frame is drawn between the two spots.</summary>
        [Test]
        public void ATeleportAfterTheStep_IsDrawnAtOnce_AndTheNextStepStartsThere()
        {
            BodyRootSmoother smoother = new();
            Step(smoother, Root, Vector3.forward);
            Root.position = new Vector3(20f, 0f, 0f);
            smoother.Restart(Root);
            smoother.Draw(Root, 0.5f);
            Assert.AreEqual(new Vector3(20f, 0f, 0f), Root.position);

            smoother.BeginStep(Root);
            Assert.AreEqual(new Vector3(20f, 0f, 0f), Root.position);
        }

        /// <summary>
        /// Stepping off a shuttle with lag (2026-12-26 trace): 4.5 m to make up, and 0.56 m back a third of a second later. The
        /// second one stopped the fade dead, from 28 to 15 m/s in a frame.
        /// </summary>
        [Test]
        public void AJumpDuringAFade_KeepsTheFadesSpeed_AndBothFadeOut()
        {
            const float Tick = 1f / 30f;
            const int SecondJump = 10;
            BodyRootSmoother smoother = new();
            Step(smoother, Root, Vector3.zero);
            Vector3 stepped = Vector3.zero;
            Vector3 drawn = Vector3.zero;
            float lastStep = 0f;
            float harshest = 0f;
            for (int tick = 0; tick < 60; tick++)
            {
                smoother.BeginStep(Root);
                stepped += tick switch { 0 => Vector3.forward * 4.5f, SecondJump => Vector3.back * 0.56f, _ => Vector3.zero };
                Root.position = stepped;
                smoother.Absorb(Root);
                smoother.EndStep(Root);
                smoother.Draw(Root, 1f, Tick);
                float step = Root.position.z - drawn.z;
                harshest = Mathf.Max(harshest, Mathf.Abs(step - lastStep));
                (drawn, lastStep) = (Root.position, step);
            }

            Assert.Less(harshest, 0.2f, "The fade never jerks: its own start is 0.1 m a tick, stopping it dead was 0.41.");
            Assert.AreEqual(3.94f, drawn.z, 1e-3f, "Both jumps are faded out.");
        }

        /// <summary>
        /// Leaving a shuttle at 10 m/s (2026-12-26 traces): the step left the grid before the frame's carry, and the body moved
        /// 0.19 m in a frame that was due a metre.
        /// </summary>
        [Test]
        public void ChangingGrids_TheRootGoesOnAsItWent_AndTheMissedCarryFadesIn()
        {
            const float Frame = 1f / 12f;
            const float Tick = 1f / 30f;
            const ushort Grid = 3;
            Vector3 speed = Vector3.forward * 10f;
            BodyRootSmoother smoother = new();
            Step(smoother, Root, Vector3.zero);
            for (int frame = 0; frame < 5; frame++)
            {
                GridShift shift = new(default, new GridFrame(speed * Frame, 0f));
                Root.position = shift.Point(Root.position);
                smoother.Carry(shift);
                smoother.Draw(Root, 1f, Frame, Grid);
            }

            float last = Root.position.z;
            float step = speed.z * Frame;
            for (int frame = 0; frame < 24; frame++)
            {
                // Two and a half ticks a frame, in the world's frame now; the first frame had but one tick of them.
                smoother.BeginStep(Root);
                Root.position += speed * (frame == 0 ? Tick : Frame);
                smoother.EndStep(Root);
                smoother.Draw(Root, 1f, Frame);
                float moved = Root.position.z - last;
                Assert.AreEqual(speed.z * Frame, moved, frame == 0 ? 1e-3f : 0.2f, $"Frame {frame} after the change.");
                Assert.AreEqual(step, moved, 0.17f, "No frame changes the pace by much.");
                (last, step) = (Root.position.z, moved);
            }

            smoother.BeginStep(Root);
            Assert.AreEqual(Root.position.z, last, 1e-3f, "It ends where the steps are.");
        }

        [Test]
        public void ATeleportThatChangesGrids_IsntEased()
        {
            BodyRootSmoother smoother = new();
            for (int frame = 0; frame < 3; frame++)
            {
                Step(smoother, Root, Vector3.forward);
                smoother.Draw(Root, 1f, 0.1f, 3);
            }

            smoother.BeginStep(Root);
            Root.position = new Vector3(20f, 0f, 0f);
            smoother.Restart(Root);
            smoother.EndStep(Root);
            smoother.Draw(Root, 1f, 0.1f);
            Assert.AreEqual(new Vector3(20f, 0f, 0f), Root.position);
        }

        /// <summary>4.5 m in half a second took a body from 15 to 28 m/s and back.</summary>
        [TestCase(0.2f)]
        [TestCase(1f)]
        [TestCase(4.5f)]
        public void AJump_FadesNoHarderThanTheBodyCanBePulled(float metres)
        {
            const float Tick = 1f / 30f;
            BodyRootSmoother smoother = new();
            Step(smoother, Root, Vector3.zero);
            smoother.BeginStep(Root);
            Root.position = Vector3.forward * metres;
            smoother.Absorb(Root);
            smoother.EndStep(Root);
            float drawn = 0f;
            float speed = 0f;
            for (int frame = 0; frame < 60; frame++)
            {
                smoother.Draw(Root, 1f, Tick);
                float next = (Root.position.z - drawn) / Tick;
                Assert.LessOrEqual(Mathf.Abs(next - speed) / Tick, 24.5f, $"Frame {frame}.");
                (drawn, speed) = (Root.position.z, next);
            }

            Assert.AreEqual(metres, drawn, 1e-3f);
        }

        [Test]
        public void BodyMoverPlace_MovesARootUnderAnEnabledCharacterController()
        {
            CharacterController controller = _body.AddComponent<CharacterController>();
            BodyMover.Place(Root, new Vector3(3f, 1f, -2f), Quaternion.Euler(0f, 45f, 0f));
            Assert.AreEqual(new Vector3(3f, 1f, -2f), Root.position);
            Assert.AreEqual(45f, Root.eulerAngles.y, 0.01f);
            Assert.IsTrue(controller.enabled, "The controller is back on.");
        }

        [Test]
        public void Stopping_PutsTheRootWhereTheLastStepLeftIt()
        {
            BodyRootSmoother smoother = new();
            Step(smoother, Root, Vector3.forward);
            smoother.Draw(Root, 0.3f);
            smoother.Stop(Root);
            Assert.AreEqual(Vector3.forward, Root.position, "A body that stops stepping isn't left a tick behind.");

            smoother.Draw(Root, 0.5f);
            Assert.AreEqual(Vector3.forward, Root.position, "Nothing is drawn until the next step.");
        }
    }
}
