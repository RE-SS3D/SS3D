using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>Furniture secured with a wrench (<see cref="FloorBolts"/>): /tg/'s <c>default_unfasten_wrench</c>.</summary>
    public sealed class FloorBoltsTests
    {
        private static readonly Vector3 Home = new(8, 0, 8);
        private static readonly Vector3 Away = new(19, 0, 8); // the next chunk

        private List<GameObject> _instantiated;
        private TileMapTestUtilities.MapContext _context;

        [SetUp]
        public void SetUp()
        {
            _instantiated = new List<GameObject>();
            _context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(_context, Home);
            TileMapTestUtilities.PlacePlenum(_context, Away);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _instantiated)
                Object.DestroyImmediate(go);
        }

        [Test]
        public void BoltedDown_ALockerBelongsToTheTileItStandsOn()
        {
            FloorBolts locker = Place(LockerPrefabSetup.LockerPaths[0], out PlacedTileObject placed);
            Assert.IsFalse(locker.DragLocked, "a locker starts loose");
            locker.transform.position = Away + new Vector3(0.3f, 0f, -0.2f);

            Assert.IsTrue(locker.ServerSetBolted(_context.Map, true));

            Assert.IsTrue(locker.DragLocked, "bolted, it can't be dragged");
            Assert.AreEqual(new Vector2Int(19, 8), placed.WorldOrigin);
            Assert.AreEqual(new Vector2Int(3, 8), placed.Origin);
            Assert.That(locker.transform.position.x, Is.EqualTo(Away.x).Within(0.01f), "it stands on the tile's centre");
            Assert.IsNull(At(Home), "nothing is left at home");
            Assert.AreSame(placed, At(Away));

            _context.Map.ClearTileObject(Home, TileLayer.Plenum, Direction.North);
            Assert.IsTrue(placed != null && At(Away) == placed, "losing its old floor doesn't take it");
        }

        [Test]
        public void BoltingDown_NeedsAFreeFloorTile()
        {
            FloorBolts locker = Place(LockerPrefabSetup.LockerPaths[0], out PlacedTileObject placed);
            TileObjectSo other = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, "Other");
            Assert.IsTrue(_context.Map.PlaceTileObject(other, Away, Direction.North, true, false, false, out GameObject there));
            _instantiated.Add(there);

            locker.transform.position = Away;
            Assert.IsFalse(locker.ServerSetBolted(_context.Map, true), "something stands there");
            locker.transform.position = new Vector3(10, 0, 8);
            Assert.IsFalse(locker.ServerSetBolted(_context.Map, true), "no floor");
            locker.transform.position = new Vector3(200, 0, 200);
            Assert.IsFalse(locker.ServerSetBolted(_context.Map, true), "no map");
            Assert.AreSame(placed, At(Home));

            locker.transform.position = Home + new Vector3(0.2f, 0f, 0f);
            Assert.IsTrue(locker.ServerSetBolted(_context.Map, true), "its own tile always takes it back");
        }

        [Test]
        public void LooseMachine_IsOffTheGrid()
        {
            FloorBolts generator = Place(FloorBoltsPrefabSetup.BoltedPaths[4], out PlacedTileObject placed);
            FuelPowerGenerator power = generator.GetComponent<FuelPowerGenerator>();
            Assert.AreSame(placed, power.TileObject);
            Assert.IsTrue(power.MayTurnOn);

            Assert.IsTrue(generator.ServerSetBolted(_context.Map, false));
            Assert.IsNull(power.TileObject, "loose, it is on no tile for power");
            Assert.IsFalse(power.MayTurnOn);

            Assert.IsTrue(generator.ServerSetBolted(_context.Map, true));
            Assert.AreSame(placed, power.TileObject);
        }

        [Test]
        public void SavedMap_KeepsOnlyChangedBolts()
        {
            FloorBolts vendor = Place(FloorBoltsPrefabSetup.BoltedPaths[0], out _);
            Assert.IsNull(vendor.CaptureSetup(), "the default isn't saved");
            vendor.ServerSetBolted(_context.Map, false);
            StringAssert.Contains("\"bolted\":false", vendor.CaptureSetup());
        }

        [Test]
        public void SavedMap_HasABoltedLockerOnTheTileItWasBoltedTo()
        {
            FloorBolts locker = Place(LockerPrefabSetup.LockerPaths[0], out PlacedTileObject placed);
            locker.transform.position = Away;
            Assert.IsTrue(locker.ServerSetBolted(_context.Map, true));

            SavedTileMap saved = JsonUtility.FromJson<SavedTileMap>(JsonUtility.ToJson(_context.Map.Save()));
            (SavedTileChunk chunk, SavedPlacedTileObject record) = saved.savedChunkList
                .SelectMany(chunk => chunk.savedTiles.SelectMany(tile => tile.GetPlacedObjects()).Select(record => (chunk, record)))
                .Single(entry => entry.record.tileObjectSOName == placed.tileObjectSO.NameString);

            Vector3 at = chunk.originPosition + new Vector3(record.origin.x, 0f, record.origin.y);
            Assert.AreEqual(Away, at);
            StringAssert.Contains("\"bolted\":true", record.setup.Single().json);
        }

        [Test]
        public void Prefabs_StartAsTheirRecipeSays()
        {
            foreach (string path in FloorBoltsPrefabSetup.BoltedPaths)
                AssertPrefab(path, bolted: true);
            foreach (string path in LockerPrefabSetup.LockerPaths)
                AssertPrefab(path, bolted: false);
            foreach (string path in FloorBoltsPrefabSetup.CarriedPaths)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsTrue(prefab.TryGetComponent(out FloorBolts bolts) && bolts.Anchored, $"{path} starts bolted (Run Inventory Content Prefab Recipes)");
                Assert.IsTrue(prefab.TryGetComponent(out CarriedMachine machine), $"{path} can be carried (Run Inventory Content Prefab Recipes)");
                Assert.IsTrue(machine.LeftGrip != null && machine.RightGrip != null, $"{path} has a grip for each hand");
            }
        }

        /// <summary>
        /// A click resolves interactions on the nearest <see cref="Selectable"/> above the collider hit, so one on a child part
        /// hides the wrench (and the lift) on the root. The booze dispenser's body had one, left from a dispense verb since gone.
        /// </summary>
        [Test]
        public void Prefabs_EveryPartClicksThroughToTheBolts()
        {
            List<string> hidden = new();
            foreach (string path in FloorBoltsPrefabSetup.BoltedPaths.Concat(LockerPrefabSetup.LockerPaths).Concat(FloorBoltsPrefabSetup.CarriedPaths))
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                foreach (Collider part in prefab.GetComponentsInChildren<Collider>(true))
                {
                    Selectable clicked = part.GetComponentInParent<Selectable>(true);
                    if (clicked == null || clicked.GetComponent<FloorBolts>() == null)
                        hidden.Add($"{path}: {part.name} clicks {(clicked != null ? clicked.name : "nothing")}");
                }
            }

            Assert.That(hidden, Is.Empty, "These parts don't reach the wrench");
        }

        private static void AssertPrefab(string path, bool bolted)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsTrue(prefab.TryGetComponent(out FloorBolts bolts), $"{path} has floor bolts (Run Inventory Content Prefab Recipes)");
            Assert.AreEqual(bolted, bolts.Anchored, path);
            Assert.AreEqual(bolted, prefab.GetComponent<Draggable>().IsLocked, path);
            Assert.IsTrue(prefab.GetComponent<Rigidbody>().isKinematic, path);
        }

        private FloorBolts Place(string path, out PlacedTileObject placed)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, prefab.name, prefab, "EditModeTest_" + prefab.name);
            Assert.IsTrue(_context.Map.PlaceTileObject(so, Home, Direction.North, true, false, false, out GameObject go));
            _instantiated.Add(go);
            placed = go.GetComponent<PlacedTileObject>();
            return go.GetComponent<FloorBolts>();
        }

        private PlacedTileObject At(Vector3 position) =>
            _context.Map.TryGetTileLocation(TileLayer.FurnitureBase, position, out ITileLocation location)
            && location.TryGetPlacedObject(out PlacedTileObject placed)
                ? placed
                : null;
    }
}
