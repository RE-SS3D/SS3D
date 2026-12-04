using System;
using NUnit.Framework;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Item Pose Editor edits (Documents/architecture/systems/inventory.md): turns are about fixed axes, Rest keeps the
    /// root rotation equal to it, Icon edits turn the override on, Held edits keep the grip point, and an undo
    /// snapshot puts the stored fields back exactly.
    /// </summary>
    public class ItemPoseEditTests
    {
        private const float Tolerance = 0.01f;

        private static readonly Vector3 Rest = new(270f, 0f, 0f);
        private static readonly Vector3 GripPosition = new(0.1f, -0.05f, 0.2f);
        private static readonly Vector3 Grip = new(0f, 90f, 0f);

        private GameObject _go;
        private Item _item;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("ItemPoseEditTests");
            _item = _go.AddComponent<Item>();
            Transform attachmentPoint = new GameObject("AttachmentPoint").transform;
            attachmentPoint.SetParent(_go.transform, false);
            attachmentPoint.SetLocalPositionAndRotation(GripPosition, Quaternion.Euler(Grip));
            _item.AttachmentPoint = attachmentPoint;
            _go.transform.localRotation = Quaternion.Euler(Rest);
            SerializedObject so = new(_item);
            so.FindProperty("_restRotation").vector3Value = Rest;
            so.FindProperty("_iconRotation").vector3Value = new Vector3(1f, 2f, 3f);
            so.FindProperty("_overrideIconRotation").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_go);
        }

        [Test]
        public void TurnRest_TurnsAboutTheWorldAxis_AndMovesTheRoot()
        {
            ItemPoseEdit.Turn(_item, ItemPose.Rest, Vector3.up, 90f);

            Quaternion expected = Quaternion.AngleAxis(90f, Vector3.up) * Quaternion.Euler(Rest);
            Assert.Less(Quaternion.Angle(expected, _item.WorldRestRotation), Tolerance);
            Assert.Less(Quaternion.Angle(_item.WorldRestRotation, _go.transform.localRotation), Tolerance);
            Assert.IsTrue(ItemRestPoseRecipe.RestMatchesRoot(_item));
        }

        [Test]
        public void TurnIcon_StartsFromRest_AndTurnsTheOverrideOn()
        {
            ItemPoseEdit.Turn(_item, ItemPose.Icon, Vector3.forward, -90f);

            Assert.IsTrue(_item.OverridesIconRotation);
            Quaternion expected = Quaternion.AngleAxis(-90f, Vector3.forward) * Quaternion.Euler(Rest);
            Assert.Less(Quaternion.Angle(expected, _item.IconRotation), Tolerance);
        }

        [Test]
        public void FollowRest_TurnsTheOverrideOff()
        {
            ItemPoseEdit.Turn(_item, ItemPose.Icon, Vector3.up, 90f);

            ItemPoseEdit.FollowRest(_item);

            Assert.IsFalse(_item.OverridesIconRotation);
            Assert.Less(Quaternion.Angle(_item.WorldRestRotation, _item.IconRotation), Tolerance);
        }

        [Test]
        public void TurnHeld_TurnsTheItemAboutTheHandAxis_AndKeepsTheGripPoint()
        {
            ItemPoseEdit.Turn(_item, ItemPose.HeldRight, Vector3.right, 90f);

            // The grip point lands on the hand, so the item in the hand turns by the inverse of the grip's turn.
            Quaternion expected = Quaternion.Euler(Grip) * Quaternion.AngleAxis(-90f, Vector3.right);
            Quaternion itemInHand = Quaternion.Inverse(_item.AttachmentPoint.localRotation);
            Quaternion turnedInHand = Quaternion.AngleAxis(90f, Vector3.right) * Quaternion.Inverse(Quaternion.Euler(Grip));
            Assert.Less(Quaternion.Angle(turnedInHand, itemInHand), Tolerance, "the item turned 90° about the hand's X");
            Assert.Less(Quaternion.Angle(expected, _item.AttachmentPoint.localRotation), Tolerance);
            Assert.AreEqual(GripPosition, _item.AttachmentPoint.localPosition);
        }

        [Test]
        public void HeldLeft_WithoutAnAlt_IsNotEditable()
        {
            Assert.IsNotNull(ItemPoseEdit.WhyNotEditable(_item, ItemPose.HeldLeft));
            Assert.Throws<InvalidOperationException>(() => ItemPoseEdit.Turn(_item, ItemPose.HeldLeft, Vector3.up, 90f));
        }

        [Test]
        public void HeldLeft_SharingTheAttachmentPointTransform_IsNotEditable()
        {
            _item.AttachmentPointAlt = _item.AttachmentPoint;

            Assert.IsTrue(ItemPoseEdit.LeftHandShared(_item));
            Assert.IsNotNull(ItemPoseEdit.WhyNotEditable(_item, ItemPose.HeldLeft));
        }

        [Test]
        public void SplitLeftHand_CopiesTheGripMirrored_AndTurnsIndependently()
        {
            _item.AttachmentPointAlt = _item.AttachmentPoint;

            ItemPoseEdit.SplitLeftHand(_item);
            ItemPoseEdit.Turn(_item, ItemPose.HeldLeft, Vector3.up, 90f);

            // The left hand's shared grip is the right one mirrored across the item's X, so the split starts there.
            Quaternion grip = Quaternion.Euler(Grip);
            Quaternion mirrored = new(grip.x, -grip.y, -grip.z, grip.w);
            Assert.IsFalse(ItemPoseEdit.LeftHandShared(_item));
            Assert.Less((new Vector3(-GripPosition.x, GripPosition.y, GripPosition.z) - _item.AttachmentPointAlt.localPosition).magnitude, 1e-5f);
            Assert.AreSame(_item.AttachmentPoint.parent, _item.AttachmentPointAlt.parent);
            Assert.Less(Quaternion.Angle(grip, _item.AttachmentPoint.localRotation), Tolerance);
            Quaternion expected = mirrored * Quaternion.AngleAxis(-90f, Vector3.up);
            Assert.Less(Quaternion.Angle(expected, _item.AttachmentPointAlt.localRotation), Tolerance);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void JoinLeftHand_UndoesTheSplit(bool altWasAttachmentPoint)
        {
            _item.AttachmentPointAlt = altWasAttachmentPoint ? _item.AttachmentPoint : null;
            int children = _go.transform.childCount;

            ItemPoseEdit.SplitLeftHand(_item);
            ItemPoseEdit.JoinLeftHand(_item, altWasAttachmentPoint);

            Assert.AreEqual(children, _go.transform.childCount);
            Assert.AreEqual(altWasAttachmentPoint ? _item.AttachmentPoint : null, _item.AttachmentPointAlt);
        }

        [TestCase(ItemPose.Rest)]
        [TestCase(ItemPose.Icon)]
        [TestCase(ItemPose.HeldRight)]
        public void Restore_PutsTheStoredFieldsBack(ItemPose pose)
        {
            ItemPoseEdit.Snapshot before = ItemPoseEdit.Capture(_item, pose);
            ItemPoseEdit.Turn(_item, pose, Vector3.up, 45f);

            ItemPoseEdit.Restore(_item, before);

            SerializedObject so = new(_item);
            Assert.AreEqual(Rest, so.FindProperty("_restRotation").vector3Value);
            Assert.AreEqual(new Vector3(1f, 2f, 3f), so.FindProperty("_iconRotation").vector3Value);
            Assert.IsFalse(so.FindProperty("_overrideIconRotation").boolValue);
            Assert.Less(Quaternion.Angle(Quaternion.Euler(Grip), _item.AttachmentPoint.localRotation), Tolerance);
            Assert.Less(Quaternion.Angle(Quaternion.Euler(Rest), _go.transform.localRotation), Tolerance);
        }

        [Test]
        public void CleanEuler_RemovesFloatNoise()
        {
            Quaternion noisy = Quaternion.AngleAxis(90f, Vector3.up) * Quaternion.AngleAxis(-90f, Vector3.up)
                * Quaternion.Euler(0f, 270f, 90f);

            Vector3 clean = ItemPoseEdit.CleanEuler(noisy);

            Assert.Less(Quaternion.Angle(Quaternion.Euler(0f, 270f, 90f), Quaternion.Euler(clean)), Tolerance);
            foreach (float angle in new[] { clean.x, clean.y, clean.z })
            {
                Assert.AreEqual(0f, angle % 90f, "{0} is not a whole quarter turn", clean);
                Assert.GreaterOrEqual(angle, 0f);
                Assert.Less(angle, 360f);
            }
        }

        [Test]
        public void CleanEuler_WrapsNearlyAFullTurnToZero()
        {
            Assert.AreEqual(Vector3.zero, ItemPoseEdit.CleanEuler(Quaternion.Euler(0f, -0.001f, 0f)));
        }
    }
}
