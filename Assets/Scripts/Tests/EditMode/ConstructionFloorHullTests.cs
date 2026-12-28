using System;
using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Assembly;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Construction;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>
    /// S2 of 2026-11_construction-mvp1: cell and object rules for floors and hull, nothing spent when a
    /// step cannot finish, and a blasted hull hole that turns airtight again once plated.
    /// </summary>
    public class ConstructionFloorHullTests
    {
        private readonly List<GameObject> _objects = new();

        [TearDown]
        public void Cleanup()
        {
            foreach (GameObject go in _objects) if (go != null) Object.DestroyImmediate(go);
            _objects.Clear();
        }

        private static AssemblyStepRule Rule(ConstructionStep step) => ConstructionRecipes.Get(step);

        private static TileObjectSo Plenum() => TileMapTestUtilities.CreateTileSo(TileLayer.Plenum, "Plenum");

        private static PlacedTileObject PlaceFloor(TileMapTestUtilities.MapContext context, Vector3 position, string name = "TestFloor")
        {
            TileObjectSo floor = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, name);
            Assert.True(context.Map.PlaceTileObject(floor, position, Direction.North, true, false, false, out GameObject go));
            return go.GetComponent<PlacedTileObject>();
        }

        private static PlacedTileObject PlenumAt(TileMapTestUtilities.MapContext context, Vector3 position)
        {
            Assert.True(context.Query.TryGetOccupant(context.Query.WorldToTile(position), TileLayer.Plenum, Direction.North, out ITileOccupant occupant));
            return (PlacedTileObject)occupant;
        }

        private static void SetArea(TileMapTestUtilities.MapContext context, Vector3 position, ushort area) =>
            Assert.True(context.Map.TrySetAreaId(context.Query.WorldToTile(position), area));

        [Test]
        public void HullHole_MatchesOnlyACellWithoutPlating()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Vector3.zero);
            AssemblyStepRule patch = Rule(ConstructionStep.PlacePlating);

            Assert.False(ConstructionCellRules.Matches(context.Map, patch, Vector3.zero), "Plated cell is not a hole");
            Assert.True(ConstructionCellRules.Matches(context.Map, patch, new Vector3(1, 0, 0)), "Empty cell in a chunk is a hole");
        }

        [Test]
        public void HullHole_OutsideTheStation_IsRefusedOnTheServer()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Vector3.zero);
            AssemblyStepRule patch = Rule(ConstructionStep.PlacePlating);
            Vector3 hole = new(1, 0, 0);

            Assert.AreEqual("Outside the station", ConstructionCellRules.Validate(context.Map, patch, hole, Plenum(), checkStation: true));
            Assert.IsNull(ConstructionCellRules.Validate(context.Map, patch, hole, Plenum(), checkStation: false), "Clients cannot see areas");

            SetArea(context, hole, 3);
            Assert.IsNull(ConstructionCellRules.Validate(context.Map, patch, hole, Plenum(), checkStation: true));
        }

        [Test]
        public void Cable_GoesOnOpenPlatingAndCatwalks_OnceATile()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            AssemblyStepRule lay = Rule(ConstructionStep.LayCable);
            TileObjectSo cable = TileMapTestUtilities.CreateTileSo(TileLayer.Wire, "TestCable");
            Vector3 catwalk = new(1, 0, 0);
            Vector3 floored = new(2, 0, 0);
            TileMapTestUtilities.PlacePlenum(context, Vector3.zero);
            TileMapTestUtilities.PlacePlenum(context, floored);
            Assert.True(context.Map.PlaceTileObject(TileMapTestUtilities.CreateTileSo(TileLayer.Plenum, "Catwalk"), catwalk, Direction.North, true, false, false, out _));
            PlaceFloor(context, floored);

            Assert.IsNull(ConstructionCellRules.Validate(context.Map, lay, Vector3.zero, cable, checkStation: true));
            Assert.IsNull(ConstructionCellRules.Validate(context.Map, lay, catwalk, cable, checkStation: true), "A catwalk in space too");
            Assert.False(ConstructionCellRules.Matches(context.Map, lay, floored), "Not through a floor tile");
            Assert.False(ConstructionCellRules.Matches(context.Map, lay, new Vector3(3, 0, 0)), "Not over a hole");

            Assert.True(context.Map.PlaceTileObject(cable, Vector3.zero, Direction.North, true, false, false, out _));
            Assert.AreEqual(ConstructionCellRules.CableThere, ConstructionCellRules.Validate(context.Map, lay, Vector3.zero, cable, checkStation: true));
        }

        [Test]
        public void FloorTile_GoesOnBarePlatingOnly()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Vector3.zero);
            TileMapTestUtilities.PlacePlenum(context, new Vector3(1, 0, 0));
            PlaceFloor(context, new Vector3(1, 0, 0));
            AssemblyStepRule lay = Rule(ConstructionStep.PlaceFloorTile);

            Assert.True(ConstructionCellRules.Matches(context.Map, lay, Vector3.zero), "Bare plating takes a tile");
            Assert.False(ConstructionCellRules.Matches(context.Map, lay, new Vector3(1, 0, 0)), "Already floored");
            Assert.False(ConstructionCellRules.Matches(context.Map, lay, new Vector3(2, 0, 0)), "No plating underneath");
        }

        [Test]
        public void ObjectRules_PryFloor_RepairOnlyDamagedPlating()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Vector3.zero);
            PlacedTileObject floor = PlaceFloor(context, Vector3.zero, ConstructionNames.FloorTurf);
            PlacedTileObject plating = PlenumAt(context, Vector3.zero);
            plating.tileObjectSO.genericType = TileObjectGenericType.Plenum;

            Assert.True(ConstructionObjectRules.Matches(Rule(ConstructionStep.PryFloorTile), floor));
            TileMapTestUtilities.PlacePlenum(context, new Vector3(1, 0, 0));
            PlacedTileObject grass = PlaceFloor(context, new Vector3(1, 0, 0), "TileGrass");
            Assert.False(ConstructionObjectRules.Matches(Rule(ConstructionStep.PryFloorTile), grass), "Grass is not pried up into nothing");
            Assert.False(ConstructionObjectRules.Matches(Rule(ConstructionStep.PryFloorTile), plating));

            AssemblyStepRule repair = Rule(ConstructionStep.RepairPlating);
            plating.ServerSetIntegrity(200f, StructuralIntegrityStage.Intact);
            Assert.False(ConstructionObjectRules.Matches(repair, plating), "Intact plating needs no weld");
            plating.ServerSetIntegrity(40f, StructuralIntegrityStage.Cracked);
            Assert.True(ConstructionObjectRules.Matches(repair, plating));
            Assert.False(ConstructionObjectRules.Matches(repair, floor), "The plating rule never touches the floor layer");
        }

        // Guards: a reinforced floor comes up with a wrench for two rods, a crowbar only gets told so, and plating tiles pry up (construction.md §4)
        [Test]
        public void ReinforcedFloor_TakesAWrench_AndTellsACrowbarSo()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Vector3.zero);
            PlacedTileObject floor = PlaceFloor(context, Vector3.zero, AssemblyNames.ReinforcedFloor);
            floor.tileObjectSO.genericType = TileObjectGenericType.Floor;

            List<string> nodes = new();
            TileAssemblyHost.CollectNodes(floor, context.Map, null, nodes);
            CollectionAssert.Contains(nodes, AssemblyNodes.ReinforcedFloor);
            CollectionAssert.DoesNotContain(nodes, AssemblyNodes.FloorTurf);

            AssemblyStepRule undo = Rule(ConstructionStep.TakeUpReinforcedFloor);
            AssemblyStepRule lay = Rule(ConstructionStep.ReinforceFloor);
            Assert.True(ConstructionObjectRules.Matches(undo, floor));
            Assert.AreEqual((lay.ItemAssetName, lay.Count), (undo.ReturnAssetName, undo.ReturnCount), "You get back what it cost");

            TileAssemblyHost host = new(AssemblyNodes.ReinforcedFloor, floor, context.Map);
            AssemblyStepRule pry = AssemblyRecipes.GetByGenericName("ConstructionPryReinforcedFloor");
            AssemblyInputInfo crowbar = new("Crowbar", 1, AssemblyToolKind.Crowbar);
            Assert.False(AssemblyEngine.CanRun(host, pry, crowbar, out _), "A crowbar never takes it up");
            Assert.AreEqual(ActionMessageKeys.FloorNeedsWrench, AssemblyEngine.BlockedWarning(host, pry, crowbar));
            Assert.IsNull(AssemblyEngine.BlockedWarning(host, pry, new AssemblyInputInfo("Wrench", 1, AssemblyToolKind.Wrench)));

            Assert.True(ConstructionFloorTiles.IsPryable("TilePlating"));
        }

        // Guards: girder, floor tile and wreckage steps are offered on the hovered floor or plating (D14), not on an empty cell
        [Test]
        public void CellSteps_AreOfferedOnTheFloorOrPlatingYouHover()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            Vector3 bare = Vector3.zero, floored = new(1, 0, 0);
            TileMapTestUtilities.PlacePlenum(context, bare);
            TileMapTestUtilities.PlacePlenum(context, floored);
            PlacedTileObject floor = PlaceFloor(context, floored);
            floor.tileObjectSO.genericType = TileObjectGenericType.Floor;
            PlacedTileObject barePlating = PlenumAt(context, bare);
            PlacedTileObject flooredPlating = PlenumAt(context, floored);
            barePlating.tileObjectSO.genericType = TileObjectGenericType.Plenum;
            flooredPlating.tileObjectSO.genericType = TileObjectGenericType.Plenum;

            TileCoord bareCoord = ConstructionCellRules.CoordOf(context.Map, bare);
            bool wreckage = false;
            Func<TileCoord, TileLayer, bool> lookup = (c, layer) => wreckage && c == bareCoord && layer == TileLayer.Turf;

            AssemblyStepRule lay = Rule(ConstructionStep.PlaceFloorTile);
            AssemblyStepRule girder = Rule(ConstructionStep.PlaceGirder);
            AssemblyStepRule clear = Rule(ConstructionStep.ClearWreckage);
            Assert.False(lay.IsCellAction || girder.IsCellAction || clear.IsCellAction, "Only the hull hole is clicked through its ghost");
            Assert.True(lay.ActsOnCell && girder.ActsOnCell && clear.ActsOnCell);
            Assert.True(Rule(ConstructionStep.PlacePlating).IsCellAction);

            Assert.True(ConstructionObjectRules.Matches(lay, barePlating, context.Map, lookup), "Lay a tile on bare plating");
            Assert.False(ConstructionObjectRules.Matches(lay, flooredPlating, context.Map, lookup), "Already floored");
            Assert.False(ConstructionObjectRules.Matches(lay, floor, context.Map, lookup), "Not on the floor tile itself");

            Assert.True(ConstructionObjectRules.Matches(girder, floor, context.Map, lookup), "Construct a girder on a floor tile");
            Assert.True(ConstructionObjectRules.Matches(girder, barePlating, context.Map, lookup), "or on bare plating");

            Assert.False(ConstructionObjectRules.Matches(clear, barePlating, context.Map, lookup), "No wreckage, nothing to clear");
            wreckage = true;
            Assert.True(ConstructionObjectRules.Matches(clear, barePlating, context.Map, lookup), "Clear wreckage from its plating");
        }

        // Guards: a damaged floor tile is replaced by prying it up and laying a new one; a Cracked one is scrap
        [Test]
        public void PryingACrackedTile_ReturnsNothing()
        {
            AssemblyStepRule pry = Rule(ConstructionStep.PryFloorTile);
            Assert.True(pry.NoReturnWhenCracked);
            Assert.AreEqual(ConstructionNames.FloorTileItem, pry.ReturnAssetName, "An intact or damaged tile comes back");
        }

        // Guards: a pried floor returns its own kind of tile, and that tile lays the same floor back (D17)
        [Test]
        public void FloorTileKinds_RoundTrip()
        {
            foreach ((string turf, string item, string _, bool _) in ConstructionFloorTiles.Kinds)
            {
                Assert.AreEqual(item, ConstructionFloorTiles.ItemFor(turf));
                Assert.AreEqual(turf, ConstructionFloorTiles.TurfFor(item));
            }

            Assert.AreEqual("FloorTileWhite", ConstructionFloorTiles.ItemFor("TileWhite"));
            Assert.AreEqual("FloorTileWood", ConstructionFloorTiles.ItemFor("TileWood"));
            Assert.IsNull(ConstructionFloorTiles.ItemFor("TileGrass"), "Grass is not a laid tile");
            Assert.False(ConstructionFloorTiles.IsPryable("TileGrass"));
            Assert.AreEqual(ConstructionNames.FloorTurf, ConstructionFloorTiles.TurfFor("Unknown"), "Unknown tiles lay grey");
            Assert.AreEqual(string.Empty, ConstructionApply.ReturnNameFor(Rule(ConstructionStep.PryFloorTile), null));
        }

        /// <summary>The hand's reach (<c>Hand._range</c>): construction reads it from the hand, it has no reach of its own.</summary>
        private const float HandReach = 1.5f;

        [Test]
        public void Reach_IsOneCellAroundTheBody()
        {
            Assert.True(ConstructionCellRules.InReach(new Vector3(0.4f, 0f, 0.2f), new Vector3(1f, 0f, 1f), HandReach));
            Assert.False(ConstructionCellRules.InReach(Vector3.zero, new Vector3(3f, 0f, 0f), HandReach));
        }

        [TestCase(0f, 0f, true, TestName = "The cell you stand in")]
        [TestCase(1f, 0f, true, TestName = "The cell next door")]
        [TestCase(-1f, 1f, true, TestName = "A diagonal neighbour")]
        [TestCase(2f, 0f, true, TestName = "Two cells along a line, just")]
        [TestCase(2f, 1f, false, TestName = "Two across and one up")]
        [TestCase(3f, 0f, false, TestName = "Three cells away")]
        public void Reach_FromTheMiddleOfACell_IsItsNeighboursAndTheNextOneAlongALine(float cellX, float cellZ, bool expected)
        {
            Assert.AreEqual(expected, ConstructionCellRules.InReach(Vector3.zero, new Vector3(cellX, 0f, cellZ), HandReach));
        }

        [Test]
        public void Reach_IsMeasuredToTheCellsNearestEdge_NotItsCentre()
        {
            // The neighbour's centre is a whole tile away from the middle of your cell, which a reach of 0.6 would refuse;
            // its near edge is half a tile, which it reaches.
            Assert.True(ConstructionCellRules.InReach(Vector3.zero, new Vector3(1f, 0f, 0f), 0.6f));
            Assert.False(ConstructionCellRules.InReach(Vector3.zero, new Vector3(2f, 0f, 0f), 0.6f));
        }

        [Test]
        public void Reach_IsWhateverTheHandReaches()
        {
            // A shorter reach (a different hand, a tuned prefab) reaches fewer cells, with no number of its own in the rule.
            Assert.True(ConstructionCellRules.InReach(Vector3.zero, new Vector3(1f, 0f, 0f), 1f));
            Assert.False(ConstructionCellRules.InReach(Vector3.zero, new Vector3(2f, 0f, 0f), 1f));
        }

        [Test]
        public void StepThatCannotApply_SpendsNothing()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Vector3.zero);
            PlacedTileObject floor = PlaceFloor(context, Vector3.zero);

            GameObject go = new("FloorTiles");
            _objects.Add(go);
            Item tiles = go.AddComponent<Item>();
            tiles.Init("FloorTile", 1f, new List<SS3D.Systems.Trait>());
            int before = tiles.StackCount;

            AssemblyStepRule lay = Rule(ConstructionStep.PlaceFloorTile);
            Assert.False(ConstructionApply.TryApplyCell(lay, default, Plenum(), tiles, null), "No TileSubSystem in EditMode");
            Assert.False(ConstructionApply.TryApplyObject(Rule(ConstructionStep.PryFloorTile), floor, tiles, null));
            TileAssemblyHost floorHost = new(AssemblyNodes.FloorTurf, floor, context.Map);
            new AssemblyStepInteraction(floorHost, Rule(ConstructionStep.PryFloorTile)).Cancel(null, new InteractionReference(1));
            Assert.AreEqual(before, tiles.StackCount, "A step that does not finish costs nothing");
        }

        [Test]
        public void BlastedHullHole_IsAirtightAgainOncePlated()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            using AtmosSimulation simulation = EditorTests.Atmospherics.AtmosTestFixtures.CreateSealedRoomSimulation(context, 4, out int map);
            context.Map.RegisterMutationObserver(new AtmosTileObserver(simulation));
            Vector3 position = new(2, 0, 2);
            TileCoord tile = new(map, 2, 2);
            SetArea(context, position, 1);

            StructuralDamageService service = new(context.Query, context.Construction);
            service.ApplyBlastFloorDamage(tile, 90f);
            service.ApplyBlastFloorDamage(tile, 110f);
            Assert.False(context.Query.TryGetOccupant(tile, TileLayer.Plenum, Direction.North, out _), "Two blasts open the hull");

            AssemblyStepRule patch = Rule(ConstructionStep.PlacePlating);
            Assert.True(ConstructionCellRules.Matches(context.Map, patch, position), "The breach is a hull hole");
            Assert.IsNull(ConstructionCellRules.Validate(context.Map, patch, position, Plenum(), checkStation: true),
                "The hole kept its area, so it can be patched");

            for (int i = 0; i < 100; i++) simulation.Tick(AtmosConstants.TickInterval);
            Assert.True(context.Construction.TryPlaceTile(Plenum(), position, Direction.North, replaceExisting: false).Success);
            Assert.True(context.Query.TryGetOccupancy(tile, out TileOccupancy occupancy) && occupancy.HasPlenum);

            for (int i = 0; i < 20; i++) simulation.Tick(AtmosConstants.TickInterval);
            float settled = simulation.GetTotalMoles();
            for (int i = 0; i < 200; i++) simulation.Tick(AtmosConstants.TickInterval);
            Assert.That(simulation.GetTotalMoles(), Is.EqualTo(settled).Within(settled * 0.01f + 0.1f),
                "Once plated the room stops venting");
        }
    }
}
