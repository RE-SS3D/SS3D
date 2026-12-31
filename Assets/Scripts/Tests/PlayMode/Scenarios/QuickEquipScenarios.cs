using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>
    /// Equipping and unequipping fast keeps the item in the hand (RE-SS3D/SS3D#1536: boots and a backpack lay on the floor
    /// while the HUD still showed them in hand).
    /// </summary>
    [Category(TestCategories.Scenarios)]
    public class QuickEquipScenarios : ScenarioFixture
    {
        // Guards: an item deleted out of a hand keeps its holder until its despawn (ItemLifecycle.ServerDelete never lets go),
        // so a new item put in that hand in the same frame (an assembly's result replacing its parts) took the grip slot
        // the deleted one still held and hung where it was spawned instead (contributor-scale debt Phase D, found by
        // ItemPlacementCheck) · Not cheaper because: needs the hand's display rig and a real despawn
        [UnityTest]
        public IEnumerator ItemDeletedFromAHand_LeavesItsGripToTheNextOneInTheSameFrame()
        {
            EmptyHands(Body);
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Item first = items.SpawnItemInContainer(Items.Crowbar, hand.Container);
            Assert.IsNotNull(first, "the first item spawns in the hand");
            yield return Hold(0.2f);

            first.Delete();
            Item next = items.SpawnItem(Items.Wrench, Body.transform.position + Vector3.forward, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(next), "the next item goes in the same hand");
            yield return Hold(0.2f);
            Assert.IsTrue(next.transform.IsChildOf(Body.transform), "The next item hangs from the hand, not where it spawned");
        }

        // Guards: the host runs each container change once, as server, not again in the host client's per-container replay
        // (AttachedContainer.HandleStoredItemsChanged): one OnContentsChanged per change, and the backpack ends frozen in the
        // hand. Replayed out of order, the back's late remove unfroze it there · Not cheaper because: needs FishNet's real
        // SyncList write and the host client's read
        [UnityTest]
        public IEnumerator HandToBackToHandInOneTick_KeepsTheItemInTheHand()
        {
            EmptyHands(Body);
            HumanInventory inventory = Body.GetComponentInParent<HumanInventory>();
            Assert.IsTrue(inventory.TryGetTypeContainer(ContainerType.Bag, 0, out AttachedContainer back), "the body has a back slot");
            // Copy first: Delete removes from the list being enumerated, and FishNet 4's list enumerator throws on that.
            foreach (Item worn in new List<Item>(back.Items))
                worn?.Delete();
            AttachedContainer hand = Body.GetComponent<Hands>().SelectedHand.Container;

            Item backpack = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.Backpack, hand);
            Assert.IsNotNull(backpack, "the backpack spawns in the hand");
            yield return Hold(0.3f);

            int handChanges = 0;
            int backChanges = 0;
            AttachedContainer.ContainerContentsHandler countHand = (_, _, _, _) => handChanges++;
            AttachedContainer.ContainerContentsHandler countBack = (_, _, _, _) => backChanges++;
            hand.OnContentsChanged += countHand;
            back.OnContentsChanged += countBack;

            // Two clicks the server handles in one tick: on the back, and straight back into the hand.
            Assert.IsTrue(hand.TransferItemToOther(backpack, Vector2Int.zero, back), "the backpack goes on the back");
            Assert.IsTrue(back.TransferItemToOther(backpack, Vector2Int.zero, hand), "the backpack comes back to the hand");
            yield return Hold(0.5f);
            hand.OnContentsChanged -= countHand;
            back.OnContentsChanged -= countBack;

            Assert.AreEqual(2, handChanges, "The host hears the hand's remove and add once each");
            Assert.AreEqual(2, backChanges, "The host hears the back's add and remove once each");

            Assert.AreEqual(hand, backpack.Container, "The server keeps it in the hand");
            Assert.AreEqual(hand, backpack.AppliedHolder, "The host shows it in the hand");
            Assert.IsTrue(backpack.GetComponent<Rigidbody>().isKinematic, "It stays frozen in the hand");
            Assert.IsTrue(backpack.transform.IsChildOf(hand.transform.root), "It stays on the body");
            Assert.Less(Vector3.Distance(backpack.transform.position, Body.transform.position), 1.5f, "It did not fall away");
        }

        // Guards: Y puts a mask on, U puts a belt on and with it worn takes from it, and I stows in the backpack and takes the
        // last thing back out (QuickEquip, inventory-storage.md §9) · Not cheaper because: the keys go through the gameplay
        // input context to the owner's click on a live body's own slots
        [UnityTest]
        public IEnumerator QuickEquipKeys_WearStowAndTakeBack()
        {
            EmptyHands(Body);
            HumanInventory inventory = Body.GetComponentInParent<HumanInventory>();
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            AttachedContainer mask = Emptied(inventory, ContainerType.Mask);
            AttachedContainer belt = Emptied(inventory, ContainerType.Belt);
            AttachedContainer back = Emptied(inventory, ContainerType.Bag);
            Item backpack = items.SpawnItemInContainer(Items.Backpack, back);
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            // Only now: a device added while the window has no focus starts disabled.
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                Item gasMask = items.SpawnItemInContainer(Items.FacewearGasMask, hand.Container);
                yield return Hold(0.4f);
                yield return Press(keyboard, Key.Y);
                yield return WaitFor(() => mask.Items.Contains(gasMask), "Y puts the mask on");

                Item medicalBelt = items.SpawnItemInContainer(Items.MedicalBelt, hand.Container);
                yield return Hold(0.4f);
                yield return Press(keyboard, Key.U);
                yield return WaitFor(() => belt.Items.Contains(medicalBelt), "U puts the belt on");

                Item wrench = items.SpawnItemInContainer(Items.Wrench, hand.Container);
                Assert.IsTrue(ItemStorage.TryGetStorageOn(backpack, out AttachedContainer storage), "the backpack holds things");
                yield return Hold(0.4f);
                yield return Press(keyboard, Key.I);
                yield return WaitFor(() => storage.Items.Contains(wrench), "I stows the wrench in the backpack");
                yield return Hold(0.4f);
                yield return Press(keyboard, Key.I);
                yield return WaitFor(() => hand.ItemInHand == wrench, "and takes it back out with an empty hand");
            }
            finally
            {
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
                InputSystem.RemoveDevice(keyboard);
            }
        }

        private static AttachedContainer Emptied(HumanInventory inventory, ContainerType type)
        {
            Assert.IsTrue(inventory.TryGetTypeContainer(type, 0, out AttachedContainer slot), $"the body has a {type} slot");
            foreach (Item worn in new List<Item>(slot.Items))
                worn?.Delete();

            return slot;
        }

        private static IEnumerator Press(Keyboard keyboard, Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return WaitFor(() => keyboard[key].isPressed, $"{key} is pressed");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return WaitFor(() => !keyboard[key].isPressed, $"{key} is let go");
        }
    }
}
