using System.Collections.Generic;
using System.IO;
using System.Linq;
using EditorTests;
using NUnit.Framework;
using SS3D.Data.Persistence;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>Tabletop machines stand on tables, and on the floor when the table goes (<see cref="FurnitureStacking"/>).</summary>
    public sealed class FurnitureStackingTests
    {
        private const float TableTop = 0.74f;
        private static readonly Vector3 Cell = new(20, 0, 20);

        private readonly List<GameObject> _instantiated = new();
        private TileMapTestUtilities.MapContext _context;
        private TileObjectSo _table;
        private TileObjectSo _machine;
        private TileObjectSo _locker;

        [SetUp]
        public void SetUp()
        {
            _context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(_context, Cell);
            _table = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, "Table");
            _table.surfaceHeight = TableTop;
            _machine = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureTop, "Microwave");
            _machine.tabletop = true;
            _machine.blocksWalkers = true;
            _machine.structuralDamageEnabled = true;
            _locker = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, "Locker");
            _locker.blocksWalkers = true;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _instantiated.Where(go => go != null))
                Object.DestroyImmediate(go);
            _instantiated.Clear();
        }

        [Test]
        public void Machine_StandsOnTheTable_WhicheverIsPlacedFirst([Values] bool tableFirst)
        {
            Place(tableFirst ? _table : _machine);
            Place(tableFirst ? _machine : _table);

            Assert.AreEqual(TableTop, On(TileLayer.FurnitureTop).transform.position.y, 0.001f);
            Assert.IsNotNull(On(TileLayer.FurnitureBase), "and the table stays");
        }

        [Test]
        public void Machine_DropsToTheFloor_WhenItsTableGoes()
        {
            Place(_table);
            Place(_machine);

            Assert.IsTrue(_context.Construction.TryClearTile(Cell, TileLayer.FurnitureBase, Direction.North).Success);

            Assert.IsNotNull(On(TileLayer.FurnitureTop), "the machine stays");
            Assert.AreEqual(0f, On(TileLayer.FurnitureTop).transform.position.y, 0.001f);
        }

        // A remote client works the height out from its own map as the table spawns and despawns.
        [Test]
        public void ClientRegistration_MovesTheMachineToo()
        {
            Place(_table);
            Place(_machine);
            PlacedTileObject table = On(TileLayer.FurnitureBase);

            _context.Map.RemoveClientPlacedObject(table);
            Assert.AreEqual(0f, On(TileLayer.FurnitureTop).transform.position.y, 0.001f);

            _context.Map.AddClientPlacedObject(table);
            Assert.AreEqual(TableTop, On(TileLayer.FurnitureTop).transform.position.y, 0.001f);
        }

        // Clearing anything on a tile whose lower furniture slot was empty used to take the crate standing there with it.
        [Test]
        public void ClearingACable_LeavesWhatStandsOnTheFloor()
        {
            Place(TileMapTestUtilities.CreateTileSo(TileLayer.Wire, "Cables"));
            Place(_machine);

            Assert.IsTrue(_context.Construction.TryClearTile(Cell, TileLayer.Wire, Direction.North).Success);

            Assert.IsNotNull(On(TileLayer.FurnitureTop));
        }

        [Test]
        public void Machine_AndALocker_NeverShareATile([Values] bool lockerFirst)
        {
            TileObjectSo first = lockerFirst ? _locker : _machine;
            TileObjectSo second = lockerFirst ? _machine : _locker;
            Place(first);

            CollectionAssert.Contains(
                _context.Construction.TryPreviewTile(second, Cell, Direction.North, replaceExisting: false).Failures,
                BuildFailReason.LayerOccupied);

            // A replace swaps the other one out, as a finished machine does its frame.
            Assert.IsTrue(_context.Construction.TryPlaceTile(second, Cell, Direction.North, replaceExisting: true).Success);
            Assert.IsNotNull(On(second.layer));
            Assert.IsNull(On(first.layer));
        }

        // Owner, 2026-12-17: a machine wrenched down without a table still claims its tile.
        [Test]
        public void Machine_BoltedToTheFloor_KeepsTheTileToItself([Values] bool bolted)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FloorBoltsPrefabSetup.CarriedPaths[0]);
            TileObjectSo microwave = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureTop, prefab.name, prefab, "EditModeTest_" + prefab.name);
            microwave.tabletop = true;
            Place(microwave);
            FloorBolts bolts = On(TileLayer.FurnitureTop).GetComponent<FloorBolts>();
            Assert.IsTrue(bolts.Anchored);
            if (!bolted)
                Assert.IsTrue(bolts.ServerSetBolted(_context.Map, false));

            TileObjectSo tableFrame = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, "TableFrame");
            TileObjectSo walkable = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, "CargoPad");
            foreach (TileObjectSo other in new[] { _locker, tableFrame, walkable, _machine })
            {
                CollectionAssert.Contains(
                    _context.Construction.TryPreviewTile(other, Cell, Direction.North, replaceExisting: false).Failures,
                    BuildFailReason.LayerOccupied, other.NameString);
            }
        }

        [Test]
        public void LiftedMachine_FreesItsTile_AndIsSetDownOnATable()
        {
            Vector3 tableCell = Cell + Vector3.right;
            TileMapTestUtilities.PlacePlenum(_context, tableCell);
            Place(_machine);
            Place(_table, tableCell);
            PlacedTileObject machine = On(TileLayer.FurnitureTop);

            Assert.IsTrue(TileRelocation.TryLift(_context.Map, machine));
            Assert.IsFalse(TileRelocation.TryLift(_context.Map, machine), "it is already off the map");
            Assert.IsTrue(machine != null && machine.IsLifted, "the object itself stays");
            Assert.IsNull(On(TileLayer.FurnitureTop));
            Place(_locker);
            Assert.IsFalse(TileRelocation.TrySetDown(_context.Map, machine, new Vector2Int(20, 20), Direction.East), "its old tile is taken now");
            Assert.IsTrue(machine.IsLifted);

            Assert.IsTrue(TileRelocation.TrySetDown(_context.Map, machine, new Vector2Int(21, 20), Direction.East));

            Assert.IsFalse(machine.IsLifted);
            Assert.AreSame(machine, On(TileLayer.FurnitureTop, tableCell));
            Assert.That(Vector3.Distance(tableCell + (Vector3.up * TableTop), machine.transform.position), Is.LessThan(0.001f));
            Assert.AreEqual(Direction.East, machine.Direction);
            Assert.AreEqual(90f, machine.transform.eulerAngles.y, 0.1f);
        }

        [Test]
        public void Click_OnATablesSideOrTop_MeansThatTable([Values(0.4f, TableTop)] float height)
        {
            Assert.IsTrue(CarryRules.TryGetClickedCell(new Vector3(20f, 0f, 20f), new Vector3(20.47f, height, 20.1f), out Vector2Int cell));
            Assert.AreEqual(new Vector2Int(21, 20), cell);
            Assert.IsFalse(CarryRules.TryGetClickedCell(Vector3.zero, new Vector3(0.5f, 2f, 0f), out _), "high up a wall");
        }

        [Test]
        public void FallingMachine_GoesToTheNearestFreeTile()
        {
            Vector3 free = Cell + (Vector3.right * 2f);
            TileMapTestUtilities.PlacePlenum(_context, Cell + Vector3.right);
            TileMapTestUtilities.PlacePlenum(_context, free);
            Place(_machine);
            Place(_locker, Cell + Vector3.right);
            PlacedTileObject machine = On(TileLayer.FurnitureTop);
            Assert.IsTrue(TileRelocation.TryLift(_context.Map, machine));
            Vector3 feet = Cell + (Vector3.right * 1.2f);

            Assert.IsTrue(CarryRules.TryFindNear(_context.Map, machine, feet, Direction.North, out Vector2Int cell));
            Assert.AreEqual(new Vector2Int(22, 20), cell);
            Assert.IsFalse(CarryRules.TryFindNear(_context.Map, machine, new Vector3(200f, 0f, 200f), Direction.North, out _), "nothing to stand on");
        }

        [Test]
        public void FallingMachine_StaysThisSideOfAWall()
        {
            Vector3 beyond = Cell + (Vector3.right * 2f);
            Vector3 thisSide = Cell + (Vector3.left * 2f);
            TileMapTestUtilities.PlacePlenum(_context, beyond);
            TileMapTestUtilities.PlacePlenum(_context, thisSide);
            TileMapTestUtilities.PlaceAirtightWall(_context, Cell + Vector3.right);
            Place(_machine);
            PlacedTileObject machine = On(TileLayer.FurnitureTop);
            Assert.IsTrue(TileRelocation.TryLift(_context.Map, machine));
            Place(_locker);

            Assert.IsTrue(CarryRules.TryFindNear(_context.Map, machine, Cell + (Vector3.right * 0.45f), Direction.North, out Vector2Int cell));
            Assert.AreEqual(new Vector2Int(18, 20), cell, "the nearer free tile is behind the wall");
        }

        // Guards: the console's janicart, spawned facing a wall, stood in the room behind it (review of RE-SS3D/SS3D#2089)
        [Test]
        public void NewFurniture_StandsBesideTheBody_NeverBehindTheWallItFaces()
        {
            Vector3 right = Cell + Vector3.right;
            TileMapTestUtilities.PlacePlenum(_context, right);
            Assert.AreEqual(new Vector2Int(21, 20), Beside(), "the tile it faces");

            TileMapTestUtilities.PlaceAirtightWall(_context, right);
            TileMapTestUtilities.PlacePlenum(_context, right + Vector3.right);
            TileMapTestUtilities.PlacePlenum(_context, right + Vector3.forward);
            TileMapTestUtilities.PlaceAirtightWall(_context, Cell + Vector3.forward);
            Assert.IsNull(Beside(), "beyond the wall, or round a corner nobody could step, is no place");

            TileMapTestUtilities.PlacePlenum(_context, Cell + Vector3.left);
            Assert.AreEqual(new Vector2Int(19, 20), Beside(), "behind it, on this side");
        }

        [Test]
        public void NewFurniture_NeverStandsInADoorway([Values(TileLayer.Turf, TileLayer.Firelock)] TileLayer layer)
        {
            Vector3 right = Cell + Vector3.right;
            TileMapTestUtilities.PlacePlenum(_context, right);
            TileMapTestUtilities.PlacePlenum(_context, Cell + Vector3.left);
            TileObjectSo door = TileMapTestUtilities.CreateTileSo(layer, "TestDoor");
            door.genericType = TileObjectGenericType.Door;
            Assert.IsTrue(_context.Map.PlaceTileObject(door, right, Direction.North, true, false, true, out _));

            Assert.AreEqual(new Vector2Int(19, 20), Beside());
        }

        private Vector2Int? Beside() =>
            CarryRules.TryFindBeside(_context.Map, _locker, Cell, Vector3.right, Direction.East, out Vector2Int cell) ? cell : null;

        [Test]
        public void PutDown_RefusesADiagonalBetweenTwoWalls([Values] bool bothWalls)
        {
            Vector3 corner = Cell + new Vector3(1f, 0f, 1f);
            TileMapTestUtilities.PlacePlenum(_context, corner);
            TileMapTestUtilities.PlaceAirtightWall(_context, Cell + Vector3.right);
            if (bothWalls)
            {
                TileMapTestUtilities.PlaceAirtightWall(_context, Cell + Vector3.forward);
            }

            Place(_machine);
            PlacedTileObject machine = On(TileLayer.FurnitureTop);
            Assert.IsTrue(TileRelocation.TryLift(_context.Map, machine));

            Assert.AreEqual(!bothWalls, CarryRules.CanPutDown(_context.Map, machine, Cell, new Vector2Int(21, 21), Direction.North));
        }

        [Test]
        public void PutDown_StopsAtAGlassPane_FromEitherSide([Values] bool fromThePanesTile)
        {
            Vector3 beside = Cell + Vector3.right;
            TileMapTestUtilities.PlacePlenum(_context, beside);
            Vector3 feet = fromThePanesTile ? Cell : beside;
            Vector2Int target = fromThePanesTile ? new Vector2Int(21, 20) : new Vector2Int(20, 20);
            Place(_machine);
            PlacedTileObject machine = On(TileLayer.FurnitureTop);
            Assert.IsTrue(TileRelocation.TryLift(_context.Map, machine));
            Assert.IsTrue(CarryRules.CanPutDown(_context.Map, machine, feet, target, Direction.North), "open floor");

            TileObjectSo pane = TileMapTestUtilities.CreateTileSo(TileLayer.GlassPane, GlassPaneRules.AssetName);
            Assert.IsTrue(_context.Construction.TryPlaceTile(pane, Cell, Direction.East, replaceExisting: false).Success);

            Assert.IsFalse(CarryRules.CanPutDown(_context.Map, machine, feet, target, Direction.North));
        }

        [Test]
        public void MapEditor_OnlyPlacesAMachineOnATable()
        {
            PlacementPlan bare = MapEditorPlacementRules.Plan(_context.Map, _machine, Cell, Direction.North, true, true);
            Place(_table);
            PlacementPlan onTable = MapEditorPlacementRules.Plan(_context.Map, _machine, Cell, Direction.North, true, true);

            CollectionAssert.Contains(bare.Failures, BuildFailReason.NeedsTable);
            Assert.IsTrue(onTable.CanPlace, onTable.PrimaryMessage);
        }

        [Test]
        public void Machine_BlocksWalkersOnTheFloorOnly()
        {
            Place(_machine);
            Assert.IsTrue(BlocksWalker(), "on the floor it is in the way");
            Place(_table);
            Assert.IsFalse(BlocksWalker(), "a creature walks under a table");
        }

        [Test]
        public void Hit_LandsOnTheMachineOrTheTable_ByWhereItMeets()
        {
            _table.structuralDamageEnabled = true;
            Place(_table);
            Place(_machine);
            AddBox(On(TileLayer.FurnitureBase), new Vector3(1f, TableTop, 1f));
            AddBox(On(TileLayer.FurnitureTop), new Vector3(0.5f, 0.5f, 0.5f));
            Physics.SyncTransforms();
            TileCoord coord = _context.Query.WorldToTile(Cell, _context.Map.MapId);

            Assert.IsTrue(StructuralHitResolver.TryResolve(_context.Query, coord, Cell + new Vector3(-0.25f, 1f, 0f), Vector3.right,
                out StructuralHitTarget high));
            Assert.IsTrue(StructuralHitResolver.TryResolve(_context.Query, coord, Cell + new Vector3(-0.5f, 0.4f, 0f), Vector3.right,
                out StructuralHitTarget low));

            Assert.AreEqual(TileLayer.FurnitureTop, high.Placed.Layer);
            Assert.AreEqual(TileLayer.FurnitureBase, low.Placed.Layer);
        }

        [Test]
        public void ShippedMaps_StandEveryTabletopMachineOnATable()
        {
            Dictionary<string, TileObjectSo> assets = new();
            foreach (string guid in AssetDatabase.FindAssets("t:TileObjectSo"))
            {
                TileObjectSo so = AssetDatabase.LoadAssetAtPath<TileObjectSo>(AssetDatabase.GUIDToAssetPath(guid));
                assets[so.name] = so;
            }

            var problems = new List<string>();
            int machines = 0;
            foreach (string path in Directory.GetFiles("Builds/Game/Data/StationTemplates", "*.json")
                .Where(path => !MapManifest.IsManifest(Path.GetFileNameWithoutExtension(path))))
            {
                var envelope = JsonUtility.FromJson<PersistenceEnvelope>(File.ReadAllText(path));
                var map = JsonUtility.FromJson<SavedTileMap>(envelope.chunks.Single(chunk => chunk.contributorId == "tilemap").payloadJson);
                foreach (SavedTileChunk chunk in map.savedChunkList)
                {
                    foreach (IGrouping<Vector2Int, ISavedTileLocation> cell in chunk.savedTiles.Where(tile => tile != null).GroupBy(tile => tile.Location))
                    {
                        TileObjectSo[] here = cell.SelectMany(tile => tile.GetPlacedObjects())
                            .Select(saved => assets.GetValueOrDefault(saved.tileObjectSOName)).Where(so => so != null).ToArray();
                        foreach (TileObjectSo so in here.Where(so => so.tabletop))
                        {
                            machines++;
                            if (!here.Any(under => under.surfaceHeight > 0f))
                                problems.Add($"{Path.GetFileName(path)}: {so.name} at {chunk.originPosition + new Vector3(cell.Key.x, 0f, cell.Key.y)} has no table");
                        }
                    }
                }
            }

            Assert.Greater(machines, 0, "found tabletop machines in shipped maps");
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        private void Place(TileObjectSo so) => Place(so, Cell);

        private void Place(TileObjectSo so, Vector3 cell) =>
            Assert.IsTrue(_context.Construction.TryPlaceTile(so, cell, Direction.North, replaceExisting: false).Success, so.NameString);

        private PlacedTileObject On(TileLayer layer) => On(layer, Cell);

        private PlacedTileObject On(TileLayer layer, Vector3 cell) =>
            _context.Map.GetTileLocation(layer, cell).TryGetPlacedObject(out PlacedTileObject placed) ? placed : null;

        private bool BlocksWalker()
        {
            TileOccupancy occupancy = default;
            TileOccupancyEvaluator.Evaluate(_context.Map, _context.Map.GetTileLocations(Cell), ref occupancy);
            return occupancy.BlocksWalker;
        }

        private static void AddBox(PlacedTileObject placed, Vector3 size)
        {
            placed.gameObject.SetActive(true);
            BoxCollider box = placed.gameObject.AddComponent<BoxCollider>();
            box.size = size;
            box.center = new Vector3(0f, size.y / 2f, 0f);
        }
    }
}
