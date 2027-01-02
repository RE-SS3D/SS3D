using FishNet.Component.Transforming;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Selection;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Loose furniture can be dragged (<c>FurnitureDragPrefabSetup</c>): gas canisters, water and fuel tanks, office
    /// chairs, potted plants. Without a NetworkTransform only the server would see it move. The large gas tanks stay put.
    /// </summary>
    public sealed class FurnitureDragPrefabTests
    {
        private static readonly string[] Draggables = FurnitureDragPrefabSetup.Paths;

        [TestCaseSource(nameof(Draggables))]
        public void LooseFurniture_IsDraggable_AndItsMovesReachClients(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);
            Assert.AreEqual(1, prefab.GetComponents<Draggable>().Length, $"{path} has one Draggable on its root (Run Inventory Content Prefab Recipes)");
            Assert.AreEqual(1, prefab.GetComponents<NetworkTransform>().Length, $"{path} has one NetworkTransform on its root");
            Assert.IsTrue(prefab.TryGetComponent(out NetworkObject _), path);
            Assert.IsTrue(prefab.TryGetComponent(out Rigidbody body) && body.isKinematic, $"{path} has a kinematic body");
        }

        /// <summary>
        /// A dragged locker went unclickable once it was taken out through a door (owner, 2026-12-12): the pick index found
        /// tile objects only where they were placed. Draggable furniture counts as moving, so it is found where it is.
        /// </summary>
        [TestCaseSource(nameof(Draggables))]
        [TestCase("Assets/Content/WorldObjects/Furniture/Storage/Lockers/LockerSecure.prefab")]
        public void DraggableFurniture_StaysPickableWhereverItIsTaken(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);
            Selectable selectable = prefab.GetComponentInChildren<Selectable>(true);
            Assert.IsNotNull(selectable, path);
            Assert.IsTrue(Selectable.IsMovable(selectable), $"{path}: the pick index must follow it");
        }

        [TestCase("LargeTankAir")]
        [TestCase("LargeTankOxygen")]
        [TestCase("LargeTankPlasma")]
        public void LargeGasTank_StaysPut(string name)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                $"Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters/{name}.prefab");
            Assert.IsNotNull(prefab, name);
            Assert.IsFalse(prefab.TryGetComponent(out Draggable _), "/tg/ large tanks are stationary");
        }
    }
}
