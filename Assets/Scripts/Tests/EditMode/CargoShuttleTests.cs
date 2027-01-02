using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Data.Persistence;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.Evacuation;
using SS3D.Systems.Persistence;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using SS3D.Systems.Tile.SpawnPoints;
using SS3D.Systems.Tile.Validation;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The cargo shuttle's timetable and shipped hull, and where it can dock on the shipped stations (cargo.md §2).</summary>
    public sealed class CargoShuttleTests
    {
        private TileGroup _hull;

        [OneTimeSetUp]
        public void Load()
        {
            _hull = TileGroupStore.Load(CargoShuttleSubSystem.Template);
            Assert.IsNotNull(_hull, "the cargo shuttle ships with the game");
        }

        // Guards: tg parity, 5.5 s of ignition and a minute in transit each way, and no second call meanwhile.
        [Test]
        public void ATrip_IsAnIgnitionAndAMinute_EachWay()
        {
            CargoShuttleClock clock = new();
            Assert.IsFalse(clock.Tick(1000f), "It waits at CentCom");
            foreach ((CargoShuttlePlace leaving, CargoShuttlePlace going, CargoShuttlePlace there) in new[]
            {
                (CargoShuttlePlace.LeavingCentCom, CargoShuttlePlace.ToStation, CargoShuttlePlace.Station),
                (CargoShuttlePlace.LeavingStation, CargoShuttlePlace.ToCentCom, CargoShuttlePlace.CentCom),
            })
            {
                Assert.IsTrue(clock.Send());
                Assert.IsFalse(clock.Send());
                Assert.AreEqual((leaving, 65.5f), (clock.Place, clock.SecondsToArrival));
                Assert.IsFalse(clock.Tick(5f));
                Assert.IsTrue(clock.Tick(0.6f));
                Assert.AreEqual((going, 60f), (clock.Place, clock.SecondsToArrival));
                Assert.IsFalse(clock.Tick(59f));
                Assert.IsTrue(clock.Tick(1f));
                Assert.AreEqual((there, 0f), (clock.Place, clock.SecondsToArrival));
            }
        }

        [Test]
        public void TheHull_HasOneDoor_ADeckToLoad_AndOnlyAssetsThatExist()
        {
            Assert.IsTrue(_hull.official);
            Assert.AreEqual(TileGroupUse.Shuttle, _hull.use);
            Assert.AreEqual(_hull.dock.cell, _hull.cells.Single(cell => cell.kind == TileGroupCellKind.Door).cell);
            Assert.AreEqual(30, _hull.cells.Count(cell => cell.kind == TileGroupCellKind.Floor), "a container to a tile");
            HashSet<Vector2Int> plenum = _hull.tiles.Where(tile => tile.tileObjectSOName == "Plenum").Select(tile => tile.origin).ToHashSet();
            CollectionAssert.IsEmpty(_hull.cells.Where(cell => !plenum.Contains(cell.cell)).Select(cell => cell.cell));
            CollectionAssert.IsEmpty(_hull.tiles.Where(tile => string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(tile.id)))
                .Select(tile => tile.tileObjectSOName).Distinct());
            CollectionAssert.IsEmpty(_hull.cells.Where(cell => cell.decal != 0 || cell.paint != 0).Select(cell => cell.cell), "clients are sent the station's only");
            Assert.AreEqual(Direction.North, EvacEngineAudio.NoseOf(_hull));
        }

        [TestCase("Firststation")]
        [TestCase("RuntimeStation")]
        [TestCase("disposaltest")]
        public void AStation_HasADockForIt_NearItsOrderingConsole(string station)
        {
            var envelope = JsonUtility.FromJson<PersistenceEnvelope>(File.ReadAllText($"Builds/Game/Data/StationTemplates/{station}.json"));
            string Payload(string id) => envelope.chunks.Single(chunk => chunk.contributorId == id).payloadJson;
            Dictionary<Vector2Int, List<string>> built = new();
            foreach (SavedTileChunk chunk in JsonUtility.FromJson<SavedTileMap>(Payload("tilemap")).savedChunkList)
            {
                foreach (ISavedTileLocation tile in chunk.savedTiles.Where(tile => tile != null && tile.GetPlacedObjects().Count > 0))
                {
                    Vector2Int cell = new(Mathf.RoundToInt(chunk.originPosition.x) + tile.Location.x, Mathf.RoundToInt(chunk.originPosition.z) + tile.Location.y);
                    if (!built.TryGetValue(cell, out List<string> names))
                        built[cell] = names = new List<string>();
                    names.AddRange(tile.GetPlacedObjects().Select(placed => placed.tileObjectSOName));
                }
            }

            SavedSpawnPointRecord[] markers = JsonUtility.FromJson<SavedSpawnPointChunkPayload>(Payload("spawn-points")).records;
            TileEdge[] Marked(SpawnPointKind kind) => markers.Where(record => record.kind == kind)
                .Select(record => new TileEdge(TileCoord.At(record.position, TileMapRegistry.StationId), record.direction)).ToArray();
            TileEdge[] evacuation = Marked(SpawnPointKind.EvacDock);
            bool Fits(TileEdge dock) => built.TryGetValue(dock.Tile.Grid, out List<string> there) && there.Any(name => name.Contains("Airlock"))
                && built.ContainsKey(dock.Tile.Grid - TileHelper.CoordinateDifferenceInFrontFacingDirection(dock.Outward))
                && DockSpace.CellsOf(_hull, dock).All(cell => !built.ContainsKey(cell) && !evacuation.Any(lane => DockSpace.IsInLane(cell, lane)));

            TileEdge[] marked = Marked(SpawnPointKind.CargoDock);
            if (marked.Length > 0)
            {
                Assert.IsTrue(Fits(marked.Single()), "the marker is on an airlock with room for the hull");
                return;
            }

            Vector2Int[] consoles = built.Where(tile => tile.Value.Contains("CargoOrderingConsole")).Select(tile => tile.Key).ToArray();
            Assert.IsNotEmpty(consoles);
            Assert.IsTrue(built.Keys.Where(cell => consoles.Any(console => Vector2Int.Distance(cell, console) < CargoDockFinder.SearchRadius))
                .Any(cell => TileHelper.CardinalDirections().Any(outward => Fits(new TileEdge(new TileCoord(TileMapRegistry.StationId, cell), outward)))),
                "an airlock near the console has room for the hull");
        }
    }
}
