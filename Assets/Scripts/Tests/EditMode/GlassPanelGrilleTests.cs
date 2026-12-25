using EditorTests;
using NUnit.Framework;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.Tile.Connections.DualGrid;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.Commands;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The glass panel and its grille as two pieces (owner, 2026-12-04): the build check lets the grille share the glass
    /// panel's cell and no other wall's, the grille draws the whole-tile piece its joined sides pick, and the map editor
    /// files the grille with the walls, places the set as both pieces and paints walls over the grille (<see cref="GlassPanelRules"/>).
    /// </summary>
    public sealed class GlassPanelGrilleTests
    {
        private static readonly Vector3 Cell = new(30, 0, 30);

        private readonly List<GameObject> _instantiated = new();
        private readonly Dictionary<string, GenericObjectSo> _assets = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = _instantiated.Count - 1; i >= 0; i--)
            {
                if (_instantiated[i] != null)
                    Object.DestroyImmediate(_instantiated[i]);
            }

            _instantiated.Clear();
            _assets.Clear();
        }

        [TestCase(GlassPanelRules.GlassPanel)]
        [TestCase(GlassPanelRules.ShuttleWindow)]
        public void Grille_UnderItsGlass_CanBeBuilt(string glass)
        {
            TileMapTestUtilities.MapContext context = CellWith(Wall(glass));

            PreviewResult preview = context.Construction.TryPreviewTile(Grille(), Cell, Direction.North, replaceExisting: false);

            Assert.IsTrue(preview.CanBuild, string.Join(", ", preview.Failures));
        }

        [TestCase(GlassPanelRules.GlassPanel)]
        [TestCase(GlassPanelRules.ShuttleWindow)]
        public void Glass_OverTheGrille_CanBeBuilt(string glass)
        {
            TileMapTestUtilities.MapContext context = CellWith(Grille());

            PreviewResult preview = context.Construction.TryPreviewTile(
                Wall(glass), Cell, Direction.North, replaceExisting: false);

            Assert.IsTrue(preview.CanBuild, string.Join(", ", preview.Failures));
        }

        [TestCase(GlassPanelRules.Set)]
        [TestCase(GlassPanelRules.ShuttleSet)]
        public void SetGhost_OverALoneGrille_CanBeBuilt(string set)
        {
            TileMapTestUtilities.MapContext context = CellWith(Grille());

            PreviewResult preview = context.Construction.TryPreviewTile(
                Wall(set), Cell, Direction.North, replaceExisting: false);

            Assert.IsTrue(preview.CanBuild, string.Join(", ", preview.Failures));
        }

        [Test]
        public void Grille_InAnyOtherWall_FailsWithNoFurnitureInWalls()
        {
            TileMapTestUtilities.MapContext context = CellWith(Wall("DualGridSteelWall"));

            PreviewResult preview = context.Construction.TryPreviewTile(Grille(), Cell, Direction.North, replaceExisting: false);

            Assert.IsFalse(preview.CanBuild);
            CollectionAssert.Contains(preview.Failures, BuildFailReason.NoFurnitureInWalls);
        }

        [Test]
        public void AnyOtherWall_OverTheGrille_FailsWithNoWallsOnFurniture()
        {
            TileMapTestUtilities.MapContext context = CellWith(Grille());

            PreviewResult preview = context.Construction.TryPreviewTile(
                Wall("DualGridSteelWindow"), Cell, Direction.North, replaceExisting: false);

            Assert.IsFalse(preview.CanBuild);
            CollectionAssert.Contains(preview.Failures, BuildFailReason.NoWallsOnFurniture);
        }

        [Test]
        public void OtherFurniture_UnderTheGlassPanel_FailsWithNoFurnitureInWalls()
        {
            TileMapTestUtilities.MapContext context = CellWith(Wall(GlassPanelRules.GlassPanel));
            TileObjectSo locker = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, "Locker");
            locker.genericType = TileObjectGenericType.None;

            PreviewResult preview = context.Construction.TryPreviewTile(locker, Cell, Direction.North, replaceExisting: false);

            Assert.IsFalse(preview.CanBuild);
            CollectionAssert.Contains(preview.Failures, BuildFailReason.NoFurnitureInWalls);
        }

        [Test]
        public void GlassPanelOverOtherFurniture_FailsWithNoWallsOnFurniture()
        {
            TileObjectSo locker = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, "Locker");
            locker.genericType = TileObjectGenericType.None;
            TileMapTestUtilities.MapContext context = CellWith(locker);

            PreviewResult preview = context.Construction.TryPreviewTile(
                Wall(GlassPanelRules.GlassPanel), Cell, Direction.North, replaceExisting: false);

            Assert.IsFalse(preview.CanBuild);
            CollectionAssert.Contains(preview.Failures, BuildFailReason.NoWallsOnFurniture);
        }

        [Test]
        public void WallPaintedOverGlassAndGrille_ClearsTheGrille_AndOneUndoPutsBothBack()
        {
            TileObjectSo glass = Wall(GlassPanelRules.GlassPanel);
            TileMapTestUtilities.MapContext context = CellWith(glass, Grille());
            TileObjectSo steel = Wall("DualGridSteelWall");
            MapEditorCommandService service = CreateService(context);

            PlacementPlan plan = MapEditorPlacementRules.Plan(context.Map, steel, Cell, Direction.North, forceReplace: true, autoSubfloor: false);
            Assert.IsTrue(plan.CanPlace, string.Join(", ", plan.Failures));
            Assert.IsTrue(plan.ClearsGrille);

            var commands = new List<IMapEditorCommand>();
            Assert.IsTrue(MapEditorCommandFactory.TryCreatePlaceCommands(PlaceDto(steel.NameString), service.Context, commands));
            Assert.AreEqual(2, commands.Count, "the grille's clear, then the wall");
            Assert.IsTrue(service.ExecuteCompound(commands));
            Assert.AreEqual("DualGridSteelWall", OccupantName(context, TileLayer.Turf));
            Assert.IsNull(OccupantName(context, TileLayer.FurnitureBase));

            Assert.IsTrue(service.Undo());
            Assert.AreEqual(GlassPanelRules.GlassPanel, OccupantName(context, TileLayer.Turf));
            Assert.AreEqual(GlassPanelRules.Grille, OccupantName(context, TileLayer.FurnitureBase));
        }

        [Test]
        public void WallPaintedOverALoneGrille_TakesItsPlace()
        {
            TileMapTestUtilities.MapContext context = CellWith(Grille());

            PlacementPlan plan = MapEditorPlacementRules.Plan(
                context.Map, Wall("DualGridSteelWindow"), Cell, Direction.North, forceReplace: true, autoSubfloor: false);

            Assert.IsTrue(plan.CanPlace, string.Join(", ", plan.Failures));
            Assert.IsTrue(plan.ClearsGrille);
        }

        [Test]
        public void GlassPanelPaintedOverTheGrille_StandsOnIt()
        {
            TileMapTestUtilities.MapContext context = CellWith(Grille());

            PlacementPlan plan = MapEditorPlacementRules.Plan(
                context.Map, Wall(GlassPanelRules.GlassPanel), Cell, Direction.North, forceReplace: true, autoSubfloor: false);

            Assert.IsTrue(plan.CanPlace, string.Join(", ", plan.Failures));
            Assert.IsFalse(plan.ClearsGrille);
        }

        [Test]
        public void WallPaintedOverOtherFurniture_IsStillRefused()
        {
            TileMapTestUtilities.MapContext context = CellWith(Tile(TileLayer.FurnitureBase, "Locker", TileObjectGenericType.None));

            PlacementPlan plan = MapEditorPlacementRules.Plan(
                context.Map, Wall("DualGridSteelWall"), Cell, Direction.North, forceReplace: true, autoSubfloor: false);

            Assert.IsFalse(plan.CanPlace);
            Assert.IsFalse(plan.ClearsGrille);
            CollectionAssert.Contains(plan.Failures, BuildFailReason.NoWallsOnFurniture);
        }

        [TestCase(GlassPanelRules.Set, GlassPanelRules.GlassPanel)]
        [TestCase(GlassPanelRules.ShuttleSet, GlassPanelRules.ShuttleWindow)]
        public void SetOverAnotherWall_PlacesTheGlassThenTheGrille_AndOneUndoTakesBoth(string set, string glass)
        {
            TileMapTestUtilities.MapContext context = CellWith(Wall("DualGridSteelWall"));
            Wall(glass);
            Grille();
            MapEditorCommandService service = CreateService(context);

            var commands = new List<IMapEditorCommand>();
            Assert.IsTrue(MapEditorCommandFactory.TryCreatePlaceCommands(PlaceDto(set), service.Context, commands));
            Assert.AreEqual(2, commands.Count, "the glass, then the grille");
            Assert.IsTrue(service.ExecuteCompound(commands));
            Assert.AreEqual(glass, OccupantName(context, TileLayer.Turf));
            Assert.AreEqual(GlassPanelRules.Grille, OccupantName(context, TileLayer.FurnitureBase));

            Assert.IsTrue(service.Undo());
            Assert.AreEqual("DualGridSteelWall", OccupantName(context, TileLayer.Turf));
            Assert.IsNull(OccupantName(context, TileLayer.FurnitureBase));
        }

        [Test]
        public void ShuttleSet_OverAGlassPanelAndItsGrille_SwapsTheGlassAndKeepsTheGrille()
        {
            TileMapTestUtilities.MapContext context = CellWith(Wall(GlassPanelRules.GlassPanel), Grille());
            Wall(GlassPanelRules.ShuttleWindow);
            MapEditorCommandService service = CreateService(context);

            var commands = new List<IMapEditorCommand>();
            Assert.IsTrue(MapEditorCommandFactory.TryCreatePlaceCommands(
                PlaceDto(GlassPanelRules.ShuttleSet), service.Context, commands));
            Assert.AreEqual(1, commands.Count, "the grille is already there");
            Assert.IsTrue(service.ExecuteCompound(commands));
            Assert.AreEqual(GlassPanelRules.ShuttleWindow, OccupantName(context, TileLayer.Turf));
            Assert.AreEqual(GlassPanelRules.Grille, OccupantName(context, TileLayer.FurnitureBase));
        }

        [Test]
        public void SetOverALoneGlassPanel_AddsTheGrille()
        {
            TileMapTestUtilities.MapContext context = CellWith(Wall(GlassPanelRules.GlassPanel));
            Grille();
            MapEditorCommandService service = CreateService(context);

            var commands = new List<IMapEditorCommand>();
            Assert.IsTrue(MapEditorCommandFactory.TryCreatePlaceCommands(PlaceDto(GlassPanelRules.Set), service.Context, commands));
            Assert.AreEqual(1, commands.Count, "the glass is already there");
            Assert.IsTrue(service.ExecuteCompound(commands));
            Assert.AreEqual(GlassPanelRules.Grille, OccupantName(context, TileLayer.FurnitureBase));
        }

        [Test]
        public void SetOverALoneGrille_AddsTheGlass()
        {
            TileMapTestUtilities.MapContext context = CellWith(Grille());
            Wall(GlassPanelRules.GlassPanel);
            MapEditorCommandService service = CreateService(context);

            var commands = new List<IMapEditorCommand>();
            Assert.IsTrue(MapEditorCommandFactory.TryCreatePlaceCommands(PlaceDto(GlassPanelRules.Set), service.Context, commands));
            Assert.AreEqual(1, commands.Count, "the grille is already there");
            Assert.IsTrue(service.ExecuteCompound(commands));
            Assert.AreEqual(GlassPanelRules.GlassPanel, OccupantName(context, TileLayer.Turf));
            Assert.AreEqual(GlassPanelRules.Grille, OccupantName(context, TileLayer.FurnitureBase));
        }

        [Test]
        public void Rules_GoByAssetName()
        {
            Assert.IsTrue(GlassPanelRules.IsSet(GlassPanelRules.Set));
            Assert.IsTrue(GlassPanelRules.TakesGrille(GlassPanelRules.GlassPanel));
            Assert.IsTrue(GlassPanelRules.TakesGrille(GlassPanelRules.Set));
            Assert.IsTrue(GlassPanelRules.TakesGrille(GlassPanelRules.ShuttleWindow));
            Assert.IsTrue(GlassPanelRules.TakesGrille(GlassPanelRules.ShuttleSet));
            Assert.AreEqual(GlassPanelRules.ShuttleWindow, GlassPanelRules.GlassOf(GlassPanelRules.ShuttleSet));
            Assert.AreEqual(GlassPanelRules.ShuttleSet, GlassPanelRules.SetOf(GlassPanelRules.ShuttleWindow));
            Assert.IsFalse(GlassPanelRules.TakesGrille("DualGridShuttleWall"));
            Assert.IsFalse(GlassPanelRules.TakesGrille("DualGridSteelWindow"));
            Assert.IsFalse(GlassPanelRules.TakesGrille(null));
            Assert.IsFalse(GlassPanelRules.IsGrille(GlassPanelRules.GlassPanel));
        }

        [Test]
        public void AllPieces_AreDualGridWalls_KeptToExperimentalMaps()
        {
            foreach (string piece in new[] { GlassPanelRules.GlassPanel, GlassPanelRules.Grille, GlassPanelRules.Set,
                         GlassPanelRules.ShuttleWindow, GlassPanelRules.ShuttleSet })
            {
                Assert.IsTrue(ExperimentalWallRules.AllowedOn(piece, experimentalWallsMap: true), piece);
                Assert.IsFalse(ExperimentalWallRules.AllowedOn(piece, experimentalWallsMap: false), piece);
            }
        }

        // The grille joins by its four sides: one side or two opposite draw the straight piece along them, none the
        // straight piece along its facing; diagonals never count.
        [TestCase(None, false, DualGridTilePiece.Straight, 1)]
        [TestCase(None, true, DualGridTilePiece.Straight, 0)]
        [TestCase(North, false, DualGridTilePiece.Straight, 1)]
        [TestCase(North, true, DualGridTilePiece.Straight, 1)]
        [TestCase(East, false, DualGridTilePiece.Straight, 0)]
        [TestCase(East | West, false, DualGridTilePiece.Straight, 0)]
        [TestCase(North | South, true, DualGridTilePiece.Straight, 1)]
        [TestCase(North | East, false, DualGridTilePiece.Corner, 0)]
        [TestCase(North | East | NorthEast, false, DualGridTilePiece.Corner, 0)]
        [TestCase(East | South, false, DualGridTilePiece.Corner, 1)]
        [TestCase(West | North | East, false, DualGridTilePiece.Junction, 0)]
        [TestCase(North | East | South | West, false, DualGridTilePiece.Cross, 0)]
        public void Grille_DrawsThePieceItsSidesPick(int connections, bool loneEastWest, DualGridTilePiece piece, int expectedTurns)
        {
            Assert.AreEqual(piece, DualGridWallMeshes.TileFrameOf((byte)connections, loneEastWest, out int turns));
            Assert.AreEqual(expectedTurns, turns);
        }

        [Test]
        public void Grille_IsFiledWithTheWalls_OtherFurnitureStaysWhereItWas()
        {
            const string walls = "Assets/Content/Data/TileMap/Resources/Structures/Walls/";
            Assert.AreEqual(MapEditorSubcategory.WallsAndWindows,
                MapEditorCatalogHeuristics.ClassifyTile(TileLayer.FurnitureBase, TileObjectGenericType.None, walls + "DualGridGrille.asset"));
            Assert.AreEqual(MapEditorSubcategory.Machines,
                MapEditorCatalogHeuristics.ClassifyTile(TileLayer.FurnitureBase, TileObjectGenericType.None,
                    "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Power/SMES.asset"));
        }

        private const int None = 0;
        private const int North = 1 << (int)Direction.North;
        private const int NorthEast = 1 << (int)Direction.NorthEast;
        private const int East = 1 << (int)Direction.East;
        private const int South = 1 << (int)Direction.South;
        private const int West = 1 << (int)Direction.West;

        private TileObjectSo Grille() => Tile(TileLayer.FurnitureBase, GlassPanelRules.Grille, TileObjectGenericType.None);

        private TileObjectSo Wall(string name) => Tile(TileLayer.Turf, name, TileObjectGenericType.Wall);

        private TileObjectSo Tile(TileLayer layer, string name, TileObjectGenericType type)
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(layer, name);
            so.genericType = type;
            _assets[so.NameString] = so;
            return so;
        }

        /// <summary>A plenum at <see cref="Cell"/> with <paramref name="standing"/> on it, in that order.</summary>
        private TileMapTestUtilities.MapContext CellWith(params TileObjectSo[] standing)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(context, Cell);
            foreach (TileObjectSo tile in standing)
            {
                bool placed = context.Map.PlaceTileObject(tile, Cell, Direction.North, skipBuildCheck: true,
                    replaceExisting: false, skipAdjacency: false, out GameObject _);
                Assert.IsTrue(placed, $"Expected {tile.NameString} to be placed.");
            }

            return context;
        }

        private MapEditorCommandService CreateService(TileMapTestUtilities.MapContext context)
        {
            var service = new MapEditorCommandService();
            service.Bind(context.Map, loader: null, context.Construction);
            service.Context.AssetResolver = name => _assets.TryGetValue(name, out GenericObjectSo asset) ? asset : null;
            return service;
        }

        /// <summary>A map editor click on <see cref="Cell"/> facing north, with the editor's default replace.</summary>
        private static MapEditorCommandDto PlaceDto(string assetName) => new()
        {
            Kind = MapEditorCommandKind.PlaceTile,
            AssetName = assetName,
            Position = Cell,
            Direction = Direction.North,
            ReplaceExisting = true,
        };

        private static string OccupantName(TileMapTestUtilities.MapContext context, TileLayer layer) =>
            context.Map.TryGetTileLocation(layer, Cell, out ITileLocation location)
            && location.TryGetPlacedObject(out PlacedTileObject placed)
            && placed != null
                ? placed.NameString
                : null;
    }
}
