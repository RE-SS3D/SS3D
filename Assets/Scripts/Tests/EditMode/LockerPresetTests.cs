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
    /// What each type of locker comes with (<see cref="LockerPresetSetup.Presets"/>): every /tg/ item is known to be in the
    /// game or missing, the prefabs match the tables, it all fits, and which saved lockers use it.
    /// </summary>
    public sealed class LockerPresetTests
    {
        private static IEnumerable<string> Lockers => LockerPrefabSetup.LockerPaths;

        [Test]
        public void EveryLocker_SaysWhatTgPutsInIt() =>
            CollectionAssert.AreEquivalent(Lockers.Select(Path.GetFileNameWithoutExtension), TgClosets.ByLocker.Keys);

        [Test]
        public void EveryTgItem_IsInTheGameOrMissing()
        {
            IEnumerable<string> ids = TgClosets.ByLocker.Values.SelectMany(closet => closet.Items)
                .Concat(TgClosets.Bags.Values.SelectMany(items => items)).Select(item => item.Id).Distinct();
            CollectionAssert.AreEquivalent(ids, TgItems.InGame.Keys, "TgItems has one row for each id in TgClosets");
            CollectionAssert.IsSubsetOf(TgClosets.Bags.Keys, TgItems.InGame.Keys);
            string[] unknown = TgItems.InGame.Values.Where(name => name != TgItems.Missing && LockerPresetSetup.FindReference(name) == null).ToArray();
            Assert.IsEmpty(unknown, "every name is an item's asset reference");
        }

        [Test]
        public void APreset_LeavesOutWhatIsMissingOrUnlikely_AndOpensABagItLacks()
        {
            Assert.AreEqual(TgItems.Missing, TgItems.InGame["storage/bag/garment/hos"]);
            CollectionAssert.Contains(LockerPresetSetup.Presets["LockerHOS"], "JumpsuitHeadOfSecurity", "from the garment bag");
            CollectionAssert.Contains(LockerPresetSetup.Presets["SecurityLocker"], "StunBaton", "from the full belt");
            CollectionAssert.DoesNotContain(LockerPresetSetup.Presets["LockerTools"], "Toolbelt", "a one in five roll");
            CollectionAssert.DoesNotContain(LockerPresetSetup.Presets.Keys, "LockerArmory", "waits for the owner");
            CollectionAssert.DoesNotContain(LockerPresetSetup.Presets.Keys, "LockerSyndicate", "empty in /tg/ too");
        }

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
            CollectionAssert.AreEqual(items.Take(LockerPresetSetup.SlotsOf(prefab)), preset.Items.Select(reference => reference.name));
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
