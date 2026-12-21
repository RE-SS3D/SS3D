using System.Collections.Generic;
using System.Reflection;
using FishNet.Object.Synchronizing;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Any gun (the M4, the C20R, the energy rifles, the flamethrower, the pistols) is held with one hand until the player puts the other on
    /// it. These cover the rules every other system reads (<see cref="TwoHandedWeaponRules"/>) on real hands and containers; the networked
    /// round (the RPC, the replicated flag, a late joiner) is the PlayMode scenario.
    /// </summary>
    public class TwoHandGripTests
    {
        private readonly List<GameObject> _spawned = new();
        private Hands _hands;
        private Hand _left;
        private Hand _right;

        [SetUp]
        public void SetUp()
        {
            GameObject body = Spawn("Body");
            _hands = body.AddComponent<Hands>();
            _left = CreateHand(body, HandSide.Left);
            _right = CreateHand(body, HandSide.Right);
            _hands.PlayerHands = new List<Hand> { _left, _right };
            Select(_right);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject spawned in _spawned)
            {
                Object.DestroyImmediate(spawned);
            }

            _spawned.Clear();
        }

        [Test]
        public void ATwoHandedGun_FitsEitherHand_WhateverTheOtherHoldsWhenNothingIsGripped()
        {
            Item m4 = CreateGun(RangedWeaponProfile.M4);
            Item crowbar = CreateItem();
            _right.Container.AddItem(crowbar);

            Assert.IsTrue(TwoHandedWeaponRules.CanPlaceInHand(m4, _left, _hands), "the left hand takes it with the right one full");
            Assert.IsTrue(_left.Container.AddItem(m4));
            Assert.AreSame(m4, _left.ItemInHand);
            Assert.AreSame(crowbar, _right.ItemInHand, "the other hand keeps what it holds");
        }

        [Test]
        public void APickup_GoesToThePreferredHand_NotToTheGunsGripHand()
        {
            Item m4 = CreateGun(RangedWeaponProfile.M4);

            Assert.IsTrue(TwoHandedWeaponRules.TryResolveHandForItem(_hands, m4, _left, out Hand target));
            Assert.AreSame(_left, target, "the left hand picks it up");
        }

        [Test]
        public void AGunHeldWithOneHand_IsAimedFromTheHip_AndNothingIsReserved()
        {
            Item m4 = CreateGun(RangedWeaponProfile.M4);
            _left.Container.AddItem(m4);
            Select(_left);

            Assert.IsTrue(TwoHandedWeaponRules.TryGetWieldedRangedWeapon(_hands, out Hand holding, out _));
            Assert.AreSame(_left, holding);
            Assert.IsTrue(TwoHandedWeaponRules.IsAimedOneHanded(_hands));
            Assert.IsFalse(TwoHandedWeaponRules.TryGetGrippedItem(_hands, out _, out _));
            Assert.IsFalse(TwoHandedWeaponRules.IsHandReserved(_right, _hands), "the other hand is free for something else");
            Assert.IsTrue(TwoHandedWeaponRules.ShouldMirrorUpperBody(_hands), "a gun in the left hand is posed from the left, like a pistol");
        }

        // A tool aimed as a gun (the rapid pipe dispenser) is held by the same rules as a gun of its hold style, and
        // never fires: nothing that fires reads it.
        [Test]
        public void AToolHeldAsARifle_IsAimedFromTheHip_TakesBothHands_AndIsNoWeapon()
        {
            Item tool = CreateRangedTool(WeaponHoldStyle.Rifle);
            _right.Container.AddItem(tool);

            Assert.IsTrue(TwoHandedWeaponRules.TryGetWieldedRangedItem(_hands, out Hand holding, out RangedItemExtension wielded));
            Assert.AreSame(_right, holding);
            Assert.AreSame(tool.GetComponent<RangedItemExtension>(), wielded);
            Assert.IsFalse(TwoHandedWeaponRules.TryGetWieldedRangedWeapon(_hands, out _, out _), "it does not fire");
            Assert.AreSame(tool, TwoHandedWeaponRules.ResolvePresentationItem(_hands));
            Assert.IsTrue(TwoHandedWeaponRules.IsAimedOneHanded(_hands), "one hand on a rifle-held tool aims it from the hip");
            Assert.IsFalse(TwoHandedWeaponRules.IsPistolHold(_hands, out _));
            Assert.IsTrue(TwoHandedWeaponRules.TryFindGripCandidate(_hands, out _, out _, out RangedItemExtension candidate), "the other hand can go on it");
            Assert.AreSame(wielded, candidate);

            SetGrip(true);
            Assert.IsTrue(TwoHandedWeaponRules.TryGetGrippedItem(_hands, out _, out _));
            Assert.IsFalse(TwoHandedWeaponRules.IsAimedOneHanded(_hands), "both hands on it, it is held as a rifle at the shoulder");
            Assert.IsTrue(TwoHandedWeaponRules.IsHandReserved(_left, _hands));
        }

        [Test]
        public void AToolHeldAsAPistol_IsHeldOutInOneHand()
        {
            _right.Container.AddItem(CreateRangedTool(WeaponHoldStyle.Pistol));

            Assert.IsTrue(TwoHandedWeaponRules.IsPistolHold(_hands, out bool offHandBusy));
            Assert.IsTrue(offHandBusy, "aimed with one hand, held out on the aim line");
            Assert.IsFalse(TwoHandedWeaponRules.IsAimedOneHanded(_hands));
        }

        [Test]
        public void AGunInTheHandThatIsNotSelected_IsNotWielded()
        {
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.M4));
            Select(_left);

            Assert.IsFalse(TwoHandedWeaponRules.TryGetWieldedRangedWeapon(_hands, out _, out _), "it is wielded from the selected hand, as a pistol is");
            Assert.IsFalse(TwoHandedWeaponRules.IsAimedOneHanded(_hands));
        }

        [Test]
        public void APistol_IsHeldOutWithOneHand_UntilTheOtherHandIsOnIt()
        {
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.Stechkin));

            Assert.IsFalse(TwoHandedWeaponRules.IsAimedOneHanded(_hands), "a pistol keeps its own hold, held out, not from the hip");
            Assert.IsTrue(TwoHandedWeaponRules.IsPistolHold(_hands, out bool offHandBusy));
            Assert.IsTrue(offHandBusy, "the other hand is empty too, but it is not on the gun: one hand until it is");
            Assert.IsTrue(TwoHandedWeaponRules.TryFindGripCandidate(_hands, out _, out _, out _), "the other hand can go on it");

            SetGrip(true);

            Assert.IsTrue(TwoHandedWeaponRules.TryGetGrippedItem(_hands, out _, out _));
            Assert.IsTrue(TwoHandedWeaponRules.IsPistolHold(_hands, out offHandBusy));
            Assert.IsFalse(offHandBusy, "both hands on it: the other one cups it");
            Assert.IsTrue(TwoHandedWeaponRules.IsHandReserved(_left, _hands));
            Assert.IsFalse(TwoHandedWeaponRules.IsAimedOneHanded(_hands));
        }

        [Test]
        public void APistol_WithTheOtherHandBusy_StaysOnOneHand()
        {
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.Stechkin));
            _left.Container.AddItem(CreateItem());

            Assert.IsTrue(TwoHandedWeaponRules.IsPistolHold(_hands, out bool offHandBusy));
            Assert.IsTrue(offHandBusy);
            Assert.IsFalse(TwoHandedWeaponRules.TryFindGripCandidate(_hands, out _, out _, out _), "that hand holds something");
        }

        [TestCase("M4")]
        [TestCase("C20R")]
        [TestCase("LaserRifle")]
        [TestCase("IonRifle")]
        [TestCase("Flamethrower")]
        [TestCase("Stechkin")]
        [TestCase("SecurityPistol")]
        [TestCase("Taser")]
        public void EveryGun_IsAGripCandidate_InEitherHand(string name)
        {
            RangedWeaponProfile profile = (RangedWeaponProfile)typeof(RangedWeaponProfile).GetProperty(name).GetValue(null);

            Item gun = CreateGun(profile);
            _left.Container.AddItem(gun);
            Assert.IsTrue(TwoHandedWeaponRules.TryFindGripCandidate(_hands, out Hand gunHand, out Hand gripHand, out _));
            Assert.AreSame(_left, gunHand);
            Assert.AreSame(_right, gripHand, "it would move to the selected hand");

            _left.Container.RemoveItem(gun);
            _right.Container.AddItem(gun);
            Assert.IsTrue(TwoHandedWeaponRules.TryFindGripCandidate(_hands, out gunHand, out gripHand, out _));
            Assert.AreSame(_right, gunHand);
            Assert.AreSame(_right, gripHand, "it stays in the selected hand");
        }

        [Test]
        public void NoGripCandidate_WhileTheOtherHandHoldsSomething()
        {
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.M4));
            _left.Container.AddItem(CreateItem());

            Assert.IsFalse(TwoHandedWeaponRules.TryFindGripCandidate(_hands, out _, out _, out _));
        }

        [Test]
        public void NoGripCandidate_WhileBothHandsAreOnTheGunAlready()
        {
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.M4));
            SetGrip(true);

            Assert.IsFalse(TwoHandedWeaponRules.TryFindGripCandidate(_hands, out _, out _, out _));
        }

        [Test]
        public void BothHandsOnTheGun_ReserveTheOtherHand_AndTakeTheRifleStance()
        {
            Item m4 = CreateGun(RangedWeaponProfile.M4);
            _right.Container.AddItem(m4);
            Select(_left);
            SetGrip(true);

            Assert.IsTrue(TwoHandedWeaponRules.TryGetGrippedItem(_hands, out Hand gunHand, out _));
            Assert.AreSame(_right, gunHand);
            Assert.IsTrue(TwoHandedWeaponRules.TryGetWieldedRangedWeapon(_hands, out Hand wielded, out _));
            Assert.AreSame(_right, wielded, "the gripped gun is wielded from its hand whichever hand is selected");
            Assert.IsTrue(TwoHandedWeaponRules.IsHandReserved(_left, _hands));
            Assert.IsFalse(TwoHandedWeaponRules.IsHandReserved(_right, _hands), "the gun's own hand is not reserved");
            Assert.IsFalse(_hands.CanSelectHand(_left), "the resting hand cannot be selected");
            Assert.IsFalse(TwoHandedWeaponRules.IsAimedOneHanded(_hands));
            Assert.IsFalse(TwoHandedWeaponRules.ShouldMirrorUpperBody(_hands), "a rifle held with both hands is posed from its own hand, the right");
        }

        [Test]
        public void TheReservedHand_TakesNothing()
        {
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.M4));
            SetGrip(true);
            Item crowbar = CreateItem();

            Assert.IsFalse(TwoHandedWeaponRules.CanPlaceInHand(crowbar, _left, _hands));
            Assert.IsFalse(TwoHandedWeaponRules.TryResolveHandForItem(_hands, crowbar, _left, out _));
            Assert.IsFalse(_left.Container.AddItem(crowbar), "the container itself refuses, so no route around the rule");
            Assert.IsTrue(_left.IsEmpty());
        }

        [Test]
        public void TheGripFlag_AloneIsNotAGrip()
        {
            Item m4 = CreateGun(RangedWeaponProfile.M4);
            _left.Container.AddItem(m4);
            _right.Container.AddItem(CreateItem());
            SetGrip(true);

            Assert.IsFalse(TwoHandedWeaponRules.TryGetGrippedItem(_hands, out _, out _), "the other hand holds something");
            Assert.IsFalse(TwoHandedWeaponRules.IsHandReserved(_right, _hands));
            Assert.IsTrue(_hands.CanSelectHand(_right));
        }

        [Test]
        public void BothHandsOnAGunInTheLeftHand_ReserveTheRight_AndPoseFromTheLeft()
        {
            Item m4 = CreateGun(RangedWeaponProfile.M4);
            _left.Container.AddItem(m4);
            Select(_left);
            SetGrip(true);

            Assert.IsTrue(TwoHandedWeaponRules.TryGetGrippedItem(_hands, out Hand gunHand, out _));
            Assert.AreSame(_left, gunHand, "the gun stays in the hand it was gripped from");
            Assert.IsTrue(TwoHandedWeaponRules.IsHandReserved(_right, _hands));
            Assert.IsTrue(TwoHandedWeaponRules.ShouldMirrorUpperBody(_hands), "the stance is mirrored for the left hand");
        }

        [Test]
        public void TheGrip_EndsWhenTheGunLeavesItsHand()
        {
            Item m4 = CreateGun(RangedWeaponProfile.M4);
            _right.Container.AddItem(m4);
            SetGrip(true);

            _right.Container.RemoveItem(m4);
            EndBrokenGrip();

            Assert.IsFalse(_hands.TwoHandGrip, "dropping or storing the gun leaves no grip behind");
            Assert.IsFalse(TwoHandedWeaponRules.IsHandReserved(_left, _hands));
        }

        [Test]
        public void TheGrip_EndsWhenAHandIsLost()
        {
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.M4));
            SetGrip(true);

            _hands.PlayerHands.Remove(_left);
            EndBrokenGrip();

            Assert.IsFalse(_hands.TwoHandGrip);
        }

        [Test]
        public void TheGrip_StaysWhileTheHandsStillHoldIt()
        {
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.M4));
            SetGrip(true);

            EndBrokenGrip();

            Assert.IsTrue(_hands.TwoHandGrip);
        }

        [Test]
        public void GrippingAGunInTheSelectedLeftHand_KeepsItThere()
        {
            Item m4 = CreateGun(RangedWeaponProfile.M4);
            _left.Container.AddItem(m4);
            Select(_left);

            Assert.IsTrue(TwoHandedWeaponRules.TryFindGripCandidate(_hands, out Hand gunHand, out Hand gripHand, out _));
            Assert.AreSame(_left, gripHand, "the selected hand keeps the gun");
            Assert.IsTrue(TwoHandedWeaponRules.TryMoveGun(gunHand, gripHand));
            Assert.AreSame(m4, _left.ItemInHand);
        }

        [Test]
        public void GrippingAGunFromTheSelectedEmptyHand_MovesItIntoThatHand()
        {
            Item m4 = CreateGun(RangedWeaponProfile.M4);
            _left.Container.AddItem(m4);
            Assert.IsTrue(TwoHandedWeaponRules.TryFindGripCandidate(_hands, out Hand gunHand, out Hand gripHand, out _));

            Assert.IsTrue(TwoHandedWeaponRules.TryMoveGun(gunHand, gripHand));

            Assert.AreSame(m4, _right.ItemInHand, "the right hand was selected");
            Assert.IsTrue(_left.IsEmpty(), "the left hand is free to rest on it");
            SetGrip(true);
            Assert.IsTrue(TwoHandedWeaponRules.TryGetGrippedItem(_hands, out Hand gripped, out _));
            Assert.AreSame(_right, gripped);
        }

        [Test]
        public void TheGripMenuEntry_OffersTheToggle_ForTheGunInHand_RifleOrPistol()
        {
            Item m4 = CreateGun(RangedWeaponProfile.M4);
            Item pistol = CreateGun(RangedWeaponProfile.Stechkin);
            _right.Container.AddItem(m4);
            InteractionEvent hold = new(_right, null, Vector3.zero, Vector3.up);
            TwoHandGripInteraction forM4 = new(m4.GetComponent<RangedWeaponItemExtension>());
            TwoHandGripInteraction forPistol = new(pistol.GetComponent<RangedWeaponItemExtension>());

            Assert.IsTrue(forM4.CanInteract(hold));
            Assert.AreEqual("Hold with both hands", forM4.GetName(hold));
            Assert.IsFalse(forPistol.CanInteract(hold), "a gun that is not in a hand has nothing to grip");
            _right.Container.RemoveItem(m4);
            _right.Container.AddItem(pistol);
            Assert.IsTrue(forPistol.CanInteract(hold), "a pistol takes both hands too");
            _right.Container.RemoveItem(pistol);
            _right.Container.AddItem(m4);

            SetGrip(true);
            Assert.IsTrue(forM4.CanInteract(hold), "and it lets go again");
            Assert.AreEqual("Hold with one hand", forM4.GetName(hold));
            Assert.AreEqual(InteractionId.Of<TwoHandGripInteraction>(), ((IInteraction)forM4).Id, "the wire id does not change with the state");
        }

        private void SetGrip(bool grip)
        {
            FieldInfo field = typeof(Hands).GetField("_twoHandGrip", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            ((SyncVar<bool>)field.GetValue(_hands)).Value = grip;
        }

        private void Select(Hand hand)
        {
            FieldInfo field = typeof(Hands).GetField("_selectedHand", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            ((SyncVar<Hand>)field.GetValue(_hands)).Value = hand;
        }

        private void EndBrokenGrip()
        {
            typeof(Hands).GetMethod("ServerEndBrokenGrip", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Invoke(_hands, null);
        }

        private Hand CreateHand(GameObject body, HandSide side)
        {
            GameObject handObject = Spawn(side + "Hand");
            handObject.transform.SetParent(body.transform);
            AttachedContainer container = handObject.AddComponent<AttachedContainer>();
            container.Init(new Vector2Int(1, 1), null);
            typeof(AttachedContainer).GetField("_type", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(container, ContainerType.Hand);
            Hand hand = handObject.AddComponent<Hand>();
            typeof(Hand).GetField("_side", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(hand, side);
            hand.Container = container;
            hand.HandsController = _hands;
            return hand;
        }

        private Item CreateItem()
        {
            Item item = Spawn("Item").AddComponent<Item>();
            item.Init("Item", 1f, new List<Trait>());
            return item;
        }

        private Item CreateGun(RangedWeaponProfile profile)
        {
            Item item = CreateItem();
            RangedWeaponItemExtension weapon = item.gameObject.AddComponent<RangedWeaponItemExtension>();
            typeof(RangedWeaponItemExtension).GetField("_profile", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(weapon, profile);
            return item;
        }

        private Item CreateRangedTool(WeaponHoldStyle holdStyle)
        {
            Item item = CreateItem();
            RangedItemExtension.SetUp(item.gameObject, holdStyle, Vector3.forward * 0.3f, Quaternion.identity);
            return item;
        }

        private GameObject Spawn(string name)
        {
            GameObject spawned = new(name);
            _spawned.Add(spawned);
            return spawned;
        }
    }
}
