using EditorTests;
using NUnit.Framework;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.Commands;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    public sealed class MapEditorUndoRedoTests
    {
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

        [Test]
        public void Place_Undo_ClearsTile_Redo_Restores()
        {
            TileMapTestUtilities.MapContext mapCtx = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 pos = new(3, 0, 3);
            TileMapTestUtilities.PlacePlenum(mapCtx, pos);

            TileObjectSo floor = RegisterTile(TileLayer.Turf, "UndoFloor", TileObjectGenericType.Floor);
            MapEditorCommandService service = CreateService(mapCtx);

            Assert.IsTrue(service.Execute(new PlaceTileCommand(floor.NameString, pos, Direction.North, false)));
            Assert.AreEqual(1, service.UndoDepth);
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.Turf, pos));

            Assert.IsTrue(service.Undo());
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.Turf, pos));
            Assert.AreEqual(1, service.RedoDepth);

            Assert.IsTrue(service.Redo());
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.Turf, pos));
        }

        [Test]
        public void BlockedPlace_IsNoUndoStep_AndLeavesTheBlockerAlone()
        {
            TileMapTestUtilities.MapContext mapCtx = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 pos = new(5, 0, 5);
            TileMapTestUtilities.PlacePlenum(mapCtx, pos);
            TileObjectSo first = RegisterTile(TileLayer.Turf, "BlockerFloor", TileObjectGenericType.Floor);
            TileObjectSo second = RegisterTile(TileLayer.Turf, "BlockedFloor", TileObjectGenericType.Floor);
            MapEditorCommandService service = CreateService(mapCtx);
            Assert.IsTrue(service.Execute(new PlaceTileCommand(first.NameString, pos, Direction.North, false)));

            PlaceTileCommand blocked = new(second.NameString, pos, Direction.North, replaceExisting: false);
            Assert.IsFalse(service.Execute(blocked), "the slot is taken");
            Assert.AreEqual(1, service.UndoDepth);

            blocked.Revert(service.Context);
            Assert.AreEqual("BlockerFloor", GetOccupantName(mapCtx, TileLayer.Turf, pos), "reverting a refused place clears nothing");
        }

        [Test]
        public void EmptyClear_IsNoUndoStep_AndRevertsToNothing()
        {
            TileMapTestUtilities.MapContext mapCtx = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 pos = new(6, 0, 6);
            TileMapTestUtilities.PlacePlenum(mapCtx, pos);
            TileObjectSo floor = RegisterTile(TileLayer.Turf, "NeverPlaced", TileObjectGenericType.Floor);
            MapEditorCommandService service = CreateService(mapCtx);

            ClearTileCommand clear = new(floor.NameString, pos, Direction.North);
            Assert.IsFalse(service.Execute(clear));
            Assert.AreEqual(0, service.UndoDepth);

            clear.Revert(service.Context);
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.Turf, pos), "an empty clear puts nothing back");
        }

        [Test]
        public void MoveOntoAnOccupiedTile_KeepsTheSource()
        {
            TileMapTestUtilities.MapContext mapCtx = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 from = new(7, 0, 7);
            Vector3 to = new(8, 0, 7);
            TileMapTestUtilities.PlacePlenum(mapCtx, from);
            TileMapTestUtilities.PlacePlenum(mapCtx, to);
            TileObjectSo moving = RegisterTile(TileLayer.Turf, "MovingFloor", TileObjectGenericType.Floor);
            TileObjectSo blocker = RegisterTile(TileLayer.Turf, "SittingFloor", TileObjectGenericType.Floor);
            MapEditorCommandService service = CreateService(mapCtx);
            Assert.IsTrue(service.Execute(new PlaceTileCommand(moving.NameString, from, Direction.North, false)));
            Assert.IsTrue(service.Execute(new PlaceTileCommand(blocker.NameString, to, Direction.North, false)));

            Assert.IsFalse(service.Execute(new MoveTileCommand(moving.NameString, from, to, Direction.North)));
            Assert.AreEqual("MovingFloor", GetOccupantName(mapCtx, TileLayer.Turf, from), "a refused move loses nothing");
            Assert.AreEqual("SittingFloor", GetOccupantName(mapCtx, TileLayer.Turf, to));
            Assert.AreEqual(2, service.UndoDepth);
        }

        [Test]
        public void Move_Undo_PutsItBack()
        {
            TileMapTestUtilities.MapContext mapCtx = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 from = new(9, 0, 9);
            Vector3 to = new(10, 0, 9);
            TileMapTestUtilities.PlacePlenum(mapCtx, from);
            TileMapTestUtilities.PlacePlenum(mapCtx, to);
            TileObjectSo moving = RegisterTile(TileLayer.Turf, "MovedFloor", TileObjectGenericType.Floor);
            MapEditorCommandService service = CreateService(mapCtx);
            Assert.IsTrue(service.Execute(new PlaceTileCommand(moving.NameString, from, Direction.North, false)));

            Assert.IsTrue(service.Execute(new MoveTileCommand(moving.NameString, from, to, Direction.North)));
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.Turf, from));
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.Turf, to));

            Assert.IsTrue(service.Undo());
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.Turf, from));
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.Turf, to));
        }

        [Test]
        public void Move_MultiCellObjectOneTile_PassesOverItsOwnCells_AndUndoes()
        {
            TileMapTestUtilities.MapContext mapCtx = TileMapTestUtilities.CreateContext(_instantiated);
            for (int x = 8; x <= 11; x++)
                for (int z = 8; z <= 9; z++)
                    TileMapTestUtilities.PlacePlenum(mapCtx, new Vector3(x, 0, z));
            TileObjectSo cryotube = RegisterTile(TileLayer.FurnitureBase, "MovedCryotube", TileObjectGenericType.None);
            cryotube.width = 2;
            cryotube.height = 2;
            MapEditorCommandService service = CreateService(mapCtx);
            Assert.IsTrue(service.Execute(new PlaceTileCommand(cryotube.NameString, new Vector3(10, 0, 9), Direction.North, false)));

            // Grabbed by its far corner and dragged one tile east: the anchor moves one tile too.
            Assert.IsTrue(service.Execute(new MoveTileCommand(cryotube.NameString, new Vector3(9, 0, 8), new Vector3(10, 0, 8), Direction.North)));
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.FurnitureBase, new Vector3(11, 0, 9)));
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.FurnitureBase, new Vector3(10, 0, 8)));
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.FurnitureBase, new Vector3(9, 0, 9)));

            Assert.IsTrue(service.Undo());
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.FurnitureBase, new Vector3(9, 0, 8)));
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.FurnitureBase, new Vector3(11, 0, 9)));
        }

        [Test]
        public void Replace_Undo_RestoresPreviousAsset()
        {
            TileMapTestUtilities.MapContext mapCtx = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 pos = new(4, 0, 4);
            TileMapTestUtilities.PlacePlenum(mapCtx, pos);

            TileObjectSo first = RegisterTile(TileLayer.Turf, "FirstFloor", TileObjectGenericType.Floor);
            TileObjectSo second = RegisterTile(TileLayer.Turf, "SecondFloor", TileObjectGenericType.Floor);
            MapEditorCommandService service = CreateService(mapCtx);

            Assert.IsTrue(service.Execute(new PlaceTileCommand(first.NameString, pos, Direction.North, false)));

            MapEditorCommandDto replaceDto = new()
            {
                Kind = MapEditorCommandKind.PlaceTile,
                AssetName = second.NameString,
                Position = pos,
                Direction = Direction.North,
                ReplaceExisting = true,
            };
            IMapEditorCommand replace = MapEditorCommandFactory.FromDto(replaceDto, service.Context);
            Assert.IsTrue(service.Execute(replace));

            Assert.AreEqual("SecondFloor", GetOccupantName(mapCtx, TileLayer.Turf, pos));

            Assert.IsTrue(service.Undo());
            Assert.AreEqual("FirstFloor", GetOccupantName(mapCtx, TileLayer.Turf, pos));
        }

        [Test]
        public void CompoundPlace_OneUndo_ClearsAll()
        {
            TileMapTestUtilities.MapContext mapCtx = TileMapTestUtilities.CreateContext(_instantiated);
            TileObjectSo floor = RegisterTile(TileLayer.Turf, "BatchFloor", TileObjectGenericType.Floor);
            MapEditorCommandService service = CreateService(mapCtx);

            Vector3 a = new(1, 0, 1);
            Vector3 b = new(2, 0, 1);
            Vector3 c = new(3, 0, 1);
            TileMapTestUtilities.PlacePlenum(mapCtx, a);
            TileMapTestUtilities.PlacePlenum(mapCtx, b);
            TileMapTestUtilities.PlacePlenum(mapCtx, c);

            Assert.IsTrue(service.ExecuteCompound(new IMapEditorCommand[]
            {
                new PlaceTileCommand(floor.NameString, a, Direction.North, false),
                new PlaceTileCommand(floor.NameString, b, Direction.North, false),
                new PlaceTileCommand(floor.NameString, c, Direction.North, false),
            }));

            Assert.AreEqual(1, service.UndoDepth);
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.Turf, a));
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.Turf, b));
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.Turf, c));

            Assert.IsTrue(service.Undo());
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.Turf, a));
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.Turf, b));
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.Turf, c));
        }

        [Test]
        public void FloorDecal_Undo_Clears_Redo_Restores()
        {
            TileMapTestUtilities.MapContext mapCtx = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 pos = new(5, 0, 5);
            TileMapTestUtilities.PlacePlenum(mapCtx, pos);
            MapEditorCommandService service = CreateService(mapCtx);

            MapEditorCommandDto dto = new()
            {
                Kind = MapEditorCommandKind.SetFloorDecal,
                Position = pos,
                DecalId = 7,
            };
            Assert.IsTrue(service.Execute(MapEditorCommandFactory.FromDto(dto, service.Context)));

            Assert.IsTrue(mapCtx.Map.TryGetFloorDecalId(pos, out ushort id));
            Assert.AreEqual(7, id);

            Assert.IsTrue(service.Undo());
            Assert.IsTrue(mapCtx.Map.TryGetFloorDecalId(pos, out id));
            Assert.AreEqual(0, id);

            Assert.IsTrue(service.Redo());
            Assert.IsTrue(mapCtx.Map.TryGetFloorDecalId(pos, out id));
            Assert.AreEqual(7, id);
        }

        [Test]
        public void Clear_Undo_ReplacesClearedAsset()
        {
            TileMapTestUtilities.MapContext mapCtx = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 pos = new(6, 0, 6);
            TileMapTestUtilities.PlacePlenum(mapCtx, pos);

            TileObjectSo floor = RegisterTile(TileLayer.Turf, "ClearableFloor", TileObjectGenericType.Floor);
            MapEditorCommandService service = CreateService(mapCtx);

            Assert.IsTrue(service.Execute(new PlaceTileCommand(floor.NameString, pos, Direction.North, false)));
            Assert.IsTrue(service.Execute(new ClearTileCommand(floor.NameString, pos, Direction.North)));
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.Turf, pos));

            Assert.IsTrue(service.Undo());
            Assert.AreEqual("ClearableFloor", GetOccupantName(mapCtx, TileLayer.Turf, pos));
        }

        [Test]
        public void ReplaceWall_KeepsWallMounts_AndUndoKeepsThem()
        {
            TileMapTestUtilities.MapContext mapCtx = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 pos = new(7, 0, 7);
            TileMapTestUtilities.PlacePlenum(mapCtx, pos);

            TileObjectSo steel = RegisterTile(TileLayer.Turf, "SteelWallUndo", TileObjectGenericType.Wall);
            TileObjectSo reinforced = RegisterTile(TileLayer.Turf, "ReinforcedWallUndo", TileObjectGenericType.Wall);
            TileObjectSo mount = RegisterTile(TileLayer.WallMountHigh, "WallMountUndo", TileObjectGenericType.None);
            MapEditorCommandService service = CreateService(mapCtx);

            Assert.IsTrue(service.Execute(new PlaceTileCommand(steel.NameString, pos, Direction.North, false)));
            Assert.IsTrue(service.Execute(new PlaceTileCommand(mount.NameString, pos, Direction.North, false)));
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.WallMountHigh, pos), "mount should build on the wall");

            Assert.IsTrue(service.Execute(Replace(service, reinforced, pos)));
            Assert.AreEqual("ReinforcedWallUndo", GetOccupantName(mapCtx, TileLayer.Turf, pos));
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.WallMountHigh, pos), "a wall-for-wall swap keeps its mounts");

            Assert.IsTrue(service.Undo());
            Assert.AreEqual("SteelWallUndo", GetOccupantName(mapCtx, TileLayer.Turf, pos));
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.WallMountHigh, pos), "undoing the swap keeps the mounts");

            Assert.IsTrue(service.Redo());
            Assert.AreEqual("ReinforcedWallUndo", GetOccupantName(mapCtx, TileLayer.Turf, pos));
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.WallMountHigh, pos));
        }

        [Test]
        public void ReplaceWallWithFloor_DropsMounts_UndoRestoresThem()
        {
            TileMapTestUtilities.MapContext mapCtx = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 pos = new(8, 0, 8);
            TileMapTestUtilities.PlacePlenum(mapCtx, pos);

            TileObjectSo wall = RegisterTile(TileLayer.Turf, "WallToFloor", TileObjectGenericType.Wall);
            TileObjectSo floor = RegisterTile(TileLayer.Turf, "FloorFromWall", TileObjectGenericType.Floor);
            TileObjectSo mount = RegisterTile(TileLayer.WallMountLow, "LowMountUndo", TileObjectGenericType.None);
            MapEditorCommandService service = CreateService(mapCtx);

            Assert.IsTrue(service.Execute(new PlaceTileCommand(wall.NameString, pos, Direction.North, false)));
            Assert.IsTrue(service.Execute(new PlaceTileCommand(mount.NameString, pos, Direction.East, false)));

            Assert.IsTrue(service.Execute(Replace(service, floor, pos)));
            Assert.AreEqual("FloorFromWall", GetOccupantName(mapCtx, TileLayer.Turf, pos));
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.WallMountLow, pos, Direction.East), "a floor holds no mounts");

            Assert.IsTrue(service.Undo());
            Assert.AreEqual("WallToFloor", GetOccupantName(mapCtx, TileLayer.Turf, pos));
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.WallMountLow, pos, Direction.East), "undo brings the mount back");
        }

        [Test]
        public void ClearWall_Undo_RestoresWallMounts_Redo_ClearsThemAgain()
        {
            TileMapTestUtilities.MapContext mapCtx = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 pos = new(9, 0, 9);
            TileMapTestUtilities.PlacePlenum(mapCtx, pos);

            TileObjectSo wall = RegisterTile(TileLayer.Turf, "ClearedWall", TileObjectGenericType.Wall);
            TileObjectSo mount = RegisterTile(TileLayer.WallMountHigh, "ClearedWallMount", TileObjectGenericType.None);
            MapEditorCommandService service = CreateService(mapCtx);

            Assert.IsTrue(service.Execute(new PlaceTileCommand(wall.NameString, pos, Direction.North, false)));
            Assert.IsTrue(service.Execute(new PlaceTileCommand(mount.NameString, pos, Direction.South, false)));

            Assert.IsTrue(service.Execute(new ClearTileCommand(wall.NameString, pos, Direction.North)));
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.Turf, pos));
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.WallMountHigh, pos, Direction.South), "clearing a wall drops its mounts");

            Assert.IsTrue(service.Undo());
            Assert.AreEqual("ClearedWall", GetOccupantName(mapCtx, TileLayer.Turf, pos));
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.WallMountHigh, pos, Direction.South), "undo brings the mount back");

            Assert.IsTrue(service.Redo());
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.Turf, pos));
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.WallMountHigh, pos, Direction.South));
        }

        // Review of the dual-grid walls PR: the select tool's move places its movers without the build check, which
        // skipped "Someone is standing there", so a moved wall or closed airlock could land on a player.
        [TestCase(TileObjectGenericType.Wall)]
        [TestCase(TileObjectGenericType.Door)]
        public void MoveCells_SolidTurfOntoABody_IsRefused_AndNothingLeavesTheMap(TileObjectGenericType type)
        {
            TileMapTestUtilities.MapContext mapCtx = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 from = new(3, 0, 3);
            Vector3 to = new(4, 0, 3);
            TileMapTestUtilities.PlacePlenum(mapCtx, from);
            TileMapTestUtilities.PlacePlenum(mapCtx, to);
            TileObjectSo solid = RegisterTile(TileLayer.Turf, "SolidMovedOntoBody", type);
            PlaceWithoutChecks(mapCtx, solid, from);
            mapCtx.Map.IsBodyInCell = cell => cell == to;
            MapEditorCommandService service = CreateService(mapCtx);
            MoveCellsCommand move = new(new[] { from }, from, to);

            Assert.IsFalse(service.Execute(move), "a body on the target refuses the move");
            Assert.AreEqual(BuildFailMessages.Format(BuildFailReason.BodyInTheWay), move.Refusal);
            Assert.AreEqual(0, service.UndoDepth, "a refused move is no undo step");
            Assert.AreEqual("SolidMovedOntoBody", GetOccupantName(mapCtx, TileLayer.Turf, from), "the mover stays put");
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.Turf, to));
        }

        [Test]
        public void MoveCells_OneWallOnABody_RefusesTheWholeSelection()
        {
            TileMapTestUtilities.MapContext mapCtx = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 a = new(3, 0, 5);
            Vector3 b = new(3, 0, 6);
            Vector3 step = new(1, 0, 0);
            foreach (Vector3 cell in new[] { a, b, a + step, b + step })
                TileMapTestUtilities.PlacePlenum(mapCtx, cell);
            TileObjectSo wall = RegisterTile(TileLayer.Turf, "WallInASelection", TileObjectGenericType.Wall);
            PlaceWithoutChecks(mapCtx, wall, a);
            PlaceWithoutChecks(mapCtx, wall, b);
            mapCtx.Map.IsBodyInCell = cell => cell == b + step;
            MapEditorCommandService service = CreateService(mapCtx);

            Assert.IsFalse(service.Execute(new MoveCellsCommand(new[] { a, b }, a, a + step)));
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.Turf, a), "the wall beside the clear cell stays too");
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.Turf, b));
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.Turf, a + step));
        }

        [Test]
        public void MoveCells_WallWithABodyBesideTheTarget_MovesAndUndoes()
        {
            TileMapTestUtilities.MapContext mapCtx = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 from = new(3, 0, 8);
            Vector3 to = new(4, 0, 8);
            TileMapTestUtilities.PlacePlenum(mapCtx, from);
            TileMapTestUtilities.PlacePlenum(mapCtx, to);
            TileObjectSo wall = RegisterTile(TileLayer.Turf, "WallBesideBodyMoved", TileObjectGenericType.Wall);
            PlaceWithoutChecks(mapCtx, wall, from);
            mapCtx.Map.IsBodyInCell = cell => cell == new Vector3(5, 0, 8);
            MapEditorCommandService service = CreateService(mapCtx);

            Assert.IsTrue(service.Execute(new MoveCellsCommand(new[] { from }, from, to)));
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.Turf, from));
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.Turf, to));

            Assert.IsTrue(service.Undo());
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.Turf, from));
            Assert.IsFalse(HasOccupant(mapCtx, TileLayer.Turf, to));
        }

        [Test]
        public void MoveCells_FloorOntoABody_Moves()
        {
            TileMapTestUtilities.MapContext mapCtx = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 from = new(3, 0, 10);
            Vector3 to = new(4, 0, 10);
            TileMapTestUtilities.PlacePlenum(mapCtx, from);
            TileMapTestUtilities.PlacePlenum(mapCtx, to);
            TileObjectSo floor = RegisterTile(TileLayer.Turf, "FloorMovedOntoBody", TileObjectGenericType.Floor);
            PlaceWithoutChecks(mapCtx, floor, from);
            mapCtx.Map.IsBodyInCell = cell => cell == to;
            MapEditorCommandService service = CreateService(mapCtx);

            Assert.IsTrue(service.Execute(new MoveCellsCommand(new[] { from }, from, to)), "a floor under a body is fine");
            Assert.IsTrue(HasOccupant(mapCtx, TileLayer.Turf, to));
        }

        /// <summary>Sets a tile up the way a loaded map does, so the test's setup never trips the build rules.</summary>
        private static void PlaceWithoutChecks(TileMapTestUtilities.MapContext mapCtx, TileObjectSo tile, Vector3 pos) =>
            Assert.IsTrue(mapCtx.Map.PlaceTileObject(tile, pos, Direction.North, skipBuildCheck: true, replaceExisting: false,
                skipAdjacency: true, out GameObject _));

        private static IMapEditorCommand Replace(MapEditorCommandService service, TileObjectSo tile, Vector3 pos) =>
            MapEditorCommandFactory.FromDto(new MapEditorCommandDto
            {
                Kind = MapEditorCommandKind.PlaceTile,
                AssetName = tile.NameString,
                Position = pos,
                Direction = Direction.North,
                ReplaceExisting = true,
            }, service.Context);

        private MapEditorCommandService CreateService(TileMapTestUtilities.MapContext mapCtx)
        {
            var service = new MapEditorCommandService();
            service.Bind(mapCtx.Map, loader: null, mapCtx.Construction);
            service.Context.AssetResolver = name =>
                _assets.TryGetValue(name, out GenericObjectSo asset) ? asset : null;
            return service;
        }

        private TileObjectSo RegisterTile(TileLayer layer, string name, TileObjectGenericType genericType)
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(layer, name);
            so.genericType = genericType;
            _assets[so.NameString] = so;
            return so;
        }

        private static bool HasOccupant(TileMapTestUtilities.MapContext ctx, TileLayer layer, Vector3 pos,
            Direction direction = Direction.North) =>
            ctx.Map.TryGetTileLocation(layer, pos, out ITileLocation location)
            && location.TryGetPlacedObject(out PlacedTileObject placed, direction)
            && placed != null;

        private static string GetOccupantName(TileMapTestUtilities.MapContext ctx, TileLayer layer, Vector3 pos)
        {
            Assert.IsTrue(ctx.Map.TryGetTileLocation(layer, pos, out ITileLocation location));
            Assert.IsTrue(location.TryGetPlacedObject(out PlacedTileObject placed));
            return placed.NameString;
        }
    }
}
