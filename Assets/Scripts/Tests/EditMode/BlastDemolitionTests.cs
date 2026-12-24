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
            TileRemovalSchedule.Clear();
        }

        [Test]
        public void QueuedPieces_AreOnTheRemovalSchedule_UntilTheyComeOff()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            for (int x = 0; x <= 3; x++)
                TileMapTestUtilities.PlacePlenum(context, new Vector3(x, 0, 0));
            TileMapTestUtilities.PlaceAirtightWall(context, new Vector3(1, 0, 0));
            TileMapTestUtilities.PlaceAirtightWall(context, new Vector3(3, 0, 0));
            StructuralDamageService service = new(context.Query, context.Construction) { DefersBlastDemolition = true };
            new BlastResolutionService(context.Query, service).Resolve(Tile(context, 0), 300f, 20f);

            PlacedTileObject near = Turf(context, 1);
            PlacedTileObject far = Turf(context, 3);
            Assert.IsTrue(TileRemovalSchedule.Contains(near));
            Assert.IsTrue(TileRemovalSchedule.Contains(far));

            service.RunPendingDemolition(0L, atLeastOne: true);
            Assert.IsFalse(TileRemovalSchedule.Contains(near), "off the map, off the schedule");
            Assert.IsTrue(TileRemovalSchedule.Contains(far), "the wall left standing still waits");

            service.FlushDemolition();
            Assert.That(TileRemovalSchedule.Count, Is.Zero);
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

        [Test]
        public void StrongerFloorQueuedLater_DrainsBeforeTheWalls()
        {
            TileMapTestUtilities.MapContext context = Corridor(out StructuralDamageService service);
            TileMapTestUtilities.PlaceAirtightWall(context, new Vector3(1, 0, 0));
            TileMapTestUtilities.PlaceAirtightWall(context, new Vector3(3, 0, 0));
            new BlastResolutionService(context.Query, service).Resolve(Tile(context, 0), 300f, 20f);

            service.ApplyBlastFloorDamage(Tile(context, 2), 5000f);
            Assert.That(service.PendingDemolitions, Is.EqualTo(3));

            service.RunPendingDemolition(0L, atLeastOne: true);
            Assert.False(context.Query.TryGetOccupant(Tile(context, 2), TileLayer.Plenum, Direction.North, out _),
                "The strongest hit goes first, though it was queued last");
            Assert.IsNotNull(Turf(context, 1));
            Assert.IsNotNull(Turf(context, 3));
        }

        [Test]
        public void DemolishAround_ClearsOnlyTheQueuedPiecesNearATile()
        {
            TileMapTestUtilities.MapContext context = Corridor(out StructuralDamageService service);
            TileMapTestUtilities.PlaceAirtightWall(context, new Vector3(1, 0, 0));
            TileMapTestUtilities.PlaceAirtightWall(context, new Vector3(3, 0, 0));
            new BlastResolutionService(context.Query, service).Resolve(Tile(context, 0), 300f, 20f);

            service.DemolishAround(Tile(context, 4), 1);

            Assert.IsNull(Turf(context, 3), "The wall beside the body is gone before it flies");
            Assert.IsNotNull(Turf(context, 1), "The rest waits for the drain");
            Assert.That(service.PendingDemolitions, Is.EqualTo(1));
            service.RunPendingDemolition(0L, atLeastOne: true);
            Assert.IsNull(Turf(context, 1));
            Assert.That(service.PendingDemolitions, Is.Zero);
        }

        [Test]
        public void QueuedPlenum_IsNoStationVolumeToTheNextBlast()
        {
            TileMapTestUtilities.MapContext context = Corridor(out StructuralDamageService service);
            service.ApplyBlastFloorDamage(Tile(context, 1), 500f);
            Assert.That(service.PendingDemolitions, Is.EqualTo(1));
            var reached = new HashSet<TileCoord>();

            new BlastResolutionService(context.Query, service, applyFloorDamage: (tile, _) => reached.Add(tile))
                .Resolve(Tile(context, 0), 60f, 10f);

            Assert.That(reached, Has.Member(Tile(context, 0)));
            Assert.That(reached, Has.No.Member(Tile(context, 2)), "The blast stops at the hole, as if the plenum were gone");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DestroyedFirelock_LetsTheBlastThrough(bool deferred)
        {
            TileMapTestUtilities.MapContext context = Corridor(out StructuralDamageService service);
            service.DefersBlastDemolition = deferred;
            PlaceShutFirelock(context, 2);
            var reached = new Dictionary<TileCoord, float>();

            new BlastResolutionService(context.Query, service, applyFloorDamage: (tile, force) => reached.Add(tile, force))
                .Resolve(Tile(context, 0), 600f, 30f);

            Assert.That(reached.Keys, Has.Member(Tile(context, 4)), "What lies behind a blown firelock is in the blast");
            Assert.That(reached[Tile(context, 4)], Is.GreaterThan(100f));
            service.FlushDemolition();
            Assert.False(context.Query.TryGetOccupant(Tile(context, 2), TileLayer.Firelock, Direction.North, out _));
        }

        [Test]
        public void StandingFirelock_HoldsTheBlast()
        {
            TileMapTestUtilities.MapContext context = Corridor(out StructuralDamageService service);
            PlaceShutFirelock(context, 2);
            var reached = new HashSet<TileCoord>();

            new BlastResolutionService(context.Query, service, applyFloorDamage: (tile, _) => reached.Add(tile))
                .Resolve(Tile(context, 0), 60f, 5f);

            Assert.That(reached, Has.Member(Tile(context, 1)));
            Assert.That(reached, Has.No.Member(Tile(context, 3)));
            Assert.True(context.Query.TryGetOccupant(Tile(context, 2), TileLayer.Firelock, Direction.North, out _));
        }

        [TestCase("TestDoor", TileObjectGenericType.Door, 130f, false, TestName = "Under a door that went, the pipe goes")]
        [TestCase("TestDoor", TileObjectGenericType.Door, 90f, true, TestName = "Little gets past the door, so the pipe stands")]
        [TestCase("TestDoor", TileObjectGenericType.Door, 60f, true, TestName = "Under a door that stands, the pipe stands")]
        [TestCase("SteelWall", TileObjectGenericType.Wall, 110f, true, TestName = "Little gets past the wall, so the pipe stands")]
        [TestCase("SteelWall", TileObjectGenericType.Wall, 140f, false, TestName = "A girder left standing doesn't shield the pipe")]
        [TestCase("SteelWall", TileObjectGenericType.Wall, 160f, false, TestName = "Under a wall that went with its girder, the pipe goes")]
        public void PipeUnderDestroyedTurf(string turfName, TileObjectGenericType type, float force, bool survives)
        {
            TileMapTestUtilities.MapContext context = Corridor(out StructuralDamageService service);
            TileObjectSo turf = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, turfName);
            turf.genericType = type;
            Vector3 position = new(2, 0, 0);
            Assert.True(context.Map.PlaceTileObject(turf, position, Direction.North, true, false, false, out _));
            context.Map.PlaceTileObject(TileMapTestUtilities.CreateTileSo(TileLayer.Disposal, "TestDisposalPipe"), position,
                Direction.North, true, false, false, out _);

            Hit(service, Tile(context, 2), force);

            Assert.That(context.Query.TryGetOccupant(Tile(context, 2), TileLayer.Disposal, Direction.North, out _), Is.EqualTo(survives));
        }

        [TestCase(true, 90f, false)]
        [TestCase(true, 50f, true)]
        [TestCase(false, 90f, false)]
        public void OpenFirelock_GoesWithTheTurfOverIt(bool floored, float force, bool survives)
        {
            TileMapTestUtilities.MapContext context = Corridor(out StructuralDamageService service);
            if (floored)
                context.Map.PlaceTileObject(TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "TestFloor"), new Vector3(2, 0, 0),
                    Direction.North, true, false, false, out _);
            PlaceFirelock<OpenShutter>(context, 2);

            Hit(service, Tile(context, 2), force);

            Assert.That(context.Query.TryGetOccupant(Tile(context, 2), TileLayer.Firelock, Direction.North, out _), Is.EqualTo(survives));
        }

        /// <summary>What a blast does to one tile: its structures as the wave passes, then its floor.</summary>
        private static void Hit(StructuralDamageService service, TileCoord tile, float force)
        {
            service.TryApplyStructuralDamage(tile, force, StructuralDamageSource.Blast);
            service.ApplyBlastFloorDamage(tile, force);
            service.FlushDemolition();
        }

        private void PlaceShutFirelock(TileMapTestUtilities.MapContext context, int x) => PlaceFirelock<ShutShutter>(context, x);

        private void PlaceFirelock<TShutter>(TileMapTestUtilities.MapContext context, int x)
            where TShutter : MonoBehaviour
        {
            GameObject prefab = new("BlastFirelock");
            prefab.AddComponent<PlacedTileObject>();
            prefab.AddComponent<TShutter>();
            _objects.Add(prefab);
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.Firelock, "TestFirelock", prefab, "blast-firelock");
            so.genericType = TileObjectGenericType.Door;
            Assert.True(context.Map.PlaceTileObject(so, new Vector3(x, 0, 0), Direction.North, true, false, false, out _));
        }

        private sealed class ShutShutter : MonoBehaviour, IDynamicTileOccupant
        {
            public bool IsOpen => false;
        }

        private sealed class OpenShutter : MonoBehaviour, IDynamicTileOccupant
        {
            public bool IsOpen => true;
        }

        /// <summary>Plenum from x 0 to 4 in a row, and a deferring service over it.</summary>
        private TileMapTestUtilities.MapContext Corridor(out StructuralDamageService service)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            for (int x = 0; x <= 4; x++)
                TileMapTestUtilities.PlacePlenum(context, new Vector3(x, 0, 0));
            service = new StructuralDamageService(context.Query, context.Construction) { DefersBlastDemolition = true };
            return context;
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
