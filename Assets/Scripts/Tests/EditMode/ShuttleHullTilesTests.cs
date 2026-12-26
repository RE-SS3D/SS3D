using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Construction;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections.DualGrid;
using SS3D.Tests.EditMode;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>What a tile draws or closes by the tiles beside it is the same on a turned shuttle as on the station.</summary>
    public sealed class ShuttleHullTilesTests
    {
        private const int ShuttleId = 4;
        private const float Yaw = 37f;

        private static readonly Vector3 Cell = new(5f, 0f, 5f);

        private readonly List<Object> _objects = new();
        private TileMapTestUtilities.MapContext _station;
        private TileMapTestUtilities.MapContext _aboard;
        private TileSubSystem _tiles;

        [SetUp]
        public void SetUp()
        {
            Transform root = new GameObject("ShuttleRoot").transform;
            root.SetPositionAndRotation(new Vector3(100f, 0f, 40f), Quaternion.Euler(0f, Yaw, 0f));
            GameObject host = new("Tiles");
            _tiles = host.AddComponent<TileSubSystem>();
            TileMap station = TileMap.Create("station");
            TileMap shuttle = TileMap.Create("shuttle", ShuttleId, new MapFrame(root));
            _objects.AddRange(new Object[] { host, station.gameObject, shuttle.gameObject, root.gameObject });
            typeof(TileSubSystem).GetField("_currentMap", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(_tiles, station);
            _tiles.Maps.Add(station);
            _tiles.Maps.Add(shuttle);
            SubSystems.Register(_tiles);
            var query = new TileQueryService(station, _tiles.Maps);
            var construction = new ConstructionService(station, query, _tiles.Maps);
            _station = new TileMapTestUtilities.MapContext(station, query, construction);
            _aboard = new TileMapTestUtilities.MapContext(shuttle, query, (ConstructionService)construction.On(ShuttleId));
        }

        [TearDown]
        public void TearDown()
        {
            SubSystems.Unregister(_tiles);
            foreach (Object obj in _objects)
                Object.DestroyImmediate(obj);
            _objects.Clear();
        }

        [Test]
        public void AHullWall_FacesOutside_WhereTheShuttleEnds()
        {
            byte run = (1 << (int)Direction.East) | (1 << (int)Direction.West);
            foreach (TileMapTestUtilities.MapContext context in new[] { _station, _aboard })
            {
                for (int x = -1; x <= 1; x++)
                {
                    TileMapTestUtilities.PlacePlenum(context, Cell + new Vector3(x, 0f, 0f));
                    TileMapTestUtilities.PlacePlenum(context, Cell + new Vector3(x, 0f, -1f));
                }

                PlacedTileObject wall = Turf(context, ShuttleHullRules.Wall, Cell);

                Assert.AreEqual(0b1001, DualGridOutside.CornersOf(context.Map, wall, run, false),
                    $"map {context.Map.MapId}: only its north side is open to space");
            }
        }

        [Test]
        public void AGrille_LooksForTheWindowOverIt_OnItsOwnMap()
        {
            foreach (TileMapTestUtilities.MapContext context in new[] { _station, _aboard })
            {
                PlacedTileObject grille = Grille(context, Cell);
                PlacedTileObject beside = Grille(context, Cell + Vector3.right);
                var rule = new GrilleConnectionRule(context.Map);
                Assert.IsTrue(rule.IsConnected(grille, beside), $"map {context.Map.MapId}: bare grilles join");

                Turf(context, GlassPanelRules.ShuttleWindow, Cell);
                Turf(context, GlassPanelRules.GlassPanel, Cell + Vector3.right);

                Assert.IsFalse(rule.IsConnected(grille, beside), $"map {context.Map.MapId}: under a hull window it leaves the station's alone");
            }
        }

        [Test]
        public void APane_ClosesAndFacesItsOwnSideOfTheTurnedTile()
        {
            TileMapTestUtilities.PlacePlenum(_aboard, Cell);
            TileObjectSo pane = TileMapTestUtilities.CreateTileSo(TileLayer.GlassPane, GlassPaneRules.AssetName);
            pane.genericType = TileObjectGenericType.None;

            PlaceResult result = _aboard.Construction.TryPlaceTile(pane, Cell, Direction.East, replaceExisting: false);

            Assert.IsTrue(result.Success);
            Assert.IsTrue(_aboard.Query.TryGetOccupancy(TileCoord.At(Cell, ShuttleId), out TileOccupancy aboard));
            Assert.AreEqual(GlassPaneRules.Edge(Direction.East), aboard.PaneEdges);
            Assert.IsFalse(_aboard.Query.TryGetOccupancy(TileCoord.At(Cell, TileMapRegistry.StationId), out TileOccupancy station) && station.PaneEdges != 0,
                "it closed the station's tile of the same coordinates too");
            Assert.Less(Quaternion.Angle(Quaternion.Euler(0f, Yaw + 90f, 0f), result.Instance.transform.rotation), 0.1f);
        }

        [Test]
        public void AMountOnAHullWall_ComesInToItsFace_AlongTheTurnedTile()
        {
            DualGridWallKit kit = ScriptableObject.CreateInstance<DualGridWallKit>();
            _objects.Add(kit);
            kit.EditorSetFaceDepth(0.164f);
            GameObject prefab = new("ShuttleHullTilesWall");
            _objects.Add(prefab);
            prefab.AddComponent<PlacedTileObject>();
            typeof(DualGridWallConnector).GetField("_kit", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(prefab.AddComponent<DualGridWallConnector>(), kit);
            prefab.SetActive(false);
            TileObjectSo wall = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "DualGridSteelWall", prefab, "shuttle-hull-tiles-wall");
            wall.genericType = TileObjectGenericType.Wall;
            TileMapTestUtilities.PlacePlenum(_aboard, Cell);
            Assert.IsTrue(_aboard.Map.PlaceTileObject(wall, Cell, Direction.North, true, false, true, out _));

            GameObject mount = new("Mount");
            _objects.Add(mount);
            mount.transform.SetParent(_aboard.Map.Frame.Root);
            mount.transform.SetPositionAndRotation(_aboard.Map.Frame.ToWorld(Cell), Quaternion.Euler(0f, Yaw + 90f, 0f));
            WallMountStandoff standoff = mount.AddComponent<WallMountStandoff>();
            typeof(WallMountStandoff).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(standoff, null);

            Vector3 stands = _aboard.Map.Frame.ToMap(mount.transform.position);
            Assert.AreEqual(Cell.x - (WallMountStandoff.ClassicFaceDepth - kit.FaceDepth), stands.x, 1e-3f);
            Assert.AreEqual(Cell.z, stands.z, 1e-3f);
        }

        private static PlacedTileObject Turf(TileMapTestUtilities.MapContext context, string name, Vector3 cell)
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, name);
            so.genericType = TileObjectGenericType.Wall;
            return Built(context, so, cell);
        }

        private static PlacedTileObject Grille(TileMapTestUtilities.MapContext context, Vector3 cell)
        {
            PlacedTileObject grille = Built(context, TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, "Grille"), cell);
            grille.gameObject.AddComponent<DualGridGrilleConnector>();
            return grille;
        }

        private static PlacedTileObject Built(TileMapTestUtilities.MapContext context, TileObjectSo so, Vector3 cell)
        {
            Assert.IsTrue(context.Map.PlaceTileObject(so, cell, Direction.North, true, false, true, out GameObject built));
            return built.GetComponent<PlacedTileObject>();
        }
    }
}
