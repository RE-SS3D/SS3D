using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a two-handed rifle is held and aimed with one hand until the owner puts the other hand on it (clicking its well, or the toggle X twice calls), the server then puts it in the selected hand and reserves the other hand, and it lets go when asked or when the gun leaves · Not cheaper because: the grip is a server-owned replicated flag set through an owner RPC, read back by the live hand containers, the selection and the body snapshot together
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Combat)]
    public class TwoHandGripScenarios : ScenarioFixture
    {
        private const string Taser = "b35a2498ed516c0ad8a703bd70069a85";

        [UnityTest]
        public IEnumerator TwoHandedRifle_IsHeldWithOneHand_UntilTheOwnerPutsTheOtherHandOnIt()
        {
            EmptyHands(Body);
            Hands hands = Body.GetComponent<Hands>();
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            Hand left = TwoHandedWeaponRules.FindHand(hands, HandSide.Left);
            Hand right = TwoHandedWeaponRules.FindHand(hands, HandSide.Right);
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();

            // One hand: the rifle in the left hand, the right one free for something else.
            hands.ServerSelectHand(left);
            Item m4 = items.SpawnItem(Items.M4, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(left.Container.AddItem(m4), "The left hand takes a rifle that takes both hands");
            Assert.IsTrue(right.Container.AddItem(items.SpawnItem(Taser, Body.transform.position, Quaternion.identity)), "and the right hand holds something else");
            yield return WaitFor(() => state.Snapshot.OneHandedAim, "a rifle in one hand is aimed from the hip");
            Assert.IsFalse(hands.RequestToggleTwoHandGrip(), "no hand is free to go on it");
            Assert.IsFalse(hands.TwoHandGrip);

            // The other hand empty and selected: clicking the rifle's well puts that hand on it too.
            right.ItemInHand.Delete();
            yield return Hold(0.2f);
            hands.ServerSelectHand(right);
            Assert.IsTrue(hands.TryRequestGripFromHandClick(left), "clicking the rifle with the free hand selected is a grip");
            yield return WaitFor(() => hands.TwoHandGrip, "the server puts the hands on the rifle");
            Assert.AreSame(m4, right.ItemInHand, "the rifle moves to the selected hand");
            Assert.IsTrue(left.IsEmpty(), "and the left hand rests on it");
            Assert.AreSame(right, hands.SelectedHand, "the rifle's hand is the selected one");
            Assert.IsTrue(TwoHandedWeaponRules.IsHandReserved(left, hands));
            Assert.IsFalse(hands.CanSelectHand(left));
            yield return WaitFor(() => !state.Snapshot.OneHandedAim, "the body takes the rifle stance");
            Item refused = items.SpawnItem(Taser, Body.transform.position, Quaternion.identity);
            Assert.IsFalse(left.Container.AddItem(refused), "the resting hand takes nothing");
            refused.Delete();

            // Clicking the resting hand lets go, and the rifle stays in the right hand.
            Assert.IsTrue(hands.TryRequestGripFromHandClick(left), "clicking the resting hand lets go");
            yield return WaitFor(() => !hands.TwoHandGrip, "the server lets go");
            Assert.AreSame(m4, right.ItemInHand);
            Assert.IsTrue(hands.CanSelectHand(left));
            yield return WaitFor(() => state.Snapshot.OneHandedAim, "the rifle is aimed from the hip again");

            // The toggle X twice calls, then dropping the rifle ends the grip with no state left behind.
            Assert.IsTrue(hands.RequestToggleTwoHandGrip(), "the toggle puts the hands on it");
            yield return WaitFor(() => hands.TwoHandGrip, "the server puts the hands on the rifle");
            right.Container.Dump();
            Assert.IsFalse(hands.TwoHandGrip, "a rifle that leaves its hand takes the grip with it");
            Assert.IsFalse(TwoHandedWeaponRules.IsHandReserved(left, hands));
            Assert.IsTrue(hands.CanSelectHand(left));
            EmptyHands(Body);
        }

        [UnityTest]
        public IEnumerator Pistol_IsHeldWithOneHand_UntilTheOwnerPutsTheOtherHandOnIt()
        {
            EmptyHands(Body);
            Hands hands = Body.GetComponent<Hands>();
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            Hand left = TwoHandedWeaponRules.FindHand(hands, HandSide.Left);
            Hand right = TwoHandedWeaponRules.FindHand(hands, HandSide.Right);
            hands.ServerSelectHand(right);
            Assert.IsTrue(right.Container.AddItem(SubSystems.Get<ItemSubSystem>().SpawnItem(Taser, Body.transform.position, Quaternion.identity)));
            state.CmdSetCombatMode(HumanoidCombatMode.Ranged);
            yield return WaitFor(() => state.Snapshot.PistolHold && state.Snapshot.OffHandBusy, "a pistol is aimed with one hand, the other one free too");

            Assert.IsTrue(hands.RequestToggleTwoHandGrip(), "the free hand can go on it");
            yield return WaitFor(() => hands.TwoHandGrip, "the server puts the other hand on the pistol");
            yield return WaitFor(() => state.Snapshot.PistolHold && !state.Snapshot.OffHandBusy, "the other hand cups the grip");
            Assert.IsTrue(TwoHandedWeaponRules.IsHandReserved(left, hands), "and rests on it, taking nothing");

            Assert.IsTrue(hands.RequestToggleTwoHandGrip(), "the same toggle lets go");
            yield return WaitFor(() => !hands.TwoHandGrip, "the server lets go");
            yield return WaitFor(() => state.Snapshot.OffHandBusy, "the pistol is aimed with one hand again");
            EmptyHands(Body);
        }
    }
}
