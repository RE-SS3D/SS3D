using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>
    /// Blasts take pipes, cables, wall mounts and machine wrecks off the map, unless their asset says
    /// <see cref="TileObjectSo.indestructible"/>. A weaker blast leaves them.
    /// </summary>
    public class BlastFittingTests
    {
        private readonly List<GameObject> _objects = new();
        private TileMapTestUtilities.MapContext _context;
        private TileCoord _tile;

        [SetUp]
        public void Build()
        {
            _context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(_context, Vector3.zero);
            _tile = _context.Query.WorldToTile(Vector3.zero);
        }

        [TearDown]
        public void Cleanup()
        {
            foreach (GameObject go in _objects)
                if (go != null) Object.DestroyImmediate(go);
            _objects.Clear();
            TileRemovalSchedule.Clear();
        }

        [Test]
        public void PipesAndCablesUnderAFloor_GoWithWhatGetsThroughIt(
            [Values(TileLayer.Wire, TileLayer.PipeLeft, TileLayer.PipeMiddle, TileLayer.PipeRight, TileLayer.PipeManifold)] TileLayer layer,
            [Values] bool deferred)
        {
            Place(TileLayer.Turf);
            Place(layer);
            StructuralDamageService service = Service(deferred);

            Hit(service, 80f);
            Assert.IsFalse(Stands(TileLayer.Turf));
            Assert.IsTrue(Stands(layer), "20 got through the floor");

            Hit(service, 20f);
            Assert.IsFalse(Stands(layer), "on bare plating it takes the whole blast, and the damage adds up");
            Assert.IsTrue(Stands(TileLayer.Plenum));
        }

        [TestCase(25f, true)]
        [TestCase(40f, false)]
        public void PumpOnTheFloor_TakesTheWholeBlast(float force, bool survives)
        {
            Place(TileLayer.Turf);
            Place(TileLayer.PipeSurface);
            Hit(Service(true), force);
            Assert.IsTrue(Stands(TileLayer.Turf), "the floor holds either way");
            Assert.That(Stands(TileLayer.PipeSurface), Is.EqualTo(survives));
        }

        [TestCase(15f, true)]
        [TestCase(40f, false)]
        public void WallMount_GoesWhileItsWallStands(float force, bool survives)
        {
            TileMapTestUtilities.PlaceAirtightWall(_context, Vector3.zero);
            Place(TileLayer.WallMountHigh, Direction.East);
            Hit(Service(true), force);
            Assert.IsTrue(Stands(TileLayer.Turf));
            Assert.That(Stands(TileLayer.WallMountHigh, Direction.East), Is.EqualTo(survives));
        }

        [TestCase(15f, false, true, TestName = "A dented casing stands")]
        [TestCase(30f, true, true, TestName = "A blast that only breaks it leaves the wreck")]
        [TestCase(45f, true, false, TestName = "A blast twice its strength takes the wreck")]
        public void MachineCasing(float force, bool broken, bool stands)
        {
            GameObject prefab = new("BlastCasing");
            prefab.AddComponent<PlacedTileObject>();
            prefab.AddComponent<BreakableDevice>();
            _objects.Add(prefab);
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, "TestCasing", prefab, "blast-casing");
            Assert.IsTrue(_context.Map.PlaceTileObject(so, Vector3.zero, Direction.North, true, false, false, out GameObject placed));
            BreakableDevice device = placed.GetComponent<BreakableDevice>();
            Assert.That(device.MaxIntegrity, Is.EqualTo(20f));
            bool broke = false;
            device.OnBrokenChanged += isBroken => broke = isBroken;
            StructuralDamageService service = Service(true);

            Hit(service, force);
            Assert.That(broke, Is.EqualTo(broken), "it breaks before it goes, so a canister still bursts");
            Assert.That(Stands(TileLayer.FurnitureBase), Is.EqualTo(stands));

            if (broken && stands)
            {
                Hit(service, 20f);
                Assert.IsFalse(Stands(TileLayer.FurnitureBase), "a wreck goes to the next blast that would have broken it");
            }
        }

        [TestCase(30f, true)]
        [TestCase(45f, false)]
        public void WallMountedMachine_GoesAtTwiceItsStrength(float force, bool stands)
        {
            TileMapTestUtilities.PlaceAirtightWall(_context, Vector3.zero);
            GameObject prefab = new("BlastWallMachine");
            prefab.AddComponent<PlacedTileObject>();
            prefab.AddComponent<BreakableDevice>();
            _objects.Add(prefab);
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.WallMountHigh, "TestWallMachine", prefab, "blast-wall-machine");
            Assert.IsTrue(_context.Map.PlaceTileObject(so, Vector3.zero, Direction.East, true, false, false, out _));

            Hit(Service(true), force);

            Assert.IsTrue(Stands(TileLayer.Turf), "the wall holds");
            Assert.That(Stands(TileLayer.WallMountHigh, Direction.East), Is.EqualTo(stands));
        }

        [Test]
        public void IndestructibleFittings_StayThroughABlastTheHullHolds()
        {
            TileLayer[] layers = { TileLayer.Wire, TileLayer.PipeMiddle, TileLayer.PipeSurface, TileLayer.WallMountLow };
            foreach (TileLayer layer in layers)
                Place(layer, indestructible: true);

            Hit(Service(true), 190f);

            Assert.IsTrue(Stands(TileLayer.Plenum));
            foreach (TileLayer layer in layers)
                Assert.IsTrue(Stands(layer), layer.ToString());
        }

        private StructuralDamageService Service(bool deferred) =>
            new(_context.Query, _context.Construction) { DefersBlastDemolition = deferred };

        private void Hit(StructuralDamageService service, float force)
        {
            service.TryApplyStructuralDamage(_tile, force, StructuralDamageSource.Blast);
            service.ApplyBlastFloorDamage(_tile, force);
            service.FlushDemolition();
        }

        private void Place(TileLayer layer, Direction direction = Direction.North, bool indestructible = false)
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(layer);
            so.indestructible = indestructible;
            Assert.IsTrue(_context.Map.PlaceTileObject(so, Vector3.zero, direction, true, false, false, out _));
        }

        private bool Stands(TileLayer layer, Direction direction = Direction.North) =>
            _context.Query.TryGetOccupant(_tile, layer, direction, out _);
    }
}
