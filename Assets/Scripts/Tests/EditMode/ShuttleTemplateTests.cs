using EditorTests;
using FishNet.Transporting;
using NUnit.Framework;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Management;
using SS3D.Data.Persistence;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.Commands;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using SS3D.Systems.Tile.MapEditor.UI;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Templates beyond a plain group of tiles: what a shuttle takes of the box round it, the door it docks by, the rooms it
    /// brings, files from before there were shuttles, and what the Templates tool lists and saves.
    /// </summary>
    public sealed class ShuttleTemplateTests
    {
        private const string FirstName = "ZZ template test 1";
        private const string SecondName = "ZZ template test 2";

        private readonly List<GameObject> _instantiated = new();
        private readonly Dictionary<string, GenericObjectSo> _assets = new();
        private TileMapTestUtilities.MapContext _map;
        private MapEditorCommandService _service;
        private FakeRooms _rooms;
        private List<Vector2Int> _box;

        [SetUp]
        public void SetUp()
        {
            _map = TileMapTestUtilities.CreateContext(_instantiated);
            _rooms = new FakeRooms();
            _service = new MapEditorCommandService();
            _service.Bind(_map.Map, loader: null, _map.Construction, rooms: _rooms);
            _service.Context.AssetResolver = name => _assets.TryGetValue(name, out GenericObjectSo asset) ? asset : null;
            Asset("Plenum", TileLayer.Plenum, TileObjectGenericType.Floor);
            Asset("Floor", TileLayer.Turf, TileObjectGenericType.Floor);
            Asset("Wall", TileLayer.Turf, TileObjectGenericType.Wall);
            Asset("ShuttleWindow", TileLayer.Turf, TileObjectGenericType.Wall);
            Asset("Door", TileLayer.Turf, TileObjectGenericType.Door);
            Asset("Table", TileLayer.FurnitureBase, TileObjectGenericType.None);
        }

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
            TileGroupStore.Delete(FirstName, out _);
            TileGroupStore.Delete(SecondName, out _);
        }

        [Test]
        public void AShuttle_LeavesOutTheSpaceRoundIt_AndKeepsAHoleInside()
        {
            Build("#####", "#. .D", "#####");

            TileGroup shuttle = CaptureShuttle();
            Assert.AreEqual(new Vector2Int(5, 3), shuttle.size, "the box was two tiles wider on every side");
            Assert.AreEqual(15, shuttle.cells.Length);
            Assert.AreEqual(TileGroupCellKind.Empty, shuttle.cells.Single(cell => cell.cell == new Vector2Int(2, 1)).kind);

            TileGroup room = TileGroupCapture.Capture(_service.Context, _box, "Room", out string refusal);
            Assert.IsNotNull(room, refusal);
            Assert.AreEqual(new Vector2Int(9, 7), room.size, "a room is the whole box");
        }

        [Test]
        public void ASingleDoorOut_IsTheDockingDoor_WithItsWayOut()
        {
            Build("#####", "#D..D", "#.###", "#.#  ", "###  ");

            TileGroup shuttle = CaptureShuttle();
            Assert.AreEqual(new Vector2Int(4, 3), shuttle.dock.cell, "the door inside is no way out");
            Assert.AreEqual(Direction.East, shuttle.dock.outward);
        }

        [Test]
        public void SeveralDoorsOut_NeedOnePicked_AndNoneIsRefused()
        {
            Build("#####", "D...D", "#####");
            Assert.IsNull(TileGroupCapture.Capture(_service.Context, _box, "Two", out string refusal, TileGroupUse.Shuttle));
            Assert.IsNotEmpty(refusal);

            TileGroup shuttle = CaptureShuttle(new Vector2Int(0, 1));
            Assert.AreEqual(Vector2Int.up, shuttle.dock.cell);
            Assert.AreEqual(Direction.West, shuttle.dock.outward);

            Assert.IsNull(TileGroupCapture.Capture(_service.Context, _box, "Wall", out _, TileGroupUse.Shuttle, null, new Vector2Int(2, 2)),
                "a wall is no door to dock by");
        }

        [Test]
        public void AHullWithoutADoor_IsNotSavedAsAShuttle()
        {
            Build("###", "#.#", "###");
            Assert.IsNull(TileGroupCapture.Capture(_service.Context, _box, "Sealed", out string refusal, TileGroupUse.Shuttle));
            Assert.IsNotEmpty(refusal);
            Assert.IsNotNull(TileGroupCapture.Capture(_service.Context, _box, "Sealed", out _));
        }

        [Test]
        public void APicture_TellsWindowsAndFurnitureApart()
        {
            Build("#W#", "#.D", "###");
            Place("Table", 1, 1);

            TileGroupSummary summary = TileGroupSummary.Of(CaptureShuttle());
            Assert.AreEqual(TileGroupCellKind.Window, summary.KindAt(1, 2));
            Assert.AreEqual(TileGroupCellKind.Object, summary.KindAt(1, 1));
            Assert.AreEqual(TileGroupCellKind.Door, summary.KindAt(2, 1));
            Assert.AreEqual(TileGroupCellKind.Outside, summary.KindAt(3, 1), "beyond the edge");
        }

        [Test]
        public void AShuttle_BringsItsRooms_AndOneForTheRest_AndUndoTakesThemBack()
        {
            Build("#####", "#...D", "#####");
            _rooms.At[new Vector2Int(1, 1)] = 7;
            _rooms.Named[7] = new TileGroupRoom { name = "Cockpit", department = "Command" };
            TileGroup shuttle = CaptureShuttle();
            Assert.AreEqual("Cockpit", shuttle.rooms.Single().name);

            // The pivot of a 5 × 3 group is its middle; a quarter turn takes its west end north.
            Assert.IsTrue(_service.Execute(new PlaceTileGroupCommand("Shuttle", shuttle, new Vector3(30f, 0f, 30f), 1, false)));
            CollectionAssert.AreEqual(new[] { "Cockpit", "Shuttle" }, _rooms.Brought.Select(room => room.name));
            Assert.AreEqual(1, _rooms.Cells[new Vector2Int(30, 31)]);
            Assert.AreEqual(2, _rooms.Cells[new Vector2Int(30, 30)], "floor in no room joins the shuttle's own");
            Assert.AreEqual(2, _rooms.Cells[new Vector2Int(30, 28)], "so does the door");
            Assert.AreEqual(0, _rooms.Cells[new Vector2Int(31, 30)], "a wall is in no room");

            Assert.IsTrue(_service.Undo());
            Assert.AreEqual(1, _rooms.Undone);

            IReadOnlyList<TileGroupRoom> first = _rooms.Brought;
            Assert.IsTrue(_service.Redo());
            Assert.AreEqual(1, _rooms.Redone, "a redo puts the same rooms back");
            Assert.AreSame(first, _rooms.Brought, "and makes no new ones");
        }

        [Test]
        public void ARoomTemplate_BringsNoRooms()
        {
            Build("###", "#.D", "###");
            TileGroup room = TileGroupCapture.Capture(_service.Context, _box, "Room", out _);
            Assert.IsTrue(_service.Execute(new PlaceTileGroupCommand("Room", room, new Vector3(30f, 0f, 30f), 0, false)));
            Assert.IsNull(_rooms.Brought);
        }

        [Test]
        public void AFileFromBeforeShuttles_IsARoomOfNoKind()
        {
            TileGroup old = JsonUtility.FromJson<TileGroup>(
                "{\"name\":\"Old\",\"size\":{\"x\":1,\"y\":1},\"cells\":[{\"cell\":{\"x\":0,\"y\":0},\"kind\":2,\"decal\":0,\"paint\":0}]}");
            TileGroupSummary summary = TileGroupSummary.Of(old);
            Assert.AreEqual(TileGroupUse.Room, summary.Use);
            Assert.AreEqual("General", summary.Kind);
            Assert.IsEmpty(old.rooms);
        }

        [Test]
        public void Kinds_KeepToTheirUse()
        {
            Assert.AreEqual("Mining", TemplateKind.Get(TileGroupUse.Shuttle, "mining").Id);
            Assert.AreEqual("Other", TemplateKind.Get(TileGroupUse.Shuttle, "Medical").Id);
            Assert.AreEqual("General", TemplateKind.Get(TileGroupUse.Room, null).Id);
        }

        [Test]
        public void TheStore_RenamesAndMakesOfficial_WithoutLosingTheFile()
        {
            Assume.That(TileGroupStore.Exists(FirstName) || TileGroupStore.Exists(SecondName), Is.False);
            Build("###", "#.D", "###");
            TileGroup shuttle = TileGroupCapture.Capture(_service.Context, _box, FirstName, out _, TileGroupUse.Shuttle, "Mining");
            Assert.IsTrue(TileGroupStore.Save(shuttle, out string refusal), refusal);

            Assert.IsTrue(TileGroupStore.Rename(FirstName, SecondName, out refusal), refusal);
            Assert.IsNull(TileGroupStore.Load(FirstName));
            Assert.IsTrue(TileGroupStore.SetOfficial(SecondName, true, out refusal), refusal);
            TileGroup official = TileGroupStore.Load(SecondName);
            Assert.IsTrue(official.official);
            Assert.AreEqual("Mining", official.kind);
            Assert.AreEqual(shuttle.dock.cell, official.dock.cell);

            Assert.IsTrue(TileGroupStore.Save(shuttle, out _), "the first name is free again");
            Assert.IsFalse(TileGroupStore.Rename(FirstName, SecondName.ToUpperInvariant(), out _), "that name is taken, in any case");
            Assert.IsTrue(TileGroupStore.SetOfficial(SecondName, false, out refusal), refusal);
            Assert.IsFalse(TileGroupStore.IsOfficial(SecondName));
        }

        [Test]
        public void MakingATemplateUnofficial_NeverWritesOverTheServersOwn()
        {
            Assume.That(TileGroupStore.Exists(FirstName), Is.False);
            Build("###", "#.D", "###");
            TileGroup shuttle = TileGroupCapture.Capture(_service.Context, _box, FirstName, out _, TileGroupUse.Shuttle, "Mining");
            Assert.IsTrue(TileGroupStore.Save(shuttle, out string refusal), refusal);
            Assert.IsTrue(TileGroupStore.SetOfficial(FirstName, true, out refusal), refusal);
            shuttle.kind = "Cargo";
            LocalStorage.SaveObject(PersistencePaths.TileGroups + "/" + FirstName, shuttle, overwrite: true);

            Assert.IsFalse(TileGroupStore.SetOfficial(FirstName, false, out refusal));
            StringAssert.Contains(FirstName, refusal);
            Assert.IsTrue(TileGroupStore.IsOfficial(FirstName), "it stays where it was");

            Assert.IsTrue(TileGroupStore.Delete(FirstName, out _));
            Assert.AreEqual("Cargo", TileGroupStore.Load(FirstName).kind, "the server's own is untouched");
        }

        [Test]
        public void TheDock_ListsTheOpenTab_AndASearchCoversBoth()
        {
            MapEditorTileGroups model = Listed(Template("Bar", TileGroupUse.Room, "Service"), Template("Barge", TileGroupUse.Shuttle, "Cargo"),
                Template("Brig", TileGroupUse.Room, "Security"));
            CollectionAssert.AreEqual(new[] { "Bar", "Brig" }, model.Shown().Select(shown => shown.Name));

            model.Browse(TileGroupUse.Room, "Security");
            Assert.AreEqual("Brig", model.Shown().Single().Name);

            model.SetSearch("bar");
            CollectionAssert.AreEqual(new[] { "Bar", "Barge" }, model.Shown().Select(shown => shown.Name));
        }

        [Test]
        public void ASave_OpensItsTab_AndClosesTheForm()
        {
            MapEditorTileGroups model = Listed(Template("Bar", TileGroupUse.Room, "Service"));
            model.DraftFrom(new[] { Vector2Int.zero, Vector2Int.right });
            Assert.IsNotNull(model.Draft);

            model.HandleList(new TileGroupListReply { Notice = string.Empty }, Channel.Reliable);
            Assert.IsNotNull(model.Draft, "refused: the form stays");

            model.HandleList(new TileGroupListReply { Groups = new[] { Template("Pod", TileGroupUse.Shuttle, "Evacuation") }, Saved = "Pod" }, Channel.Reliable);
            Assert.IsNull(model.Draft);
            Assert.AreEqual(TileGroupUse.Shuttle, model.Use);
        }

        [Test]
        public void AShuttlesForm_WaitsForItsDoor_AndIgnoresLateAnswers()
        {
            TemplateDraft draft = new(TileGroupUse.Shuttle, "Mining", null);
            draft.Ask(2);
            TileGroupPreviewReply two = new()
            {
                Id = 2, Template = new TileGroupSummary { Kinds = new byte[1] }, Doors = new[] { Vector2Int.zero, Vector2Int.one },
            };
            Assert.IsFalse(draft.Answer(new TileGroupPreviewReply { Id = 1 }));
            Assert.IsTrue(draft.Answer(two));
            Assert.IsFalse(draft.IsReady);
            Assert.IsFalse(draft.PickDoor(Vector2Int.up));
            Assert.IsTrue(draft.PickDoor(Vector2Int.one));
            Assert.IsTrue(draft.IsReady);

            draft.Ask(3);
            draft.Answer(new TileGroupPreviewReply { Id = 3, Template = two.Template, Doors = new[] { Vector2Int.left } });
            Assert.AreEqual(Vector2Int.left, draft.Dock, "the picked door is no longer in the box, and the only one left is taken");
        }

        [Test]
        public void TheTemplatesTool_TakesTheInputFromTheTabBehindIt()
        {
            MapEditorViewModel model = new();
            model.OpenSubTab(MapEditorSubcategory.Rooms);
            Assert.IsTrue(model.IsRoomCategory);
            model.SetTool(MapEditorTool.Templates);
            Assert.IsFalse(model.IsRoomCategory);
        }

        private static TileGroupSummary Template(string name, TileGroupUse use, string kind) =>
            new() { Name = name, Use = use, Kind = kind, Size = Vector2Int.one, Kinds = new byte[1] };

        private static MapEditorTileGroups Listed(params TileGroupSummary[] templates)
        {
            MapEditorTileGroups model = new();
            model.HandleList(new TileGroupListReply { Groups = templates }, Channel.Reliable);
            return model;
        }

        /// <summary>Rows from the north, the last one at y 0: # wall, W window, D door, . floor, space nothing.</summary>
        private void Build(params string[] rows)
        {
            for (int row = 0; row < rows.Length; row++)
            {
                for (int x = 0; x < rows[row].Length; x++)
                {
                    if (rows[row][x] == ' ')
                        continue;

                    int y = rows.Length - 1 - row;
                    Place("Plenum", x, y);
                    Place(rows[row][x] switch { '#' => "Wall", 'W' => "ShuttleWindow", 'D' => "Door", _ => "Floor" }, x, y);
                }
            }

            _box = MapEditorBox(new Vector2Int(-2, -2), new Vector2Int(rows.Max(row => row.Length) + 1, rows.Length + 1));
        }

        private static List<Vector2Int> MapEditorBox(Vector2Int from, Vector2Int to)
        {
            HashSet<Vector2Int> cells = new();
            MapEditorPlacementRules.AddRectangle(cells, from, to);
            return cells.ToList();
        }

        private TileGroup CaptureShuttle(Vector2Int? dock = null)
        {
            TileGroup group = TileGroupCapture.Capture(_service.Context, _box, "Shuttle", out string refusal, TileGroupUse.Shuttle, "Other", dock);
            Assert.IsNotNull(group, refusal);
            return JsonUtility.FromJson<TileGroup>(JsonUtility.ToJson(group));
        }

        private void Asset(string name, TileLayer layer, TileObjectGenericType type)
        {
            TileObjectSo tile = TileMapTestUtilities.CreateTileSo(layer, name);
            tile.genericType = type;
            _assets[name] = tile;
        }

        private void Place(string name, int x, int y) =>
            Assert.IsTrue(_map.Construction.TryPlaceTile((TileObjectSo)_assets[name], new Vector3(x, 0f, y), Direction.North,
                replaceExisting: false, skipBuildCheck: true).Success, $"{name} at {x}, {y}");

        private sealed class FakeRooms : IMapEditorRooms
        {
            public bool IsAuthored => true;
            public Dictionary<Vector2Int, ushort> At { get; } = new();
            public Dictionary<ushort, TileGroupRoom> Named { get; } = new();
            public IReadOnlyList<TileGroupRoom> Brought { get; private set; }
            public IReadOnlyDictionary<Vector2Int, ushort> Cells { get; private set; }
            public int Undone { get; private set; }
            public int Redone { get; private set; }

            public ushort RoomAt(Vector2Int cell) => At.TryGetValue(cell, out ushort room) ? room : (ushort)0;

            public IRoomMembershipChange Assign(IReadOnlyDictionary<Vector2Int, ushort> rooms) => null;

            public bool TryDescribe(ushort room, out TileGroupRoom described) => Named.TryGetValue(room, out described);

            public IRoomMembershipChange Bring(IReadOnlyList<TileGroupRoom> rooms, IReadOnlyDictionary<Vector2Int, ushort> cells)
            {
                Brought = rooms;
                Cells = cells;
                return new Change(this);
            }

            private sealed class Change : IRoomMembershipChange
            {
                private readonly FakeRooms _owner;

                public Change(FakeRooms owner) => _owner = owner;

                public void Undo() => _owner.Undone++;

                public void Redo() => _owner.Redone++;
            }
        }
    }
}
