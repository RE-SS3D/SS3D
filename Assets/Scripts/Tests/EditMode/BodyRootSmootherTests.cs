using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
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
