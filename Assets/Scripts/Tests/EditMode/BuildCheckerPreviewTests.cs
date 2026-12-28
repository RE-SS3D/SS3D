using EditorTests;
using NUnit.Framework;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    public sealed class BuildCheckerPreviewTests
    {
        private readonly List<GameObject> _instantiated = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = _instantiated.Count - 1; i >= 0; i--)
            {
                if (_instantiated[i] != null)
                    Object.DestroyImmediate(_instantiated[i]);
            }

            _instantiated.Clear();
        }

        // A sits west of B. A mount's direction is the side it sticks out of, into the next cell.
        private static readonly Vector3 CellA = new(20, 0, 20);
        private static readonly Vector3 CellB = new(21, 0, 20);

        [Test]
        public void Preview_WallFacingNeighbourMount_FailsWithNeighbourMountBlocks()
        {
            TileMapTestUtilities.MapContext context = WallBesideMountedWall(Direction.West);

            PreviewResult preview = context.Construction.TryPreviewTile(
                CreateWall("WallIntoMount"), CellA, Direction.North, replaceExisting: false);

            Assert.IsFalse(preview.CanBuild);
            CollectionAssert.Contains(preview.Failures, BuildFailReason.NeighbourWallMountBlocksWall);
        }

        [Test]
        public void Preview_WallBesideMountFacingAway_Succeeds()
        {
            TileMapTestUtilities.MapContext context = WallBesideMountedWall(Direction.East);

            PreviewResult preview = context.Construction.TryPreviewTile(
                CreateWall("WallBesideMount"), CellA, Direction.North, replaceExisting: false);

            Assert.IsTrue(preview.CanBuild, string.Join(", ", preview.Failures));
        }

        [Test]
        public void Preview_ReplaceWallInMountedRow_Succeeds()
        {
            // A wall row where B carries a mount facing away from A: swapping A's wall must not be refused.
            TileMapTestUtilities.MapContext context = WallBesideMountedWall(Direction.North);
            TileMapTestUtilities.PlaceAirtightWall(context, CellA);

            PreviewResult preview = context.Construction.TryPreviewTile(
                CreateWall("ReinforcedRowWall"), CellA, Direction.North, replaceExisting: true);

            Assert.IsTrue(preview.CanBuild, string.Join(", ", preview.Failures));
        }

        [Test]
        public void Preview_MountFacingNeighbourWall_FailsWithBlockedByNeighbourWall()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(context, CellA);
            TileMapTestUtilities.PlacePlenum(context, CellB);
            TileMapTestUtilities.PlaceAirtightWall(context, CellA);
            TileMapTestUtilities.PlaceAirtightWall(context, CellB);

            TileObjectSo mount = TileMapTestUtilities.CreateTileSo(TileLayer.WallMountHigh, "MountIntoWall");

            PreviewResult intoWall = context.Construction.TryPreviewTile(mount, CellB, Direction.West, replaceExisting: false);
            PreviewResult away = context.Construction.TryPreviewTile(mount, CellB, Direction.East, replaceExisting: false);

            Assert.IsFalse(intoWall.CanBuild);
            CollectionAssert.Contains(intoWall.Failures, BuildFailReason.WallMountBlockedByNeighbourWall);
            Assert.IsTrue(away.CanBuild, string.Join(", ", away.Failures));
        }

        // The supply crate takes the upper furniture slot so it can stand on a cargo pad; it never goes into a locker.
        [TestCase(false, true)]
        [TestCase(true, false)]
        public void Preview_CrateOverFurniture_OnlyGoesOverSomethingFlat(bool solidUnder, bool allowed)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(context, CellA);
            TileObjectSo under = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, "Under");
            under.blocksWalkers = solidUnder;
            Assert.IsTrue(context.Construction.TryPlaceTile(under, CellA, Direction.North, replaceExisting: false).Success);
            TileObjectSo crate = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureTop, "Crate");
            crate.blocksWalkers = true;

            PreviewResult preview = context.Construction.TryPreviewTile(crate, CellA, Direction.North, replaceExisting: false);

            Assert.AreEqual(allowed, preview.CanBuild, string.Join(", ", preview.Failures));
        }

        // Grass and dirt stand higher than a vent sitting in the floor (owner, 2026-12-27: it isn't placeable there).
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void Preview_VentAndGround_ShareATileOnlyOnALaidFloor(bool natural, bool allowed)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(context, CellA);
            TileMapTestUtilities.PlacePlenum(context, CellB);
            TileObjectSo ground = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "Ground");
            ground.genericType = TileObjectGenericType.Floor;
            ground.naturalGround = natural;
            TileObjectSo vent = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, "InsetVent");
            vent.sitsInFloor = true;
            Assert.IsTrue(context.Construction.TryPlaceTile(ground, CellA, Direction.North, replaceExisting: false).Success);
            Assert.IsTrue(context.Construction.TryPlaceTile(vent, CellB, Direction.North, replaceExisting: false).Success);

            PreviewResult ventOnGround = context.Construction.TryPreviewTile(vent, CellA, Direction.North, replaceExisting: false);
            PreviewResult groundUnderVent = context.Construction.TryPreviewTile(ground, CellB, Direction.North, replaceExisting: true);

            Assert.AreEqual(allowed, ventOnGround.CanBuild, string.Join(", ", ventOnGround.Failures));
            Assert.AreEqual(allowed, groundUnderVent.CanBuild, string.Join(", ", groundUnderVent.Failures));
            if (!allowed)
                CollectionAssert.Contains(ventOnGround.Failures, BuildFailReason.NaturalGroundBuriesIt);
        }

        // Playtest bug "Noclipping doors": a door or wall built on the builder's own tile spawned its
        // colliders on the body, which got pushed into the next wall and could walk out anywhere.
        [TestCase(TileObjectGenericType.Wall)]
        [TestCase(TileObjectGenericType.Door)]
        public void Preview_SolidTurfOnABody_FailsWithBodyInTheWay(TileObjectGenericType type)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(context, CellA);
            context.Map.IsBodyInCell = cell => cell == CellA;

            TileObjectSo solid = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "SolidOnBody");
            solid.genericType = type;
            PreviewResult preview = context.Construction.TryPreviewTile(solid, CellA, Direction.North, replaceExisting: false);

            Assert.IsFalse(preview.CanBuild);
            CollectionAssert.Contains(preview.Failures, BuildFailReason.BodyInTheWay);
        }

        // The supermatter crystal: /tg/ melts it on a closed turf; here nothing closed builds on it (electricity.md §2).
        [TestCase(TileObjectGenericType.Wall, false)]
        [TestCase(TileObjectGenericType.Door, false)]
        [TestCase(TileObjectGenericType.Floor, true)]
        public void Evaluate_OnFurnitureThatBlocksWalls_RefusesWallsAndDoorsOnly(TileObjectGenericType type, bool allowed)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            ITileLocation[] locations = CreateEmptyLocations();
            SetPlaced(locations, TileLayer.Plenum, "Plenum");
            SetPlaced(locations, TileLayer.FurnitureBase, "Crystal");
            ((SingleTileLocation)locations[(int)TileLayer.FurnitureBase]).PlacedObject.tileObjectSO.blocksWalls = true;

            TileObjectSo turf = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "SolidOnCrystal");
            turf.genericType = type;
            BuildFailReason[] failures = BuildChecker.Evaluate(
                locations, turf, Direction.North, Vector3.zero, new PlacedTileObject[8], replaceExisting: false, context.Map);

            Assert.AreEqual(!allowed, System.Array.IndexOf(failures, BuildFailReason.TileBlocksWalls) >= 0, string.Join(", ", failures));
        }

        [Test]
        public void Preview_FloorUnderABody_Succeeds()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(context, CellA);
            context.Map.IsBodyInCell = cell => cell == CellA;

            TileObjectSo floor = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "FloorUnderBody");
            floor.genericType = TileObjectGenericType.Floor;
            PreviewResult preview = context.Construction.TryPreviewTile(floor, CellA, Direction.North, replaceExisting: false);

            Assert.IsTrue(preview.CanBuild, string.Join(", ", preview.Failures));
        }

        [Test]
        public void Preview_WallBesideABody_Succeeds()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(context, CellA);
            context.Map.IsBodyInCell = cell => cell == CellB;

            PreviewResult preview = context.Construction.TryPreviewTile(
                CreateWall("WallBesideBody"), CellA, Direction.North, replaceExisting: false);

            Assert.IsTrue(preview.CanBuild, string.Join(", ", preview.Failures));
        }

        private TileMapTestUtilities.MapContext WallBesideMountedWall(Direction mountFacing)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(context, CellA);
            TileMapTestUtilities.PlacePlenum(context, CellB);
            TileMapTestUtilities.PlaceAirtightWall(context, CellB);

            TileObjectSo mount = TileMapTestUtilities.CreateTileSo(TileLayer.WallMountHigh, "NeighbourMount");
            Assert.IsTrue(context.Map.PlaceTileObject(mount, CellB, mountFacing,
                skipBuildCheck: true, replaceExisting: false, skipAdjacency: true, out GameObject _));
            return context;
        }

        private static TileObjectSo CreateWall(string name)
        {
            TileObjectSo wall = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, name);
            wall.genericType = TileObjectGenericType.Wall;
            return wall;
        }

        [Test]
        public void Preview_FloorWithoutPlenum_FailsWithMissingPlenum()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileObjectSo floor = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "SteelFloor");
            floor.genericType = TileObjectGenericType.Floor;

            PreviewResult preview = context.Construction.TryPreviewTile(
                floor, new Vector3(3, 0, 3), Direction.North, replaceExisting: false);

            Assert.IsFalse(preview.CanBuild);
            CollectionAssert.Contains(preview.Failures, BuildFailReason.TurfNeedsPlenum);
            Assert.AreEqual("Floors and walls need a plenum underneath", preview.PrimaryMessage);
        }

        [Test]
        public void Preview_FloorWithPlenum_Succeeds()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 pos = new(4, 0, 4);
            TileMapTestUtilities.PlacePlenum(context, pos);

            TileObjectSo floor = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "SteelFloor");
            floor.genericType = TileObjectGenericType.Floor;

            PreviewResult preview = context.Construction.TryPreviewTile(floor, pos, Direction.North, replaceExisting: false);

            Assert.IsTrue(preview.CanBuild);
            Assert.IsEmpty(preview.Failures);
        }

        [Test]
        public void Preview_OccupiedLayerWithoutReplace_FailsWithLayerOccupied()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 pos = new(5, 0, 5);
            TileMapTestUtilities.PlacePlenum(context, pos);

            TileObjectSo floor = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "SteelFloor");
            floor.genericType = TileObjectGenericType.Floor;
            Assert.IsTrue(context.Construction.TryPlaceTile(floor, pos, Direction.North, replaceExisting: false).Success);

            TileObjectSo otherFloor = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "WoodFloor");
            otherFloor.genericType = TileObjectGenericType.Floor;

            PreviewResult preview = context.Construction.TryPreviewTile(
                otherFloor, pos, Direction.North, replaceExisting: false);

            Assert.IsFalse(preview.CanBuild);
            CollectionAssert.Contains(preview.Failures, BuildFailReason.LayerOccupied);
        }

        [Test]
        public void Preview_ReplaceOnOccupiedLayer_WithoutPlenumStillFails()
        {
            ITileLocation[] locations = CreateEmptyLocations();
            TileObjectSo floor = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "SteelFloor");
            floor.genericType = TileObjectGenericType.Floor;

            // Occupy turf without a valid plenum underneath.
            var turf = (SingleTileLocation)locations[(int)TileLayer.Turf];
            GameObject go = new("ExistingFloor");
            _instantiated.Add(go);
            turf.PlacedObject = go.AddComponent<PlacedTileObject>();

            BuildFailReason[] failures = BuildChecker.Evaluate(
                locations, floor, Direction.North, Vector3.zero, new PlacedTileObject[8], replaceExisting: true);

            CollectionAssert.Contains(failures, BuildFailReason.TurfNeedsPlenum);
            CollectionAssert.DoesNotContain(failures, BuildFailReason.LayerOccupied);
        }

        [TestCase("Catwalk")]
        [TestCase("Lattice")]
        public void Preview_WallOnCatwalkOrLattice_FailsWithTurfNeedsPlenum(string plenumName)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 pos = new(6, 0, 6);
            PlaceOnPlenumLayer(context, plenumName, pos);

            PreviewResult preview = context.Construction.TryPreviewTile(
                CreateWall("WallOnGrating"), pos, Direction.North, replaceExisting: false);

            Assert.IsFalse(preview.CanBuild);
            CollectionAssert.Contains(preview.Failures, BuildFailReason.TurfNeedsPlenum);
        }

        [TestCase("Catwalk")]
        [TestCase("Lattice")]
        public void Preview_FloorOnCatwalkOrLattice_FailsWithTurfNeedsPlenum(string plenumName)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 pos = new(7, 0, 7);
            PlaceOnPlenumLayer(context, plenumName, pos);

            TileObjectSo floor = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "SteelFloor");
            floor.genericType = TileObjectGenericType.Floor;

            PreviewResult preview = context.Construction.TryPreviewTile(floor, pos, Direction.North, replaceExisting: false);

            Assert.IsFalse(preview.CanBuild);
            CollectionAssert.Contains(preview.Failures, BuildFailReason.TurfNeedsPlenum);
        }

        [TestCase("Catwalk")]
        [TestCase("Lattice")]
        public void Preview_WireOnCatwalkOrLattice_Succeeds(string plenumName)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 pos = new(8, 0, 8);
            PlaceOnPlenumLayer(context, plenumName, pos);

            TileObjectSo wire = TileMapTestUtilities.CreateTileSo(TileLayer.Wire, "Cable");
            wire.genericType = TileObjectGenericType.None;

            PreviewResult preview = context.Construction.TryPreviewTile(wire, pos, Direction.North, replaceExisting: false);

            Assert.IsTrue(preview.CanBuild, string.Join(", ", preview.Failures));
        }

        // The build menu places in replace mode, which then clears what the cell can no longer hold.
        [Test]
        public void Replace_CrateOnBareFloor_StaysThere()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(context, CellA);
            TileObjectSo floor = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "SteelFloor");
            floor.genericType = TileObjectGenericType.Floor;
            Assert.IsTrue(context.Construction.TryPlaceTile(floor, CellA, Direction.North, replaceExisting: false).Success);
            TileObjectSo crate = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureTop, "Crate");
            crate.blocksWalkers = true;

            Assert.IsTrue(context.Construction.TryPlaceTile(crate, CellA, Direction.North, replaceExisting: true).Success);

            Assert.IsFalse(TileMapTestUtilities.IsLayerEmpty(context.Map, TileLayer.FurnitureTop, CellA));
        }

        [Test]
        public void InvalidatedByReplace_PlenumSwappedForCatwalk_ClearsTurfAndMountsButKeepsWire()
        {
            ITileLocation[] locations = CreateEmptyLocations();
            SetPlaced(locations, TileLayer.Plenum, "Catwalk");
            SetPlaced(locations, TileLayer.Turf, "TestWall");
            SetPlaced(locations, TileLayer.Wire, "Cable");

            List<ITileLocation> invalid = BuildChecker.GetInvalidatedByReplace(locations, TileLayer.Plenum);

            CollectionAssert.Contains(invalid, locations[(int)TileLayer.Turf]);
            CollectionAssert.Contains(invalid, locations[(int)TileLayer.WallMountHigh]);
            CollectionAssert.Contains(invalid, locations[(int)TileLayer.WallMountLow]);
            CollectionAssert.DoesNotContain(invalid, locations[(int)TileLayer.Wire]);
        }

        private static void PlaceOnPlenumLayer(TileMapTestUtilities.MapContext context, string name, Vector3 position)
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.Plenum, name);
            so.genericType = TileObjectGenericType.None;
            Assert.IsTrue(context.Construction.TryPlaceTile(so, position, Direction.North, replaceExisting: false).Success,
                $"Expected {name} placement to succeed.");
        }

        private void SetPlaced(ITileLocation[] locations, TileLayer layer, string prefabName)
        {
            PlacedTileObject placed = PlacedTileObject.Create(Vector3.zero, Vector2Int.zero, Direction.North,
                TileMapTestUtilities.CreateTileSo(layer, prefabName));
            _instantiated.Add(placed.gameObject);
            ((SingleTileLocation)locations[(int)layer]).PlacedObject = placed;
        }

        [Test]
        public void Format_KnownReasons_AreNonEmpty()
        {
            foreach (BuildFailReason reason in System.Enum.GetValues(typeof(BuildFailReason)))
                Assert.IsFalse(string.IsNullOrWhiteSpace(BuildFailMessages.Format(reason)));
        }

        private static ITileLocation[] CreateEmptyLocations()
        {
            TileLayer[] layers = TileHelper.GetTileLayers();
            var locations = new ITileLocation[layers.Length];
            foreach (TileLayer layer in layers)
                locations[(int)layer] = TileHelper.CreateTileLocation(layer, 0, 0);
            return locations;
        }
    }
}
