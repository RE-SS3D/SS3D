using System.Collections;
using System.Linq;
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

            // A client can name any item on its body as the source, so the pair itself has to be in the hand.
            AttachedContainer pocket = Body.GetComponentsInChildren<AttachedContainer>()
                .First(container => container.Type == ContainerType.Pocket);
            pocket.Dump(); // Some jobs start with both pockets full.
            hand.Container.RemoveItem(cuffs);
            Assert.IsTrue(pocket.AddItem(cuffs));
            InteractionEvent stowed = new(cuffs, dummy.GetComponent<BodyDraggable>(), dummy.transform.position, Vector3.up);
            Assert.IsFalse(new CuffInteraction().CanInteract(stowed), "A pair in a pocket cuffs nobody");
            pocket.RemoveItem(cuffs);
            Assert.IsTrue(hand.Container.AddItem(cuffs));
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

            InteractionController interactions = Body.GetComponent<InteractionController>();
            string[] offered = InteractionDiscovery.GetViableInteractionsFromTarget(hand, dummy.gameObject, dummy.transform.position, IntentType.Help, out InteractionEvent looking)
                .Select(entry => entry.Interaction.GetType().Name + entry.Interaction.GetName(looking)).ToArray();
            CollectionAssert.AllItemsAreUnique(offered, "The menu lists each verb once");
            CollectionAssert.DoesNotContain(offered, nameof(StruggleInteraction) + "Struggle free", "Only the prisoner struggles");
            Assert.IsNull(Run(dummy.gameObject, nameof(UncuffInteraction)), "The menu offers to take them off");
            yield return Hold(0.6f);
            interactions.CancelActiveDelayedInteraction();
            yield return Hold(0.3f);
            Teleport(dummy, Body.transform.position + (Vector3.back * 0.6f));
            yield return Hold(0.3f);
            Assert.IsNull(Run(dummy.gameObject, nameof(UncuffInteraction)), "and again, after the prisoner was moved");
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

            Assert.IsTrue(restraint.RequestStruggle());
            Assert.IsFalse(restraint.RequestStruggle(), "A second press waits for the server's answer to the first");
            yield return WaitFor(() => restraint.IsStruggling, "the resist key starts it");
            Body.GetComponent<InteractionController>().CancelActiveDelayedInteraction();
            yield return WaitFor(() => !restraint.IsStruggling, "the Cancel key stops it");

            Assert.IsTrue(restraint.RequestStruggle());
            yield return Hold(2f);
            Assert.IsTrue(restraint.IsStruggling, "Hands that can't be used don't stop it");
            Assert.IsFalse(restraint.RequestStruggle(), "One go at a time");
            Assert.IsNotNull(Run(Body.gameObject, nameof(StruggleInteraction)), "from the menu too");

            Teleport(Body, Body.transform.position + (Vector3.right * 1f));
            yield return WaitFor(() => !restraint.IsStruggling, "being moved ends it");
            Assert.IsTrue(restraint.IsCuffed, "and the cuffs stay on");

            restraint.ServerRelease();
            yield return Hold(0.3f);
            Assert.IsFalse(BodyRestraint.IsLocalPlayerCuffed);
        }

        [UnityTest]
        public IEnumerator SomeoneOnTheFloor_CantCrawlOutOfTheCuffs()
        {
            Vector3 beside = Body.transform.position + (Vector3.back * 0.9f);
            Body.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(beside, Quaternion.identity);
            yield return Hold(0.5f);
            BodyRestraint restraint = dummy.GetComponent<BodyRestraint>();
            EmptyHands(Body);
            SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(ItemIds.Handcuffs, Body.GetComponent<Hands>().SelectedHand.Container);
            yield return Hold(0.2f);

            // Down for part of it, so the step sees them fall, lie and get up again.
            Assert.IsNull(Run(dummy.gameObject, nameof(CuffInteraction)));
            yield return Hold(0.3f);
            dummy.GetComponent<Ragdoll>().ServerKnockdown(1.5f);
            yield return WaitFor(() => restraint.IsOffItsFeet, "they go down", 2f);
            Teleport(dummy, dummy.transform.position + (Vector3.right * 0.3f));
            yield return WaitFor(() => restraint.IsCuffed, "the cuffs go on all the same", CuffInteraction.Seconds + 2f);
        }

        [UnityTest]
        public IEnumerator SomeoneTakenOutOfReach_IsNeitherCuffedNorFreed()
        {
            Vector3 beside = Body.transform.position + (Vector3.back * 0.9f);
            Vector3 away = Body.transform.position + (Vector3.back * 2.9f);
            Body.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(beside, Quaternion.identity);
            yield return Hold(0.5f);
            BodyRestraint restraint = dummy.GetComponent<BodyRestraint>();
            Ragdoll ragdoll = dummy.GetComponent<Ragdoll>();
            EmptyHands(Body);
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Item cuffs = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(ItemIds.Handcuffs, hand.Container);
            yield return Hold(0.2f);

            // Off their feet, so that they moved doesn't end the step: only that they are out of reach does.
            Assert.IsNull(Run(dummy.gameObject, nameof(CuffInteraction)));
            yield return Hold(0.3f);
            ragdoll.ServerKnockdown(CuffInteraction.Seconds + 2f);
            yield return WaitFor(() => restraint.IsOffItsFeet, "they go down", 2f);
            yield return HoldOutOfReach(dummy, away, hand);
            yield return Hold(CuffInteraction.Seconds + 0.5f);
            Assert.IsFalse(restraint.IsCuffed, "Nobody is cuffed from across the room");
            Assert.AreEqual(cuffs, hand.ItemInHand, "and the pair stays in the hand");

            yield return WaitFor(() => !restraint.IsOffItsFeet, "they get up", 10f);
            Teleport(dummy, beside);
            EmptyHands(Body);
            Assert.IsTrue(restraint.ServerCuff());
            yield return Hold(0.5f);
            Assert.IsNull(Run(dummy.gameObject, nameof(UncuffInteraction)));
            yield return Hold(0.3f);
            ragdoll.ServerKnockdown(UncuffInteraction.Seconds + 2f);
            yield return WaitFor(() => restraint.IsOffItsFeet, "they go down again", 2f);
            yield return HoldOutOfReach(dummy, away, hand);
            yield return Hold(UncuffInteraction.Seconds + 0.5f);
            Assert.IsTrue(restraint.IsCuffed, "nor freed from there");
        }

        /// <summary>Keeps someone downed at <paramref name="position"/> past the step's next check: now and then the ragdoll slides back.</summary>
        private static IEnumerator HoldOutOfReach(Entity body, Vector3 position, Hand hand)
        {
            for (float until = Time.time + 0.75f; Time.time < until;)
            {
                if (hand.CanInteract(body.gameObject))
                    MoveDowned(body, position);

                Assert.IsFalse(hand.CanInteract(body.gameObject), "They lie out of reach");
                yield return null;
            }
        }

        /// <summary>Moves a ragdoll whole: with only the root moved, its limbs' physics pulls the body back to where it fell.</summary>
        private static void MoveDowned(Entity body, Vector3 position)
        {
            Vector3 offset = position - body.transform.position;
            Rigidbody[] limbs = body.GetComponentsInChildren<Rigidbody>();
            Vector3[] places = System.Array.ConvertAll(limbs, limb => limb.position + offset);
            Teleport(body, position);
            for (int i = 0; i < limbs.Length; i++)
            {
                limbs[i].position = places[i];
                limbs[i].transform.position = places[i];
            }

            Physics.SyncTransforms();
        }

        private string Run(GameObject target, string genericName) =>
            Body.GetComponent<InteractionController>()
                .RunInteractionForTesting(target, target.transform.position, genericName, IntentType.Help);
    }
}
