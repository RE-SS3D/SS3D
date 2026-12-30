using System.Collections.Generic;
using System.Reflection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Systems;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>
    /// A client presents an item from the item's own replicated holder (<see cref="Item.Holder"/>), never from a message
    /// on another object it may not have (contributor-scale debt Phase D). The containers' own list messages can arrive
    /// in any order, or not at all for a container out of the client's range, and change nothing about where the item is.
    /// </summary>
    public class ItemPlacementApplierTests
    {
        private readonly List<GameObject> _made = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _made)
            {
                if (go != null)
                {
                    Object.DestroyImmediate(go);
                }
            }

            _made.Clear();
        }

        // Playtest: a gas mask dragged from a pocket into a toolbox hung visible under the toolbox when the pocket's
        // remove arrived after the toolbox's add.
        [Test]
        public void LateRemoveFromTheOldContainer_LeavesTheItemInTheNewOne()
        {
            AttachedContainer pocket = CreateContainer("Pocket", attachItems: false);
            AttachedContainer toolbox = CreateContainer("Toolbox", attachItems: true);
            Item mask = CreateItem(out MeshRenderer renderer, out BoxCollider collider);

            Holds(mask, pocket);
            ListChanged(toolbox, SyncListOperation.Add, default, new StoredItem(mask, Vector2Int.zero));
            Holds(mask, toolbox);
            ListChanged(pocket, SyncListOperation.RemoveAt, new StoredItem(mask, Vector2Int.zero), default);

            Assert.IsTrue(renderer.forceRenderingOff, "Still hidden inside the toolbox");
            Assert.IsFalse(collider.enabled, "Still frozen inside the toolbox");
            Assert.AreEqual(toolbox.transform, mask.transform.parent, "Still parented to the toolbox");
            Assert.AreEqual(toolbox, mask.AppliedHolder);
        }

        [Test]
        public void LooseThenStored_EndsInTheNewContainer()
        {
            AttachedContainer pocket = CreateContainer("Pocket", attachItems: false);
            AttachedContainer toolbox = CreateContainer("Toolbox", attachItems: true);
            Item mask = CreateItem(out MeshRenderer renderer, out BoxCollider collider);

            Holds(mask, pocket);
            Holds(mask, null);
            Holds(mask, toolbox);

            Assert.IsTrue(renderer.forceRenderingOff);
            Assert.IsFalse(collider.enabled);
            Assert.AreEqual(toolbox.transform, mask.transform.parent);
        }

        // Guards: a quick round trip (hand → back → hand) within one tick nets to no change of the item's holder, so the
        // client's four list messages, in either order, leave it in the hand, frozen and shown (RE-SS3D/SS3D#1536).
        [TestCase(true)]
        [TestCase(false)]
        public void RoundTripWithinATick_EndsInTheHand(bool handFirst)
        {
            AttachedContainer hand = CreateContainer("Hand", attachItems: true, hideItems: false);
            AttachedContainer back = CreateContainer("Back", attachItems: true);
            Item backpack = CreateItem(out MeshRenderer renderer, out BoxCollider collider);
            Holds(backpack, hand);
            var stored = new StoredItem(backpack, Vector2Int.zero);

            if (handFirst)
            {
                ListChanged(hand, SyncListOperation.RemoveAt, stored, default);
                ListChanged(hand, SyncListOperation.Add, default, stored);
            }

            ListChanged(back, SyncListOperation.Add, default, stored);
            ListChanged(back, SyncListOperation.RemoveAt, stored, default);
            if (!handFirst)
            {
                ListChanged(hand, SyncListOperation.RemoveAt, stored, default);
                ListChanged(hand, SyncListOperation.Add, default, stored);
            }

            Holds(backpack, hand);

            Assert.IsFalse(renderer.forceRenderingOff, "Shown in the hand");
            Assert.IsFalse(collider.enabled, "Still frozen in the hand");
            Assert.AreEqual(hand.transform, backpack.transform.parent, "Parented to the hand");
            Assert.AreEqual(hand, backpack.AppliedHolder);
        }

        [Test]
        public void RemoveIntoTheWorld_ShowsAndReleasesTheItem()
        {
            AttachedContainer toolbox = CreateContainer("Toolbox", attachItems: true);
            Item mask = CreateItem(out MeshRenderer renderer, out BoxCollider collider);

            Holds(mask, toolbox);
            Holds(mask, null);

            Assert.IsFalse(renderer.forceRenderingOff);
            Assert.IsTrue(collider.enabled);
            Assert.IsNull(mask.transform.parent);
            Assert.IsNull(mask.AppliedHolder);
            Assert.IsTrue(mask.IsShown);
        }

        // Guards: a crowbar deleted in the hand left the body holding a weapon, so its next punch played the overhead chop.
        [Test]
        public void AnItemDeletedInAHand_IsReportedAsGone()
        {
            AttachedContainer hand = CreateContainer("Hand", attachItems: true, hideItems: false);
            Item crowbar = CreateItem(out _, out _);
            Holds(crowbar, hand);
            List<Item> gone = new();
            hand.OnItemDetached += (_, item) => gone.Add(item);

            ItemPlacementApplier.Forget(crowbar);
            ItemPlacementApplier.Forget(crowbar);

            Assert.AreEqual(new List<Item> { crowbar }, gone);
        }

        // Guards: an item in someone's hand, whose colliders are off, can be pointed at by name, and one inside a bag
        // can't, even when the bag itself is in a hand (the server names only what is in plain view).
        [Test]
        public void AStoredItem_IsInPlainView_InAHand_AndNotInABag()
        {
            AttachedContainer hand = CreateContainer("Hand", attachItems: true, hideItems: false);
            Item mask = CreateItem(out _, out _);
            Assert.IsFalse(OpenStorage.IsStored(mask), "loose");
            Assert.IsFalse(OpenStorage.IsStoredInPlainView(mask), "loose: its colliders are on");

            Holds(mask, hand);
            Assert.IsTrue(OpenStorage.IsStored(mask));
            Assert.IsTrue(OpenStorage.IsStoredInPlainView(mask), "held");
            Holds(mask, null);

            Item bag = CreateItem(out _, out _);
            AttachedContainer inside = CreateContainer("Inside", attachItems: true);
            inside.transform.SetParent(bag.transform, false);
            Holds(mask, inside);
            Assert.IsFalse(OpenStorage.IsStoredInPlainView(mask), "in a bag on the floor");

            Holds(bag, hand);
            Assert.IsTrue(OpenStorage.IsStoredInPlainView(bag), "the held bag");
            Assert.IsFalse(OpenStorage.IsStoredInPlainView(mask), "in a held bag");
        }

        // The SMES megacells at the world origin: a client out of the machine's range spawns the cell but never the
        // machine. The cell must stay hidden, frozen and unclickable where it is, and take its place once the machine
        // spawns on the client.
        [Test]
        public void ItemFirst_ContainerNotSpawnedHere_StaysHiddenUntilItStarts()
        {
            AttachedContainer cellBank = CreateContainer("CellBank", attachItems: true);
            Spawn(cellBank, 42);
            Item cell = CreateItem(out MeshRenderer renderer, out BoxCollider collider);

            HoldsPending(cell, 42, cellBank.ComponentIndex);
            Assert.IsTrue(renderer.forceRenderingOff, "hidden while its container isn't here");
            Assert.IsFalse(collider.enabled, "not clickable");
            Assert.IsNull(cell.transform.parent);
            Assert.IsNull(cell.Container);
            Assert.IsTrue(cell.IsInContainer(), "stored all the same");

            ItemPlacementApplier.ContainerStarted(cellBank);
            Assert.AreEqual(cellBank, cell.Container);
            Assert.AreEqual(cellBank, cell.AppliedHolder);
            Assert.AreEqual(cellBank.transform, cell.transform.parent);
            Assert.IsTrue(renderer.forceRenderingOff, "still hidden inside it");
        }

        [Test]
        public void ContainerFirst_ItemTakesItsPlaceAtOnce()
        {
            AttachedContainer cellBank = CreateContainer("CellBank", attachItems: true);
            Spawn(cellBank, 42);
            ItemPlacementApplier.ContainerStarted(cellBank);
            Item cell = CreateItem(out MeshRenderer renderer, out _);

            Holds(cell, cellBank);

            Assert.AreEqual(cellBank.transform, cell.transform.parent);
            Assert.IsTrue(renderer.forceRenderingOff);
        }

        // A late join reads a batch: the item's holder is read before its container spawns, so it names it by id, and the
        // container starts before the item does. The item must still find it, though no container start comes after.
        [Test]
        public void ContainerStartedBeforeAPendingItem_ItemStillTakesItsPlace()
        {
            AttachedContainer cellBank = CreateContainer("CellBank", attachItems: true);
            Spawn(cellBank, 42);
            ItemPlacementApplier.ContainerStarted(cellBank);
            Item cell = CreateItem(out MeshRenderer renderer, out BoxCollider collider);

            HoldsPending(cell, 42, cellBank.ComponentIndex);

            Assert.AreEqual(cellBank, cell.Container);
            Assert.AreEqual(cellBank.transform, cell.transform.parent);
            Assert.IsTrue(renderer.forceRenderingOff, "hidden inside it");
            Assert.IsFalse(collider.enabled);
        }

        // A client destroys an out-of-range locker; items parented under it went with it while the server still counted
        // the client as their observer. They stay, let go where they are, and go back in when the locker returns.
        [Test]
        public void ContainerLeavesTheClient_ItsItemsStayAndReturnWithIt()
        {
            AttachedContainer locker = CreateContainer("Locker", attachItems: true);
            Spawn(locker, 7);
            Item mask = CreateItem(out MeshRenderer renderer, out BoxCollider collider);
            Holds(mask, locker);

            ItemPlacementApplier.ContainerLost(locker);
            Assert.IsNull(mask.transform.parent, "let go before the locker is destroyed");
            Object.DestroyImmediate(locker.gameObject);
            Assert.IsTrue(mask != null, "survives the locker");
            Assert.IsTrue(renderer.forceRenderingOff, "still hidden");
            Assert.IsFalse(collider.enabled, "still frozen");
            Assert.IsNull(mask.Container);

            AttachedContainer back = CreateContainer("Locker", attachItems: true);
            Spawn(back, 7);
            ItemPlacementApplier.ContainerStarted(back);
            Assert.AreEqual(back.transform, mask.transform.parent);
            Assert.AreEqual(back, mask.Container);
            Assert.IsTrue(renderer.forceRenderingOff);
        }

        // An item stored in a bag that is itself in a container out of range stays hidden; the bag is global, so the
        // item's own holder resolves, and only the bag's visibility hides it.
        [Test]
        public void AnItemInABag_FollowsTheBagsVisibility()
        {
            AttachedContainer locker = CreateContainer("Locker", attachItems: true);
            Item bag = CreateItem(out _, out _);
            AttachedContainer inside = CreateContainer("Inside", attachItems: true, hideItems: false);
            inside.transform.SetParent(bag.transform, false);
            Item mask = CreateItem(out MeshRenderer renderer, out _);
            Holds(mask, inside);
            Assert.IsFalse(renderer.forceRenderingOff, "an open rack shows it");

            Holds(bag, locker);
            Assert.IsTrue(renderer.forceRenderingOff, "hidden with the bag");

            Holds(bag, null);
            Assert.IsFalse(renderer.forceRenderingOff, "shown with the bag");
        }

        // A holder set before its container spawned (map load, a setup restore) is written with the id the container has
        // when it is sent, and two holders on one container are equal by reference.
        [Test]
        public void Holder_NamesItsContainerBySendTime_AndComparesByReference()
        {
            AttachedContainer cellBank = CreateContainer("CellBank", attachItems: true);
            ItemHolder beforeSpawn = ItemHolder.In(cellBank);
            Assert.AreEqual(beforeSpawn, ItemHolder.In(cellBank));
            Assert.AreNotEqual(beforeSpawn, ItemHolder.None);
            Assert.AreNotEqual(beforeSpawn, ItemHolder.Pending(42, cellBank.ComponentIndex));
            Assert.AreEqual(ItemHolder.Pending(42, 3), ItemHolder.Pending(42, 3));
            Assert.AreNotEqual(ItemHolder.Pending(42, 3), ItemHolder.Pending(43, 3));

            Spawn(cellBank, 42);
            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteItemHolder(beforeSpawn);
            PooledReader reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);
            ItemHolder read = reader.ReadItemHolder();

            Assert.AreEqual(ItemHolder.Pending(42, cellBank.ComponentIndex), read, "no network here, so it stays pending by its ids");
            Assert.IsTrue(read.Names(cellBank));
            Assert.AreEqual(ItemHolder.Transit, RoundTrip(ItemHolder.Transit));
            Assert.AreEqual(ItemHolder.None, RoundTrip(ItemHolder.None));
        }

        // Guards: a late joiner learns that an item is in a disposal pipe only from its holder (the visibility RPC is gone),
        // so Transit alone must leave it hidden and frozen.
        [Test]
        public void TransitOnAFreshPeer_IsHiddenAndFrozen()
        {
            Item item = CreateItem(out MeshRenderer renderer, out BoxCollider collider);

            SS3D.Tests.PrivateFields.Set(item, "_holder", ItemHolder.Transit);
            ItemPlacementApplier.Apply(item);

            Assert.IsTrue(renderer.forceRenderingOff, "Hidden in the pipe");
            Assert.IsFalse(collider.enabled, "Frozen in the pipe");
        }

        // Guards: a wall-mounted charge put into a bag is no longer held in the world (ca91e01dc).
        [Test]
        public void StoringAHeldItem_LetsGoOfEveryHoldAndAnchored()
        {
            AttachedContainer bag = CreateContainer("Bag", attachItems: true);
            Item charge = CreateItem(out _, out _);
            object physics = SS3D.Tests.PrivateFields.Get(charge, "_physics");
            physics.GetType().GetMethod("SetHold").Invoke(physics, new object[] { ItemHolds.WallMount, true });
            SS3D.Tests.PrivateFields.Set(charge, "_anchored", true);
            Assert.AreEqual(ItemHolds.WallMount, charge.Holds);
            Assert.IsTrue(charge.Anchored);

            Assert.IsTrue(bag.AddItem(charge), "The bag takes it");

            Assert.AreEqual(ItemHolds.None, charge.Holds, "Storing lets go of every hold");
            Assert.IsFalse(charge.Anchored, "and it no longer reads as fixed");
        }

        // Guards: a shuttle's cargo list and an item's holder arrive in either order, and the holder wins: a rifle picked up
        // off a deck used to be pulled out of the hand by the late deck message.
        [TestCase(true)]
        [TestCase(false)]
        public void AHeldItem_StaysInTheHand_WhateverItsDeck(bool attachItems)
        {
            Transform deck = Track(new GameObject("Deck")).transform;
            AttachedContainer hand = CreateContainer("Hand", attachItems, hideItems: false);
            Item rifle = CreateItem(out _, out _);
            ItemPlacementApplier.SetDeck(rifle, deck);
            Assert.AreEqual(deck, rifle.transform.parent, "loose aboard");

            Holds(rifle, hand);
            Transform held = rifle.transform.parent;
            Assert.AreEqual(attachItems ? hand.transform : null, held, "off the deck, in the hand");

            ItemPlacementApplier.SetDeck(rifle, null);
            Assert.AreEqual(held, rifle.transform.parent, "the deck's late remove");
            ItemPlacementApplier.SetDeck(rifle, deck);
            Assert.AreEqual(held, rifle.transform.parent, "the deck's early add");

            Holds(rifle, null);
            Assert.AreEqual(deck, rifle.transform.parent, "let go aboard");
        }

        // Guards: an item the map keeps goes back under it when it leaves the deck; one spawned aboard has nowhere else to go.
        [Test]
        public void LeavingADeck_GoesHome()
        {
            Transform map = Track(new GameObject("Map")).transform;
            Transform deck = Track(new GameObject("Deck")).transform;
            Transform ownMap = new GameObject("OwnMap").transform;
            ownMap.SetParent(deck, false);
            Item kept = CreateItem(out _, out _);
            Item aboard = CreateItem(out _, out _);
            kept.transform.SetParent(map, true);
            aboard.transform.SetParent(ownMap, true);

            ItemPlacementApplier.SetDeck(kept, deck);
            ItemPlacementApplier.SetDeck(aboard, deck);
            Assert.AreEqual(deck, kept.transform.parent);
            Assert.AreEqual(deck, aboard.transform.parent);

            ItemPlacementApplier.SetDeck(kept, null);
            ItemPlacementApplier.SetDeck(aboard, null);
            Assert.AreEqual(map, kept.transform.parent);
            Assert.IsNull(aboard.transform.parent);
        }

        private static ItemHolder RoundTrip(ItemHolder holder)
        {
            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteItemHolder(holder);
            return ReaderPool.Retrieve(writer.GetArraySegment(), null).ReadItemHolder();
        }

        /// <summary>As a client's read of the item's holder does: the value changes, then the applier runs.</summary>
        private static void Holds(Item item, AttachedContainer container)
        {
            SS3D.Tests.PrivateFields.Set(item, "_holder", ItemHolder.In(container));
            ItemPlacementApplier.Apply(item);
        }

        private static void HoldsPending(Item item, int objectId, byte componentIndex)
        {
            SS3D.Tests.PrivateFields.Set(item, "_holder", ItemHolder.Pending(objectId, componentIndex));
            ItemPlacementApplier.Apply(item);
        }

        /// <summary>A container's own list message, which presents nothing.</summary>
        private static void ListChanged(AttachedContainer container, SyncListOperation op, StoredItem oldItem, StoredItem newItem)
        {
            MethodInfo handler = typeof(AttachedContainer).GetMethod("HandleStoredItemsChanged", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(handler, "AttachedContainer.HandleStoredItemsChanged");
            handler.Invoke(container, new object[] { op, 0, oldItem, newItem, false });
        }

        /// <summary>As if the container's object were spawned on this peer with <paramref name="objectId"/>.</summary>
        private static void Spawn(AttachedContainer container, int objectId)
        {
            NetworkObject networkObject = container.GetComponent<NetworkObject>();
            Assert.IsNotNull(networkObject, "an AttachedContainer brings its NetworkObject");
            SS3D.Tests.PrivateFields.Set(networkObject, "<ObjectId>k__BackingField", objectId);
            SS3D.Tests.PrivateFields.Set(networkObject, "<IsDeinitializing>k__BackingField", false);
            SS3D.Tests.PrivateFields.Set(container, "_networkObjectCache", networkObject);
            SS3D.Tests.PrivateFields.Set(container, "_componentIndexCache", (byte)0);
        }

        private AttachedContainer CreateContainer(string name, bool attachItems, bool hideItems = true)
        {
            GameObject go = Track(new GameObject(name));
            AttachedContainer container = go.AddComponent<AttachedContainer>();
            container.Init(new Vector2Int(4, 2), null);
            SS3D.Tests.PrivateFields.Set(container, "_attachItems", attachItems);
            SS3D.Tests.PrivateFields.Set(container, "_hideItems", hideItems);
            return container;
        }

        private Item CreateItem(out MeshRenderer renderer, out BoxCollider collider)
        {
            GameObject go = Track(new GameObject("GasMask"));
            renderer = go.AddComponent<MeshRenderer>();
            collider = go.AddComponent<BoxCollider>();
            Item item = go.AddComponent<Item>();
            item.Init("GasMask", 1f, new List<Trait>());
            return item;
        }

        private GameObject Track(GameObject go)
        {
            _made.Add(go);
            return go;
        }
    }
}
