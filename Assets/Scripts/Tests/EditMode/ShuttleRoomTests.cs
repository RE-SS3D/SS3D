using EditorTests;
using NUnit.Framework;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Area;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.Commands;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The rooms a shuttle template carries, on the area system itself: everything set on them is saved and placed again, a
    /// shuttle placed over itself keeps their names, and edits made after placing one survive undo and redo.
    /// </summary>
    public sealed class ShuttleRoomTests
    {
        private static readonly Vector2Int Aboard = new(30, 30);

        private readonly List<GameObject> _instantiated = new();
        private readonly Dictionary<string, GenericObjectSo> _assets = new();
        private AreaSubSystem _areas;
        private MapEditorCommandService _service;

        [SetUp]
        public void SetUp()
        {
            TileMapTestUtilities.EnsureTestAssetsRegistered();
            TileMapTestUtilities.MapContext map = TileMapTestUtilities.CreateContext(_instantiated);
            GameObject holder = new("Areas");
            _instantiated.Add(holder);
            FishNet.Object.NetworkObject networkObject = holder.AddComponent<FishNet.Object.NetworkObject>();
            _areas = holder.AddComponent<AreaSubSystem>();
            PrivateFields.Set(_areas, "_networkObjectCache", networkObject);
            TileMapRegistry maps = new();
            maps.Add(map.Map);
            PrivateFields.Set(_areas, "_map", map.Map);
            PrivateFields.Set(_areas, "_maps", maps);
            PrivateFields.Set(_areas, "_query", map.Query);
            AreaRegistry registry = (AreaRegistry)PrivateFields.Get(_areas, "_registry");
            PrivateFields.Set(_areas, "_painting", new AreaPaintingService(map.Map, map.Query, registry, new List<IAreaApcOrigin>()));

            _service = new MapEditorCommandService();
            _service.Bind(map.Map, loader: null, map.Construction, rooms: new MapEditorRooms(_areas, map.Map));
            _service.Context.AssetResolver = name => _assets.TryGetValue(name, out GenericObjectSo asset) ? asset : null;
            Asset("Plenum", TileLayer.Plenum, TileObjectGenericType.Floor);
            Asset("Floor", TileLayer.Turf, TileObjectGenericType.Floor);
            Asset("Wall", TileLayer.Turf, TileObjectGenericType.Wall);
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
        }

        [TestCase(true)]
        [TestCase(false)]
        public void EverythingSetOnARoom_IsSavedAndPlacedAgain(bool needsNoPower)
        {
            Place(Shuttle(new TileGroupRoom { name = "Cockpit" }));
            AreaRecord made = RoomAboard();
            Assert.IsTrue(made.NeedsNoPower, "a file that doesn't say needs none");
            made.ParentTag = "Command";
            made.AmbienceProfileId = "station";
            made.LightProfileId = "cold";
            made.DefaultRequiredAccess = new AccessMask(AccessLevel.Armory);
            made.NeedsNoPower = needsNoPower;
            made.AiAccess = AreaAiAccess.Hidden;

            Assert.IsTrue(_service.Context.Rooms.TryDescribe(made.Id.Value, out TileGroupRoom saved));
            saved = JsonUtility.FromJson<TileGroupRoom>(JsonUtility.ToJson(saved));
            Assert.IsTrue(_service.Undo());
            Place(Shuttle(saved));

            AreaRecord placed = RoomAboard();
            Assert.AreNotSame(made, placed);
            Assert.AreEqual("Cockpit", placed.DisplayName);
            Assert.AreEqual("Command", placed.ParentTag);
            Assert.AreEqual("station", placed.AmbienceProfileId);
            Assert.AreEqual("cold", placed.LightProfileId);
            Assert.AreEqual(new AccessMask(AccessLevel.Armory), placed.DefaultRequiredAccess);
            Assert.AreEqual(needsNoPower, placed.NeedsNoPower);
            Assert.AreEqual(AreaAiAccess.Hidden, placed.AiAccess);
        }

        [Test]
        public void PlacedOverItself_ItKeepsItsRoomsName_AndASecondOneIsNumbered()
        {
            TileGroup shuttle = Shuttle(new TileGroupRoom { name = "Cockpit" });
            Place(shuttle);
            AreaRecord first = RoomAboard();
            Place(shuttle);
            Assert.AreNotSame(first, RoomAboard());
            Assert.AreEqual("Cockpit", RoomAboard().DisplayName);

            Assert.IsTrue(_service.Execute(new PlaceTileGroupCommand("Shuttle", shuttle, new Vector3(40f, 0f, 30f), 0, false)));
            Assert.AreEqual("Cockpit 2", RoomAt(new Vector2Int(40, 30)).DisplayName);

            Assert.IsTrue(_service.Undo());
            Assert.IsTrue(_service.Undo());
            Assert.AreSame(first, RoomAboard(), "undo brings back the room it replaced");
        }

        [Test]
        public void ItsOwnRooms_NeverNumberEachOther()
        {
            TileGroup shuttle = Shuttle(new TileGroupRoom { name = "Room 2" });
            shuttle.rooms = new[] { shuttle.rooms[0], new TileGroupRoom { name = "Room 1" } };
            Place(shuttle);
            Assert.AreEqual("Room 2", RoomAboard().DisplayName);
        }

        [Test]
        public void EditingARoomOfAPlacedShuttle_SurvivesUndoAndRedoOfBoth()
        {
            Place(Shuttle(new TileGroupRoom { name = "Cockpit" }));
            AreaRecord room = RoomAboard();
            Assert.IsTrue(_service.Execute(new EditAreaPropertiesCommand(_areas, room, "Bridge", "Command", "", "", 0, true, AreaAiAccess.OffLimits)));

            Assert.IsTrue(_service.Undo());
            Assert.AreEqual("Cockpit", room.DisplayName);
            Assert.AreEqual(AreaAiAccess.Normal, room.AiAccess);
            Assert.IsTrue(_service.Undo());
            Assert.AreEqual(0, _service.Context.Rooms.RoomAt(Aboard));

            Assert.IsTrue(_service.Redo());
            Assert.AreEqual("Cockpit", RoomAboard().DisplayName);
            Assert.IsTrue(_service.Redo());
            Assert.AreSame(room, RoomAboard());
            Assert.AreEqual("Bridge", RoomAboard().DisplayName);
            Assert.AreEqual("Command", RoomAboard().ParentTag);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FloorInAShuttlesHole_KeepsItsRoom_OnlyWhenItStays(bool keepUnderEmpty)
        {
            TileGroup shuttle = Shuttle(new TileGroupRoom { name = "Cockpit" });
            shuttle.size = new Vector2Int(2, 1);
            shuttle.cells = new[] { shuttle.cells[0], new TileGroupCell { cell = Vector2Int.right, kind = TileGroupCellKind.Empty } };
            Vector2Int hole = TileGroup.TurnAt(shuttle.size, Aboard, 0).Cell(Vector2Int.right);
            Assert.IsTrue(_service.Execute(new PlaceTileGroupCommand("Lobby", Shuttle(new TileGroupRoom { name = "Lobby" }),
                new Vector3(hole.x, 0f, hole.y), 0, false)));
            ushort lobby = _service.Context.Rooms.RoomAt(hole);
            Assert.AreNotEqual(0, lobby);

            Assert.IsTrue(_service.Execute(new PlaceTileGroupCommand("Shuttle", shuttle, new Vector3(Aboard.x, 0f, Aboard.y), 0, keepUnderEmpty)));

            Assert.AreEqual(keepUnderEmpty ? lobby : 0, _service.Context.Rooms.RoomAt(hole));
        }

        [Test]
        public void ARefusedRedo_StaysNext_SoLaterStepsStillFindTheRoom()
        {
            TileGroup shuttle = Shuttle(new TileGroupRoom { name = "Cockpit" });
            shuttle.tiles = new[] { Saved("Plenum"), Saved("Wall") };
            Place(shuttle);
            AreaRecord room = RoomAboard();
            Assert.IsTrue(_service.Execute(new EditAreaPropertiesCommand(_areas, room, "Bridge", "", "", "", 0, true, AreaAiAccess.OffLimits)));
            Assert.IsTrue(_service.Undo());
            Assert.IsTrue(_service.Undo());

            _service.Context.Map.IsBodyInCell = _ => true;
            for (int i = 0; i < 2; i++)
            {
                Assert.IsFalse(_service.Redo());
                Assert.AreEqual(2, _service.RedoDepth);
                Assert.AreEqual(BuildFailMessages.Format(BuildFailReason.BodyInTheWay), _service.RedoRefusal);
            }

            _service.Context.Map.IsBodyInCell = _ => false;
            Assert.IsTrue(_service.Redo());
            Assert.IsNull(_service.RedoRefusal);
            Assert.IsTrue(_service.Redo());
            Assert.AreSame(room, RoomAboard());
            Assert.AreEqual("Bridge", room.DisplayName);
        }

        private void Place(TileGroup shuttle) =>
            Assert.IsTrue(_service.Execute(new PlaceTileGroupCommand("Shuttle", shuttle, new Vector3(Aboard.x, 0f, Aboard.y), 0, false)));

        private AreaRecord RoomAboard() => RoomAt(Aboard);

        private AreaRecord RoomAt(Vector2Int cell)
        {
            Assert.IsTrue(_areas.TryGetArea(new AreaId(_service.Context.Rooms.RoomAt(cell)), out AreaRecord room), $"a room at {cell}");
            return room;
        }

        /// <summary>One tile of floor, in <paramref name="room"/>.</summary>
        private static TileGroup Shuttle(TileGroupRoom room) => new()
        {
            name = "Shuttle",
            use = TileGroupUse.Shuttle,
            size = Vector2Int.one,
            rooms = new[] { room },
            cells = new[] { new TileGroupCell { kind = TileGroupCellKind.Floor, room = 1 } },
            tiles = new[] { Saved("Plenum"), Saved("Floor") },
        };

        private static SavedPlacedTileObject Saved(string name) => new() { tileObjectSOName = name, dir = Direction.North };

        private void Asset(string name, TileLayer layer, TileObjectGenericType type)
        {
            TileObjectSo tile = TileMapTestUtilities.CreateTileSo(layer, name);
            tile.genericType = type;
            _assets[name] = tile;
        }
    }
}
