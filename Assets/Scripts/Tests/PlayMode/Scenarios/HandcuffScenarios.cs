using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Restraints;
using UnityEngine;
using UnityEngine.TestTools;
using ItemIds = SS3D.Data.Generated.Items;

namespace SS3D.Tests
{
    // Guards: held cuffs go on someone, empty and stop their hands, hold them on a drag they would walk out of, and come back
    // to the hand that takes them off; a cuffed body can work at its own cuffs with no hand to use (main-hud.md §7) · Not
    // cheaper because: the delayed steps, the hand gate, the rope and the spawned item only meet on spawned, networked bodies
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Drag)]
    public class HandcuffScenarios : ScenarioFixture
    {
        private const string WrenchAsset = "772da386eb7b01745913050fee544c32";

        [UnityTest]
        public IEnumerator Cuffs_HoldSomeone_AndComeBackToTheHand()
        {
            // Away from the wall the spawn point faces.
            Vector3 beside = Body.transform.position + (Vector3.back * 0.9f);
            Body.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(beside, Quaternion.identity);
            yield return Hold(0.5f);
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            BodyRestraint restraint = dummy.GetComponent<BodyRestraint>();
            Hand theirs = dummy.GetComponent<Hands>().SelectedHand;
            EmptyHands(dummy);
            Item wrench = items.SpawnItemInContainer(WrenchAsset, theirs.Container);
            EmptyHands(Body);
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Item cuffs = items.SpawnItemInContainer(ItemIds.Handcuffs, hand.Container);
            yield return Hold(0.2f);

            Assert.IsNull(Run(dummy.gameObject, nameof(CuffInteraction)), "Held cuffs go on someone in reach");
            yield return Hold(1f);
            Assert.IsFalse(restraint.IsCuffed, "It takes its time");
            yield return WaitFor(() => restraint.IsCuffed, "the cuffs go on", CuffInteraction.Seconds + 2f);
            yield return Hold(0.3f);
            Assert.IsTrue(cuffs == null, "The pair is worn, not held");
            Assert.IsTrue(hand.IsEmpty());
            Assert.IsNull(wrench.Container, "What the prisoner held falls");
            Assert.IsFalse(theirs.CanUseHand, "Cuffed hands do nothing");

            BodyDraggable drag = dummy.GetComponent<BodyDraggable>();
            Assert.IsNull(Run(dummy.gameObject, "DragInteraction"), "A prisoner is led by the arm");
            yield return WaitFor(() => drag.Dragged, "the drag starts");
            drag.ServerRequestBreakFree();
            yield return Hold(0.3f);
            Assert.IsTrue(drag.Dragged, "A cuffed body can't walk out of the drag");
            Body.GetComponent<HumanoidLivingController>().CmdReleaseDrag();
            yield return WaitFor(() => !drag.Dragged, "the dragger lets go");

            hand.Interact(new InteractionEvent(hand, restraint, dummy.transform.position, Vector3.up), new UncuffInteraction(restraint));
            yield return WaitFor(() => !restraint.IsCuffed, "the cuffs come off", UncuffInteraction.Seconds + 2f);
            yield return WaitFor(() => hand.ItemInHand != null, "the pair is in the hand that took it off");
            Assert.IsTrue(hand.ItemInHand.TryGetComponent(out Handcuffs _));
            Assert.IsTrue(theirs.CanUseHand, "Free hands work again");
            wrench.Delete();
        }

        [UnityTest]
        public IEnumerator ACuffedBody_WorksAtItsCuffs_UntilItIsMoved()
        {
            BodyRestraint restraint = Body.GetComponent<BodyRestraint>();
            EmptyHands(Body);
            Assert.IsTrue(restraint.ServerCuff());
            yield return Hold(0.3f);
            Assert.IsTrue(BodyRestraint.IsLocalPlayerCuffed, "The HUD's alert reads the local body");

            Assert.IsTrue(restraint.ServerStartStruggle());
            yield return Hold(2f);
            Assert.IsTrue(restraint.IsStruggling, "Hands that can't be used don't stop it");
            Assert.IsFalse(restraint.ServerStartStruggle(), "One go at a time");

            Teleport(Body, Body.transform.position + (Vector3.right * 1f));
            yield return WaitFor(() => !restraint.IsStruggling, "being moved ends it");
            Assert.IsTrue(restraint.IsCuffed, "and the cuffs stay on");

            restraint.ServerRelease();
            yield return Hold(0.3f);
            Assert.IsFalse(BodyRestraint.IsLocalPlayerCuffed);
        }

        private string Run(GameObject target, string genericName) =>
            Body.GetComponent<InteractionController>()
                .RunInteractionForTesting(target, target.transform.position, genericName, IntentType.Help);
    }
}
