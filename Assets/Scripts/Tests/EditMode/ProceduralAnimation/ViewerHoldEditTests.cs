using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The Item holds mode of the procedural animation viewer: the grip maths (<see cref="ItemGrip"/>) and the per-item edit
    /// model (<see cref="ViewerHoldEdit"/>) that reads an item's grips and hold style from its prefab and tracks what changed.
    /// Saving into the prefab (<c>ViewerHoldPrefabs</c>) is Editor-only and was exercised against a copy of a real prefab.
    /// </summary>
    public class ViewerHoldEditTests
    {
        private const float Tolerance = 1e-4f;

        private readonly List<GameObject> _spawned = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _spawned)
            {
                Object.DestroyImmediate(go);
            }

            _spawned.Clear();
        }

        // ItemGrip

        [Test]
        public void Mirrored_Twice_IsTheOriginalGrip()
        {
            ItemGrip grip = new(new Vector3(0.12f, -0.3f, 0.07f), Quaternion.Euler(20f, 75f, -40f));

            Assert.IsTrue(grip.Mirrored().Mirrored().Same(grip));
        }

        [Test]
        public void Mirrored_FlipsTheGripAcrossTheItemsX()
        {
            ItemGrip grip = new(new Vector3(0.12f, -0.3f, 0.07f), Quaternion.Euler(0f, 90f, 0f));

            ItemGrip mirrored = grip.Mirrored();

            Assert.AreEqual(-grip.Position.x, mirrored.Position.x, Tolerance);
            Assert.AreEqual(grip.Position.y, mirrored.Position.y, Tolerance);
            Assert.AreEqual(grip.Position.z, mirrored.Position.z, Tolerance);
        }

        [Test]
        public void Same_ToleratesRoundingButNotARealMove()
        {
            ItemGrip grip = new(new Vector3(0.1f, 0.2f, 0.3f), Quaternion.Euler(10f, 20f, 30f));

            Assert.IsTrue(grip.Same(new ItemGrip(grip.Position + new Vector3(1e-6f, 0f, 0f), grip.Rotation)));
            Assert.IsFalse(grip.Same(new ItemGrip(grip.Position + new Vector3(0.001f, 0f, 0f), grip.Rotation)));
            Assert.IsFalse(grip.Same(new ItemGrip(grip.Position, grip.Rotation * Quaternion.Euler(0f, 0.5f, 0f))));
        }

        [Test]
        public void Shifted_NoMoveNoTurn_IsTheSameGrip()
        {
            ItemGrip grip = new(new Vector3(0.05f, 0.25f, -0.1f), Quaternion.Euler(340f, 90f, 95f));

            Assert.IsTrue(grip.Shifted(Vector3.one, Vector3.zero, Quaternion.identity).Same(grip));
            Assert.IsTrue(grip.Shifted(new Vector3(2f, 0.5f, 3f), Vector3.zero, Quaternion.identity).Same(grip));
        }

        [TestCase(1f, 1f, 1f)]
        [TestCase(2f, 2f, 2f)]
        [TestCase(2f, 1f, 0.5f)]
        public void Shifted_Move_MovesTheItemInTheSocketByExactlyThat(float sx, float sy, float sz)
        {
            Vector3 scale = new(sx, sy, sz);
            ItemGrip grip = new(new Vector3(0.05f, 0.25f, -0.1f), Quaternion.Euler(340f, 90f, 95f));
            Vector3 move = new(0.01f, -0.02f, 0.03f);

            grip.ItemInSocket(scale, out Vector3 before, out Quaternion rotationBefore);
            grip.Shifted(scale, move, Quaternion.identity).ItemInSocket(scale, out Vector3 after, out Quaternion rotationAfter);

            AssertNear(before + move, after);
            Assert.Less(Quaternion.Angle(rotationBefore, rotationAfter), 0.01f);
        }

        [Test]
        public void Shifted_Turn_TurnsTheItemAboutTheGripPoint()
        {
            Vector3 scale = new(1f, 1f, 1f);
            ItemGrip grip = new(new Vector3(0.05f, 0.25f, -0.1f), Quaternion.Euler(340f, 90f, 95f));
            Quaternion turn = Quaternion.Euler(10f, -25f, 40f);

            grip.ItemInSocket(scale, out Vector3 before, out Quaternion rotationBefore);
            grip.Shifted(scale, Vector3.zero, turn).ItemInSocket(scale, out Vector3 after, out Quaternion rotationAfter);

            AssertNear(turn * before, after);
            Assert.Less(Quaternion.Angle(turn * rotationBefore, rotationAfter), 0.01f);
        }

        [Test]
        public void Shifted_ThenUndone_IsTheOriginalGrip()
        {
            Vector3 scale = new(1.5f, 1f, 0.75f);
            ItemGrip grip = new(new Vector3(0.05f, 0.25f, -0.1f), Quaternion.Euler(340f, 90f, 95f));
            Vector3 move = new(0.02f, 0f, -0.015f);
            Quaternion turn = Quaternion.Euler(0f, 30f, 15f);

            ItemGrip there = grip.Shifted(scale, move, turn);
            ItemGrip back = there.Shifted(scale, -move, Quaternion.identity).Shifted(scale, Vector3.zero, Quaternion.Inverse(turn));

            Assert.IsTrue(back.Same(grip), $"{back.Position} vs {grip.Position}");
        }

        // ViewerHoldEdit, read from an in-memory item

        [Test]
        public void Reads_TheRightGrip_FromTheAttachmentPoint()
        {
            Item item = CreateItem(out Transform root);
            item.AttachmentPoint = CreatePoint(root, new Vector3(0.1f, 0.2f, 0.3f), Quaternion.Euler(0f, 90f, 0f));

            ViewerHoldEdit edit = new(root.gameObject);

            AssertNear(new Vector3(0.1f, 0.2f, 0.3f), edit.Right.Position);
            Assert.Less(Quaternion.Angle(Quaternion.Euler(0f, 90f, 0f), edit.Right.Rotation), 0.01f);
            Assert.IsFalse(edit.LeftOwn);
            Assert.IsFalse(edit.Dirty);
        }

        [Test]
        public void GripPosition_IsInTheItemRootsOwnUnits_WhateverItsScale()
        {
            Item item = CreateItem(out Transform root);
            root.localScale = new Vector3(2f, 2f, 2f);
            item.AttachmentPoint = CreatePoint(root, new Vector3(0.1f, 0f, 0f), Quaternion.identity);

            ViewerHoldEdit edit = new(root.gameObject);

            AssertNear(new Vector3(0.1f, 0f, 0f), edit.Right.Position);
        }

        [Test]
        public void LeftHand_WithNoGripOfItsOwn_HoldsTheRightGripMirrored()
        {
            Item item = CreateItem(out Transform root);
            item.AttachmentPoint = CreatePoint(root, new Vector3(0.1f, 0.2f, 0.3f), Quaternion.Euler(0f, 90f, 0f));

            ViewerHoldEdit edit = new(root.gameObject);

            Assert.IsTrue(edit.Left.Same(edit.Right.Mirrored()));
            Assert.IsTrue(edit.GripOf(true).Same(edit.Left));
            Assert.IsTrue(edit.GripOf(false).Same(edit.Right));
        }

        [Test]
        public void Reads_AnOwnLeftGrip_FromTheAttachmentPointAlt()
        {
            Item item = CreateItem(out Transform root);
            item.AttachmentPoint = CreatePoint(root, new Vector3(0.1f, 0.2f, 0.3f), Quaternion.identity);
            item.AttachmentPointAlt = CreatePoint(root, new Vector3(-0.05f, 0.2f, 0.25f), Quaternion.Euler(0f, -90f, 0f));

            ViewerHoldEdit edit = new(root.gameObject);

            Assert.IsTrue(edit.LeftOwn);
            Assert.IsTrue(edit.SavedLeftOwn);
            AssertNear(new Vector3(-0.05f, 0.2f, 0.25f), edit.Left.Position);
            Assert.IsFalse(edit.Left.Same(edit.Right.Mirrored()));
        }

        [Test]
        public void AnAltThatIsTheAttachmentPoint_IsNotAnOwnLeftGrip()
        {
            Item item = CreateItem(out Transform root);
            item.AttachmentPoint = CreatePoint(root, new Vector3(0.1f, 0.2f, 0.3f), Quaternion.identity);
            item.AttachmentPointAlt = item.AttachmentPoint;

            ViewerHoldEdit edit = new(root.gameObject);

            Assert.IsFalse(edit.LeftOwn);
        }

        [Test]
        public void ItemWithNoGripPoint_GripsAtItsOrigin()
        {
            CreateItem(out Transform root);

            ViewerHoldEdit edit = new(root.gameObject);

            AssertNear(Vector3.zero, edit.Right.Position);
            Assert.IsFalse(edit.LeftOwn);
        }

        [Test]
        public void OwnStyle_IsAutoWithoutAnItemHoldStyle_AndTheItemsOwnWithOne()
        {
            CreateItem(out Transform root);
            Assert.AreEqual(HoldStyle.Auto, new ViewerHoldEdit(root.gameObject).OwnStyle);

            root.gameObject.AddComponent<ItemHoldStyle>().SetStyle(HoldStyle.Platter);

            Assert.AreEqual(HoldStyle.Platter, new ViewerHoldEdit(root.gameObject).OwnStyle);
        }

        [Test]
        public void ResolvedStyle_FollowsTheOwnStyleOverTheSize()
        {
            CreateItem(out Transform root);
            ViewerHoldEdit edit = new(root.gameObject)
            {
                OwnStyle = HoldStyle.Soda,
            };

            Assert.AreEqual(HoldStyle.Soda, edit.ResolvedStyle);
            Assert.AreNotEqual(HoldStyle.Auto, edit.AutoStyle);
        }

        // Dirty tracking

        [Test]
        public void MovingTheRightGrip_MakesTheEditDirty_AndReloadDropsIt()
        {
            Item item = CreateItem(out Transform root);
            item.AttachmentPoint = CreatePoint(root, new Vector3(0.1f, 0.2f, 0.3f), Quaternion.identity);
            ViewerHoldEdit edit = new(root.gameObject);

            edit.SetGrip(false, edit.Right.Shifted(Vector3.one, new Vector3(0.01f, 0f, 0f), Quaternion.identity));

            Assert.IsTrue(edit.RightDirty);
            Assert.IsTrue(edit.Dirty);
            Assert.IsFalse(edit.LeftDirty);

            edit.Reload();

            Assert.IsFalse(edit.Dirty);
            AssertNear(new Vector3(0.1f, 0.2f, 0.3f), edit.Right.Position);
        }

        [Test]
        public void ChangingTheStyle_MakesTheEditDirty_AndChangingItBackClearsIt()
        {
            CreateItem(out Transform root);
            ViewerHoldEdit edit = new(root.gameObject);

            edit.OwnStyle = HoldStyle.Platter;
            Assert.IsTrue(edit.StyleDirty);
            Assert.IsTrue(edit.Dirty);

            edit.OwnStyle = HoldStyle.Auto;
            Assert.IsFalse(edit.StyleDirty);
            Assert.IsFalse(edit.Dirty);
        }

        [Test]
        public void SplitLeft_StartsWhereTheMirroredGripIs_AndJoinLeftGoesBack()
        {
            Item item = CreateItem(out Transform root);
            item.AttachmentPoint = CreatePoint(root, new Vector3(0.1f, 0.2f, 0.3f), Quaternion.Euler(0f, 90f, 0f));
            ViewerHoldEdit edit = new(root.gameObject);
            ItemGrip mirrored = edit.Left;

            edit.SplitLeft();

            Assert.IsTrue(edit.LeftOwn);
            Assert.IsTrue(edit.Left.Same(mirrored), "the item should look the same until it is moved");
            Assert.IsTrue(edit.LeftDirty, "having an own grip is a change to save");

            edit.JoinLeft();

            Assert.IsFalse(edit.LeftOwn);
            Assert.IsFalse(edit.LeftDirty);
            Assert.IsFalse(edit.Dirty);
        }

        [Test]
        public void SetGrip_OnAMirroredLeftHand_EditsTheSharedGrip_SoBothHandsFollow()
        {
            Item item = CreateItem(out Transform root);
            item.AttachmentPoint = CreatePoint(root, new Vector3(0.1f, 0.2f, 0.3f), Quaternion.Euler(0f, 90f, 0f));
            ViewerHoldEdit edit = new(root.gameObject);

            ItemGrip wanted = new(new Vector3(-0.15f, 0.25f, 0.3f), Quaternion.Euler(10f, -80f, 5f));
            edit.SetGrip(true, wanted);

            Assert.IsFalse(edit.LeftOwn, "the left hand still shares the right's grip");
            Assert.IsTrue(edit.Left.Same(wanted), "the left hand holds what it was given");
            Assert.IsTrue(edit.Right.Same(wanted.Mirrored()), "the right hand holds the mirror image of it");
            Assert.IsTrue(edit.RightDirty);
            Assert.IsFalse(edit.LeftDirty, "an own left grip is the only left change");
        }

        [Test]
        public void SetGrip_OnTheRightHand_MovesTheMirroredLeftOneToo()
        {
            Item item = CreateItem(out Transform root);
            item.AttachmentPoint = CreatePoint(root, new Vector3(0.1f, 0.2f, 0.3f), Quaternion.identity);
            ViewerHoldEdit edit = new(root.gameObject);

            ItemGrip before = edit.Right;

            edit.SetGrip(false, edit.Right.Shifted(Vector3.one, new Vector3(0.02f, 0f, 0f), Quaternion.identity));

            Assert.IsFalse(edit.Right.Same(before), "the grip moved");
            Assert.IsTrue(edit.Left.Same(edit.Right.Mirrored()), "the left hand follows it, mirrored");
            Assert.AreEqual(-edit.Right.Position.x, edit.Left.Position.x, Tolerance);
        }

        [Test]
        public void MovingTheOwnLeftGrip_LeavesTheRightGripAlone()
        {
            Item item = CreateItem(out Transform root);
            item.AttachmentPoint = CreatePoint(root, new Vector3(0.1f, 0.2f, 0.3f), Quaternion.identity);
            item.AttachmentPointAlt = CreatePoint(root, new Vector3(-0.1f, 0.2f, 0.3f), Quaternion.identity);
            ViewerHoldEdit edit = new(root.gameObject);

            edit.SetGrip(true, edit.Left.Shifted(Vector3.one, new Vector3(0f, 0.02f, 0f), Quaternion.identity));

            Assert.IsTrue(edit.LeftDirty);
            Assert.IsFalse(edit.RightDirty);
        }

        private Item CreateItem(out Transform root)
        {
            GameObject go = new("HoldItem");
            _spawned.Add(go);
            Item item = go.AddComponent<Item>();
            item.Init("HoldItem", 1f, new List<Trait>());
            root = go.transform;
            return item;
        }

        private Transform CreatePoint(Transform root, Vector3 localPosition, Quaternion localRotation)
        {
            Transform point = new GameObject("Grip").transform;
            point.SetParent(root, false);
            point.SetLocalPositionAndRotation(localPosition, localRotation);
            return point;
        }

        private static void AssertNear(Vector3 expected, Vector3 actual)
        {
            Assert.AreEqual(expected.x, actual.x, Tolerance, $"x of {actual} vs {expected}");
            Assert.AreEqual(expected.y, actual.y, Tolerance, $"y of {actual} vs {expected}");
            Assert.AreEqual(expected.z, actual.z, Tolerance, $"z of {actual} vs {expected}");
        }
    }
}
