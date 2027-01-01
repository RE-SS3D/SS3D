using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile.MapEditor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// What each type of locker comes with (<see cref="LockerPresetSetup.Presets"/>): the prefabs match the table, it all
    /// fits, and which saved lockers use it.
    /// </summary>
    public sealed class LockerPresetTests
    {
        private static IEnumerable<string> Lockers => LockerPrefabSetup.LockerPaths;

        [Test]
        public void EveryPreset_IsALockers() =>
            CollectionAssert.IsSubsetOf(LockerPresetSetup.Presets.Keys, Lockers.Select(Path.GetFileNameWithoutExtension));

        [TestCaseSource(nameof(Lockers))]
        public void ALocker_PacksItsTypesPreset_AndItFits(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            AttachedContainer storage = LockerPresetSetup.StorageOf(prefab);
            ContainerStartingContents preset = ContainerStartingContents.Of(storage);
            Assert.IsNotEmpty(storage.SetupKey, "what a mapper adds to a locker saves");
            if (!LockerPresetSetup.Presets.TryGetValue(prefab.name, out string[] items))
            {
                Assert.IsNull(preset, "a type with no row comes empty");
                return;
            }

            Assert.IsNotNull(preset, "run LockerPresetSetup.SetupAll");
            CollectionAssert.AreEqual(items, preset.Items.Select(reference => reference.name));
            Assert.LessOrEqual(items.Length, storage.Size.x * storage.Size.y, "every item has a slot");
            foreach (string guid in preset.Items.Select(reference => reference.Id))
            {
                Item item = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)).GetComponent<Item>();
                Assert.IsTrue(storage.CanContainItem(item), $"{item.name} goes in");
                Assert.IsFalse(MapEditorSandboxRules.IsDeniedAsset(item.name), $"a sandbox builder may not place {item.name}");
            }
        }

        [TestCase("{\"items\":[]}", true, Description = "nothing saved is the default")]
        [TestCase("{\"items\":[{\"itemName\":\"Wrench\",\"count\":1}]}", false, Description = "filled before its type had a preset")]
        [TestCase("{\"items\":[{\"itemName\":\"Wrench\",\"count\":1}],\"preset\":1}", true)]
        [TestCase("{\"items\":[],\"preset\":2}", false)]
        public void ASavedLocker_UsesItsPreset_UnlessItWasFilledWithoutOne(string json, bool uses) =>
            Assert.AreEqual(uses, ContainerContentsSetup.UsesPreset(JsonUtility.FromJson<ContainerContentsSetup.SavedContents>(json)));
    }
}
