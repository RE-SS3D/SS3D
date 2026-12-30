using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Computers;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a PDA's card, pen and cell go in and come out from the hand, the world, the HUD and the menu, never through the inventory's own commands, and a door stays shut to its owner while the card is out (pda.md §2) · Not cheaper because: the moves go through owner RPCs that check a spawned body's hands and reach, and the door reads the worn card in its server proximity pass
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Access)]
    public class DeviceSlotScenarios : ScenarioFixture
    {
        private readonly List<string> _warnings = new();

        private HumanInventory Inventory => Body.GetComponent<HumanInventory>();

        private Hand Selected => Inventory.Hands.SelectedHand;

        private Hand Other => Inventory.Hands.PlayerHands.First(hand => hand != Selected);

        [TearDown]
        public void StopListening()
        {
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.ClientWarningReceived -= _warnings.Add;
            }
        }

        [UnityTest]
        public IEnumerator WornPda_TakesWhatIsUsedOnIt_AndGivesItBackFromTheMenu()
        {
            SubSystems.Get<ActionMessageSubSystem>().ClientWarningReceived += _warnings.Add;
            DeviceSlots pda = WearPda();
            yield return WaitFor(() => pda.Cell != null && pda.ItemIn(DeviceSlotKind.Pen) != null, "it comes with a pen and a cell");

            // A click with the card in the hand, as the HUD's worn slot does it.
            Item card = Give(Items.IDCard, Selected);
            yield return Hold(0.2f);
            Assert.IsTrue(HeldItemUse.TryOn(Inventory, pda.Item));
            yield return WaitFor(() => pda.ItemIn(DeviceSlotKind.Card) == card, "the card goes in");
            Assert.IsTrue(card.IsShown, "the card's top edge sticks out of the case");
            Assert.Less(card.transform.lossyScale.x, 0.9f, "it is shrunk to fit the case");

            // A second card swaps, and the first comes to the hand.
            Item second = Give(Items.IDCard, Selected);
            yield return Hold(0.2f);
            Assert.IsTrue(HeldItemUse.TryOn(Inventory, pda.Item));
            yield return WaitFor(() => pda.ItemIn(DeviceSlotKind.Card) == second && Selected.ItemInHand == card, "the cards swap");

            // Eject with the hand full: into the other hand; with both full: onto the floor.
            Pick(pda, "EjectCard");
            yield return WaitFor(() => Other.ItemInHand == second, "the card comes to the free hand");
            Pick(pda, "TakeOutPen");
            Item pen = pda.ItemIn(DeviceSlotKind.Pen);
            yield return WaitFor(() => pda.ItemIn(DeviceSlotKind.Pen) == null, "the pen comes out");
            Assert.IsNull(pen.Container, "both hands are full, so it drops");
            Assert.Less(Vector3.Distance(pen.transform.position, Body.transform.position), 2f);

            // Wrong things, and near misses, are refused with a line and stay in the hand.
            EmptyHands(Body);
            yield return null;
            foreach (string refused in new[] { Items.Crowbar, Items.PowerCell, Items.Megacell })
            {
                Item item = Give(refused, Selected);
                yield return Hold(0.2f);
                _warnings.Clear();
                Assert.IsTrue(HeldItemUse.TryOn(Inventory, pda.Item));
                yield return WaitFor(() => _warnings.Count > 0, $"{item.name} is refused with a line");
                Assert.AreSame(Selected.Container, item.Container, item.name);
                item.Delete();
                yield return null;
            }

            // A screwdriver drops the cell.
            Give(Items.ScrewdriverBlue, Selected);
            yield return Hold(0.2f);
            Item cell = pda.ItemIn(DeviceSlotKind.Cell);
            Assert.IsTrue(HeldItemUse.TryOn(Inventory, pda.Item));
            yield return WaitFor(() => pda.Cell == null && cell.Container == null, "the cell drops out");
        }

        [UnityTest]
        public IEnumerator PdaOnTheFloor_TakesACard_AndIsStillPickedUpByAnEmptyHand()
        {
            Vector3 beside = Body.transform.position + Body.transform.forward * 0.6f;
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(Items.PDA, beside);
            DeviceSlots pda = item.GetComponent<DeviceSlots>();
            yield return Hold(1f);
            InteractionController interactions = Body.GetComponent<InteractionController>();

            Item card = Give(Items.IDCard, Selected);
            yield return Hold(0.2f);
            string refusal = interactions.RunInteractionForTesting(item.gameObject, item.transform.position, nameof(InsertIntoDeviceInteraction), IntentType.Help);
            Assert.IsNull(refusal, refusal);
            yield return WaitFor(() => pda.ItemIn(DeviceSlotKind.Card) == card, "the card goes in on the floor");

            refusal = interactions.RunInteractionForTesting(item.gameObject, item.transform.position, "PickupInteraction", IntentType.Help);
            Assert.IsNull(refusal, refusal);
            yield return WaitFor(() => Selected.ItemInHand == item, "an empty hand picks the PDA up");
            Assert.AreSame(card, pda.ItemIn(DeviceSlotKind.Card));

            // In one hand, with a pen in the other: the click on its well.
            Hand holding = Selected;
            Item pen = Give(Items.PenBlue, Other);
            yield return Hold(0.2f);
            Inventory.Hands.ServerSelectHand(Other);
            yield return WaitFor(() => Selected != holding, "the other hand is selected");
            Assert.IsTrue(interactions.InteractInHand(item.gameObject, Selected.gameObject, includeSourceOnly: false));
            yield return WaitFor(() => pda.ItemIn(DeviceSlotKind.Pen) == pen, "the pen goes in");
            Assert.IsNotNull(Selected.ItemInHand, "and the pen it came with is in the hand");
        }

        [UnityTest]
        public IEnumerator DraggedCard_GoesIn_ButInventoryMovesAreRefused()
        {
            DeviceSlots pda = WearPda();
            AttachedContainer cardSlot = pda.Slot(DeviceSlotKind.Card);
            Item card = Give(Items.IDCard, Selected);
            yield return Hold(0.2f);

            Inventory.ClientTransferItem(card, Vector2Int.zero, cardSlot);
            yield return Hold(1f);
            Assert.AreSame(Selected.Container, card.Container, "a transfer into the slot is refused");

            pda.ClientDrop(card);
            yield return WaitFor(() => pda.ItemIn(DeviceSlotKind.Card) == card, "a drag onto the PDA puts it in");

            Inventory.ClientTransferItem(card, Vector2Int.zero, Selected.Container);
            Inventory.ClientPlaceItemInWorld(card, Body.transform.position + (Body.transform.forward * 0.6f), Vector3.up);
            yield return Hold(1f);
            Assert.AreSame(cardSlot, card.Container, "and no transfer or drop takes it out again");

            // On the floor out of anyone's hands, the drag's command has nothing to put a card in.
            Item far = SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(Items.PDA, Body.transform.position + Vector3.right);
            Item loose = Give(Items.IDCard, Selected);
            yield return Hold(0.5f);
            far.GetComponent<DeviceSlots>().ClientDrop(loose);
            yield return Hold(0.5f);
            Assert.AreSame(Selected.Container, loose.Container, "a drag only reaches a PDA the body carries");
            Inventory.ClientPlaceItemInWorld(loose, Body.transform.position + (Body.transform.forward * 0.6f), Vector3.up);
            yield return WaitFor(() => loose.Container == null, "the same drag to the floor does take a card out of a hand");
        }

        [UnityTest]
        public IEnumerator Door_RefusesItsOwner_WhileTheCardIsOut()
        {
            AirLockOpener door = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).SingleOrDefault();
            Assert.IsNotNull(door, "The test room has one airlock");
            yield return WaitFor(() => door.IsPowered, "the door's APC powers it");
            DeviceSlots pda = WearPda();
            Item card = Give(Items.IDCard, Selected);
            IdAccessSubSystem idAccess = SubSystems.Get<IdAccessSubSystem>();
            CrewRecord record = idAccess.CreateCrewRecord("Slots", "Assistant", Department.Civilian, AccessMask.None);
            idAccess.BindIdCard(card.GetComponent<IDCard>(), record.Id);
            yield return Hold(0.2f);
            Assert.IsTrue(HeldItemUse.TryOn(Inventory, pda.Item));
            yield return WaitFor(() => pda.ItemIn(DeviceSlotKind.Card) == card, "the card goes in");
            yield return Console.Expect("accessgrant me Security", "Granted");

            Teleport(Body, Beside(door, 1f));
            yield return WaitFor(() => door.IsOpen, "the door opens to the card in the worn PDA", 4f);
            Teleport(Body, Beside(door, 3f));
            yield return WaitFor(() => !door.IsOpen, "the door closes behind them", 8f);

            // Out of the PDA and out of reach: the owner has no card on them.
            Give(Items.Crowbar, Selected);
            Give(Items.Crowbar, Other);
            yield return Hold(0.2f);
            Pick(pda, "EjectCard");
            yield return WaitFor(() => card.Container == null, "the card drops");
            Assert.AreEqual(1f, card.transform.lossyScale.x, 0.01f, "at its own size again");
            Teleport(Body, Beside(door, 1f));
            yield return Hold(1.5f);
            Assert.IsFalse(door.IsOpen, "the door refuses its owner while the card is out");
        }

        [UnityTest]
        public IEnumerator OldMapPda_WithTwoCards_KeepsOne_AndReportsTheOther()
        {
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(Items.PDA, Body.transform.position + Vector3.right);
            yield return Hold(0.3f);
            string json = "{\"items\":[" + string.Join(",", new[] { 0, 1 }.Select(x =>
                $"{{\"id\":\"{Items.IDCard}\",\"itemName\":\"IDCard\",\"position\":{{\"x\":{x},\"y\":0}},\"count\":1,\"setup\":[]}}")) + "]}";
            List<string> skipped = new();

            ObjectSetup.Restore(item.gameObject, new[] { new SavedSetupEntry("container", json) }, "PDA", skipped.Add);
            yield return Hold(0.3f);

            Assert.AreEqual(1, item.GetComponent<DeviceSlots>().Slot(DeviceSlotKind.Card).ItemCount);
            Assert.AreEqual(1, skipped.Count, string.Join("; ", skipped));
        }

        /// <summary>The body wears an empty PDA in its ID slot.</summary>
        private DeviceSlots WearPda()
        {
            EmptyHands(Body);
            Assert.IsTrue(Inventory.TryGetTypeContainer(ContainerType.Identification, 0, out AttachedContainer slot));
            slot.Purge();
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.PDA, slot);
            Assert.IsNotNull(item);
            return item.GetComponent<DeviceSlots>();
        }

        private static Item Give(string id, Hand hand)
        {
            hand.ItemInHand?.Delete();
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(id, hand.Container);
            Assert.IsNotNull(item, id);
            return item;
        }

        /// <summary>Runs one of the PDA's menu entries from the selected hand, as a pick in its right-click menu does.</summary>
        private void Pick(DeviceSlots pda, string name)
        {
            InteractionEvent context = new(Selected, null, Selected.transform.position, Vector3.up);
            InteractionEntry entry = InteractionDiscovery.InHandEntries(context, pda.gameObject, null, false)
                .Find(candidate => candidate.Interaction.Id.Name == name);
            Assert.IsNotNull(entry.Interaction, name + " is in the menu");
            Assert.IsInstanceOf<IMenuOnlyInteraction>(entry.Interaction, "and never the click");
            MethodInfo run = typeof(InteractionController).GetMethod("RunInHandInteraction", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsTrue((bool)run.Invoke(Body.GetComponent<InteractionController>(), new object[] { entry, context, pda.gameObject }));
        }

        private Vector3 Beside(AirLockOpener door, float tiles)
        {
            Vector3 at = door.transform.position;
            float towardMainRoom = Mathf.Sign(ScenarioAtmos.MainRoom.center.x - at.x);
            return new Vector3(at.x + (towardMainRoom * tiles), Body.transform.position.y, at.z);
        }
    }
}
