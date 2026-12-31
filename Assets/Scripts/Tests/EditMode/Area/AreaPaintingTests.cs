using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Area;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Electricity;
using SS3D.Systems.Persistence;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using UnityEngine;

namespace EditorTests
{
    public class AreaPaintingTests
    {
        private readonly List<GameObject> _objects = new();
        private TileMapTestUtilities.MapContext _context;
        private AreaRegistry _registry;
        private List<IAreaApcOrigin> _apcs;
        private AreaPaintingService _painting;

        [SetUp]
        public void SetUp()
        {
            TileMapTestUtilities.EnsureTestAssetsRegistered();
            _context = TileMapTestUtilities.CreateContext(_objects);
            _registry = new AreaRegistry();
            _apcs = new List<IAreaApcOrigin>();
            _painting = new AreaPaintingService(_context.Map, _context.Query, _registry, _apcs);
            for (int x = 0; x < 4; x++) TileMapTestUtilities.PlacePlenum(_context, new Vector3(x, 0, 0));
            _registry.Register(new AreaRecord { Id = new AreaId(1), DisplayName = "Engineering", ParentTag = "Engineering" });
            _registry.Register(new AreaRecord { Id = new AreaId(2), DisplayName = "Vault", ParentTag = "Command", DefaultRequiredAccess = new AccessMask(AccessLevel.Armory) });
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects) if (go != null) Object.DestroyImmediate(go);
            _objects.Clear();
        }

        private ushort At(int x)
        {
            _context.Map.TryGetAreaId(new TileCoord(_context.Map.MapId, x, 0), out ushort id);
            return id;
        }

        [Test]
        public void StrokeTransfersMembershipAndUndoesAsOneEdit()
        {
            _context.Map.TrySetAreaId(new TileCoord(_context.Map.MapId, 0, 0), 1);
            Assert.IsTrue(_painting.TryPaint(2, new[] { Vector2Int.zero, Vector2Int.right, Vector2Int.zero }, out var stroke, out string error), error);
            Assert.AreEqual(2, At(0));
            Assert.AreEqual(2, At(1));
            Assert.IsTrue(_painting.HasAuthoredAreas);
            stroke.Undo();
            Assert.AreEqual(1, At(0));
            Assert.AreEqual(0, At(1));
            Assert.IsFalse(_painting.HasAuthoredAreas);
            stroke.Redo();
            Assert.AreEqual(2, At(0));
            Assert.AreEqual(2, At(1));
        }

        [Test]
        public void DeletingLastTileRetiresRoomAndUndoRestoresMetadata()
        {
            _painting.TryPaint(2, new[] { Vector2Int.zero }, out _, out _);
            Assert.IsTrue(_painting.TryPaint(0, new[] { Vector2Int.zero }, out var erase, out _));
            Assert.AreEqual(0, At(0));
            Assert.IsFalse(_registry.TryGet(new AreaId(2), out _));
            erase.Undo();
            Assert.AreEqual(2, At(0));
            Assert.IsTrue(_registry.TryGet(new AreaId(2), out AreaRecord room));
            Assert.AreEqual("Vault", room.DisplayName);
            Assert.AreEqual(new AccessMask(AccessLevel.Armory), room.DefaultRequiredAccess);
            erase.Redo();
            Assert.IsFalse(_registry.TryGet(new AreaId(2), out _));
        }

        // Playtest 2026-12-30: a structure deleted before its room left a room that no stroke could erase.
        [Test]
        public void ARoomWhoseFloorIsGone_IsErased()
        {
            Assert.IsTrue(_painting.TryPaint(2, new[] { Vector2Int.zero, Vector2Int.right }, out _, out _));
            for (int x = 0; x < 2; x++) _context.Map.ClearTileObject(new Vector3(x, 0, 0), TileLayer.Plenum, Direction.North);
            Assert.AreEqual(2, At(0), "The room outlives its floor");

            Assert.IsFalse(_painting.TryPaint(1, new[] { Vector2Int.zero }, out _, out _), "Painting still needs a floor");
            Assert.IsTrue(_painting.TryPaint(0, new[] { Vector2Int.zero }, out var erase, out string error), error);
            Assert.AreEqual(0, At(0));
            Assert.AreEqual(0, At(1), "With no floor left anywhere, one tile erases the whole room");
            Assert.IsFalse(_registry.TryGet(new AreaId(2), out _));

            erase.Undo();
            Assert.AreEqual(2, At(0));
            Assert.AreEqual(2, At(1));
            Assert.IsTrue(_registry.TryGet(new AreaId(2), out _));
        }

