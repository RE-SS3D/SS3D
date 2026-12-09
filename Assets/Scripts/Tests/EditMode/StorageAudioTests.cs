using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Inventory.Containers;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// <see cref="StorageAudio"/>: carried storage rustles, as /tg/'s <c>atom_storage</c> does; a locker doesn't, and
    /// neither does a supply crate, though it's an item.
    /// </summary>
    public class StorageAudioTests
    {
        [TestCase("Assets/Content/WorldObjects/Items/Clothing/Backpack.prefab", true)]
        [TestCase("Assets/Content/WorldObjects/Furniture/Storage/Lockers/Locker.prefab", false)]
        [TestCase("Assets/Content/WorldObjects/Items/Functional/Storage/Objects/Crates/SupplyCrate.prefab", false)]
        public void Storage_RustlesOnlyWhenCarried(string prefabPath, bool rustles)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            AttachedContainer storage = prefab.GetComponentsInChildren<AttachedContainer>(true).First(container => container.HasUi);
            Assert.AreEqual(rustles, StorageAudio.IsCarriedStorage(storage));
        }
    }
}
