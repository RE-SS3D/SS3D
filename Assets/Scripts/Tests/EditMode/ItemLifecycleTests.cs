using NUnit.Framework;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The one delete path, <see cref="ItemLifecycle.ServerDelete"/>.</summary>
    public class ItemLifecycleTests
    {
        private const string CellPath = "Assets/Content/WorldObjects/Items/Functional/Parts/PowerCells/MegacellUpgraded.prefab";

        // At quit or Play Mode exit an APC's OnStopServer sees its cell in no scene, and FishNet refuses to despawn
        // that ("is a prefab"). A prefab asset is the one object in no scene a test can hold.
        [Test]
        public void ServerDelete_LeavesAnItemInNoSceneAlone()
        {
            Item item = AssetDatabase.LoadAssetAtPath<GameObject>(CellPath).GetComponent<Item>();
            Assert.IsFalse(item.IsSceneInstance, "the asset is in no scene");

            ItemLifecycle.ServerDelete(item);

            Assert.IsFalse(item.Deleting, "nothing was deleted or despawned");
        }
    }
}
