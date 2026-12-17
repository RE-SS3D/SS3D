using System.Collections.Generic;
using System.IO;
using System.Linq;
using EditorTests;
using NUnit.Framework;
using SS3D.Data.Persistence;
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
            foreach (string path in Directory.GetFiles("Builds/Game/Data/StationTemplates", "*.json"))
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

        private void Place(TileObjectSo so) =>
            Assert.IsTrue(_context.Construction.TryPlaceTile(so, Cell, Direction.North, replaceExisting: false).Success, so.NameString);

        private PlacedTileObject On(TileLayer layer) =>
            _context.Map.GetTileLocation(layer, Cell).TryGetPlacedObject(out PlacedTileObject placed) ? placed : null;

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
