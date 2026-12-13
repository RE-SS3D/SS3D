using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;

namespace EditorTests
{
    /// <summary>
    /// What the Item holds mode edits (<see cref="ViewerHoldTarget"/>): worked out from plain facts of the scene and the
    /// panel's picks, so the rules are checked without a scene. The picks must survive the facts being read again, as they
    /// are every frame.
    /// </summary>
    public class ViewerHoldTargetTests
    {
        private static ViewerHoldFacts Carry(ViewerHands hands = ViewerHands.Both) => new()
        {
            Active = true,
            HasEdit = true,
            Mode = ViewerHoldMode.Carry,
            Carrying = true,
            Hands = hands,
            CanMoveRight = true,
            CanMoveLeft = true,
            HasPreset = true,
        };

        private static ViewerHoldFacts Combat(HeldItemAnchor anchor = HeldItemAnchor.PrimaryHand, bool secondary = true) => new()
        {
            Active = true,
            HasEdit = true,
            Mode = ViewerHoldMode.Aim,
            Carrying = false,
            Hands = ViewerHands.Both,
            HasCombatPose = true,
            CombatAnchor = anchor,
            CombatHasSecondary = secondary,
            IsGun = true,
            HeldOnScreen = true,
            CanCarryHandInAim = true,
            HasPreset = true,
        };

        private static ViewerHoldTarget Resolved(ViewerHoldFacts facts)
        {
            ViewerHoldTarget target = new();
            target.Resolve(facts);
            return target;
        }

        [Test]
        public void NoItem_NothingIsEditableAndNothingIsBlocked()
        {
            ViewerHoldFacts facts = Carry();
            facts.HasEdit = false;
            ViewerHoldTarget target = Resolved(facts);

            Assert.IsFalse(target.HasItem);
            Assert.IsFalse(target.Editing);
            Assert.IsNull(target.EditBlock, "with no item there is no reason to give");
            Assert.AreEqual(ViewerHoldContext.Carry, target.Context);
        }

        [Test]
        public void CarryWithOneHandShown_EditsThatHand_AndLocksTheEditSwitch()
        {
            ViewerHoldTarget target = Resolved(Carry(ViewerHands.Left));
            target.HandsShown(ViewerHands.Left);

            Assert.IsTrue(target.EditLeft);
            Assert.IsTrue(target.HandLocked);

            target.PickHand(false);
            Assert.IsTrue(target.EditLeft, "the only hand shown stays the one edited");
            Assert.IsFalse(target.ShowsHand(false));
        }

        [Test]
        public void CarryWithBothHands_PicksEitherHand_AndKeepsThePickWhenFactsAreReadAgain()
        {
            ViewerHoldTarget target = Resolved(Carry());
            target.PickHand(true);
            target.Resolve(Carry());

            Assert.IsTrue(target.EditLeft);
            Assert.IsFalse(target.HandLocked);
            Assert.IsTrue(target.MovesHand, "ITEM + HAND is the carry hold's default edit");
            Assert.IsTrue(target.Editing);
        }

        [Test]
        public void CarryWithNoArmPose_BlocksMovingTheHand_ButNotTheGripOnTheItem()
        {
            ViewerHoldFacts facts = Carry();
            facts.CanMoveRight = false;
            ViewerHoldTarget target = Resolved(facts);

            Assert.IsNotNull(target.EditBlock);

            target.CarryTarget = ViewerCarryTarget.Grip;
            target.Resolve(facts);
            Assert.IsNull(target.EditBlock);
            Assert.IsFalse(target.MovesHand);
        }

        [Test]
        public void SavedCompare_BlocksTheCarryHold_ButNotACombatOne()
        {
            ViewerHoldFacts carry = Carry();
            carry.Compare = ViewerHoldCompare.Saved;
            Assert.IsNotNull(Resolved(carry).EditBlock);
            Assert.AreEqual(ViewerHoldCompare.Saved, Resolved(carry).ActiveCompare);

            ViewerHoldFacts combat = Combat();
            combat.Compare = ViewerHoldCompare.Saved;
            ViewerHoldTarget target = Resolved(combat);
            Assert.AreEqual(ViewerHoldCompare.Pending, target.ActiveCompare, "compare is for the carry hold only");
            Assert.IsNull(target.EditBlock);
        }

        [Test]
        public void CombatPick_OtherHand_EditsTheSecondaryGrip()
        {
            ViewerHoldTarget target = Resolved(Combat());
            target.PickCombat(ViewerCombatTarget.OtherHand);

            Assert.IsTrue(target.EditLeft);
            Assert.IsTrue(target.EditsSecondary);
            Assert.AreEqual(ViewerCombatTarget.OtherHand, target.CombatTarget);
            Assert.IsTrue(target.Editing);
        }

        [Test]
        public void CombatPick_OtherHandOfAOneHandedWeapon_IsBlocked()
        {
            ViewerHoldTarget target = Resolved(Combat(secondary: false));
            target.PickCombat(ViewerCombatTarget.OtherHand);

            Assert.IsFalse(target.Editing);
            Assert.IsNotNull(target.EditBlock);
        }

        [Test]
        public void WeaponPick_OnAPlacedGun_EditsItsPlace()
        {
            ViewerHoldTarget target = Resolved(Combat(HeldItemAnchor.Chest));
            target.PickCombat(ViewerCombatTarget.Weapon);

            Assert.IsTrue(target.Placed);
            Assert.IsTrue(target.EditsWeapon);
            Assert.IsFalse(target.MovesWeaponHand);
            Assert.AreEqual(ViewerCombatTarget.Weapon, target.CombatTarget);
        }

