using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Body network state Phase 4, P4.2 (Documents/architecture/2026-12_body-network-state.md): the pure parts of predicted
    /// walking. The server takes a move the owner reports only while something besides the step moves the body
    /// (<see cref="OuterRootPermit"/>); walking bodies drift apart instead of blocking each other (<see cref="BodySoftContact"/>,
    /// Decision 21); a late input is stood in for by the last (<see cref="ServerMoveInputs"/>); and a modified client's input
    /// is made safe before it is stepped (<see cref="BodyMoveReplicate.Sanitize"/>).
    /// </summary>
    public class BodyMoveNetTests
    {
        [Test]
        public void Permit_TakesATinyMove_Always()
        {
            OuterRootPermit permit = new();

            Assert.IsTrue(permit.Allows(new Vector3(0.01f, 0f, 0f), 10f));
        }

        [Test]
        public void Permit_RefusesAMove_WhenNothingMovesTheBody()
        {
            OuterRootPermit permit = new();

            Assert.IsFalse(permit.Allows(new Vector3(0.5f, 0f, 0f), 10f), "a cheat: nothing moves the body");
        }

        [Test]
        public void Permit_TakesAMove_WhileAMoverWorks_AndForItsGrace()
        {
            OuterRootPermit permit = new();
            permit.Open(10f);
            Vector3 dragged = new(0.5f, 0f, 0f);

            Assert.IsTrue(permit.Allows(dragged, 10f));
            Assert.IsTrue(permit.Allows(dragged, 10f + OuterRootPermit.GraceSeconds - 0.01f), "a get-up's drift ends after its pose");
            Assert.IsFalse(permit.Allows(dragged, 10f + OuterRootPermit.GraceSeconds + 0.01f), "the grace ran out");
        }

        [Test]
        public void Permit_IsOpen_WhileAMoverWorks_AndForItsGrace()
        {
            OuterRootPermit permit = new();
            Assert.IsFalse(permit.IsOpen(10f));

            permit.Open(10f);
            Assert.IsTrue(permit.IsOpen(10f + OuterRootPermit.GraceSeconds - 0.01f), "a get-up's drift is taken after the ragdoll");
            Assert.IsFalse(permit.IsOpen(10f + OuterRootPermit.GraceSeconds + 0.01f));
        }

        [Test]
        public void Permit_RefusesTooLongAMove_EvenWhileAMoverWorks()
        {
            OuterRootPermit permit = new();
            permit.Open(10f);

            Assert.IsFalse(permit.Allows(new Vector3(OuterRootPermit.MaxMetres + 0.1f, 0f, 0f), 10f));
        }

        [Test]
        public void Permit_Reset_ForgetsTheMover()
        {
            OuterRootPermit permit = new();
            permit.Open(10f);
            permit.Reset();

            Assert.IsFalse(permit.Allows(new Vector3(0.5f, 0f, 0f), 10f));
        }

        [Test]
        public void SoftContact_PushesApart_ByTheOverlap()
        {
            Vector3 half = BodySoftContact.Push(new Vector3(0.3f, 0f, 0f), Vector3.zero, 0.6f, true);
            Vector3 full = BodySoftContact.Push(new Vector3(0.001f, 0f, 0f), Vector3.zero, 0.6f, true);

            Assert.That(half.x, Is.EqualTo(BodySoftContact.Speed * 0.5f).Within(1e-4f), "half overlapped, half speed, away");
            Assert.That(full.x, Is.EqualTo(BodySoftContact.Speed).Within(0.05f));
            Assert.That(half.y, Is.EqualTo(0f), "the push stays on the floor");
        }

        [Test]
        public void SoftContact_LeavesBodiesThatDoNotTouch()
        {
            Assert.That(BodySoftContact.Push(new Vector3(0.7f, 0f, 0f), Vector3.zero, 0.6f, true), Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void SoftContact_SplitsTwoBodiesOnOneSpot_OppositeWays()
        {
            Vector3 first = BodySoftContact.Push(Vector3.zero, Vector3.zero, 0.6f, true);
            Vector3 second = BodySoftContact.Push(Vector3.zero, Vector3.zero, 0.6f, false);

            Assert.That(first.magnitude, Is.GreaterThan(0f));
            Assert.That(first + second, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void ServerInputs_StandInForALateInput_WithTheLast_WithoutItsRoot()
        {
            ServerMoveInputs inputs = new();
            BodyMoveReplicate sent = new()
            {
                Intent = Vector3.forward,
                Flags = BodyMoveFlags.Walks | BodyMoveFlags.HasRoot | BodyMoveFlags.Drift,
                RootOffset = Vector3.one,
                Drift = Vector3.right,
                MotionTick = 40,
            };

            inputs.Take(sent, created: true);
            BodyMoveReplicate late = inputs.Take(default, created: false);
            BodyMoveReplicate later = inputs.Take(default, created: false);

            Assert.IsTrue(inputs.HasInput);
            Assert.That(late.Intent, Is.EqualTo(Vector3.forward), "keeps walking the way it went");
            Assert.IsTrue(late.Has(BodyMoveFlags.Walks));
            Assert.IsFalse(late.Has(BodyMoveFlags.HasRoot), "a reported root is taken once");
            Assert.IsFalse(late.Has(BodyMoveFlags.Drift), "and so is a get-up's drift");
            Assert.That(late.MotionTick, Is.EqualTo(41u));
            Assert.That(later.MotionTick, Is.EqualTo(42u));
        }

        [Test]
        public void ServerInputs_HaveNoInput_UntilTheOwnerSendsOne()
        {
            ServerMoveInputs inputs = new();
            inputs.Take(default, created: false);

            Assert.IsFalse(inputs.HasInput);
        }

        [Test]
        public void Sanitize_DropsNonFiniteInput_AndHoldsTheIntentToARun()
        {
            BodyMoveReplicate nan = new() { Intent = new Vector3(float.NaN, 0f, 0f) };
            BodyMoveReplicate nanDrift = new() { Drift = new Vector3(0f, 0f, float.PositiveInfinity) };
            BodyMoveReplicate fast = new() { Intent = new Vector3(3f, 2f, 0f), Facing = (BodyFacing)200 };

            Assert.IsFalse(nan.Sanitize());
            Assert.IsFalse(nanDrift.Sanitize());
            Assert.IsTrue(fast.Sanitize());
            Assert.That(fast.Intent.magnitude, Is.EqualTo(1f).Within(1e-5f), "no faster than a run");
            Assert.That(fast.Intent.y, Is.EqualTo(0f), "the intent stays on the floor");
            Assert.That(fast.Facing, Is.EqualTo(BodyFacing.Keep), "an unknown facing keeps the body's");
        }
    }
}
