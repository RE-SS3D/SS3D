using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The Item holds mode's three holds and their undo: which hold the Grip tab edits (<see cref="ViewerHoldModes.ContextFor"/>),
    /// the throw grip an item can have of its own (<see cref="ViewerHoldEdit"/>, <see cref="HeldItemPoseLibrary"/>), the combat
    /// grips the edit copies and puts back, and the undo history (<see cref="ViewerUndo{T}"/>).
    /// </summary>
    public class ViewerHoldContextTests
    {
        private const float Tolerance = 1e-4f;

        private readonly List<GameObject> _spawned = new();
        private readonly List<Object> _assets = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _spawned)
            {
                Object.DestroyImmediate(go);
            }

            foreach (Object asset in _assets)
            {
                Object.DestroyImmediate(asset);
            }

            _spawned.Clear();
            _assets.Clear();
        }

        // Which hold

        [TestCase(ViewerHoldMode.Throw, true, ViewerHoldContext.Throw)]
        [TestCase(ViewerHoldMode.Throw, false, ViewerHoldContext.Throw)]
        [TestCase(ViewerHoldMode.ThrowUnder, true, ViewerHoldContext.ThrowUnder)]
        [TestCase(ViewerHoldMode.Carry, true, ViewerHoldContext.Carry)]
        [TestCase(ViewerHoldMode.Point, true, ViewerHoldContext.Point)]
        [TestCase(ViewerHoldMode.Point, false, ViewerHoldContext.Combat)]
        [TestCase(ViewerHoldMode.Carry, false, ViewerHoldContext.Combat)]
        [TestCase(ViewerHoldMode.Aim, false, ViewerHoldContext.Combat)]
        public void ContextFor_AThrowIsTheThrowGrip_APointThePointGrip_ACombatStanceTheCombatGrip_ElseTheCarryGrip(ViewerHoldMode mode, bool carrying, ViewerHoldContext expected)
        {
            Assert.AreEqual(expected, ViewerHoldModes.ContextFor(mode, carrying));
        }

        // The throw grip

        [Test]
        public void ThrowGrip_WithoutOne_IsTheCarryGripOfEachHand()
        {
            ViewerHoldEdit edit = CreateEdit(new Vector3(0.1f, 0.2f, 0.3f));

            Assert.IsFalse(edit.HasOwnGrip(ViewerHoldContext.Throw));
            Assert.IsTrue(edit.GripIn(ViewerHoldContext.Throw, false).Same(edit.GripOf(false)));
            Assert.IsTrue(edit.GripIn(ViewerHoldContext.Throw, true).Same(edit.GripOf(true)));
            Assert.IsFalse(edit.Dirty);
        }

        [Test]
        public void SetThrowGrip_GivesTheItemAGripOfItsOwn_AndLeavesTheCarryGripAlone()
        {
            ViewerHoldEdit edit = CreateEdit(new Vector3(0.1f, 0.2f, 0.3f));
            ItemGrip carry = edit.GripOf(false);
            ItemGrip thrown = new(new Vector3(-0.05f, 0.4f, 0.02f), Quaternion.Euler(10f, 20f, 30f));

            edit.SetGripIn(ViewerHoldContext.Throw, false, thrown);

            Assert.IsTrue(edit.HasOwnGrip(ViewerHoldContext.Throw));
            Assert.IsTrue(edit.GripIn(ViewerHoldContext.Throw, false).Same(thrown));
            Assert.IsTrue(edit.GripOf(false).Same(carry), "the carry grip is not the throw grip");
            Assert.IsTrue(edit.OwnGripDirty(ViewerHoldContext.Throw));
            Assert.IsFalse(edit.PrefabDirty, "a throw grip is saved in the poses asset, not the prefab");
            Assert.IsTrue(edit.Dirty);
        }

        [Test]
        public void SetThrowGrip_ForTheLeftHand_StoresTheMirrorOfItOnTheRight()
        {
            ViewerHoldEdit edit = CreateEdit();
            ItemGrip left = new(new Vector3(0.07f, 0.1f, -0.02f), Quaternion.Euler(0f, 40f, 90f));

            edit.SetGripIn(ViewerHoldContext.Throw, true, left);

            Assert.IsTrue(edit.GripIn(ViewerHoldContext.Throw, true).Same(left));
            Assert.IsTrue(edit.GripIn(ViewerHoldContext.Throw, false).Same(left.Mirrored()));
        }

        [Test]
        public void ClearThrowGrip_ThrowsFromTheCarryGripAgain()
        {
            ViewerHoldEdit edit = CreateEdit(new Vector3(0.1f, 0f, 0f));
            edit.SetGripIn(ViewerHoldContext.Throw, false, new ItemGrip(Vector3.up, Quaternion.identity));

            edit.ClearOwnGrip(ViewerHoldContext.Throw);

            Assert.IsFalse(edit.HasOwnGrip(ViewerHoldContext.Throw));
            Assert.IsTrue(edit.GripIn(ViewerHoldContext.Throw, false).Same(edit.GripOf(false)));
            Assert.IsFalse(edit.OwnGripDirty(ViewerHoldContext.Throw), "it had none saved, so clearing it is no change");
        }

        [Test]
        public void ThrowGrip_IsReadFromThePosesAsset_AndMovingItIsAnUnsavedChange()
        {
            HeldItemPoseLibrary library = CreateLibrary();
            GameObject prefab = CreateItem(Vector3.zero);
            library.SetGrip(prefab, HeldItemSituation.ThrowOver, new HandGrip { Position = new Vector3(0.02f, 0.3f, 0f), Rotation = new Vector3(0f, 90f, 0f) });

            ViewerHoldEdit edit = new(prefab, library);

            Assert.IsTrue(edit.HasOwnGrip(ViewerHoldContext.Throw));
            Assert.AreEqual(0.3f, edit.GripIn(ViewerHoldContext.Throw, false).Position.y, Tolerance);
            Assert.IsFalse(edit.OwnGripDirty(ViewerHoldContext.Throw));
            Assert.IsNotNull(edit.SavedOwnGrip(ViewerHoldContext.Throw));

            edit.SetGripIn(ViewerHoldContext.Throw, false, new ItemGrip(new Vector3(0.02f, 0.35f, 0f), Quaternion.Euler(0f, 90f, 0f)));
            Assert.IsTrue(edit.OwnGripDirty(ViewerHoldContext.Throw));

            edit.Reload();
            Assert.IsFalse(edit.OwnGripDirty(ViewerHoldContext.Throw), "reloading drops the edit");
            Assert.AreEqual(0.3f, edit.GripIn(ViewerHoldContext.Throw, false).Position.y, Tolerance);
        }

        // The point grip

        [Test]
        public void PointGrip_WithoutOne_IsTheCarryGripOfEachHand()
        {
            ViewerHoldEdit edit = CreateEdit(new Vector3(0.1f, 0.2f, 0.3f));

            Assert.IsFalse(edit.HasOwnGrip(ViewerHoldContext.Point));
            Assert.IsTrue(edit.GripIn(ViewerHoldContext.Point, false).Same(edit.GripOf(false)));
            Assert.IsTrue(edit.GripIn(ViewerHoldContext.Point, true).Same(edit.GripOf(true)));
            Assert.IsFalse(edit.Dirty);
        }

        [Test]
        public void SetPointGrip_GivesTheItemAGripOfItsOwn_ApartFromTheCarryAndThrowGrips()
        {
            ViewerHoldEdit edit = CreateEdit(new Vector3(0.1f, 0.2f, 0.3f));
            ItemGrip carry = edit.GripOf(false);
            ItemGrip pointed = new(new Vector3(-0.05f, 0.4f, 0.02f), Quaternion.Euler(10f, 20f, 30f));

            edit.SetGripIn(ViewerHoldContext.Point, false, pointed);

            Assert.IsTrue(edit.HasOwnGrip(ViewerHoldContext.Point));
            Assert.IsTrue(edit.GripIn(ViewerHoldContext.Point, false).Same(pointed));
            Assert.IsTrue(edit.GripOf(false).Same(carry), "the carry grip is not the point grip");
            Assert.IsFalse(edit.HasOwnGrip(ViewerHoldContext.Throw), "nor is the throw grip");
            Assert.IsTrue(edit.OwnGripDirty(ViewerHoldContext.Point));
            Assert.IsFalse(edit.PrefabDirty, "a point grip is saved in the poses asset, not the prefab");
            Assert.IsTrue(edit.Dirty);
        }

        [Test]
        public void SetPointGrip_ForTheLeftHand_StoresTheMirrorOfItOnTheRight_AndClearingGoesBackToTheCarryGrip()
        {
            ViewerHoldEdit edit = CreateEdit(new Vector3(0.1f, 0f, 0f));
            ItemGrip left = new(new Vector3(0.07f, 0.1f, -0.02f), Quaternion.Euler(0f, 40f, 90f));

            edit.SetGripIn(ViewerHoldContext.Point, true, left);

            Assert.IsTrue(edit.GripIn(ViewerHoldContext.Point, true).Same(left));
            Assert.IsTrue(edit.GripIn(ViewerHoldContext.Point, false).Same(left.Mirrored()));

            edit.ClearOwnGrip(ViewerHoldContext.Point);

            Assert.IsFalse(edit.HasOwnGrip(ViewerHoldContext.Point));
            Assert.IsTrue(edit.GripIn(ViewerHoldContext.Point, false).Same(edit.GripOf(false)));
            Assert.IsFalse(edit.OwnGripDirty(ViewerHoldContext.Point), "it had none saved, so clearing it is no change");
        }

        [Test]
        public void PointGrip_IsReadFromThePosesAsset_AndMovingItIsAnUnsavedChange()
        {
            HeldItemPoseLibrary library = CreateLibrary();
            GameObject prefab = CreateItem(Vector3.zero);
            library.SetGrip(prefab, HeldItemSituation.Point, new HandGrip { Position = new Vector3(0.02f, 0.3f, 0f), Rotation = new Vector3(0f, 90f, 0f) });

            ViewerHoldEdit edit = new(prefab, library);

            Assert.IsTrue(edit.HasOwnGrip(ViewerHoldContext.Point));
            Assert.AreEqual(0.3f, edit.GripIn(ViewerHoldContext.Point, false).Position.y, Tolerance);
            Assert.IsFalse(edit.OwnGripDirty(ViewerHoldContext.Point));
            Assert.IsNotNull(edit.SavedOwnGrip(ViewerHoldContext.Point));

            edit.SetGripIn(ViewerHoldContext.Point, false, new ItemGrip(new Vector3(0.02f, 0.35f, 0f), Quaternion.Euler(0f, 90f, 0f)));
            Assert.IsTrue(edit.OwnGripDirty(ViewerHoldContext.Point));

            edit.Reload();
            Assert.IsFalse(edit.OwnGripDirty(ViewerHoldContext.Point), "reloading drops the edit");
            Assert.AreEqual(0.3f, edit.GripIn(ViewerHoldContext.Point, false).Position.y, Tolerance);
        }

        [Test]
        public void History_PointGrip_IsInTheState()
        {
            ViewerHoldEdit edit = CreateEdit();
            ViewerHoldState before = edit.Capture();

            edit.SetGripIn(ViewerHoldContext.Point, false, new ItemGrip(Vector3.up, Quaternion.identity));
            ViewerHoldState after = edit.Capture();
            Assert.IsFalse(before.Same(after));

            edit.Restore(before);

            Assert.IsFalse(edit.HasOwnGrip(ViewerHoldContext.Point));
            Assert.IsTrue(edit.Capture().Same(before));

            edit.Restore(after);
            Assert.IsTrue(edit.HasOwnGrip(ViewerHoldContext.Point));
            Assert.AreEqual(1f, edit.GripIn(ViewerHoldContext.Point, false).Position.y, Tolerance);
        }

        [Test]
        public void OwnGrips_EveryHold_IsWrittenAndReadBack_AndGoesWhenCleared()
        {
            HeldItemPoseLibrary library = CreateLibrary();
            GameObject prefab = CreateItem(new Vector3(0.1f, 0.2f, 0.3f));
            ViewerHoldEdit edit = new(prefab, library);
            for (int i = 0; i < ViewerOwnGrips.Holds.Count; i++)
            {
                edit.SetGripIn(ViewerOwnGrips.Holds[i], false, new ItemGrip(Vector3.up * (i + 1), Quaternion.Euler(0f, 90f, 0f)));
            }

            edit.WriteOwnGrips(library);
            edit.Reload();

            Assert.IsFalse(edit.OwnGripsDirty, "what was written is what is saved");
            for (int i = 0; i < ViewerOwnGrips.Holds.Count; i++)
            {
                ViewerHoldContext hold = ViewerOwnGrips.Holds[i];
                Assert.AreEqual(i + 1f, edit.GripIn(hold, false).Position.y, Tolerance, $"{hold} was mixed up with another hold.");
                edit.ClearOwnGrip(hold);
            }

            Assert.IsTrue(edit.OwnGripsDirty);
            edit.WriteOwnGrips(library);
            edit.Reload();

            foreach (ViewerHoldContext hold in ViewerOwnGrips.Holds)
            {
                Assert.IsFalse(edit.HasOwnGrip(hold));
                Assert.IsTrue(edit.GripIn(hold, false).Same(edit.GripOf(false)), "a cleared grip is the carry grip again");
            }
        }

        // Copy and paste

        [Test]
        public void Paste_Carry_TakesTheGripsAndTheStyleOfTheCopiedItem_ButNotItsThrowOrPointGrip()
        {
            ViewerHoldEdit source = CreateEdit(new Vector3(0.1f, 0.2f, 0.3f));
            source.OwnStyle = HoldStyle.Candle;
            source.SetGripIn(ViewerHoldContext.Throw, false, new ItemGrip(Vector3.up, Quaternion.identity));
            ViewerHoldEdit target = CreateEdit(new Vector3(-0.5f, 0f, 0f));

            Assert.IsTrue(target.Paste(ViewerHoldContext.Carry, source.Capture()));

            Assert.IsTrue(target.GripOf(false).Same(source.GripOf(false)));
            Assert.IsTrue(target.GripOf(true).Same(source.GripOf(true)));
            Assert.AreEqual(HoldStyle.Candle, target.OwnStyle);
            Assert.IsFalse(target.HasOwnGrip(ViewerHoldContext.Throw), "a carry paste leaves the other holds alone");
            Assert.IsTrue(target.PrefabDirty);
        }

        [Test]
        public void Paste_ThrowAndPoint_TakeOnlyTheirOwnGrip_IncludingHavingNone()
        {
            ViewerHoldEdit source = CreateEdit();
            source.SetGripIn(ViewerHoldContext.Throw, false, new ItemGrip(Vector3.up, Quaternion.identity));
            source.SetGripIn(ViewerHoldContext.Point, false, new ItemGrip(Vector3.right, Quaternion.identity));
            ViewerHoldEdit target = CreateEdit();
            target.SetGripIn(ViewerHoldContext.Throw, false, new ItemGrip(Vector3.forward, Quaternion.identity));
            target.SetGripIn(ViewerHoldContext.Point, false, new ItemGrip(Vector3.forward, Quaternion.identity));

            Assert.IsTrue(target.Paste(ViewerHoldContext.Throw, source.Capture()));
            Assert.AreEqual(1f, target.GripIn(ViewerHoldContext.Throw, false).Position.y, Tolerance);
            Assert.AreEqual(1f, target.GripIn(ViewerHoldContext.Point, false).Position.z, Tolerance, "the point grip is untouched by a throw paste");

            Assert.IsTrue(target.Paste(ViewerHoldContext.Point, source.Capture()));
            Assert.AreEqual(1f, target.GripIn(ViewerHoldContext.Point, false).Position.x, Tolerance);

            ViewerHoldEdit plain = CreateEdit();
            Assert.IsTrue(target.Paste(ViewerHoldContext.Throw, plain.Capture()));
            Assert.IsFalse(target.HasOwnGrip(ViewerHoldContext.Throw), "pasting an item that is thrown from its carry grip does that too");
        }

        [Test]
        public void Paste_Combat_NeedsTheTargetsEntryInThePosesAsset()
        {
            ViewerHoldEdit source = CreateEdit();
            source.CombatPose = new HeldItemPose { Primary = new HandGrip { Position = Vector3.up }, Anchor = HeldItemAnchor.Chest };
            ViewerHoldState copied = source.Capture();
            ViewerHoldEdit target = CreateEdit();

            Assert.IsFalse(target.Paste(ViewerHoldContext.Combat, copied), "no entry to put them in");

            HeldItemPose entry = new() { Primary = new HandGrip { Position = Vector3.down } };
            target.CombatPose = entry;
            target.RememberCombat();

            Assert.IsTrue(target.Paste(ViewerHoldContext.Combat, copied));
            Assert.AreEqual(1f, entry.Primary.Position.y, Tolerance);
            Assert.AreEqual(HeldItemAnchor.Chest, entry.Anchor);
            Assert.IsTrue(target.CombatDirty);
        }

        [Test]
        public void Paste_OntoTheSameItemAfterAnEdit_PutsTheCopyBack()
        {
            ViewerHoldEdit edit = CreateEdit(new Vector3(0.1f, 0f, 0f));
            ViewerHoldState copied = edit.Capture();
            edit.SetGrip(false, new ItemGrip(new Vector3(0.9f, 0f, 0f), Quaternion.identity));

            edit.Paste(ViewerHoldContext.Carry, copied);

            Assert.AreEqual(0.1f, edit.GripOf(false).Position.x, Tolerance);
            Assert.IsFalse(edit.PrefabDirty, "the same numbers as were read: nothing to save");
        }

        // The grip in the hold socket

        [Test]
        public void ItemGrip_FromItemInSocket_IsTheInverseOfItemInSocket()
        {
            Vector3 scale = new(1.5f, 0.8f, 2f);
            ItemGrip grip = new(new Vector3(0.03f, -0.12f, 0.2f), Quaternion.Euler(20f, 100f, -40f));

            grip.ItemInSocket(scale, out Vector3 position, out Quaternion rotation);
            ItemGrip back = ItemGrip.FromItemInSocket(scale, position, rotation);

            Assert.IsTrue(back.Same(grip));
        }

        [Test]
        public void ItemGrip_Shifted_StillMovesTheItemInTheSocketByTheTurnAndTheMove()
        {
            ItemGrip grip = new(new Vector3(0.03f, -0.12f, 0.2f), Quaternion.Euler(20f, 100f, -40f));
            Quaternion turn = Quaternion.Euler(0f, 30f, 0f);
            Vector3 move = new(0.01f, 0.02f, -0.03f);
            grip.ItemInSocket(Vector3.one, out Vector3 before, out Quaternion beforeRotation);

            ItemGrip shifted = grip.Shifted(Vector3.one, move, turn);

            shifted.ItemInSocket(Vector3.one, out Vector3 after, out Quaternion afterRotation);
            Assert.That(Vector3.Distance((turn * before) + move, after), Is.LessThan(Tolerance));
            Assert.That(Quaternion.Angle(turn * beforeRotation, afterRotation), Is.LessThan(0.01f));
        }

        // The library

        // The combat grips

        [Test]
        public void CombatGrips_CaptureAndRestore_PutBackWhatTheEditChanged()
        {
            ViewerHoldEdit edit = CreateEdit();
            HeldItemPose pose = new()
            {
                Primary = new HandGrip { Position = new Vector3(0.01f, 0.02f, 0.03f), Rotation = new Vector3(10f, 20f, 30f) },
                Secondary = new HandGrip { Position = new Vector3(0f, 0.1f, 0.2f) },
                HasSecondary = true,
            };
            edit.CombatPose = pose;
            edit.RememberCombat();
            ViewerHoldState before = edit.Capture();

            pose.Primary = new HandGrip { Position = new Vector3(0.5f, 0f, 0f) };
            Assert.IsTrue(edit.CombatDirty);
            Assert.IsTrue(edit.Dirty);

            edit.Restore(before);

            Assert.AreEqual(0.01f, pose.Primary.Position.x, Tolerance);
            Assert.IsFalse(edit.CombatDirty);
        }

        [Test]
        public void RevertCombat_GoesBackToTheBaseline_AndANewBaselineIsTheSavedOne()
        {
            ViewerHoldEdit edit = CreateEdit();
            HeldItemPose pose = new() { Primary = new HandGrip { Position = Vector3.up } };
            edit.CombatPose = pose;
            edit.RememberCombat();

            pose.Primary = new HandGrip { Position = Vector3.forward };
            Assert.IsTrue(edit.CombatDirty);

            edit.RememberCombat();
            Assert.IsFalse(edit.CombatDirty, "a save takes what is there as the saved grips");

            pose.Primary = new HandGrip { Position = Vector3.left };
            edit.RevertCombat();
            Assert.AreEqual(Vector3.forward, pose.Primary.Position);
        }

        // The one-handed aim

        [Test]
        public void OneHandedAim_HasItsOwnEntryAndBaseline_SoTheTwoHandedAimKeepsItsGrips()
        {
            ViewerHoldEdit edit = CreateEdit();
            HeldItemPose aim = new() { Primary = new HandGrip { Position = Vector3.up } };
            HeldItemPose hip = new() { Primary = new HandGrip { Position = Vector3.right } };
            edit.CombatPose = aim;
            edit.RememberCombat();

            edit.OneHanded = true;
            Assert.IsNull(edit.CombatPose, "the hip entry is not there until the stance has taken the item in it");
            Assert.IsFalse(edit.HasCombatBaseline);
            edit.CombatPose = hip;
            edit.RememberCombat();
            Assert.IsFalse(edit.CombatDirty);

            hip.Primary = new HandGrip { Position = Vector3.forward };
            Assert.IsTrue(edit.CombatDirty);

            edit.OneHanded = false;
            Assert.AreSame(aim, edit.CombatPose);
            Assert.AreSame(hip, edit.OneHandedPose);
            Assert.IsTrue(edit.CombatDirty, "the hip hold's edit is still unsaved while the two-handed aim is shown");

            edit.RevertCombat();
            Assert.AreEqual(Vector3.right, hip.Primary.Position);
            Assert.AreEqual(Vector3.up, aim.Primary.Position);
            Assert.IsFalse(edit.CombatDirty);
        }

        [Test]
        public void OneHandedAim_UndoPutsTheGripBackInTheEntryItCameFrom_WhicheverAimIsShown()
        {
            ViewerHoldEdit edit = CreateEdit();
            HeldItemPose aim = new() { Primary = new HandGrip { Position = Vector3.up } };
            HeldItemPose hip = new() { Primary = new HandGrip { Position = Vector3.right } };
            edit.CombatPose = aim;
            edit.RememberCombat();
            edit.OneHanded = true;
            edit.CombatPose = hip;
            edit.RememberCombat();
            ViewerHoldState before = edit.Capture();
            Assert.IsTrue(before.CombatHip);

            hip.Primary = new HandGrip { Position = Vector3.forward };
            edit.OneHanded = false;
            edit.Restore(before);

            Assert.AreEqual(Vector3.right, hip.Primary.Position);
            Assert.AreEqual(Vector3.up, aim.Primary.Position, "the two-handed aim was not touched");
            Assert.IsFalse(edit.CombatDirty);
        }

        [Test]
        public void HeldItemPoseLibrary_KeepsTheOneHandedEntryApartFromTheTwoHandedAim()
        {
            HeldItemPoseLibrary library = CreateLibrary();
            GameObject item = CreateItem(Vector3.zero, "HipItem");
            library.Add(new HeldItemPose { Item = item, Primary = new HandGrip { Position = Vector3.up } });
            Assert.IsFalse(library.TryGetOneHanded(item, out _));

            HeldItemPose hip = library.AddOneHanded(new HeldItemPose { Item = item, Primary = new HandGrip { Position = Vector3.right } });

            Assert.IsTrue(library.TryGetOneHanded(item, out HeldItemPose found));
            Assert.AreSame(hip, found);
            Assert.IsTrue(library.TryGetOneHandedByName(item.name, out _));
            Assert.IsTrue(library.TryGet(item, out HeldItemPose aim));
            Assert.AreNotSame(hip, aim);
            Assert.AreEqual(Vector3.up, aim.Primary.Position);
            Assert.AreEqual(1, library.OneHandedPoses.Count);

            Assert.IsTrue(library.RemoveOneHanded(item));
            Assert.IsFalse(library.TryGetOneHanded(item, out _));
            Assert.IsTrue(library.TryGet(item, out _), "the two-handed aim stays");
        }

        [Test]
        public void HandPoses_AGunFromTheHipHasASlotPairOfItsOwn()
        {
            ViewerHoldEdit edit = CreateEdit();

            Assert.AreEqual(((int)HeldItemSituation.AimOneHanded * 2) + 1, ViewerHoldEdit.HandPoseSlot(HeldItemSituation.AimOneHanded, true));
            Assert.AreEqual(ViewerHoldEdit.Situations * 2, ViewerHoldEdit.HandPoseSlots);
            edit.SetHandBone(HeldItemSituation.AimOneHanded, false, "c_index1_r", Quaternion.Euler(0f, 0f, 40f));

            Assert.IsTrue(edit.HasHandPose(HeldItemSituation.AimOneHanded, false));
            Assert.IsFalse(edit.HasHandPose(HeldItemSituation.Aim, false), "the two-handed aim's pose is its own");
        }

        // The grip from below the waist

        [Test]
        public void ThrowUnderGrip_WithoutOne_IsTheThrowGrip_ElseTheCarryGrip()
        {
            ViewerHoldEdit edit = CreateEdit(new Vector3(0.1f, 0.2f, 0.3f));

            Assert.IsFalse(edit.HasOwnGrip(ViewerHoldContext.ThrowUnder));
            Assert.IsTrue(edit.GripIn(ViewerHoldContext.ThrowUnder, false).Same(edit.GripOf(false)), "the carry grip when there is no throw grip either");

            edit.SetGripIn(ViewerHoldContext.Throw, false, new ItemGrip(Vector3.up, Quaternion.identity));
            Assert.IsTrue(edit.GripIn(ViewerHoldContext.ThrowUnder, false).Same(edit.GripIn(ViewerHoldContext.Throw, false)), "the throw grip when there is one");
            Assert.IsTrue(edit.GripIn(ViewerHoldContext.ThrowUnder, true).Same(edit.GripIn(ViewerHoldContext.Throw, true)));
        }

        [Test]
        public void SetThrowUnderGrip_StartsWhereTheThrowGripWas_AndLeavesTheOtherGripsAlone()
        {
            ViewerHoldEdit edit = CreateEdit(new Vector3(0.1f, 0.2f, 0.3f));
            edit.SetGripIn(ViewerHoldContext.Throw, false, new ItemGrip(Vector3.up, Quaternion.identity));
            ItemGrip carry = edit.GripOf(false);

            edit.SetGripIn(ViewerHoldContext.ThrowUnder, false, new ItemGrip(Vector3.forward, Quaternion.identity));

            Assert.IsTrue(edit.HasOwnGrip(ViewerHoldContext.ThrowUnder));
            Assert.AreEqual(Vector3.forward, edit.GripIn(ViewerHoldContext.ThrowUnder, false).Position);
            Assert.AreEqual(Vector3.up, edit.GripIn(ViewerHoldContext.Throw, false).Position, "the grip from above did not move");
            Assert.IsTrue(edit.GripOf(false).Same(carry));
            Assert.IsTrue(edit.OwnGripDirty(ViewerHoldContext.ThrowUnder));
            Assert.IsTrue(edit.GripsDirty);
        }

        [Test]
        public void SetThrowUnderGrip_ForTheLeftHand_StoresTheMirrorOfItOnTheRight_AndClearingGoesBackToTheThrowGrip()
        {
            ViewerHoldEdit edit = CreateEdit();
            ItemGrip left = new(new Vector3(0.1f, 0.2f, 0.3f), Quaternion.Euler(10f, 20f, 30f));

            edit.SetGripIn(ViewerHoldContext.ThrowUnder, true, left);

            Assert.IsTrue(edit.GripIn(ViewerHoldContext.ThrowUnder, true).Same(left));
            Assert.IsTrue(edit.GripIn(ViewerHoldContext.ThrowUnder, false).Same(left.Mirrored()));

            edit.ClearOwnGrip(ViewerHoldContext.ThrowUnder);
            Assert.IsFalse(edit.HasOwnGrip(ViewerHoldContext.ThrowUnder));
            Assert.IsTrue(edit.GripIn(ViewerHoldContext.ThrowUnder, false).Same(edit.GripIn(ViewerHoldContext.Throw, false)));
        }

        [Test]
        public void ThrowUnderGrip_IsReadFromThePosesAsset_AndMovingItIsAnUnsavedChange()
        {
            HeldItemPoseLibrary library = CreateLibrary();
            GameObject prefab = CreateItem(Vector3.zero);
            library.SetGrip(prefab, HeldItemSituation.ThrowUnder, new HandGrip { Position = new Vector3(0.02f, 0.3f, 0f), Rotation = new Vector3(0f, 90f, 0f) });

            ViewerHoldEdit edit = new(prefab, library);

            Assert.IsTrue(edit.HasOwnGrip(ViewerHoldContext.ThrowUnder));
            Assert.AreEqual(0.3f, edit.GripIn(ViewerHoldContext.ThrowUnder, false).Position.y, Tolerance);
            Assert.IsFalse(edit.OwnGripDirty(ViewerHoldContext.ThrowUnder));
            Assert.IsFalse(edit.HasOwnGrip(ViewerHoldContext.Throw), "the grip from above is its own");

            edit.SetGripIn(ViewerHoldContext.ThrowUnder, false, new ItemGrip(new Vector3(0.02f, 0.35f, 0f), Quaternion.Euler(0f, 90f, 0f)));
            Assert.IsTrue(edit.OwnGripDirty(ViewerHoldContext.ThrowUnder));

            edit.Reload();
            Assert.IsFalse(edit.OwnGripDirty(ViewerHoldContext.ThrowUnder), "reloading drops the edit");
            Assert.AreEqual(0.3f, edit.GripIn(ViewerHoldContext.ThrowUnder, false).Position.y, Tolerance);
        }

        [Test]
        public void Paste_ThrowUnder_TakesOnlyItsOwnGrip_IncludingHavingNone()
        {
            ViewerHoldEdit source = CreateEdit();
            source.SetGripIn(ViewerHoldContext.ThrowUnder, false, new ItemGrip(Vector3.forward, Quaternion.identity));
            ViewerHoldEdit target = CreateEdit();
            target.SetGripIn(ViewerHoldContext.Throw, false, new ItemGrip(Vector3.up, Quaternion.identity));

            Assert.IsTrue(target.Paste(ViewerHoldContext.ThrowUnder, source.Capture()));

            Assert.IsTrue(target.HasOwnGrip(ViewerHoldContext.ThrowUnder));
            Assert.AreEqual(Vector3.forward, target.GripIn(ViewerHoldContext.ThrowUnder, false).Position);
            Assert.AreEqual(Vector3.up, target.GripIn(ViewerHoldContext.Throw, false).Position, "the grip from above stays");

            Assert.IsTrue(target.Paste(ViewerHoldContext.ThrowUnder, CreateEdit().Capture()));
            Assert.IsFalse(target.HasOwnGrip(ViewerHoldContext.ThrowUnder), "a copy of an item with none pastes as none");
        }

        // Which hold, which situation

        [Test]
        public void ContextFor_AThrowFromBelowIsItsOwnHold_InEitherStance()
        {
            Assert.AreEqual(ViewerHoldContext.ThrowUnder, ViewerHoldModes.ContextFor(ViewerHoldMode.ThrowUnder, true));
            Assert.AreEqual(ViewerHoldContext.ThrowUnder, ViewerHoldModes.ContextFor(ViewerHoldMode.ThrowUnder, false));
            Assert.IsTrue(ViewerHoldModes.IsThrow(ViewerHoldMode.Throw));
            Assert.IsTrue(ViewerHoldModes.IsThrow(ViewerHoldMode.ThrowUnder));
            Assert.IsFalse(ViewerHoldModes.IsThrow(ViewerHoldMode.Point));
            Assert.IsTrue(ViewerHoldModes.IsThrow(ViewerHoldContext.ThrowUnder));
            Assert.IsFalse(ViewerHoldModes.IsThrow(ViewerHoldContext.Combat));
        }

        [TestCase(ViewerHoldContext.Carry, null)]
        [TestCase(ViewerHoldContext.Combat, HeldItemSituation.Aim)]
        [TestCase(ViewerHoldContext.Throw, HeldItemSituation.ThrowOver)]
        [TestCase(ViewerHoldContext.ThrowUnder, HeldItemSituation.ThrowUnder)]
        [TestCase(ViewerHoldContext.Point, HeldItemSituation.Point)]
        public void SituationOf_EveryHoldButCarryingHasItsOwnGripAndHandPose(ViewerHoldContext context, HeldItemSituation? expected)
        {
            Assert.AreEqual(expected, ViewerHoldModes.SituationOf(context));
        }

        // The hand poses

        private static HoldGuide.Pose Fingers(params (string Bone, float Degrees)[] bones)
        {
            HoldGuide.Pose pose = new() { Bones = new string[0], Rotations = new Quaternion[0] };
            foreach ((string bone, float degrees) in bones)
            {
                pose.SetRotation(bone, Quaternion.Euler(0f, 0f, degrees));
            }

            return pose;
        }

        [Test]
        public void HandPose_WithoutOne_IsNone_AndIsNotAChange()
        {
            ViewerHoldEdit edit = CreateEdit();

            Assert.IsNull(edit.HandPoseOf(HeldItemSituation.Aim, false));
            Assert.IsFalse(edit.HasHandPose(HeldItemSituation.ThrowUnder, false));
            Assert.IsFalse(edit.HandPosesDirty);
            Assert.IsFalse(edit.Dirty);
        }

        [Test]
        public void SetHandBone_SetsOnlyThatBone_PerSituationAndHand_AndIsAnUnsavedChange()
        {
            ViewerHoldEdit edit = CreateEdit();

            edit.SetHandBone(HeldItemSituation.ThrowOver, false, "c_index1_r", Quaternion.Euler(0f, 0f, 40f));
            edit.SetHandBone(HeldItemSituation.ThrowOver, false, "c_index2_r", Quaternion.Euler(0f, 0f, 50f));
            edit.SetHandBone(HeldItemSituation.ThrowOver, false, "c_index1_r", Quaternion.Euler(0f, 0f, 60f));

            HoldGuide.Pose pose = edit.HandPoseOf(HeldItemSituation.ThrowOver, false);
            Assert.AreEqual(2, pose.Bones.Length, "a bone set twice is one bone");
            Assert.AreEqual(60f, Quaternion.Angle(Quaternion.identity, pose.Rotations[pose.IndexOf("c_index1_r")]), 0.01f);
            Assert.IsNull(edit.HandPoseOf(HeldItemSituation.ThrowUnder, false), "the other throw is not touched");
            Assert.IsNull(edit.HandPoseOf(HeldItemSituation.ThrowOver, true), "nor the other hand");
            Assert.IsTrue(edit.HandPoseDirty(HeldItemSituation.ThrowOver, false));
            Assert.IsFalse(edit.HandPoseDirty(HeldItemSituation.ThrowUnder, false));
            Assert.IsTrue(edit.HandPosesDirty);
            Assert.IsTrue(edit.Dirty);
            Assert.IsFalse(edit.GripsDirty, "the Item grip tab has nothing unsaved");
        }

        [Test]
        public void RemoveHandBone_LeavesItAsTheCarryHoldHasIt_AndTheLastOneEmptiesThePose()
        {
            ViewerHoldEdit edit = CreateEdit();
            edit.SetHandBone(HeldItemSituation.Point, false, "c_index1_r", Quaternion.Euler(0f, 0f, 40f));
            edit.SetHandBone(HeldItemSituation.Point, false, "c_index2_r", Quaternion.Euler(0f, 0f, 50f));

            edit.RemoveHandBone(HeldItemSituation.Point, false, "c_index1_r");
            Assert.AreEqual(1, edit.HandPoseOf(HeldItemSituation.Point, false).Bones.Length);

            edit.RemoveHandBone(HeldItemSituation.Point, false, "c_index2_r");
            Assert.IsNull(edit.HandPoseOf(HeldItemSituation.Point, false));
            Assert.IsFalse(edit.HandPosesDirty, "nothing set is what it was");
        }

        [Test]
        public void HandPose_IsReadFromThePosesAsset_RevertGoesBackToIt_AndReloadDropsTheEdits()
        {
            HeldItemPoseLibrary library = CreateLibrary();
            GameObject prefab = CreateItem(Vector3.zero);
            library.SetHandPose(prefab, HeldItemSituation.Aim, false, Fingers(("c_index1_r", 30f), ("c_thumb1_r", 20f)));

            ViewerHoldEdit edit = new(prefab, library);

            Assert.IsTrue(edit.HasHandPose(HeldItemSituation.Aim, false));
            Assert.IsFalse(edit.HandPosesDirty);

            edit.SetHandBone(HeldItemSituation.Aim, false, "c_index1_r", Quaternion.Euler(0f, 0f, 80f));
            edit.SetHandBone(HeldItemSituation.Aim, false, "c_ring1_r", Quaternion.Euler(0f, 0f, 10f));
            Assert.IsTrue(edit.HandPoseDirty(HeldItemSituation.Aim, false));

            edit.RevertHandBone(HeldItemSituation.Aim, false, "c_index1_r");
            Assert.AreEqual(30f, Quaternion.Angle(Quaternion.identity, edit.HandPoseOf(HeldItemSituation.Aim, false).Rotations[edit.HandPoseOf(HeldItemSituation.Aim, false).IndexOf("c_index1_r")]), 0.01f);

            edit.RevertHandBone(HeldItemSituation.Aim, false, "c_ring1_r");
            Assert.AreEqual(-1, edit.HandPoseOf(HeldItemSituation.Aim, false).IndexOf("c_ring1_r"), "a bone the asset does not set goes back to being left alone");
            Assert.IsFalse(edit.HandPosesDirty);

            edit.SetHandBone(HeldItemSituation.Aim, false, "c_ring1_r", Quaternion.Euler(0f, 0f, 10f));
            edit.RevertHandPose(HeldItemSituation.Aim, false);
            Assert.IsFalse(edit.HandPosesDirty);

            edit.ClearHandPose(HeldItemSituation.Aim, false);
            Assert.IsTrue(edit.HandPoseDirty(HeldItemSituation.Aim, false), "using the base is a change to save: the asset has fingers set");
            edit.Reload();
            Assert.IsTrue(edit.HasHandPose(HeldItemSituation.Aim, false));
            Assert.IsFalse(edit.HandPosesDirty);
        }

        [Test]
        public void HandPose_IsInTheState_SoUndoPutsItBack_AndAnEmptyPoseIsNoPose()
        {
            ViewerHoldEdit edit = CreateEdit();
            ViewerHoldState before = edit.Capture();

            edit.SetHandBone(HeldItemSituation.ThrowUnder, false, "c_middle1_r", Quaternion.Euler(0f, 0f, 45f));
            ViewerHoldState after = edit.Capture();
            Assert.IsFalse(before.Same(after));

            edit.Restore(before);
            Assert.IsNull(edit.HandPoseOf(HeldItemSituation.ThrowUnder, false));
            Assert.IsTrue(edit.Capture().Same(before));

            edit.Restore(after);
            Assert.IsTrue(edit.HasHandPose(HeldItemSituation.ThrowUnder, false));

            // What the state holds is a copy: turning the bone again does not change the state taken before.
            edit.SetHandBone(HeldItemSituation.ThrowUnder, false, "c_middle1_r", Quaternion.Euler(0f, 0f, 90f));
            Assert.IsFalse(edit.Capture().Same(after));
            Assert.IsTrue(ViewerHoldEdit.SameHandPose(null, Fingers()), "none and an empty one are the same");
        }

        [Test]
        public void SetHandPose_TakesTheBonesOfAPoseCopied_AndNullClearsThem()
        {
            ViewerHoldEdit edit = CreateEdit();
            HoldGuide.Pose copied = Fingers(("c_index1_r", 30f));
            copied.GripPosition = Vector3.one;

            edit.SetHandPose(HeldItemSituation.Point, false, copied);
            copied.SetRotation("c_index2_r", Quaternion.Euler(0f, 0f, 5f));

            Assert.AreEqual(1, edit.HandPoseOf(HeldItemSituation.Point, false).Bones.Length, "a copy, not the same pose");
            Assert.AreEqual(Vector3.zero, edit.HandPoseOf(HeldItemSituation.Point, false).GripPosition, "the grip point is the carry hold's, not kept");

            edit.SetHandPose(HeldItemSituation.Point, false, null);
            Assert.IsNull(edit.HandPoseOf(HeldItemSituation.Point, false));
        }

        [Test]
        public void RevertCombat_PutsBackWhetherTheGripWasCaptured()
        {
            ViewerHoldEdit edit = CreateEdit();
            HeldItemPose pose = new() { Primary = new HandGrip { Position = Vector3.up }, CapturedFromAnimation = false };
            edit.CombatPose = pose;
            edit.RememberCombat();

            pose.Primary = new HandGrip { Position = Vector3.forward };
            pose.CapturedFromAnimation = true;
            Assert.IsTrue(edit.CombatDirty, "a capture over the game's attachment is a change to save");

            edit.RevertCombat();

            Assert.AreEqual(Vector3.up, pose.Primary.Position);
            Assert.IsFalse(pose.CapturedFromAnimation, "so the viewer captures it again, not a stale grip kept as captured");
            Assert.IsFalse(edit.CombatDirty);
        }

        [Test]
        public void CombatGrips_HoldTheAnchorAndThePlacement_SoUndoPutsTheWeaponBackWhereItWas()
        {
            ViewerHoldEdit edit = CreateEdit();
            HeldItemPose pose = new() { Primary = new HandGrip { Position = Vector3.up }, Anchor = HeldItemAnchor.PrimaryHand };
            edit.CombatPose = pose;
            edit.RememberCombat();
            ViewerHoldState before = edit.Capture();

            pose.Anchor = HeldItemAnchor.Chest;
            pose.ItemPlacement = new HandGrip { Position = new Vector3(0.1f, -0.2f, 0.3f), Rotation = new Vector3(5f, 6f, 7f) };
            ViewerHoldState after = edit.Capture();
            Assert.IsTrue(edit.CombatDirty, "placing the weapon is a change to save");
            Assert.IsFalse(before.Same(after));

            edit.Restore(before);
            Assert.AreEqual(HeldItemAnchor.PrimaryHand, pose.Anchor);
            Assert.IsFalse(edit.CombatDirty);

            edit.Restore(after);
            Assert.AreEqual(HeldItemAnchor.Chest, pose.Anchor);
            Assert.AreEqual(-0.2f, pose.ItemPlacement.Position.y, Tolerance);
        }

        [Test]
        public void CombatGrips_ThePlacementOnlyCountsWhileTheWeaponIsPlaced()
        {
            HeldItemPose hung = new() { Anchor = HeldItemAnchor.PrimaryHand, ItemPlacement = new HandGrip { Position = Vector3.up } };
            HeldItemPose hungElsewhere = new() { Anchor = HeldItemAnchor.PrimaryHand, ItemPlacement = new HandGrip { Position = Vector3.down } };
            HeldItemPose placed = new() { Anchor = HeldItemAnchor.Body, ItemPlacement = new HandGrip { Position = Vector3.up } };
            HeldItemPose placedElsewhere = new() { Anchor = HeldItemAnchor.Body, ItemPlacement = new HandGrip { Position = Vector3.down } };

            Assert.IsTrue(CombatGrips.Of(hung).Same(CombatGrips.Of(hungElsewhere)), "a weapon in the hand does not use the placement");
            Assert.IsFalse(CombatGrips.Of(placed).Same(CombatGrips.Of(placedElsewhere)));
            Assert.IsFalse(CombatGrips.Of(hung).Same(CombatGrips.Of(placed)), "the anchor itself is a change");
            Assert.IsFalse(CombatGrips.Of(placed).Same(CombatGrips.Of(new HeldItemPose { Anchor = HeldItemAnchor.Chest, ItemPlacement = placed.ItemPlacement })));
        }

        [Test]
        public void RevertCombat_PutsBackTheAnchorAndThePlacement()
        {
            ViewerHoldEdit edit = CreateEdit();
            HeldItemPose pose = new() { Anchor = HeldItemAnchor.Body, ItemPlacement = new HandGrip { Position = Vector3.forward } };
            edit.CombatPose = pose;
            edit.RememberCombat();

            pose.Anchor = HeldItemAnchor.PrimaryHand;
            pose.ItemPlacement = new HandGrip { Position = Vector3.back };
            edit.RevertCombat();

            Assert.AreEqual(HeldItemAnchor.Body, pose.Anchor);
            Assert.AreEqual(Vector3.forward, pose.ItemPlacement.Position);
            Assert.IsFalse(edit.CombatDirty);
        }

        [Test]
        public void CombatDirty_WithoutAnEntryOrABaseline_IsFalse()
        {
            ViewerHoldEdit edit = CreateEdit();

            Assert.IsFalse(edit.CombatDirty);
            Assert.IsFalse(edit.HasCombatBaseline);
            edit.RevertCombat();
        }

        // Undo and redo

        [Test]
        public void History_UndoGivesTheStateBefore_RedoTheStateAfter()
        {
            ViewerHoldEdit edit = CreateEdit(new Vector3(0.1f, 0f, 0f));
            ViewerUndo<ViewerHoldSnapshot> history = new();
            ViewerHoldSnapshot before = Snap(edit);

            edit.SetGrip(false, new ItemGrip(new Vector3(0.5f, 0f, 0f), Quaternion.identity));
            history.Push("grip", before, Snap(edit), 0f, false);

            Assert.IsTrue(history.CanUndo);
            Assert.IsFalse(history.CanRedo);
            Assert.AreEqual("grip", history.UndoLabel);

            Assert.IsTrue(history.TryUndo(out ViewerHoldSnapshot restore, out string label));
            Assert.AreEqual("grip", label);
            edit.Restore(restore.State);
            Assert.AreEqual(0.1f, edit.GripOf(false).Position.x, Tolerance);
            Assert.IsTrue(history.CanRedo);

            Assert.IsTrue(history.TryRedo(out restore, out _));
            edit.Restore(restore.State);
            Assert.AreEqual(0.5f, edit.GripOf(false).Position.x, Tolerance);
            Assert.IsFalse(history.CanRedo);
        }

        [Test]
        public void History_AStepThatChangedNothing_IsNotKept()
        {
            ViewerHoldEdit edit = CreateEdit();
            ViewerUndo<ViewerHoldSnapshot> history = new();

            history.Push("grip", Snap(edit), Snap(edit), 0f, false);

            Assert.IsFalse(history.CanUndo);
        }

        [Test]
        public void History_ANewEditDropsWhatCouldBeRedone()
        {
            ViewerHoldEdit edit = CreateEdit();
            ViewerUndo<ViewerHoldSnapshot> history = new();
            ViewerHoldSnapshot start = Snap(edit);
            edit.OwnStyle = HoldStyle.Soda;
            history.Push("hold style", start, Snap(edit), 0f, false);
            history.TryUndo(out _, out _);
            Assert.IsTrue(history.CanRedo);

            ViewerHoldSnapshot again = Snap(edit);
            edit.OwnStyle = HoldStyle.Platter;
            history.Push("hold style", again, Snap(edit), 1f, false);

            Assert.IsFalse(history.CanRedo);
            Assert.AreEqual(1, history.UndoCount);
        }

        [Test]
        public void History_StepsOfTheSameKindInAMoment_AreOneStep_ButNotAfterAPause()
        {
            ViewerHoldEdit edit = CreateEdit();
            ViewerUndo<ViewerHoldSnapshot> history = new();
            ViewerHoldSnapshot start = Snap(edit);

            for (int i = 1; i <= 5; i++)
            {
                ViewerHoldSnapshot before = Snap(edit);
                edit.SetGrip(false, new ItemGrip(new Vector3(i * 0.01f, 0f, 0f), Quaternion.identity));
                history.Push("grip", before, Snap(edit), i * 0.1f, true);
            }

            Assert.AreEqual(1, history.UndoCount, "a run of typed numbers undoes in one go");
            history.TryUndo(out ViewerHoldSnapshot restore, out _);
            Assert.IsTrue(restore.State.Same(start.State), "and goes back to before the first of them");

            ViewerHoldSnapshot late = Snap(edit);
            edit.SetGrip(false, new ItemGrip(Vector3.one, Quaternion.identity));
            history.Push("grip", late, Snap(edit), 0.5f, true);
            ViewerHoldSnapshot later = Snap(edit);
            edit.SetGrip(false, new ItemGrip(Vector3.zero, Quaternion.identity));
            history.Push("grip", later, Snap(edit), 0.5f + ViewerUndo<ViewerHoldSnapshot>.JoinSeconds + 1f, true);

            Assert.AreEqual(2, history.UndoCount, "a pause starts a new step");
        }

        [Test]
        public void History_KeepsOnlyTheMostRecentSteps()
        {
            ViewerHoldEdit edit = CreateEdit();
            ViewerUndo<ViewerHoldSnapshot> history = new();
            for (int i = 0; i < ViewerUndo<ViewerHoldSnapshot>.DefaultCapacity + 25; i++)
            {
                ViewerHoldSnapshot before = Snap(edit);
                edit.SetGrip(false, new ItemGrip(new Vector3((i + 1) * 0.001f, 0f, 0f), Quaternion.identity));
                history.Push("grip", before, Snap(edit), i * 10f, false);
            }

            Assert.AreEqual(ViewerUndo<ViewerHoldSnapshot>.DefaultCapacity, history.UndoCount);
        }

        [Test]
        public void History_StepsOnTwoItems_EachGoBackToItsOwnItem()
        {
            ViewerHoldEdit first = CreateEdit(new Vector3(0.1f, 0f, 0f));
            ViewerHoldEdit second = CreateEdit(new Vector3(0.2f, 0f, 0f));
            ViewerUndo<ViewerHoldSnapshot> history = new();

            ViewerHoldSnapshot a = Snap(first);
            first.SetGrip(false, new ItemGrip(Vector3.one, Quaternion.identity));
            history.Push("grip", a, Snap(first), 0f, false);
            ViewerHoldSnapshot b = Snap(second);
            second.SetGrip(false, new ItemGrip(Vector3.one, Quaternion.identity));
            history.Push("grip", b, Snap(second), 0.1f, true);

            Assert.AreEqual(2, history.UndoCount, "a step on another item never joins this one");
            history.TryUndo(out ViewerHoldSnapshot restore, out _);
            Assert.AreSame(second, restore.Edit);
            history.TryUndo(out restore, out _);
            Assert.AreSame(first, restore.Edit);
        }

        [Test]
        public void History_ThrowGripAndStyle_AreInTheState()
        {
            ViewerHoldEdit edit = CreateEdit();
            ViewerHoldState before = edit.Capture();

            edit.SetGripIn(ViewerHoldContext.Throw, false, new ItemGrip(Vector3.up, Quaternion.identity));
            edit.OwnStyle = HoldStyle.Candle;
            ViewerHoldState after = edit.Capture();
            Assert.IsFalse(before.Same(after));

            edit.Restore(before);

            Assert.IsFalse(edit.HasOwnGrip(ViewerHoldContext.Throw));
            Assert.AreEqual(HoldStyle.Auto, edit.OwnStyle);
            Assert.IsTrue(edit.Capture().Same(before));
        }

        // The carry hold's own pose: an item's arm, wrist and fingers over its hold style's preset --------------------------------------

        [Test]
        public void CarryHandPose_EverySituationAndHandHasItsOwnSlot()
        {
            HashSet<int> slots = new();
            for (int situation = 0; situation < ViewerHoldEdit.Situations; situation++)
            {
                foreach (bool secondary in new[] { false, true })
                {
                    int slot = ViewerHoldEdit.HandPoseSlot((HeldItemSituation)situation, secondary);
                    Assert.That(slot, Is.InRange(0, ViewerHoldEdit.HandPoseSlots - 1));
                    Assert.IsTrue(slots.Add(slot), "no two situations share a slot");
                }
            }

            Assert.AreEqual(ViewerHoldEdit.HandPoseSlots, slots.Count);
            Assert.AreEqual(ViewerHoldEdit.Situations, System.Enum.GetValues(typeof(HeldItemSituation)).Length, "a new situation needs its slots");
        }

        [Test]
        public void CarryHandPose_SetsArmFingersAndWrist_AndLeavesTheOtherHoldsAlone()
        {
            ViewerHoldEdit edit = CreateEdit();

            edit.SetHandBone(HeldItemSituation.Carry, false, "upper_arm_r", Quaternion.Euler(10f, 0f, 0f));
            edit.SetHandBone(HeldItemSituation.Carry, false, "forearm_r", Quaternion.Euler(20f, 0f, 0f));
            edit.SetHandBone(HeldItemSituation.Carry, false, HoldGuide.WristBone, Quaternion.Euler(0f, 30f, 0f));
            edit.SetHandBone(HeldItemSituation.Carry, false, "c_index1_r", Quaternion.Euler(0f, 0f, 40f));

            HoldGuide.Pose pose = edit.HandPoseOf(HeldItemSituation.Carry, false);
            Assert.AreEqual(4, pose.Bones.Length);
            Assert.That(Quaternion.Angle(pose.Rotations[pose.IndexOf("forearm_r")], Quaternion.Euler(20f, 0f, 0f)), Is.LessThan(1e-3f));
            Assert.IsTrue(edit.HandPoseDirty(HeldItemSituation.Carry, false));
            Assert.IsTrue(edit.Dirty, "the item's arm is the item's edit: it is saved with it");
            foreach (HeldItemSituation other in new[] { HeldItemSituation.Aim, HeldItemSituation.ThrowOver, HeldItemSituation.ThrowUnder, HeldItemSituation.Point })
            {
                Assert.IsFalse(edit.HasHandPose(other, false), other + " is not touched");
            }
        }

        [Test]
        public void CarryHandPose_IsReadFromThePosesAsset_RevertGoesBackToIt_AndUsingThePresetClearsIt()
        {
            HeldItemPoseLibrary library = CreateLibrary();
            GameObject prefab = CreateItem(Vector3.zero);
            library.SetHandPose(prefab, HeldItemSituation.Carry, false, Fingers(("forearm_r", 25f), ("c_index1_r", 30f)));

            ViewerHoldEdit edit = new(prefab, library);

            Assert.IsTrue(edit.HasHandPose(HeldItemSituation.Carry, false));
            Assert.IsFalse(edit.HandPosesDirty);
            Assert.IsNotNull(library.GetHandPoseByName(prefab.name + "(Clone)", HeldItemSituation.Carry, false), "the game finds it by the item's name");
            Assert.IsNull(library.GetHandPoseByName(prefab.name, HeldItemSituation.Aim, false), "and only in the hold it was set for");

            edit.SetHandBone(HeldItemSituation.Carry, false, "forearm_r", Quaternion.Euler(0f, 0f, 80f));
            Assert.IsTrue(edit.HandPosesDirty);
            edit.RevertHandPose(HeldItemSituation.Carry, false);
            Assert.IsFalse(edit.HandPosesDirty);

            edit.ClearHandPose(HeldItemSituation.Carry, false);
            Assert.IsFalse(edit.HasHandPose(HeldItemSituation.Carry, false), "back to the preset");
            Assert.IsTrue(edit.HandPoseDirty(HeldItemSituation.Carry, false), "the asset has a pose, so using the preset is a change to save");
        }

        [Test]
        public void CarryHandPose_UndoPutsItBack()
        {
            ViewerHoldEdit edit = CreateEdit();
            ViewerHoldState before = edit.Capture();

            edit.SetHandBone(HeldItemSituation.Carry, false, "upper_arm_r", Quaternion.Euler(10f, 0f, 0f));
            ViewerHoldState after = edit.Capture();
            Assert.IsFalse(before.Same(after));

            edit.Restore(before);

            Assert.IsFalse(edit.HasHandPose(HeldItemSituation.Carry, false));
            Assert.IsTrue(edit.Capture().Same(before));
        }

        // Two guns: mirrored, or a hand pose for each hand, and where the hands sit ----------------------------------------------------

        [Test]
        public void DualWield_IsMirroredWithTheBodysOwnSpreadUntilSet_AndUndoPutsItBack()
        {
            ViewerHoldEdit edit = CreateEdit();
            Assert.IsFalse(edit.DualCustom);
            Assert.IsTrue(edit.DualIsDefault);
            Assert.IsFalse(edit.DualDirty);
            ViewerHoldState before = edit.Capture();

            edit.DualCustom = true;
            edit.DualOffset = new Vector3(0.02f, -0.01f, 0.05f);

            Assert.IsTrue(edit.DualDirty);
            Assert.IsFalse(edit.DualIsDefault);
            Assert.IsTrue(edit.Dirty, "an unsaved two-guns setting is an unsaved item");
            Assert.IsFalse(before.Same(edit.Capture()));

            edit.Restore(before);

            Assert.IsFalse(edit.DualCustom);
            Assert.AreEqual(Vector3.zero, edit.DualOffset);
            Assert.IsFalse(edit.DualDirty);
        }

        [Test]
        public void DualWield_ALibraryEntryIsReadBackBothByPrefabAndByTheSpawnedCopysName()
        {
            HeldItemPoseLibrary library = CreateLibrary();
            GameObject item = CreateItem(Vector3.zero, "TwoGunItem");
            Assert.IsFalse(library.TryGetDualWield(item, out _));

            library.SetDualWield(item, true, new Vector3(0.01f, 0.02f, 0.03f));
            library.SetDualWield(item, true, new Vector3(0.04f, 0.05f, 0.06f));

            Assert.AreEqual(1, library.DualWield.Count, "setting it again changes the entry, it does not add one");
            Assert.IsTrue(library.TryGetDualWieldByName("TwoGunItem (Clone)", out HeldItemDualWield found));
            Assert.IsTrue(found.Custom);
            Assert.AreEqual(new Vector3(0.04f, 0.05f, 0.06f), found.Offset);
            ViewerHoldEdit edit = new(item, library);
            Assert.IsTrue(edit.DualCustom, "the edit starts from what the asset has");
            Assert.AreEqual(new Vector3(0.04f, 0.05f, 0.06f), edit.DualOffset);
            Assert.IsFalse(edit.DualDirty);

            Assert.IsTrue(library.RemoveDualWield(item));
            Assert.IsFalse(library.TryGetDualWield(item, out _));
            Assert.IsTrue(new HeldItemDualWield().IsDefault);
        }

        [Test]
        public void DualWield_AHandWithNoPoseOfItsOwnShowsTheOneHandedAims_AndTheFirstJointTurnedStartsFromIt()
        {
            ViewerHoldEdit edit = CreateEdit();
            edit.SetHandBone(HeldItemSituation.AimOneHanded, false, "c_index1_r", Quaternion.Euler(0f, 0f, 40f));
            edit.SetHandBone(HeldItemSituation.AimOneHanded, false, "c_middle1_r", Quaternion.Euler(0f, 0f, 20f));

            Assert.IsFalse(edit.HasHandPose(HeldItemSituation.AimDualWield, true));
            Assert.AreSame(edit.HandPoseOf(HeldItemSituation.AimOneHanded, false), edit.EffectiveHandPoseOf(HeldItemSituation.AimDualWield, true));

            edit.SetHandBone(HeldItemSituation.AimDualWield, true, "c_index1_r", Quaternion.Euler(0f, 0f, 70f));

            HoldGuide.Pose second = edit.HandPoseOf(HeldItemSituation.AimDualWield, true);
            Assert.AreEqual(2, second.Bones.Length, "the second hand started as the one-handed pose, not from nothing");
            Assert.AreEqual(70f, Quaternion.Angle(Quaternion.identity, second.Rotations[second.IndexOf("c_index1_r")]), 0.01f);
            Assert.AreEqual(20f, Quaternion.Angle(Quaternion.identity, second.Rotations[second.IndexOf("c_middle1_r")]), 0.01f);
            Assert.IsFalse(edit.HasHandPose(HeldItemSituation.AimDualWield, false), "the other hand keeps the one-handed aim's");
            Assert.AreEqual(40f, Quaternion.Angle(Quaternion.identity, edit.HandPoseOf(HeldItemSituation.AimOneHanded, false).Rotations[0]), 0.01f, "the one-handed pose was not changed");
        }

        [Test]
        public void DualWield_SeedingStartsBothHandsAsTheOneHandedAim_AndKeepsWhatIsSetUnlessToldTo()
        {
            ViewerHoldEdit edit = CreateEdit();
            edit.SetHandBone(HeldItemSituation.AimOneHanded, false, "c_index1_r", Quaternion.Euler(0f, 0f, 40f));
            edit.SetHandBone(HeldItemSituation.AimDualWield, true, "c_thumb1_r", Quaternion.Euler(0f, 0f, 10f));
            HoldGuide.Pose kept = edit.HandPoseOf(HeldItemSituation.AimDualWield, true);

            edit.SeedDualFromOneHanded(false);

            Assert.IsTrue(edit.HasHandPose(HeldItemSituation.AimDualWield, false));
            Assert.AreSame(kept, edit.HandPoseOf(HeldItemSituation.AimDualWield, true), "a hand that has a pose keeps it");

            edit.SeedDualFromOneHanded(true);

            Assert.AreEqual(1, edit.HandPoseOf(HeldItemSituation.AimDualWield, true).Bones.Length);
            Assert.AreEqual("c_index1_r", edit.HandPoseOf(HeldItemSituation.AimDualWield, true).Bones[0]);
        }

        private static ViewerHoldSnapshot Snap(ViewerHoldEdit edit) => new(edit, edit.Capture(), HoldStyle.None, null);

        private HeldItemPoseLibrary CreateLibrary()
        {
            HeldItemPoseLibrary library = ScriptableObject.CreateInstance<HeldItemPoseLibrary>();
            _assets.Add(library);
            return library;
        }

        private GameObject CreateItem(Vector3 grip, string name = "ContextItem")
        {
            GameObject go = new(name);
            _spawned.Add(go);
            Item item = go.AddComponent<Item>();
            item.Init(name, 1f, new List<Trait>());
            if (grip != Vector3.zero)
            {
                Transform point = new GameObject("Grip").transform;
                point.SetParent(go.transform, false);
                point.localPosition = grip;
                item.AttachmentPoint = point;
            }

            return go;
        }

        private ViewerHoldEdit CreateEdit(Vector3? grip = null) => new(CreateItem(grip ?? Vector3.zero));
    }
}
