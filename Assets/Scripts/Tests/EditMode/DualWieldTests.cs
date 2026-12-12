using System.Collections.Generic;
using System.Reflection;
using FishNet.Object.Synchronizing;
using NUnit.Framework;
using SS3D.Systems;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// A gun in each hand can be aimed together (F twice: "use the other hand too", as for a two-hand grip). These cover the rules the body,
    /// the input and the firing read (<see cref="DualWieldRules"/>, <see cref="OtherHandRules.Next"/>) on real hands and containers;
    /// the networked round (the RPC, the replicated flag) and the second gun's shot are the PlayMode scenarios.
    /// </summary>
    public class DualWieldTests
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
        public void TwoGuns_OneInEachHand_CouldBeAimedTogether()
        {
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.Stechkin));
            _left.Container.AddItem(CreateGun(RangedWeaponProfile.Stechkin));

            Assert.IsTrue(DualWieldRules.TryFindCandidate(_hands));
        }

        [Test]
        public void OneGun_IsNotADualWieldCandidate()
        {
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.Stechkin));

            Assert.IsFalse(DualWieldRules.TryFindCandidate(_hands));
        }

        [Test]
        public void AGun_AndSomethingElse_IsNotADualWieldCandidate()
        {
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.Stechkin));
            _left.Container.AddItem(CreateItem());

            Assert.IsFalse(DualWieldRules.TryFindCandidate(_hands), "the other hand has to hold a gun too");
        }

        [Test]
        public void APistol_AndAFlamethrower_AreNeverAimedTogether([Values(true, false)] bool flamethrowerSelected)
        {
            _right.Container.AddItem(CreateGun(flamethrowerSelected ? RangedWeaponProfile.Flamethrower : RangedWeaponProfile.Stechkin));
            _left.Container.AddItem(CreateGun(flamethrowerSelected ? RangedWeaponProfile.Stechkin : RangedWeaponProfile.Flamethrower));

            Assert.IsFalse(DualWieldRules.TryFindCandidate(_hands), "a flamethrower sprays on its own, never as one of two");
            Assert.AreEqual(OtherHandAction.None, OtherHandRules.Next(_hands), "F twice has nothing to do");
            SetDualWield(true);
            Assert.IsFalse(DualWieldRules.TryGet(_hands, out _, out _, out _, out _), "even a set flag makes no pair of them");
        }

        [Test]
        public void TheSelectedHandsGun_IsTheWieldedOne_TheOtherHandsIsTheSecond()
        {
            Item first = CreateGun(RangedWeaponProfile.Stechkin);
            Item second = CreateGun(RangedWeaponProfile.Stechkin);
            _right.Container.AddItem(first);
            _left.Container.AddItem(second);

            Assert.IsTrue(DualWieldRules.TryFindGuns(_hands, out Hand wieldedHand, out RangedWeaponItemExtension wielded, out Hand offHand,
                out RangedWeaponItemExtension offGun));
            Assert.AreSame(_right, wieldedHand);
            Assert.AreSame(first.GetComponent<RangedWeaponItemExtension>(), wielded);
            Assert.AreSame(_left, offHand);
            Assert.AreSame(second.GetComponent<RangedWeaponItemExtension>(), offGun);

            Select(_left);

            Assert.IsTrue(DualWieldRules.TryFindGuns(_hands, out wieldedHand, out wielded, out offHand, out offGun));
            Assert.AreSame(_left, wieldedHand, "selecting the other hand swaps which gun the body is held by");
            Assert.AreSame(second.GetComponent<RangedWeaponItemExtension>(), wielded);
            Assert.AreSame(first.GetComponent<RangedWeaponItemExtension>(), offGun);
        }

        [Test]
        public void TheDualWieldFlag_AloneIsNotADualWield()
        {
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.Stechkin));
            SetDualWield(true);

            Assert.IsTrue(_hands.DualWield, "the flag is what the server replicated");
            Assert.IsFalse(DualWieldRules.TryGet(_hands, out _, out _, out _, out _), "one gun is no pair: the hands decide");
        }

        [Test]
        public void ADualWield_IsOnWhileTheFlagIsSet_AndBothHandsHoldAGun()
        {
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.Stechkin));
            _left.Container.AddItem(CreateGun(RangedWeaponProfile.Stechkin));
            SetDualWield(true);

            Assert.IsTrue(DualWieldRules.TryGet(_hands, out _, out _, out _, out _));
            Assert.IsFalse(DualWieldRules.TryFindCandidate(_hands), "already on: nothing to start");
        }

        [Test]
        public void TheDualWield_EndsWhenAGunLeavesItsHand()
        {
            Item second = CreateGun(RangedWeaponProfile.Stechkin);
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.Stechkin));
            _left.Container.AddItem(second);
            SetDualWield(true);

            _left.Container.RemoveItem(second);
            EndBrokenDualWield();

            Assert.IsFalse(_hands.DualWield, "dropping or storing a gun leaves no dual wield behind");
        }

        [Test]
        public void TheDualWield_StaysWhileBothHandsStillHoldAGun()
        {
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.Stechkin));
            _left.Container.AddItem(CreateGun(RangedWeaponProfile.Stechkin));
            SetDualWield(true);

            EndBrokenDualWield();

            Assert.IsTrue(_hands.DualWield);
        }

        [Test]
        public void TheOtherHand_WithOneGunAndAnEmptyHand_GripsIt()
        {
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.Stechkin));

            Assert.AreEqual(OtherHandAction.GripGun, OtherHandRules.Next(_hands));
        }

        [Test]
        public void TheOtherHand_WithAGunInEachHand_AimsBoth()
        {
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.Stechkin));
            _left.Container.AddItem(CreateGun(RangedWeaponProfile.Stechkin));

            Assert.AreEqual(OtherHandAction.DualWield, OtherHandRules.Next(_hands));
        }

        [Test]
        public void TheOtherHand_AlreadyAimingBoth_LetsGo()
        {
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.Stechkin));
            _left.Container.AddItem(CreateGun(RangedWeaponProfile.Stechkin));
            SetDualWield(true);

            Assert.AreEqual(OtherHandAction.LetGoOfDualWield, OtherHandRules.Next(_hands));
        }

        [Test]
        public void TheOtherHand_OnAGrippedGun_LetsGoOfIt()
        {
            _right.Container.AddItem(CreateGun(RangedWeaponProfile.M4));
            SetGrip(true);

            Assert.AreEqual(OtherHandAction.LetGoOfGrip, OtherHandRules.Next(_hands));
        }

        [Test]
        public void TheOtherHand_HasNothingToDo_WithNoGunOrOnlyAGunNextToAnItem()
        {
            Assert.AreEqual(OtherHandAction.None, OtherHandRules.Next(_hands), "empty hands");

            _right.Container.AddItem(CreateGun(RangedWeaponProfile.Stechkin));
            _left.Container.AddItem(CreateItem());

            Assert.AreEqual(OtherHandAction.None, OtherHandRules.Next(_hands), "the other hand is full of something that is not a gun");
        }

        private void SetDualWield(bool dual)
        {
            FieldInfo field = typeof(Hands).GetField("_dualWield", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            ((SyncVar<bool>)field.GetValue(_hands)).Value = dual;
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

        private void EndBrokenDualWield()
        {
            typeof(Hands).GetMethod("ServerEndBrokenDualWield", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Invoke(_hands, null);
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

        private GameObject Spawn(string name)
        {
            GameObject spawned = new(name);
            _spawned.Add(spawned);
            return spawned;
        }
    }
}
