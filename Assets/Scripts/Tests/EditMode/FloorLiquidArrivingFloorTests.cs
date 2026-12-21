using System.Reflection;
using EditorTests;
using NUnit.Framework;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// A client that joins a round is sent the liquid on the floors before the floors themselves: the liquid must find its
    /// ground once they arrive, or it is never drawn.
    /// </summary>
    public sealed class FloorLiquidArrivingFloorTests
    {
        // Far from anything a scene left open in the editor could hold.
        private static readonly TileCoord Tile = new(0, 4310, 4310);

        private GameObject _floor;
        private TileObjectSo _kind;

        [SetUp]
        public void SetUp() => FloorLiquidMeshes.Clear();

        [TearDown]
        public void TearDown()
        {
            FloorLiquidMeshes.Clear();
            FloorLiquidMeshes.Dispose();
            Object.DestroyImmediate(_floor);
            Object.DestroyImmediate(_kind);
        }

        [Test]
        public void LiquidBeforeItsFloor_FindsTheGroundOnceTheFloorArrives()
        {
            FloorLiquidMeshes.MarkAround(Tile, 0f, 0);
            SampleAll();
            Assert.That(FloorLiquidMeshes.GroundedCells(Tile), Is.EqualTo(0), "no floor has arrived yet");

            SpawnFloor();
            FloorLiquidMeshes.FloorArrived(Tile);
            FloorLiquidMeshes.FloorArrived(Tile);
            SampleAll();

            Assert.That(FloorLiquidMeshes.GroundedCells(Tile), Is.EqualTo(FloorLiquidCells.CellCount));
        }

        [Test]
        public void AFloorWithNoLiquidNear_MakesNoMesh()
        {
            FloorLiquidMeshes.FloorArrived(Tile);

            Assert.That(FloorLiquidMeshes.Count, Is.EqualTo(0));
        }

        // Nine meshes round a wet tile, a few sampled a call.
        private static void SampleAll()
        {
            for (int i = 0; i < 4; i++)
            {
                FloorLiquidMeshes.SampleSome();
            }
        }

        private void SpawnFloor()
        {
            _kind = TileMapTestUtilities.CreateTileSo(TileLayer.Plenum, "ArrivingFloor");
            _floor = new GameObject("ArrivingFloor");
            _floor.transform.position = new Vector3(Tile.Grid.x, -0.05f, Tile.Grid.y);
            BoxCollider box = _floor.AddComponent<BoxCollider>();
            box.size = new Vector3(1f, 0.1f, 1f);
            PlacedTileObject placed = _floor.AddComponent<PlacedTileObject>();
            typeof(PlacedTileObject).GetField("_tileObjectSo", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(placed, _kind);
            Physics.SyncTransforms();
        }
    }
}
