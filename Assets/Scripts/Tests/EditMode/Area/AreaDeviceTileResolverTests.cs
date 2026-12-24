using NUnit.Framework;
using SS3D.Systems.Area;
using SS3D.Systems.Tile;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>Which room a connected client puts a device in, from the synced floor snapshot.</summary>
    public class AreaDeviceTileResolverTests
    {
        private const string LightFloor = "Assets/Content/Data/TileMap/Resources/Structures/Floors/Tiles/TileLight.asset";

        private static readonly Vector2Int Cell = new(5, 3);

        private GameObject _floor;

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_floor);

        // Guards: a light floor on a room's edge takes its own cell's room, whichever way it was laid, not the next room's
        [Test]
        public void LightFloor_BelongsToTheRoomOfItsOwnCell(
            [Values(Direction.North, Direction.East, Direction.South, Direction.West)] Direction facing)
        {
            ushort[] ids = new ushort[TileConstants.ChunkSize * TileConstants.ChunkSize];
            System.Array.Fill(ids, (ushort)9);
            ids[Cell.y * TileConstants.ChunkSize + Cell.x] = 7;
            AreaFloorVisualCache rooms = new();
            rooms.SetChunkAreaIds(Vector2Int.zero, ids);

            PlacedTileObject floor = PlaceLightFloor(facing);

            Assert.AreEqual(TileLayer.Turf, floor.Layer);
            Assert.IsTrue(AreaDeviceTileResolver.TryResolveAreaIdFromFloorCache(rooms, floor, out AreaId room));
            Assert.AreEqual(new AreaId(7), room);
        }

        private PlacedTileObject PlaceLightFloor(Direction facing)
        {
            TileObjectSo tile = AssetDatabase.LoadAssetAtPath<TileObjectSo>(LightFloor);
            Assert.IsNotNull(tile, LightFloor);
            _floor = new GameObject("LightFloorTest");
            PlacedTileObject placed = _floor.AddComponent<PlacedTileObject>();
            Set(placed, "_tileObjectSo", tile);
            Set(placed, "_worldOrigin", Cell);
            Set(placed, "_dir", facing);
            return placed;
        }

        private static void Set(PlacedTileObject placed, string field, object value) =>
            typeof(PlacedTileObject).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(placed, value);
    }
}