        [Test]
        public void AssignCarriesARoomToNewCellsAsOneUndoableStep()
        {
            // The map editor's move: the room leaves cells 0-1 and lands on 2-3, floors under all of them.
            Assert.IsTrue(_painting.TryPaint(2, new[] { Vector2Int.zero, Vector2Int.right }, out _, out _));
            Dictionary<Vector2Int, ushort> moved = new()
            {
                [Vector2Int.zero] = 0,
                [Vector2Int.right] = 0,
                [new Vector2Int(2, 0)] = 2,
                [new Vector2Int(3, 0)] = 2,
            };

            Assert.IsTrue(_painting.TryAssign(moved, out var change));
            Assert.AreEqual(new ushort[] { 0, 0, 2, 2 }, new[] { At(0), At(1), At(2), At(3) });
            Assert.IsTrue(_registry.TryGet(new AreaId(2), out _), "it still has floor, so it stays");

            change.Undo();
            Assert.AreEqual(new ushort[] { 2, 2, 0, 0 }, new[] { At(0), At(1), At(2), At(3) });
            change.Redo();
            Assert.AreEqual(new ushort[] { 0, 0, 2, 2 }, new[] { At(0), At(1), At(2), At(3) });
        }

        [Test]
        public void AssignRetiresARoomLeftWithNoCellsAndUndoRestoresIt()
        {
            Assert.IsTrue(_painting.TryPaint(2, new[] { Vector2Int.zero }, out _, out _));

            Assert.IsTrue(_painting.TryAssign(new Dictionary<Vector2Int, ushort> { [Vector2Int.zero] = 0 }, out var change));
            Assert.AreEqual(0, At(0));
            Assert.IsFalse(_registry.TryGet(new AreaId(2), out _));

            change.Undo();
            Assert.AreEqual(2, At(0));
            Assert.IsTrue(_registry.TryGet(new AreaId(2), out AreaRecord room));
            Assert.AreEqual("Vault", room.DisplayName);
        }

        [Test]
        public void AssignThatChangesNothingIsNoStep()
        {
            Assert.IsTrue(_painting.TryPaint(2, new[] { Vector2Int.zero }, out _, out _));

            Assert.IsFalse(_painting.TryAssign(new Dictionary<Vector2Int, ushort> { [Vector2Int.zero] = 2 }, out var change));
            Assert.IsNull(change);
        }

        [Test]
        public void PartialEraseKeepsRoomAndReplacingLastTileRetiresIt()
        {
            _painting.TryPaint(1, new[] { Vector2Int.zero, Vector2Int.right }, out _, out _);
            _painting.TryPaint(0, new[] { Vector2Int.zero }, out _, out _);
            Assert.IsTrue(_registry.TryGet(new AreaId(1), out _));
            _painting.TryPaint(2, new[] { Vector2Int.right }, out var replacement, out _);
            Assert.IsFalse(_registry.TryGet(new AreaId(1), out _));
            replacement.Undo();
            Assert.IsTrue(_registry.TryGet(new AreaId(1), out _));
            Assert.AreEqual(1, At(1));
        }

