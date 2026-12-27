using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapImport;
using SS3D.Tests;
using UnityEngine;

namespace EditorTests
{
    public class TileMapIntegrationTests : EditModeTest
    {
        private static readonly Vector3 Origin = new(5, 0, 5);

        [Test]
        public void MutationObserver_OnTilePlaced_WhenConstructionPlacesTile()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(instantiated);
            TileMapTestUtilities.PlacePlenum(context, Origin);

            var observer = new TileMapTestUtilities.RecordingMutationObserver();
            context.Map.RegisterMutationObserver(observer);

            TileObjectSo turfSo = TileMapTestUtilities.CreateTileSo(TileLayer.Turf);
            Assert.IsTrue(context.Construction.TryPlaceTile(turfSo, Origin, Direction.North, replaceExisting: false).Success);

            Assert.AreEqual(1, observer.PlacedCount);
            Assert.AreEqual(new TileCoord(context.Map.MapId, 5, 5), observer.LastPlacedCoord);
        }

        /// <summary>An imported item lies up to 0.3 m off its tile's middle, which at a chunk's edge is past the chunk.</summary>
        [Test]
        public void ImportedItem_AtAChunksEdge_FindsTheFurnitureOnItsTile()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(instantiated);
            Vector3 corner = new(TileChunk.ChunkSize - 1, 0, TileChunk.ChunkSize - 1);
            TileMapTestUtilities.PlacePlenum(context, corner);
            TileObjectSo locker = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase);
            Assert.IsTrue(context.Map.PlaceTileObject(locker, corner, Direction.North, true, false, true, out GameObject _));

            CollectionAssert.AreEqual(new[] { locker }, MapImportApplier.FurnitureAt(context.Map, corner + new Vector3(0.3f, 0.15f, 0.3f)).Select(placed => placed.tileObjectSO));
            CollectionAssert.IsEmpty(MapImportApplier.FurnitureAt(context.Map, corner - new Vector3(0.7f, 0f, 0f)));
        }

        [Test]
        public void MutationObserver_OnTileCleared_WhenConstructionClearsTile()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(instantiated);
            TileMapTestUtilities.PlacePlenum(context, Origin);

            var observer = new TileMapTestUtilities.RecordingMutationObserver();
            context.Map.RegisterMutationObserver(observer);

            TileObjectSo turfSo = TileMapTestUtilities.CreateTileSo(TileLayer.Turf);
            context.Construction.TryPlaceTile(turfSo, Origin, Direction.North, replaceExisting: false);

            ClearResult clearResult = context.Construction.TryClearTile(Origin, TileLayer.Turf, Direction.North);

            Assert.IsTrue(clearResult.Success);
            Assert.AreEqual(1, observer.ClearedCount);
            Assert.AreEqual(new TileCoord(context.Map.MapId, 5, 5), observer.LastClearedCoord);
            Assert.AreEqual(TileLayer.Turf, observer.LastClearedLayer);
            Assert.IsTrue(TileMapTestUtilities.IsLayerEmpty(context.Map, TileLayer.Turf, Origin));
        }

        [Test]
        public void MutationObserver_DoesNotFire_WhenPlacementFails()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(instantiated);
            var observer = new TileMapTestUtilities.RecordingMutationObserver();
            context.Map.RegisterMutationObserver(observer);

            TileObjectSo turfSo = TileMapTestUtilities.CreateTileSo(TileLayer.Turf);
            Assert.IsFalse(context.Construction.TryPlaceTile(turfSo, Origin, Direction.North, replaceExisting: false).Success);

            Assert.AreEqual(0, observer.PlacedCount);
            Assert.AreEqual(0, observer.ClearedCount);
        }

        [Test]
        public void TryPlaceTile_SucceedsAfterPlenumPlaced()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(instantiated);
            TileMapTestUtilities.PlacePlenum(context, Origin);

            TileObjectSo turfSo = TileMapTestUtilities.CreateTileSo(TileLayer.Turf);
            PlaceResult result = context.Construction.TryPlaceTile(turfSo, Origin, Direction.North, replaceExisting: false);

            Assert.IsTrue(result.Success);
            Assert.IsFalse(TileMapTestUtilities.IsLayerEmpty(context.Map, TileLayer.Turf, Origin));
        }

        [Test]
        public void TryPlaceTile_FailsWithoutPlenum()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(instantiated);
            TileObjectSo turfSo = TileMapTestUtilities.CreateTileSo(TileLayer.Turf);

            PlaceResult result = context.Construction.TryPlaceTile(turfSo, Origin, Direction.North, replaceExisting: false);

            Assert.IsFalse(result.Success);
            Assert.IsTrue(TileMapTestUtilities.IsLayerEmpty(context.Map, TileLayer.Turf, Origin));
        }

        [Test]
        public void TryPlaceTile_FailsWhenLayerOccupied()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(instantiated);
            TileMapTestUtilities.PlacePlenum(context, Origin);

            TileObjectSo turfSo = TileMapTestUtilities.CreateTileSo(TileLayer.Turf);
            Assert.IsTrue(context.Construction.TryPlaceTile(turfSo, Origin, Direction.North, replaceExisting: false).Success);

            PlaceResult secondPlace = context.Construction.TryPlaceTile(turfSo, Origin, Direction.North, replaceExisting: false);

            Assert.IsFalse(secondPlace.Success);
        }

        [Test]
        public void TryPreviewTile_MatchesPlacementEligibility()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(instantiated);
            TileObjectSo turfSo = TileMapTestUtilities.CreateTileSo(TileLayer.Turf);

            Assert.IsFalse(context.Construction.TryPreviewTile(turfSo, Origin, Direction.North, replaceExisting: false).CanBuild);

            TileMapTestUtilities.PlacePlenum(context, Origin);

            Assert.IsTrue(context.Construction.TryPreviewTile(turfSo, Origin, Direction.North, replaceExisting: false).CanBuild);
            Assert.IsTrue(context.Construction.TryPlaceTile(turfSo, Origin, Direction.North, replaceExisting: false).Success);
        }

        [Test]
        public void TryFindFreeTile_ReturnsAdjacentEmptyTurfWithPlenum()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(instantiated);
            Vector3 centre = Origin;
            Vector3 neighbour = new(6, 0, 5);

            TileMapTestUtilities.PlacePlenum(context, centre);
            TileMapTestUtilities.PlacePlenum(context, neighbour);

            TileObjectSo turfSo = TileMapTestUtilities.CreateTileSo(TileLayer.Turf);
            Assert.IsTrue(context.Construction.TryPlaceTile(turfSo, centre, Direction.North, replaceExisting: false).Success);

            TileCoord near = context.Query.WorldToTile(centre, context.Map.MapId);
            bool found = context.Query.TryFindFreeTile(near, TileLayer.Turf, out TileCoord free);

            Assert.IsTrue(found);
            Assert.AreEqual(new TileCoord(context.Map.MapId, 6, 5), free);
        }

        [Test]
        public void TryFindFreeTile_ReturnsFalseWhenNoPlenumBackedCandidateExists()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(instantiated);
            TileMapTestUtilities.PlacePlenum(context, Origin);

            TileObjectSo turfSo = TileMapTestUtilities.CreateTileSo(TileLayer.Turf);
            Assert.IsTrue(context.Construction.TryPlaceTile(turfSo, Origin, Direction.North, replaceExisting: false).Success);

            TileCoord near = context.Query.WorldToTile(Origin, context.Map.MapId);
            bool found = context.Query.TryFindFreeTile(near, TileLayer.Turf, out TileCoord free);

            Assert.IsFalse(found);
            Assert.AreEqual(default(TileCoord), free);
        }

        [Test]
        public void Clear_DestroysChunkGameObjects()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(instantiated);
            TileMapTestUtilities.PlacePlenum(context, Origin);
            TileMapTestUtilities.PlacePlenum(context, new Vector3(40, 0, 40));
            Assert.AreEqual(2, context.Map.GetComponentsInChildren<TileChunk>(true).Length);

            context.Map.Clear();

            // Round resets clear the map every round; a chunk object left behind piles up per reset.
            Assert.AreEqual(0, context.Map.ChunkCount);
            Assert.AreEqual(0, context.Map.transform.childCount);
        }

        [Test]
        public void ClearRoutine_SpreadsTheClearOverSteps_AndEmptiesTheMap()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(instantiated);
            for (int x = 0; x < 10; x++)
            {
                for (int z = 0; z < 10; z++)
                {
                    TileMapTestUtilities.PlacePlenum(context, new Vector3(x, 0, z));
                }
            }

            TileMapTestUtilities.PlacePlenum(context, new Vector3(40, 0, 40));

            IEnumerator clear = context.Map.ClearRoutine(64);
            int steps = 0;
            while (clear.MoveNext())
            {
                steps++;
            }

            // 101 tiles at 64 a step: a round reset no longer despawns a station in one frame.
            Assert.GreaterOrEqual(steps, 1);
            Assert.AreEqual(0, context.Map.ChunkCount);
            Assert.AreEqual(0, context.Map.transform.childCount);
        }

        [Test]
        public void ClearRoutine_CountsOverAllChunks()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(instantiated);
            for (int chunk = 0; chunk < 3; chunk++)
            {
                for (int i = 0; i < 40; i++)
                {
                    TileMapTestUtilities.PlacePlenum(context, new Vector3((chunk * 32) + (i % 8), 0, i / 8));
                }
            }

            Assert.AreEqual(3, context.Map.ChunkCount);

            IEnumerator clear = context.Map.ClearRoutine(64);
            Assert.IsTrue(clear.MoveNext(), "no chunk holds 64, but together they do");
            Assert.AreEqual(2, context.Map.ChunkCount, "the first step ends inside the second chunk");
            Assert.IsFalse(clear.MoveNext(), "56 are left");
            Assert.AreEqual(0, context.Map.ChunkCount);
        }

        [Test]
        public void ClearRoutine_StopsWhenAClearTakesOver()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(instantiated);
            for (int x = 0; x < 10; x++)
            {
                for (int z = 0; z < 10; z++)
                {
                    TileMapTestUtilities.PlacePlenum(context, new Vector3(x, 0, z));
                }
            }

            TileMapTestUtilities.PlacePlenum(context, new Vector3(40, 0, 40));

            IEnumerator clear = context.Map.ClearRoutine(64);
            Assert.IsTrue(clear.MoveNext(), "the first step yields with tiles left");

            // A round start's station load clears the map itself while the reset's clear is between frames.
            context.Map.Clear();

            Assert.IsFalse(clear.MoveNext(), "the superseded clear stops without touching the map again");
            Assert.AreEqual(0, context.Map.ChunkCount);
            Assert.AreEqual(0, context.Map.transform.childCount);
        }
    }
}
