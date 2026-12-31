using SS3D.Systems.Inventory.Containers.Editor;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The recipe <c>LockerPrefabSetup</c> makes lockers draggable (M15, Documents/archive/plans/drag-and-zero-g.plan.md) and
    /// wires their door and contents, which swing and fall by themselves with no Animator.
    /// </summary>
    public sealed class LockerPrefabTests
    {
        [TestCaseSource(typeof(LockerPrefabSetup), nameof(LockerPrefabSetup.LockerPaths))]
        public void Locker_IsDraggable_AndItsNetworkObjectListsTheDrag(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);
            Assert.IsTrue(prefab.TryGetComponent(out Draggable draggable), $"{path} has Draggable on its root (Run Inventory Content Prefab Recipes)");
            // FishNet 4 lists a NetworkObject's behaviours at runtime: those on its own object always count.
            Assert.AreSame(prefab.GetComponent<NetworkObject>(), draggable.GetComponentInParent<NetworkObject>(true), "The Draggable sits on the root NetworkObject");
        }

        [TestCaseSource(typeof(LockerPrefabSetup), nameof(LockerPrefabSetup.LockerPaths))]
        public void Locker_HasItsDoorAndContents_AndNoAnimator(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);
            Mesh cabinet = prefab.transform.Find("Body").GetComponent<MeshFilter>().sharedMesh;
            Assert.IsNotNull(cabinet);
            Assert.Greater(cabinet.bounds.size.y, 1.5f, "The body mesh spans the cabinet's full height");
            Assert.IsNotNull(prefab.transform.Find("Door").GetComponent<MeshFilter>().sharedMesh);
            Assert.IsEmpty(prefab.GetComponentsInChildren<Animator>(true), "No Animator");
            Assert.IsTrue(prefab.TryGetComponent(out LockerDoor door), "The root has LockerDoor");
            using SerializedObject serialized = new(door);
            Assert.AreSame(prefab.transform.Find("Door"), serialized.FindProperty("_leaf").objectReferenceValue, "It swings the door leaf");
            Assert.IsTrue(prefab.TryGetComponent(out LockerSpill _), "The root has LockerSpill");
            Assert.AreEqual(1, prefab.GetComponents<BoxCollider>().Length, "One solid box, which LockerWalls opens at the front");
            AttachedContainer storage = prefab.GetComponentInChildren<AttachedContainer>(true);
            Assert.IsTrue(storage.TryGetComponent(out LockerContents _), "The storage shows its contents");
            Assert.IsTrue(storage.HideItems, "and hides them behind the shut door");
        }

        [Test]
        public void AClickOnAnOpenLocker_ShutsIt_ButStoresWhatIsInHand()
        {
            GameObject made = new("Locker");
            try
            {
                Locker locker = made.AddComponent<Locker>();
                LockerDoorInteraction door = new(locker);
                int view = new ViewContainerInteraction(null).Priority;
                Assert.Greater(door.Priority, view, "Shut, a click opens it");
                locker.IsOpen.SetInitialValues(true);
                Assert.IsFalse(door.OpensDoor);
                Assert.Greater(door.Priority, view, "Open, a click shuts it, and its contents list is in the menu");
                Assert.Less(door.Priority, new StoreInteraction(null).Priority, "An item in hand goes in instead");
                Assert.Less(door.Priority, new PutDownByLockerInteraction(locker, null).Priority, "or down before a full one");
            }
            finally
            {
                Object.DestroyImmediate(made);
            }
        }

        [Test]
        public void WhatAFullLockerHasNoRoomFor_IsTossedFromInFront_AndPlacedThereFromElsewhere()
        {
            Item medkit = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Items/Functional/Storage/Objects/Medkits/Medkit.prefab").GetComponent<Item>();
            GameObject made = new("Locker");
            GameObject wall = new("Wall", typeof(BoxCollider));
            try
            {
                Transform locker = made.transform;
                locker.SetPositionAndRotation(new Vector3(500f, 0f, 500f), Quaternion.Euler(0f, 90f, 0f));
                Assert.IsTrue(PutDownByLockerInteraction.IsTossClear(locker, locker.TransformPoint(0.2f, 0f, 1.1f)), "Nothing in the way from in front");
                Assert.IsFalse(PutDownByLockerInteraction.IsTossClear(locker, locker.TransformPoint(0f, 0f, -0.8f)), "Behind, the locker is");
                Assert.IsFalse(PutDownByLockerInteraction.IsTossClear(locker, locker.TransformPoint(0.8f, 0f, 0f)), "and beside it too");

                Assert.IsTrue(PutDownByLockerInteraction.TryFindSpot(locker, medkit, out Vector3 spot), "There is room before it");
                Vector3 local = locker.InverseTransformPoint(spot);
                Assert.That(local.z, Is.InRange(0.35f, 0.9f), "clear of its front");
                Assert.That(local.x, Is.InRange(-0.2f, 0.2f), "before its middle");

                wall.transform.localScale = new Vector3(0.2f, 2.5f, 1f);
                wall.transform.position = locker.TransformPoint(0f, 1.25f, 0.6f);
                Physics.SyncTransforms();
                Assert.IsFalse(PutDownByLockerInteraction.TryFindSpot(locker, medkit, out _), "None with a wall there");
            }
            finally
            {
                Object.DestroyImmediate(made);
                Object.DestroyImmediate(wall);
            }
        }
    }
}
