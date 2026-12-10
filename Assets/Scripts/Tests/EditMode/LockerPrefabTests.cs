using System.Linq;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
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
        [TestCase("Assets/Content/WorldObjects/Furniture/Storage/Lockers/Locker.prefab")]
        [TestCase("Assets/Content/WorldObjects/Furniture/Storage/Lockers/LockerSecure.prefab")]
        [TestCase("Assets/Content/WorldObjects/Furniture/Storage/Lockers/SecurityLocker.prefab")]
        public void Locker_IsDraggable_AndItsNetworkObjectListsTheDrag(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);
            Assert.IsTrue(prefab.TryGetComponent(out Draggable draggable), $"{path} has Draggable on its root (Run Inventory Content Prefab Recipes)");
            // FishNet 4 lists a NetworkObject's behaviours at runtime: those on its own object always count.
            Assert.AreSame(prefab.GetComponent<NetworkObject>(), draggable.GetComponentInParent<NetworkObject>(true), "The Draggable sits on the root NetworkObject");
        }

        [TestCase("Assets/Content/WorldObjects/Furniture/Storage/Lockers/Locker.prefab")]
        [TestCase("Assets/Content/WorldObjects/Furniture/Storage/Lockers/LockerSecure.prefab")]
        [TestCase("Assets/Content/WorldObjects/Furniture/Storage/Lockers/SecurityLocker.prefab")]
        public void Locker_HasItsDoorAndContents_AndNoAnimator(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsEmpty(prefab.GetComponentsInChildren<Animator>(true), "No Animator");
            Assert.IsTrue(prefab.TryGetComponent(out LockerDoor door), "The root has LockerDoor");
            using SerializedObject serialized = new(door);
            Assert.AreSame(prefab.transform.Find("Door"), serialized.FindProperty("_leaf").objectReferenceValue, "It swings the door leaf");
            Assert.IsTrue(prefab.TryGetComponent(out LockerSpill _), "The root has LockerSpill");
            AttachedContainer storage = prefab.GetComponentInChildren<AttachedContainer>(true);
            Assert.IsTrue(storage.TryGetComponent(out LockerContents _), "The storage shows its contents");
            Assert.IsTrue(storage.HideItems, "and hides them behind the shut door");
        }
    }
}
