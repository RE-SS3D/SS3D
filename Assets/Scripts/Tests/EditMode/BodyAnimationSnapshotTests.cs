using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Replicated locomotion axes: remotes must see strafes and backpedals, not forward gait (M1m).
    /// </summary>
    public class BodyAnimationSnapshotTests
    {
        [Test]
        public void Unpack_CarriesStrafeAxes_AndDerivesSpeedMagnitude()
        {
            BodyAnimationSnapshot snapshot = BodyAnimationSnapshot.Unpack(0u, 0f, 0f, -0.6f, -0.8f, 0f, 0f, 0f);

            Assert.AreEqual(-0.6f, snapshot.MovementVelX, 1e-5f);
            Assert.AreEqual(-0.8f, snapshot.MovementVelZ, 1e-5f);
            Assert.AreEqual(1f, snapshot.MovementSpeed, 1e-5f);
        }

        [Test]
        public void Equals_DetectsDirectionChangeAtSameSpeed()
        {
            BodyAnimationSnapshot forward = BodyAnimationSnapshot.Unpack(0u, 0f, 0f, 0f, 0.3f, 0f, 0f, 0f);
            BodyAnimationSnapshot strafe = BodyAnimationSnapshot.Unpack(0u, 0f, 0f, 0.3f, 0f, 0f, 0f, 0f);

            Assert.AreEqual(forward.MovementSpeed, strafe.MovementSpeed, 1e-5f);
            Assert.IsFalse(forward.Equals(strafe));
        }

        // Guards: the wall-work hold replicates in its own bit, apart from the kneel
        [Test]
        public void Pack_RoundTripsInteractWork_ApartFromTheKneel()
        {
            BodyAnimationSnapshot snapshot = BodyAnimationSnapshot.Default;
            snapshot.InteractWork = true;

            BodyAnimationSnapshot unpacked = BodyAnimationSnapshot.Unpack(snapshot.Pack(), 0f, 0f, 0f, 0f, 0f, 0f, 0f);

            Assert.IsTrue(unpacked.InteractWork);
            Assert.IsFalse(unpacked.InteractKneel);
            Assert.IsFalse(BodyAnimationSnapshot.Default.Equals(snapshot), "A wall-work change republishes the snapshot");
        }

        // Guards: M15's being-dragged flag has the last free bit and must not disturb the wall-work bit below it
        [Test]
        public void Pack_RoundTripsIsBeingDragged_InTheTopBit()
        {
            BodyAnimationSnapshot snapshot = BodyAnimationSnapshot.Default;
            snapshot.IsBeingDragged = true;

            uint packed = snapshot.Pack();
            BodyAnimationSnapshot unpacked = BodyAnimationSnapshot.Unpack(packed, 0f, 0f, 0f, 0f, 0f, 0f, 0f);

            Assert.AreEqual(1u << 31, packed & (1u << 31));
            Assert.IsTrue(unpacked.IsBeingDragged);
            Assert.IsFalse(unpacked.InteractWork);
            Assert.IsFalse(unpacked.IsDragging);
            Assert.IsFalse(BodyAnimationSnapshot.Default.Equals(snapshot), "A drag change republishes the snapshot");
        }

        [Test]
        public void Pack_RoundTripsInteractKneel_NextToTheRangedHoldBits()
        {
            BodyAnimationSnapshot snapshot = BodyAnimationSnapshot.Default;
            snapshot.InteractKneel = true;
            snapshot.OffHandBusy = true;

            BodyAnimationSnapshot unpacked = BodyAnimationSnapshot.Unpack(snapshot.Pack(), 0f, 0f, 0f, 0f, 0f, 0f, 0f);

            Assert.IsTrue(unpacked.InteractKneel);
            Assert.IsTrue(unpacked.OffHandBusy);
            Assert.IsFalse(unpacked.PistolHold);
            Assert.IsFalse(BodyAnimationSnapshot.Default.Equals(snapshot), "A kneel change republishes the snapshot");
        }

        [Test]
        public void Pack_RoundTripsAttackWindup_WithoutDisturbingVariantOrMirror()
        {
            BodyAnimationSnapshot snapshot = BodyAnimationSnapshot.Default;
            snapshot.ActiveTrigger = AnimationTriggerId.AttackSwing;
            snapshot.AttackVariant = 2;
            snapshot.AttackWindup = 31;
            snapshot.MirrorUpperBody = true;

            BodyAnimationSnapshot unpacked = BodyAnimationSnapshot.Unpack(snapshot.Pack(), 0f, 0f, 0f, 0f, 0f, 0f, 0f);

            Assert.AreEqual(31, unpacked.AttackWindup);
            Assert.AreEqual(2, unpacked.AttackVariant);
            Assert.IsTrue(unpacked.MirrorUpperBody);
            Assert.AreEqual(AnimationTriggerId.AttackSwing, unpacked.ActiveTrigger);
        }
    }
}
