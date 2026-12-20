using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.ObjectSettings;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The Settings panel's Contents section: which placed objects count as storages a mapper fills, how its paths name a
    /// storage, and what its Add box finds.
    /// </summary>
    public sealed class MapEditorObjectContentsTests
    {
        private const string WorldObjects = "Assets/Content/WorldObjects/";
        private const string CatalogPath = "Assets/Content/Systems/Tile/MapEditorCatalog.asset";

        [TestCase("Furniture/Storage/Lockers/Locker.prefab")]
        [TestCase("Items/Functional/Storage/Objects/ToolBoxes/ToolboxBlue.prefab")]
        [TestCase("Items/Clothing/Backpack.prefab")]
        [TestCase("Items/Functional/Tools/Logistics/Parcel.prefab")]
        public void AStorageAPlayerOpens_IsListed(string path)
        {
            GameObject prefab = Load(path);
            AttachedContainer storage = ObjectContents.StoragesOf(prefab).Single();

            Assert.IsTrue(ObjectContents.TryResolve(prefab, storage.SetupKey, out AttachedContainer resolved, out Item item));
            Assert.AreSame(storage, resolved);
            Assert.IsNull(item, "a storage's own path names no item");

            ObjectContentsRow row = ObjectContents.Describe(prefab).Single();
            Assert.IsTrue(row.IsStorage);
            Assert.AreEqual(storage.SetupKey, row.AddPath, "Add goes into it");
            Assert.AreEqual(storage.Size.x * storage.Size.y, row.Max);
        }

        [TestCase("Items/Functional/Storage/Objects/SurvivalBox.prefab", Description = "packs itself, so its contents aren't saved")]
        [TestCase("Structures/Doors/Airlock.prefab", Description = "its parts aren't a storage")]
        [TestCase("Furniture/Machines/Atmospherics/Canisters/CanisterAir.prefab")]
        [TestCase("Items/Functional/Tools/Engineering/Wrench.prefab")]
        public void AnythingElse_HasNoContents(string path)
        {
            GameObject prefab = Load(path);
            CollectionAssert.IsEmpty(ObjectContents.StoragesOf(prefab));
            CollectionAssert.IsEmpty(ObjectContents.Describe(prefab));
        }

        [TestCase("")]
        [TestCase("nope")]
        [TestCase("container@")]
        [TestCase("container@1")]
        [TestCase("container@a,b")]
        [TestCase("@0,0")]
        [TestCase("container@0,0", Description = "an empty slot")]
        [TestCase("container@0,0/container", Description = "below an empty slot")]
        public void APathToNothing_ResolvesToNothing(string path)
        {
            GameObject toolbox = Load("Items/Functional/Storage/Objects/ToolBoxes/ToolboxBlue.prefab");
            Assert.IsFalse(ObjectContents.TryResolve(toolbox, path, out _, out _));
        }

        [Test]
        public void ATooLongPath_IsRefused()
        {
            GameObject toolbox = Load("Items/Functional/Storage/Objects/ToolBoxes/ToolboxBlue.prefab");
            string key = ObjectContents.StoragesOf(toolbox).Single().SetupKey;
            Assert.IsFalse(ObjectContents.TryResolve(toolbox, key + new string(' ', ObjectContents.MaxPathLength), out _, out _));
        }

        [Test]
        public void AnItemPath_NamesItsSlot()
        {
            Assert.AreEqual("container@2,1", ObjectContents.ItemPath("container", new Vector2Int(2, 1)));
            Assert.AreEqual("container@0,0/container:Pocket@3,0",
                ObjectContents.ItemPath("container@0,0/container:Pocket", new Vector2Int(3, 0)));
        }

        [Test]
        public void TheAddBox_FindsItemsOnly_BestMatchFirst()
        {
            MapEditorCatalog catalog = Catalog();

            (string AssetName, string Label)[] wrenches = catalog.SearchItems("wrench", 6).ToArray();
            CollectionAssert.IsNotEmpty(wrenches);
            Assert.AreEqual("Wrench", wrenches[0].AssetName, "a name that starts with the term comes first");

            CollectionAssert.IsEmpty(catalog.SearchItems("locker", 6), "a locker is furniture, not an item to put in one");
            CollectionAssert.IsEmpty(catalog.SearchItems("  ", 6));
            Assert.LessOrEqual(catalog.SearchItems("a", 6).Count, 6);
        }

        [Test]
        public void TheAddBox_HidesWhatTheSandboxDenies()
        {
            MapEditorCatalog catalog = Catalog();
            Assert.IsTrue(catalog.SearchItems("disk", 20).Any(match => match.AssetName == "NuclearAuthenticationDisk"),
                "the disk is in the palette");

            catalog.HideSandboxDenied = true;
            Assert.IsFalse(catalog.SearchItems("disk", 20).Any(match => match.AssetName == "NuclearAuthenticationDisk"));
        }

        private static MapEditorCatalog Catalog()
        {
            MapEditorCatalog catalog = new();
            catalog.Build(new GenericObjectSo[0], AssetDatabase.LoadAssetAtPath<MapEditorCatalogSo>(CatalogPath));
            return catalog;
        }

        private static GameObject Load(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorldObjects + path);
            Assert.IsNotNull(prefab, path);
            return prefab;
        }
    }
}
