using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>
    /// <see cref="StructuralDamageService.DefersBlastDemolition"/>: a blast decides everything at once, and the pieces
    /// it destroyed come off the map later, strongest first, with the same end result.
    /// </summary>
    public class BlastDemolitionTests
    {
        private readonly List<GameObject> _objects = new();

        [TearDown]
        public void Cleanup()
        {
            foreach (GameObject go in _objects)
                if (go != null) Object.DestroyImmediate(go);
            _objects.Clear();
        }

        [Test]
        public void DestroyedWalls_StandUntilDrained_AndComeOffStrongestFirst()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            for (int x = 0; x <= 3; x++)
                TileMapTestUtilities.PlacePlenum(context, new Vector3(x, 0, 0));
            TileMapTestUtilities.PlaceAirtightWall(context, new Vector3(1, 0, 0));
            TileMapTestUtilities.PlaceAirtightWall(context, new Vector3(3, 0, 0));
            StructuralDamageService service = new(context.Query, context.Construction) { DefersBlastDemolition = true };
            BlastResolutionService blast = new(context.Query, service);

            blast.Resolve(Tile(context, 0), 300f, 20f);

            Assert.That(service.PendingDemolitions, Is.EqualTo(2), "Both walls are destroyed: the wreck of the first is open");
            Assert.That(Turf(context, 1).IntegrityStage, Is.EqualTo(StructuralIntegrityStage.Destroyed));
            Assert.That(Turf(context, 3).IntegrityStage, Is.EqualTo(StructuralIntegrityStage.Destroyed));

            service.RunPendingDemolition(0L, atLeastOne: true);
            Assert.IsNull(Turf(context, 1), "The wall nearer the charge goes first");
            Assert.IsNotNull(Turf(context, 3));

            service.FlushDemolition();
            Assert.IsNull(Turf(context, 3));
            Assert.That(service.PendingDemolitions, Is.Zero);
        }

        [Test]
        public void Deferred_EndsWhereImmediateDoes()
        {
            TileMapTestUtilities.MapContext now = BuildRoom();
            TileMapTestUtilities.MapContext later = BuildRoom();
            StructuralDamageService immediate = new(now.Query, now.Construction);
            StructuralDamageService deferred = new(later.Query, later.Construction) { DefersBlastDemolition = true };

            new BlastResolutionService(now.Query, immediate, applyFloorDamage: immediate.ApplyBlastFloorDamage)
                .Resolve(now.Query.WorldToTile(Vector3.zero), 260f, 30f);
            new BlastResolutionService(later.Query, deferred, applyFloorDamage: deferred.ApplyBlastFloorDamage)
                .Resolve(later.Query.WorldToTile(Vector3.zero), 260f, 30f);
            Assert.That(deferred.PendingDemolitions, Is.GreaterThan(0));
            deferred.FlushDemolition();

            for (int x = -4; x <= 5; x++)
            {
                for (int z = -4; z <= 4; z++)
                {
                    Vector3 position = new(x, 0, z);
                    foreach (TileLayer layer in new[] { TileLayer.Turf, TileLayer.Plenum })
                    {
                        string where = $"{layer} at {position}";
                        bool hadNow = now.Query.TryGetOccupant(now.Query.WorldToTile(position), layer, Direction.North, out ITileOccupant a);
                        bool hadLater = later.Query.TryGetOccupant(later.Query.WorldToTile(position), layer, Direction.North, out ITileOccupant b);
                        Assert.That(hadLater, Is.EqualTo(hadNow), where);
                        if (hadNow)
                            Assert.That(((PlacedTileObject)b).IntegrityRemaining, Is.EqualTo(((PlacedTileObject)a).IntegrityRemaining).Within(0.01f), where);
                    }
                }
            }
        }

        [Test]
        public void BlownFloor_StaysUntilDrained_ThenTakesWhatStoodOnIt()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Vector3.zero);
            context.Map.PlaceTileObject(TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "TestFloor"), Vector3.zero, Direction.North,
                true, false, false, out _);
            context.Map.PlaceTileObject(TileMapTestUtilities.CreateTileSo(TileLayer.Wire), Vector3.zero, Direction.North,
                true, false, false, out _);
            StructuralDamageService service = new(context.Query, context.Construction) { DefersBlastDemolition = true };
            TileCoord tile = context.Query.WorldToTile(Vector3.zero);

            service.ApplyBlastFloorDamage(tile, 200f);
            service.ApplyBlastFloorDamage(tile, 200f);

            Assert.That(service.PendingDemolitions, Is.EqualTo(2), "A second blast over a queued floor queues nothing more");
            Assert.True(context.Query.TryGetOccupancy(tile, out TileOccupancy occupancy) && occupancy.HasPlenum, "The hull holds until it is drained");

            service.FlushDemolition();
            foreach (TileLayer layer in new[] { TileLayer.Turf, TileLayer.Plenum, TileLayer.Wire })
                Assert.False(context.Query.TryGetOccupant(tile, layer, Direction.North, out _), layer.ToString());
        }

        [Test]
        public void QueuedWall_TakesNoFurtherHits()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            for (int x = 0; x <= 1; x++)
                TileMapTestUtilities.PlacePlenum(context, new Vector3(x, 0, 0));
            TileMapTestUtilities.PlaceAirtightWall(context, new Vector3(1, 0, 0));
            StructuralDamageService service = new(context.Query, context.Construction) { DefersBlastDemolition = true };
            BlastResolutionService blast = new(context.Query, service);

            blast.Resolve(Tile(context, 0), 200f, 20f);
            blast.Resolve(Tile(context, 0), 200f, 20f);

            Assert.That(service.PendingDemolitions, Is.EqualTo(1));
            Assert.That(service.TakeBlastDestroyedCount(), Is.EqualTo(1), "The wreck is counted once");
            service.FlushDemolition();
            Assert.IsNull(Turf(context, 1));
        }

        /// <summary>A plated room with walls round it, a door and a wall inside: enough to cascade and to hold.</summary>
        private TileMapTestUtilities.MapContext BuildRoom()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            for (int x = -4; x <= 5; x++)
            {
                for (int z = -4; z <= 4; z++)
                {
                    Vector3 position = new(x, 0, z);
                    TileMapTestUtilities.PlacePlenum(context, position);
                    if (Mathf.Abs(z) == 4 || x == -4 || x == 5)
                        TileMapTestUtilities.PlaceAirtightWall(context, position);
                    else
                        context.Map.PlaceTileObject(TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "TestFloor"), position,
                            Direction.North, true, false, false, out _);
                }
            }

            foreach (Vector3 position in new[] { new Vector3(2, 0, 0), new Vector3(2, 0, 1), new Vector3(-2, 0, -1) })
            {
                context.Map.ClearTileObject(position, TileLayer.Turf, Direction.North);
                TileMapTestUtilities.PlaceAirtightWall(context, position);
            }

            return context;
        }

        private static TileCoord Tile(TileMapTestUtilities.MapContext context, int x) =>
            context.Query.WorldToTile(new Vector3(x, 0, 0));

        private static PlacedTileObject Turf(TileMapTestUtilities.MapContext context, int x) =>
            context.Query.TryGetOccupant(Tile(context, x), TileLayer.Turf, Direction.North, out ITileOccupant turf)
                ? (PlacedTileObject)turf
                : null;
    }
}