        [Test]
        public void WeaponPick_OnAGunThatHangsFromTheHand_MovesTheWeaponWithItsHand()
        {
            ViewerHoldTarget target = Resolved(Combat());
            target.PickCombat(ViewerCombatTarget.Weapon);

            Assert.IsFalse(target.Placed);
            Assert.IsFalse(target.EditsWeapon);
            Assert.IsTrue(target.MovesWeaponHand);
            Assert.AreEqual(ViewerCombatTarget.Weapon, target.CombatTarget);
            Assert.IsFalse(target.HandMovesOnWeapon, "the weapon moves with the hand, not the hand on the weapon");
        }

        [Test]
        public void WeaponPick_SurvivesTheFactsBeingReadAgain_AndPickingAHandClearsIt()
        {
            ViewerHoldTarget target = Resolved(Combat());
            target.PickCombat(ViewerCombatTarget.Weapon);
            target.Resolve(Combat());
            Assert.AreEqual(ViewerCombatTarget.Weapon, target.CombatTarget);

            target.PickHand(false);
            Assert.AreEqual(ViewerCombatTarget.TriggerHand, target.CombatTarget);
            Assert.IsTrue(target.HandMovesOnWeapon, "the trigger hand of a gun on the hand moves on the gun, the arm following");
        }

        [Test]
        public void TwoGunsShown_BlockTheGrips_AndTheGizmoSpreadsTheHands()
        {
            ViewerHoldFacts facts = Combat(secondary: false);
            facts.OneHandedAim = true;
            facts.OneHandedHold = true;
            ViewerHoldTarget target = Resolved(facts);

            Assert.IsTrue(target.DualWield);
            Assert.IsTrue(target.EditsSpread);
            Assert.AreEqual(ViewerHoldTarget.TwoGunsBlock, target.EditBlock);
            Assert.AreEqual(HeldItemSituation.AimOneHanded, target.Situation);

            facts.DualCustom = true;
            target.Resolve(facts);
            Assert.AreEqual(HeldItemSituation.AimDualWield, target.Situation, "two guns with a pose for each hand edit that pose");
        }

        [Test]
        public void TwoGunsMirrored_BlockTheSecondHandsPose_UnlessEachHandHasItsOwn()
        {
            ViewerHoldFacts facts = Combat(secondary: false);
            facts.OneHandedAim = true;
            ViewerHoldTarget target = Resolved(facts);
            target.Tab = ViewerHoldTab.Pose;
            target.Resolve(facts);

            Assert.AreEqual(ViewerHoldTarget.TwinBlock, target.BlockFor(true));
            Assert.IsNull(target.BlockFor(false));

            facts.DualCustom = true;
            target.Resolve(facts);
            Assert.IsNull(target.BlockFor(true));
        }

        [Test]
        public void ALeftHandedCombatHold_IsBlocked()
        {
            ViewerHoldFacts facts = Combat();
            facts.WeaponLeft = true;
            ViewerHoldTarget target = Resolved(facts);
            target.AlignToHold();

            Assert.IsTrue(target.EditLeft);
            Assert.IsNotNull(target.EditBlock);
        }

        [Test]
        public void AThrow_EditsTheThrowingHandOnly()
        {
            ViewerHoldFacts facts = Carry();
            facts.Mode = ViewerHoldMode.Throw;
            facts.WeaponLeft = true;
            ViewerHoldTarget target = Resolved(facts);
            target.AlignToHold();

            Assert.AreEqual(ViewerHoldContext.Throw, target.Context);
            Assert.IsTrue(target.EditLeft);
            Assert.IsTrue(target.Editing);
            Assert.IsNotNull(target.BlockFor(false));
            Assert.AreEqual(HeldItemSituation.ThrowOver, target.Situation);
        }

        [Test]
        public void APointInACombatStance_BlocksEditing()
        {
            ViewerHoldFacts facts = Combat();
            facts.Mode = ViewerHoldMode.Point;
            ViewerHoldTarget target = Resolved(facts);

            Assert.AreEqual(ViewerHoldContext.Combat, target.Context);
            Assert.IsFalse(target.Editing);
        }

        [Test]
        public void ThePoseTab_EditsTheItemsCarryPose_OrThePreset()
        {
            ViewerHoldTarget target = Resolved(Carry());
            target.Tab = ViewerHoldTab.Pose;
            target.Resolve(Carry());

            Assert.AreEqual(HeldItemSituation.Carry, target.Situation);
            Assert.IsTrue(target.EditsCarryItem);
            Assert.IsTrue(target.PoseEditable);

            target.PoseTarget = ViewerPoseTarget.Preset;
            ViewerHoldFacts noPreset = Carry();
            noPreset.HasPreset = false;
            target.Resolve(noPreset);
            Assert.IsTrue(target.PoseShared);
            Assert.IsFalse(target.PoseEditable, "a hold style with no arm pose has no preset to edit");
        }

        [Test]
        public void TheOtherHandsAimPose_IsTheSecondaryHandPose()
        {
            ViewerHoldTarget target = Resolved(Combat());
            target.Tab = ViewerHoldTab.Pose;
            target.PickHand(true);

            Assert.AreEqual(HeldItemSituation.Aim, target.Situation);
            Assert.IsTrue(target.EditsOtherHandPose);
            Assert.IsTrue(target.ShowsHand(true));
        }
    }
}