        [Test]
        public void EmptyAuthoredMapRetainsItsModeThroughPersistenceAndLegacyMigration()
        {
            _registry.Unregister(new AreaId(1));
            _painting.TryPaint(2, new[] { Vector2Int.zero }, out _, out _);
            _painting.TryPaint(0, new[] { Vector2Int.zero }, out _, out _);
            SavedAreaChunkPayload payload = new() { authored = _painting.HasAuthoredAreas, records = _painting.CaptureRecords() };
            SavedAreaChunkPayload loaded = JsonUtility.FromJson<SavedAreaChunkPayload>(JsonUtility.ToJson(payload));
            Assert.IsTrue(loaded.authored);
            Assert.IsEmpty(loaded.records);
            _painting.RestoreRecords(loaded.records, loaded.authored);
            Assert.IsTrue(_painting.HasAuthoredAreas);
            SavedTileMap legacy = new() { mapName = "Empty authored", hasAuthoredAreas = true, savedAreas = loaded.records };
            var envelope = LegacyTileMapMigrator.BuildEnvelope(legacy, legacy.mapName);
            var areaChunk = envelope.chunks.Single(chunk => chunk.contributorId == AreaPersistenceContributor.ContributorIdValue);
            Assert.IsTrue(JsonUtility.FromJson<SavedAreaChunkPayload>(areaChunk.payloadJson).authored);
        }

        [Test]
        public void AmbienceOverrideSurvivesSaveAndLoad()
        {
            Assert.IsTrue(_registry.TryGet(new AreaId(2), out AreaRecord vault));
            vault.AmbienceProfileId = "morgue";
            _painting.TryPaint(2, new[] { Vector2Int.zero }, out _, out _);

            SavedAreaChunkPayload payload = new() { authored = true, records = _painting.CaptureRecords() };
            SavedAreaChunkPayload loaded = JsonUtility.FromJson<SavedAreaChunkPayload>(JsonUtility.ToJson(payload));
            _painting.RestoreRecords(loaded.records, loaded.authored);

            Assert.IsTrue(_registry.TryGet(new AreaId(2), out AreaRecord restored));
            Assert.AreEqual("morgue", restored.AmbienceProfileId);
        }

        [Test]
        public void LightingOverrideSurvivesSaveAndLoad()
        {
            Assert.IsTrue(_registry.TryGet(new AreaId(2), out AreaRecord vault));
            vault.LightProfileId = LightProfiles.Warm;
            _painting.TryPaint(2, new[] { Vector2Int.zero }, out _, out _);

            SavedAreaChunkPayload payload = new() { authored = true, records = _painting.CaptureRecords() };
            SavedAreaChunkPayload loaded = JsonUtility.FromJson<SavedAreaChunkPayload>(JsonUtility.ToJson(payload));
            _painting.RestoreRecords(loaded.records, loaded.authored);

            Assert.IsTrue(_registry.TryGet(new AreaId(2), out AreaRecord restored));
            Assert.AreEqual(LightProfiles.Warm, restored.LightProfileId);
            Assert.AreEqual(LightProfiles.Warm, restored.EffectiveLightProfileId);
        }

        [Test]
        public void SaveWithoutLightingLoadsAsTheDepartmentDefault()
        {
            SavedAreaRecord legacy = JsonUtility.FromJson<SavedAreaRecord>(
                "{\"id\":5,\"displayName\":\"Tunnel\",\"parentTag\":\"Maintenance\"}");
            _painting.RestoreRecords(new[] { legacy });

            Assert.IsTrue(_registry.TryGet(new AreaId(5), out AreaRecord room));
            Assert.AreEqual(string.Empty, room.LightProfileId);
            Assert.AreEqual(LightProfiles.Sodium, room.EffectiveLightProfileId);
        }

        [Test]
        public void UnknownSavedLightingLoadsAsTheDepartmentDefault()
        {
            _painting.RestoreRecords(new[]
            {
                new SavedAreaRecord { id = 5, displayName = "Bay", parentTag = "Medical", lightProfileId = "disco" },
            });

            Assert.IsTrue(_registry.TryGet(new AreaId(5), out AreaRecord room));
            Assert.AreEqual(LightProfiles.Cold, room.EffectiveLightProfileId);
        }

        [TestCase("ENGINEERING", "Engineering")]
        [TestCase("Civilian", "")]
        [TestCase("eng", "")]
        public void SavedDepartmentLoadsAsAListedOneOrNone(string saved, string expected)
        {
            _painting.RestoreRecords(new[] { new SavedAreaRecord { id = 5, displayName = "Bay", parentTag = saved } });

            Assert.IsTrue(_registry.TryGet(new AreaId(5), out AreaRecord room));
            Assert.AreEqual(expected, room.ParentTag);
        }

