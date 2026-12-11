using System.Collections.Generic;
using System.Reflection;
using FishNet.Object.Synchronizing;
using NUnit.Framework;
using SS3D.Systems;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// A move between two containers (pocket to toolbox) syncs two network objects, so a client can run the new
    /// container's add before the old container's remove. The late remove must leave the item hidden, frozen and
    /// parented where the add put it (playtest: a gas mask dragged from a pocket into a toolbox hung visible
    /// under the toolbox).
    /// </summary>
    public class ContainerMoveOrderTests
    {
        private readonly List<GameObject> _spawned = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _spawned)
            {
                Object.DestroyImmediate(go);
            }

            _spawned.Clear();
        }

        [Test]
        public void LateRemoveFromTheOldContainer_LeavesTheItemInTheNewOne()
        {
            AttachedContainer pocket = CreateContainer("Pocket", attachItems: false);
            AttachedContainer toolbox = CreateContainer("Toolbox", attachItems: true);
            Item mask = CreateItem(out MeshRenderer renderer, out BoxCollider collider);

            Sync(pocket, SyncListOperation.Add, default, new StoredItem(mask, Vector2Int.zero));
            Sync(toolbox, SyncListOperation.Add, default, new StoredItem(mask, Vector2Int.zero));
            Sync(pocket, SyncListOperation.RemoveAt, new StoredItem(mask, Vector2Int.zero), default);

            Assert.IsFalse(renderer.enabled, "Still hidden inside the toolbox");
            Assert.IsFalse(collider.enabled, "Still frozen inside the toolbox");
            Assert.AreEqual(toolbox.transform, mask.transform.parent, "Still parented to the toolbox");
            Assert.AreEqual(toolbox, mask.LocalHolder);
        }

        [Test]
        public void RemoveThenAdd_StillEndsInTheNewContainer()
        {
            AttachedContainer pocket = CreateContainer("Pocket", attachItems: false);
            AttachedContainer toolbox = CreateContainer("Toolbox", attachItems: true);
            Item mask = CreateItem(out MeshRenderer renderer, out BoxCollider collider);

            Sync(pocket, SyncListOperation.Add, default, new StoredItem(mask, Vector2Int.zero));
            Sync(pocket, SyncListOperation.RemoveAt, new StoredItem(mask, Vector2Int.zero), default);
            Sync(toolbox, SyncListOperation.Add, default, new StoredItem(mask, Vector2Int.zero));

            Assert.IsFalse(renderer.enabled);
            Assert.IsFalse(collider.enabled);
            Assert.AreEqual(toolbox.transform, mask.transform.parent);
        }

        // Guards: a quick round trip (hand → back → hand) that a client replays per container as hand remove, hand add,
        // back add, back remove ends in the hand, frozen and shown, not on the floor (RE-SS3D/SS3D#1536)
        [Test]
        public void RoundTripReplayedPerContainer_EndsInTheHand()
        {
            AttachedContainer hand = CreateContainer("Hand", attachItems: true, hideItems: false);
            AttachedContainer back = CreateContainer("Back", attachItems: true);
            Item backpack = CreateItem(out MeshRenderer renderer, out BoxCollider collider);
            Sync(hand, SyncListOperation.Add, default, new StoredItem(backpack, Vector2Int.zero));

            Sync(hand, SyncListOperation.RemoveAt, new StoredItem(backpack, Vector2Int.zero), default);
            Sync(hand, SyncListOperation.Add, default, new StoredItem(backpack, Vector2Int.zero));
            Sync(back, SyncListOperation.Add, default, new StoredItem(backpack, Vector2Int.zero));
            Sync(back, SyncListOperation.RemoveAt, new StoredItem(backpack, Vector2Int.zero), default);

            Assert.IsTrue(renderer.enabled, "Shown in the hand");
            Assert.IsFalse(collider.enabled, "Still frozen in the hand");
            Assert.AreEqual(hand.transform, backpack.transform.parent, "Parented to the hand again");
            Assert.AreEqual(hand, backpack.LocalHolder);
        }

        // Guards: the same round trip in the other replay order (the back's packet first: back add, back remove, hand
        // remove, hand add) also ends in the hand (RE-SS3D/SS3D#1536)
        [Test]
        public void RoundTripReplayedBackFirst_EndsInTheHand()
        {
            AttachedContainer hand = CreateContainer("Hand", attachItems: true, hideItems: false);
            AttachedContainer back = CreateContainer("Back", attachItems: true);
            Item backpack = CreateItem(out MeshRenderer renderer, out BoxCollider collider);
            Sync(hand, SyncListOperation.Add, default, new StoredItem(backpack, Vector2Int.zero));

            Sync(back, SyncListOperation.Add, default, new StoredItem(backpack, Vector2Int.zero));
            Sync(back, SyncListOperation.RemoveAt, new StoredItem(backpack, Vector2Int.zero), default);
            Sync(hand, SyncListOperation.RemoveAt, new StoredItem(backpack, Vector2Int.zero), default);
            Sync(hand, SyncListOperation.Add, default, new StoredItem(backpack, Vector2Int.zero));

            Assert.IsTrue(renderer.enabled, "Shown in the hand");
            Assert.IsFalse(collider.enabled, "Still frozen in the hand");
            Assert.AreEqual(hand.transform, backpack.transform.parent, "Parented to the hand again");
            Assert.AreEqual(hand, backpack.LocalHolder);
        }

        [Test]
        public void RemoveIntoTheWorld_ShowsAndReleasesTheItem()
        {
            AttachedContainer toolbox = CreateContainer("Toolbox", attachItems: true);
            Item mask = CreateItem(out MeshRenderer renderer, out BoxCollider collider);

            Sync(toolbox, SyncListOperation.Add, default, new StoredItem(mask, Vector2Int.zero));
            Sync(toolbox, SyncListOperation.RemoveAt, new StoredItem(mask, Vector2Int.zero), default);

            Assert.IsTrue(renderer.enabled);
            Assert.IsTrue(collider.enabled);
            Assert.IsNull(mask.transform.parent);
            Assert.IsNull(mask.LocalHolder);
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

            Sync(hand, SyncListOperation.Add, default, new StoredItem(mask, Vector2Int.zero));
            Assert.IsTrue(OpenStorage.IsStored(mask));
            Assert.IsTrue(OpenStorage.IsStoredInPlainView(mask), "held");
            Sync(hand, SyncListOperation.RemoveAt, new StoredItem(mask, Vector2Int.zero), default);

            Item bag = CreateItem(out _, out _);
            AttachedContainer inside = CreateContainer("Inside", attachItems: true);
            inside.transform.SetParent(bag.transform, false);
            Sync(inside, SyncListOperation.Add, default, new StoredItem(mask, Vector2Int.zero));
            Assert.IsFalse(OpenStorage.IsStoredInPlainView(mask), "in a bag on the floor");

            Sync(hand, SyncListOperation.Add, default, new StoredItem(bag, Vector2Int.zero));
            Assert.IsTrue(OpenStorage.IsStoredInPlainView(bag), "the held bag");
            Assert.IsFalse(OpenStorage.IsStoredInPlainView(mask), "in a held bag");
        }

        private static void Sync(AttachedContainer container, SyncListOperation op, StoredItem oldItem, StoredItem newItem)
        {
            MethodInfo handler = typeof(AttachedContainer).GetMethod("HandleStoredItemsChanged",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(handler, "AttachedContainer.HandleStoredItemsChanged");

            // As FishNet's client read does: the list changes first, then the callback runs.
            IList<StoredItem> stored = ((SyncList<StoredItem>)SS3D.Tests.PrivateFields.Get(container, "_storedItems")).Collection;
            if (op == SyncListOperation.Add)
            {
                stored.Add(newItem);
            }
            else if (op == SyncListOperation.RemoveAt)
            {
                stored.Remove(oldItem);
            }

            handler.Invoke(container, new object[] { op, 0, oldItem, newItem, false });
        }

        private AttachedContainer CreateContainer(string name, bool attachItems, bool hideItems = true)
        {
            GameObject go = Track(new GameObject(name));
            AttachedContainer container = go.AddComponent<AttachedContainer>();
            container.Init(new Vector2Int(4, 2), null);
            SetField(container, "_attachItems", attachItems);
            SetField(container, "_hideItems", hideItems);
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
            _spawned.Add(go);
            return go;
        }

        private static void SetField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"{target.GetType().Name}.{fieldName}");
            field.SetValue(target, value);
        }
    }
}
