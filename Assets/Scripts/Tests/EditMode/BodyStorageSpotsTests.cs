using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    // Guards: where storage sits on the body for the take and put-away reach, how long it takes, and the scale the held item
    // takes coming out and going in · Not cheaper because: pure tables and curves
    public class BodyStorageSpotsTests
    {
        private const string HumanPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";

        [Test]
        public void EverySpot_IsReachedQuickly([Values] StorageSpot spot)
        {
            Assert.That(BodyStorageSpots.Of(spot).ContactSeconds, Is.InRange(0.15f, 0.3f));
        }

        [Test]
        public void WornStorage_HasItsSpot()
        {
            Assert.AreEqual(StorageSpot.Pocket, BodyStorageSpots.For(ContainerType.Pocket, true));
            Assert.AreEqual(StorageSpot.Belt, BodyStorageSpots.For(ContainerType.Belt, true));
            Assert.AreEqual(StorageSpot.Back, BodyStorageSpots.For(ContainerType.Bag, true));
            Assert.AreEqual(StorageSpot.Hip, BodyStorageSpots.For(ContainerType.Identification, true));
            Assert.AreEqual(StorageSpot.HipAcross, BodyStorageSpots.For(ContainerType.Identification, false));
            Assert.AreEqual(StorageSpot.SuitStorage, BodyStorageSpots.For(ContainerType.SuitStorage, true));
            Assert.AreEqual(StorageSpot.OtherHand, BodyStorageSpots.For(ContainerType.Hand, true));
            Assert.IsFalse(BodyStorageSpots.IsStorageSlot(ContainerType.Head), "Clothing slots equip at once");
        }

        // A spot on an unmapped bone hangs at a fixed height instead of following the body (the avatar has no chest).
        [Test]
        public void EverySpotsBone_IsOnTheHumanAvatar([Values] StorageSpot spot)
        {
            GameObject human = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath);
            string bone = HumanTrait.BoneName[(int)BodyStorageSpots.Of(spot).Anchor];
            Assert.IsTrue(human.GetComponent<Animator>().avatar.humanDescription.human.Any(mapped => mapped.humanName == bone),
                $"The human avatar maps no {bone} for {spot}");
        }

        [Test]
        public void ThePocket_IsOnTheReachingArmsSide_InFront_AndScalesWithTheBody()
        {
            Vector3 hips = new(1f, 0.9f, 2f);
            Quaternion body = Quaternion.Euler(0f, 90f, 0f);
            Vector3 right = BodyStorageSpots.Point(StorageSpot.Pocket, hips, body, true, 1f);
            Vector3 left = BodyStorageSpots.Point(StorageSpot.Pocket, hips, body, false, 1f);
            Vector3 rightLocal = Quaternion.Inverse(body) * (right - hips);
            Vector3 leftLocal = Quaternion.Inverse(body) * (left - hips);
            Assert.That(rightLocal.x, Is.GreaterThan(0.05f));
            Assert.That(leftLocal.x, Is.LessThan(-0.05f));
            Assert.That(rightLocal.z, Is.GreaterThan(0f), "In front of the hip");
            Vector3 small = BodyStorageSpots.Point(StorageSpot.Pocket, hips, body, true, 0.88f);
            Assert.That(Vector3.Distance(hips, small), Is.EqualTo(0.88f * Vector3.Distance(hips, right)).Within(1e-4f));
        }

        [Test]
        public void TheIdOrPda_IsOnTheRightHip_ForEitherHand()
        {
            Assert.That(BodyStorageSpots.Point(StorageSpot.Hip, Vector3.zero, Quaternion.identity, true, 1f).x, Is.GreaterThan(0.1f));
            Assert.That(BodyStorageSpots.Point(StorageSpot.HipAcross, Vector3.zero, Quaternion.identity, false, 1f).x, Is.GreaterThan(0.1f));
        }

        [Test]
        public void TheBack_IsBehindTheShoulder()
        {
            Vector3 local = BodyStorageSpots.Point(StorageSpot.Back, Vector3.zero, Quaternion.identity, true, 1f);
            Assert.That(local.z, Is.LessThan(0f));
            Assert.That(local.y, Is.GreaterThan(0f));
        }

        [Test]
        public void ComingOut_GrowsFromSmall_OvershootsALittle_AndSettlesAtFullSize()
        {
            Assert.That(ItemTransferCurve.Grow(0f), Is.EqualTo(ItemTransferCurve.GrowFrom).Within(1e-5f));
            float peak = 0f;
            for (float t = 0f; t <= ItemTransferCurve.GrowSeconds; t += 0.005f)
            {
                peak = Mathf.Max(peak, ItemTransferCurve.Grow(t));
            }

            Assert.That(peak, Is.InRange(1.02f, 1.08f));
            Assert.That(ItemTransferCurve.Grow(ItemTransferCurve.GrowSeconds), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(ItemTransferCurve.Grow(1f), Is.EqualTo(1f).Within(1e-5f));
        }

        [Test]
        public void GoingIn_StaysFullSize_ThenShrinksAwayByContact()
        {
            Assert.That(ItemTransferCurve.Shrink(1f), Is.EqualTo(1f));
            Assert.That(ItemTransferCurve.Shrink(ItemTransferCurve.ShrinkSeconds), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(ItemTransferCurve.Shrink(ItemTransferCurve.ShrinkSeconds * 0.5f), Is.LessThan(1f));
            Assert.That(ItemTransferCurve.Shrink(0f), Is.EqualTo(ItemTransferCurve.ShrinkTo).Within(1e-5f));
        }
    }
}
