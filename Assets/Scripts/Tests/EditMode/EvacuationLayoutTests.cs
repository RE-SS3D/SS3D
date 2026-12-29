using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Data.Persistence;
using SS3D.Systems.Evacuation;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Persistence;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using SS3D.Systems.Tile.SpawnPoints;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The shipped emergency shuttle, and the place each shipped station keeps for it (<c>round-end.md</c> §3).</summary>
    public sealed class EvacuationLayoutTests
    {
        private const int MostCells = 150;
        private const int Seats = 12;

        private TileGroup _shuttle;

        [OneTimeSetUp]
        public void Load()
        {
            _shuttle = TileGroupStore.Load("Evacuation");
            Assert.IsNotNull(_shuttle, "the emergency shuttle ships with the game");
        }

        [Test]
        public void TheShuttle_IsSmall_SeatsTheCrew_AndHasOneDoor()
        {
            Assert.IsTrue(_shuttle.official);
            Assert.AreEqual(TileGroupUse.Shuttle, _shuttle.use);
            Assert.LessOrEqual(_shuttle.cells.Length, MostCells);
            Assert.AreEqual(Seats, _shuttle.seats);
            Assert.AreEqual(Seats, _shuttle.tiles.Count(tile => tile.tileObjectSOName.StartsWith("ShuttleSeat")));
            Assert.AreEqual(_shuttle.dock.cell, _shuttle.cells.Single(cell => cell.kind == TileGroupCellKind.Door).cell);
        }

        [Test]
        public void TheShuttle_StandsOnPlenum_AndNamesOnlyAssetsThatExist()
        {
            HashSet<Vector2Int> plenum = _shuttle.tiles.Where(tile => tile.tileObjectSOName == "Plenum").Select(tile => tile.origin).ToHashSet();
            CollectionAssert.IsEmpty(_shuttle.cells.Where(cell => !plenum.Contains(cell.cell)).Select(cell => cell.cell));
            CollectionAssert.IsEmpty(_shuttle.tiles.Where(tile => string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(tile.id)))
                .Select(tile => tile.tileObjectSOName).Distinct());
        }

        /// <summary>Clients are sent the station's decals and paint only, so any here would never be seen.</summary>
        [Test]
        public void TheShuttle_HasNoDecalsOrPaint() =>
            CollectionAssert.IsEmpty(_shuttle.cells.Where(cell => cell.decal != 0 || cell.paint != 0).Select(cell => cell.cell));

        [Test]
        public void ItsEngines_AreAtItsStern() =>
            Assert.AreEqual(new Vector3(3f, 1f, 0.5f), EvacEngineAudio.EnginesOf(_shuttle), "where the hyperspace sounds come from");

        [Test]
        public void ItsNose_PointsAwayFromThem() => Assert.AreEqual(Direction.North, EvacEngineAudio.NoseOf(_shuttle));

        [TestCase("Firststation")]
        [TestCase("classic-ministation")]
        public void AStation_HasAConsole_AndAnAirlockWithRoomForTheHull(string station)
        {
            var envelope = JsonUtility.FromJson<PersistenceEnvelope>(File.ReadAllText($"Builds/Game/Data/StationTemplates/{station}.json"));
            string Payload(string id) => envelope.chunks.Single(chunk => chunk.contributorId == id).payloadJson;
            var map = JsonUtility.FromJson<SavedTileMap>(Payload("tilemap"));
            Dictionary<Vector2Int, List<string>> built = new();
            foreach (SavedTileChunk chunk in map.savedChunkList)
            {
                foreach (ISavedTileLocation tile in chunk.savedTiles.Where(tile => tile != null && tile.GetPlacedObjects().Count > 0))
                {
                    Vector3 world = chunk.originPosition + new Vector3(tile.Location.x, 0, tile.Location.y);
                    Vector2Int cell = new(Mathf.RoundToInt(world.x), Mathf.RoundToInt(world.z));
                    if (!built.TryGetValue(cell, out List<string> names))
                        built[cell] = names = new List<string>();
                    names.AddRange(tile.GetPlacedObjects().Select(placed => placed.tileObjectSOName));
                }
            }

            Assert.IsTrue(built.Values.Any(names => names.Contains("CommunicationsConsole")), "somebody has to be able to call the shuttle");

            SavedSpawnPointRecord marker = JsonUtility.FromJson<SavedSpawnPointChunkPayload>(Payload("spawn-points")).records
                .Single(record => record.kind == SpawnPointKind.EvacDock);
            TileEdge dock = new(TileCoord.At(marker.position, TileMapRegistry.StationId), marker.direction);
            Assert.IsTrue(built.TryGetValue(dock.Tile.Grid, out List<string> there) && there.Any(name => name.Contains("Airlock")),
                "the marker is on an airlock");

            Vector2Int chunkKey = new(Mathf.FloorToInt(dock.Tile.Grid.x / (float)TileConstants.ChunkSize), Mathf.FloorToInt(dock.Tile.Grid.y / (float)TileConstants.ChunkSize));
            Vector2Int local = dock.Tile.Grid - (chunkKey * TileConstants.ChunkSize);
            ushort room = map.savedChunkList.Single(chunk => chunk.chunkKey == chunkKey).areaIds[(local.y * TileConstants.ChunkSize) + local.x];
            SavedAreaRecord area = JsonUtility.FromJson<SavedAreaChunkPayload>(Payload("areas")).records.Single(record => record.id == room);
            Assert.IsTrue(area.defaultRequiredAccessBits == 0 && AreaAccessDefaults.FromParentTag(area.parentTag).IsNone,
                $"anyone can leave through {area.displayName}, whatever their job");

            GridFrame place = DockFit.Pose(new TileEdge(new TileCoord(TileMapRegistry.StationId, _shuttle.dock.cell), _shuttle.dock.outward), dock);
            string[] inTheWay = _shuttle.cells
                .Select(cell => TileCoord.At(place.PointToWorld(new Vector3(cell.cell.x, 0f, cell.cell.y)), TileMapRegistry.StationId).Grid)
                .Where(built.ContainsKey).Select(cell => $"{cell}: {string.Join(", ", built[cell])}").ToArray();
            CollectionAssert.IsEmpty(inTheWay);
        }
    }
}
