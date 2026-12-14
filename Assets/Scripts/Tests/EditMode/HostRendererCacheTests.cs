using System.Collections.Generic;
using FishNet.Object;
using NUnit.Framework;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// FishNet's host hides a non-observed object by switching off the renderers it cached under it. The cache must
    /// hold only the object's own renderers: a child NetworkObject (an item stored in a locker) has its own
    /// visibility, and once it leaves the locker the locker's range change must not switch it off.
    /// </summary>
    public class HostRendererCacheTests
    {
        private readonly List<GameObject> _made = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _made)
            {
                Object.DestroyImmediate(go);
            }

            _made.Clear();
        }

        [Test]
        public void HidingAnObject_HidesItsOwnRenderers()
        {
            NetworkObject locker = Spawned("Locker", out MeshRenderer lockerRenderer);
            MeshRenderer door = Track(new GameObject("Door")).AddComponent<MeshRenderer>();
            door.transform.SetParent(locker.transform, false);

            locker.UpdateRenderers(updateVisibility: false);
            locker.SetRenderersVisible(false, force: true);

            Assert.IsFalse(lockerRenderer.enabled);
            Assert.IsFalse(door.enabled, "a plain child renderer belongs to the object");
        }

        [Test]
        public void HidingAnObject_LeavesAChildNetworkObjectsRenderersAlone()
        {
            NetworkObject locker = Spawned("Locker", out _);
            NetworkObject item = Spawned("Item", out MeshRenderer itemRenderer);
            item.transform.SetParent(locker.transform, false);

            locker.UpdateRenderers(updateVisibility: false);
            locker.SetRenderersVisible(false, force: true);

            Assert.IsTrue(itemRenderer.enabled, "the stored item has its own visibility");
        }

        // Guards: an item that sat in a locker when the locker's cache was built and was then taken out isn't
        // switched off when the locker leaves the host's range.
        [Test]
        public void AnItemTakenOutOfALocker_StaysShownWhenTheLockerIsHidden()
        {
            NetworkObject locker = Spawned("Locker", out _);
            NetworkObject item = Spawned("Item", out MeshRenderer itemRenderer);
            item.transform.SetParent(locker.transform, false);
            locker.UpdateRenderers(updateVisibility: false);

            item.transform.SetParent(null, true);
            locker.SetRenderersVisible(false, force: true);

            Assert.IsTrue(itemRenderer.enabled);
        }

        private NetworkObject Spawned(string name, out MeshRenderer renderer)
        {
            GameObject go = Track(new GameObject(name));
            renderer = go.AddComponent<MeshRenderer>();
            return go.AddComponent<NetworkObject>();
        }

        private GameObject Track(GameObject go)
        {
            _made.Add(go);
            return go;
        }
    }
}