        [Test]
        public void CenteringCameraPreservesAngleAndZoom()
        {
            GameObject go = new("Room camera test");
            _objects.Add(go);
            Camera camera = go.AddComponent<Camera>();
            camera.transform.position = new Vector3(0, 10, -10);
            MapEditorSession session = new();
            session.Enter(camera, camera.transform.position);
            try
            {
                // The camera eases toward its targets and orbits a pivot above the ground focus: settle each step,
                // and read the view centre where it crosses the pivot's height.
                session.RotateStep(30);
                session.ZoomStep(4);
                session.Settle();
                Plane pivotHeight = new(Vector3.up, new Vector3(0, MapEditorSession.PivotHeight, 0));
                Ray before = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f));
                Assert.IsTrue(pivotHeight.Raycast(before, out float beforeDistance));
                float orbitDistance = Vector3.Distance(camera.transform.position, before.GetPoint(beforeDistance));
                Quaternion rotation = camera.transform.rotation;
                session.CenterOn(new Vector3(30, 8, 40));
                session.Settle();
                Ray after = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f));
                Assert.IsTrue(pivotHeight.Raycast(after, out float afterDistance));
                Assert.Less(Vector3.Distance(new Vector3(30, MapEditorSession.PivotHeight, 40), after.GetPoint(afterDistance)), 0.001f);
                Assert.Less(Quaternion.Angle(rotation, camera.transform.rotation), 0.001f);
                Assert.AreEqual(orbitDistance, Vector3.Distance(camera.transform.position, after.GetPoint(afterDistance)), 0.001f);
            }
            finally { session.Exit(); }
        }

        [Test]
        public void PaintingSkipsWallsAndSpaceAndRejectsUnknownRoom()
        {
            TileMapTestUtilities.PlaceAirtightWall(_context, Vector3.right);
            Assert.IsTrue(_painting.TryPaint(2, new[] { Vector2Int.zero, Vector2Int.right, new Vector2Int(100, 100) }, out _, out _));
            Assert.AreEqual(2, At(0));
            Assert.AreEqual(0, At(1));
            Assert.IsFalse(_painting.TryPaint(999, new[] { Vector2Int.zero }, out _, out _));
        }

        [Test]
        public void ApcMovesBetweenRoomsAndRemovalPreservesPaintedTiles()
        {
            TestApc apc = new() { OriginTile = new TileCoord(_context.Map.MapId, 0, 0) };
            _apcs.Add(apc);
            Assert.IsTrue(_painting.TryPaint(1, new[] { Vector2Int.zero }, out _, out _));
            Assert.IsTrue(_registry.TryGetApcArea(apc, out AreaId first));
            Assert.AreEqual(1, first.Value);
            Assert.IsTrue(_painting.TryPaint(2, new[] { Vector2Int.zero }, out var transfer, out _));
            Assert.IsTrue(_registry.TryGetApcArea(apc, out AreaId second));
            Assert.AreEqual(2, second.Value);
            transfer.Undo();
            Assert.IsTrue(_registry.TryGetApcArea(apc, out AreaId restored));
            Assert.AreEqual(1, restored.Value);
            _apcs.Clear();
            _painting.RefreshApcLinks();
            Assert.AreEqual(1, At(0));
            Assert.IsTrue(_registry.TryGet(new AreaId(1), out AreaRecord room));
            Assert.IsNull(room.Apc);
        }

        [Test]
        public void StrokeCannotMergeTwoApcsIntoOneRoomAndIsAtomic()
        {
            _apcs.Add(new TestApc { OriginTile = new TileCoord(_context.Map.MapId, 0, 0) });
            _apcs.Add(new TestApc { OriginTile = new TileCoord(_context.Map.MapId, 1, 0) });
            Assert.IsFalse(_painting.TryPaint(2, new[] { Vector2Int.zero, Vector2Int.right }, out _, out string error));
            StringAssert.Contains("one APC", error);
            Assert.AreEqual(0, At(0));
            Assert.AreEqual(0, At(1));
            Assert.IsFalse(_painting.HasAuthoredAreas);
        }

        [Test]
        public void ExistingSharedApcRoomDoesNotBlockStrokesElsewhere()
        {
            // Bug report 6: an APC placed into a room that already had one locked every stroke on the map.
            _context.Map.TrySetAreaId(new TileCoord(_context.Map.MapId, 0, 0), 1);
            _context.Map.TrySetAreaId(new TileCoord(_context.Map.MapId, 1, 0), 1);
            _apcs.Add(new TestApc { OriginTile = new TileCoord(_context.Map.MapId, 0, 0) });
            _apcs.Add(new TestApc { OriginTile = new TileCoord(_context.Map.MapId, 1, 0) });
            Assert.IsTrue(_painting.TryPaint(2, new[] { new Vector2Int(3, 0) }, out _, out string error), error);
            Assert.AreEqual(2, At(3));
            Assert.IsTrue(_painting.TryPaint(2, new[] { Vector2Int.right }, out _, out error), "Splitting the shared room: " + error);
            Assert.AreEqual(2, At(1));
        }

        [Test]
        public void StrokeCannotAddAnotherApcToARoomThatAlreadySharesOne()
        {
            _context.Map.TrySetAreaId(new TileCoord(_context.Map.MapId, 0, 0), 1);
            _context.Map.TrySetAreaId(new TileCoord(_context.Map.MapId, 1, 0), 1);
            for (int x = 0; x < 3; x++) _apcs.Add(new TestApc { OriginTile = new TileCoord(_context.Map.MapId, x, 0) });
            Assert.IsFalse(_painting.TryPaint(1, new[] { new Vector2Int(2, 0) }, out _, out string error));
            StringAssert.Contains("3 in Engineering", error);
            Assert.AreEqual(0, At(2));
        }

        [Test]
        public void AuthoredRoomWithoutApcRoundTripsMetadataAndChunkMembership()
        {
            _painting.TryPaint(2, new[] { Vector2Int.zero, new Vector2Int(3, 0) }, out _, out _);
            SavedTileMap saved = _context.Map.Save();
            saved.savedAreas = _painting.CaptureRecords();
            SavedTileMap decoded = JsonUtility.FromJson<SavedTileMap>(JsonUtility.ToJson(saved));
            Assert.IsTrue(decoded.savedAreas.All(room => room.authored));
            Assert.IsTrue(decoded.savedAreas.All(room => room.noApc));
            TileMap loaded = TileMap.Create("PaintedReload");
            _objects.Add(loaded.gameObject);
            loaded.Load(decoded, invokeMapLoadedEvent: false);
            AreaRegistry registry = new();
            AreaPaintingService restored = new(loaded, new TileQueryService(loaded), registry, new List<IAreaApcOrigin>());
            restored.RestoreRecords(decoded.savedAreas);
            Assert.IsTrue(restored.HasAuthoredAreas);
            Assert.IsTrue(registry.TryGet(new AreaId(2), out AreaRecord room));
            Assert.AreEqual("Vault", room.DisplayName);
            Assert.AreEqual(new AccessMask(AccessLevel.Armory), room.DefaultRequiredAccess);
            loaded.TryGetAreaId(new TileCoord(loaded.MapId, 0, 0), out ushort first);
            loaded.TryGetAreaId(new TileCoord(loaded.MapId, 3, 0), out ushort last);
            Assert.AreEqual(2, first);
            Assert.AreEqual(2, last);
        }

        [Test]
        public void LegacyMetadataKeepsApcDefaultMode()
        {
            SavedAreaRecord legacy = JsonUtility.FromJson<SavedAreaRecord>("{\"id\":1,\"displayName\":\"Legacy room\"}");
            _painting.RestoreRecords(new[] { legacy });
            Assert.IsFalse(_painting.HasAuthoredAreas);
            Assert.IsFalse(legacy.noApc);
        }

        [Test]
        public void CreatedRoomNamesAreNumberedAndAvoidExistingNames()
        {
            Assert.AreEqual("Room 1", _painting.NextRoomName());
            _registry.Register(new AreaRecord { Id = new AreaId(3), DisplayName = "Room 1" });
            Assert.AreEqual("Room 2", _painting.NextRoomName());
            _registry.Register(new AreaRecord { Id = new AreaId(4), DisplayName = "room 2" });
            Assert.AreEqual("Room 3", _painting.NextRoomName());
        }

        [Test]
        public void WallMountedApcUsesFacingRoomEvenWithoutAWall()
        {
            TileObjectSo mount = TileMapTestUtilities.CreateTileSo(TileLayer.WallMountHigh, "MountedApcTest");
            Assert.IsTrue(_context.Map.PlaceTileObject(mount, Vector3.zero, Direction.East,
                skipBuildCheck: true, replaceExisting: false, skipAdjacency: true, out GameObject go));
            TestApc apc = new()
            {
                OriginTile = new TileCoord(_context.Map.MapId, 0, 0), FacingDirection = Direction.East,
                TileObject = go.GetComponent<PlacedTileObject>(),
            };
            _apcs.Add(apc);
            _context.Map.TrySetAreaId(new TileCoord(_context.Map.MapId, 0, 0), 1);
            _context.Map.TrySetAreaId(new TileCoord(_context.Map.MapId, 1, 0), 2);
            _painting.RefreshApcLinks();
            Assert.AreEqual(new TileCoord(_context.Map.MapId, 1, 0), _painting.GetApcMembershipTile(apc));
            Assert.IsTrue(_registry.TryGetApcArea(apc, out AreaId room));
            Assert.AreEqual(2, room.Value);
            Assert.AreEqual(new TileCoord(_context.Map.MapId, 0, 0), apc.OriginTile,
                "Wiring and persistence still use the physical origin.");
        }

        [Test]
        public void LoadingOldAuthoredWallMembershipRemovesPhantomRoom()
        {
            TileMapTestUtilities.PlaceAirtightWall(_context, Vector3.zero);
            _context.Map.TrySetAreaId(new TileCoord(_context.Map.MapId, 0, 0), 1);
            _context.Map.TrySetAreaId(new TileCoord(_context.Map.MapId, 1, 0), 2);
            _painting.RestoreRecords(new[]
            {
                new SavedAreaRecord { id = 1, authored = true, displayName = "APC wall only" },
                new SavedAreaRecord { id = 2, authored = true, noApc = true, displayName = "Room 1" },
            });
            Assert.AreEqual(0, At(0));
            Assert.AreEqual(2, At(1));
            Assert.IsFalse(_registry.TryGet(new AreaId(1), out _));
            Assert.IsTrue(_registry.TryGet(new AreaId(2), out _));
        }

        [Test]
        public void StrokeGeometryIncludesEndpointsAndRejectsOversizedRectangles()
        {
            CollectionAssert.AreEquivalent(new[] { new Vector2Int(-1, -1), new Vector2Int(0, -1), new Vector2Int(-1, 0), Vector2Int.zero },
                MapEditorSubSystem.BuildAreaStroke(Vector2Int.zero, new Vector2Int(-1, -1), true));
            Vector2Int[] line = MapEditorSubSystem.BuildAreaStroke(Vector2Int.zero, new Vector2Int(3, 2), false);
            Assert.AreEqual(Vector2Int.zero, line[0]);
            Assert.AreEqual(new Vector2Int(3, 2), line[line.Length - 1]);
            Assert.IsEmpty(MapEditorSubSystem.BuildAreaStroke(Vector2Int.zero, new Vector2Int(1000, 1000), true));
        }

        private sealed class TestApc : IAreaApcOrigin, IElectricDevice
        {
            public TileCoord OriginTile { get; set; }
            public Direction FacingDirection { get; set; } = Direction.North;
            public PlacedTileObject TileObject { get; set; }
            public string DisplayName => "APC";
            public void SetMultipleApcsInArea(bool value) { }
        }
    }
}
