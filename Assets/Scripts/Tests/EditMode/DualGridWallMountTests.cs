using System.Collections.Generic;
using System.Reflection;
using EditorTests;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Construction;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections.DualGrid;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Wall mounts on the experimental dual-grid walls (owner, 2026-12-05): glass takes only lights, the high mounts (no
    /// APC, alarm, switch, mirror or poster, which are all low mounts), and a mount on a dual-grid wall comes in to its
    /// thinner face and, being a light, down to the height of a classic wall, which dual-grid walls are.
    /// </summary>
    public sealed class DualGridWallMountTests
    {
        private static readonly Vector3 Cell = new(20, 0, 20);

        private readonly List<GameObject> _objects = new();
        private readonly List<Object> _assets = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = _objects.Count - 1; i >= 0; i--)
            {
                if (_objects[i] != null)
                    Object.DestroyImmediate(_objects[i]);
            }

            foreach (Object asset in _assets)
            {
                if (asset != null)
                    Object.DestroyImmediate(asset);
            }

            _objects.Clear();
            _assets.Clear();
        }

        [TestCase(GlassPanelRules.GlassPanel)]
        [TestCase(GlassPanelRules.ShuttleWindow)]
        [TestCase("DualGridSteelWindow")]
        [TestCase(WindowFrameRules.Frame)]
        public void GlassWalls_TakeLightsButNoLowMounts(string wallName)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Cell);
            Assert.IsTrue(context.Map.PlaceTileObject(Wall(wallName), Cell, Direction.North, true, false, false, out _));

            BuildFailReason[] light = context.Map.EvaluateBuild(Mount("LightTubeFixture", TileLayer.WallMountHigh), Cell, Direction.East, false);
            BuildFailReason[] apc = context.Map.EvaluateBuild(Mount("APC", TileLayer.WallMountLow), Cell, Direction.East, false);

            CollectionAssert.DoesNotContain(light, BuildFailReason.NoLowMountOnWindow, "A light goes on the glass");
            CollectionAssert.Contains(apc, BuildFailReason.NoLowMountOnWindow, "An APC doesn't");
        }

        [Test]
        public void MountOnADualGridWall_ComesInToItsFace_AndALightComesDown()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Cell);
            DualGridWallKit kit = ScriptableObject.CreateInstance<DualGridWallKit>();
            _assets.Add(kit);
            kit.EditorSetFaceDepth(0.164f);
            Assert.IsTrue(context.Map.PlaceTileObject(DualGridWall(kit), Cell, Direction.North, true, false, true, out _));
            TileSubSystem tiles = RegisterTiles(context.Map);
            try
            {
                (Transform light, Transform visual) = Light(Cell, Direction.East);

                Refresh(light);

                float inset = WallMountStandoff.ClassicFaceDepth - kit.FaceDepth;
                Assert.AreEqual(Cell.x - inset, light.position.x, 1e-4f, "The light meets the thinner face");
                Assert.AreEqual(ShortWallHeight, visual.localPosition.y, 1e-4f, "and sits at a classic wall's height");
            }
            finally
            {
                SubSystems.Unregister(tiles);
            }
        }

        [Test]
        public void LightUpFirst_ComesInAndDown_WhenTheClientMapGetsItsWall()
        {
            // A remote client or late joiner: the light can spawn before its wall's PlacedTileObject reaches the client's map,
            // and a reinforced dual-grid wall has no WallPanels to refresh the light once it does.
            TileMapTestUtilities.MapContext server = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.MapContext client = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(server, Cell);
            DualGridWallKit kit = ScriptableObject.CreateInstance<DualGridWallKit>();
            _assets.Add(kit);
            kit.EditorSetFaceDepth(0.164f);
            Assert.IsTrue(server.Map.PlaceTileObject(DualGridWall(kit), Cell, Direction.North, true, false, true, out GameObject wall));
            TileSubSystem tiles = RegisterTiles(client.Map);
            try
            {
                (Transform light, Transform visual) = Light(Cell, Direction.East);
                Refresh(light);
                Assert.AreEqual(Cell.x, light.position.x, 1e-4f, "No wall on the client's map yet");

                client.Map.AddClientPlacedObject(wall.GetComponent<PlacedTileObject>());

                float inset = WallMountStandoff.ClassicFaceDepth - kit.FaceDepth;
                Assert.AreEqual(Cell.x - inset, light.position.x, 1e-4f, "The light meets the thinner face once the wall arrives");
                Assert.AreEqual(ShortWallHeight, visual.localPosition.y, 1e-4f, "and comes down to a classic wall's height");
            }
            finally
            {
                SubSystems.Unregister(tiles);
            }
        }

        [Test]
        public void MountOnAClassicWall_StaysAsModelled()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Cell);
            Assert.IsTrue(context.Map.PlaceTileObject(Wall("SteelWall"), Cell, Direction.North, true, false, true, out _));
            TileSubSystem tiles = RegisterTiles(context.Map);
            try
            {
                (Transform light, Transform visual) = Light(Cell, Direction.East);

                Refresh(light);

                Assert.AreEqual(Cell.x, light.position.x, 1e-4f);
                Assert.AreEqual(ClassicWallHeight.Enabled ? ShortWallHeight : VisualHeight,
                    visual.localPosition.y, 1e-4f, "Only the player's Classic walls setting lowers it");
            }
            finally
            {
                SubSystems.Unregister(tiles);
            }
        }

        [TestCase(WallPanelKind.Metal, 0.314f)]
        [TestCase(WallPanelKind.Wood, 0.237f)]
        public void MountOnAPanelledDualGridWall_StandsOnThePanelDrawnThere(WallPanelKind panel, float surface)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Cell);
            DualGridWallKit kit = ScriptableObject.CreateInstance<DualGridWallKit>();
            _assets.Add(kit);
            kit.EditorSetFaceDepth(0.164f);
            kit.EditorSetPanel(DualGridPanelStyle.Steel, DualGridQuarter.EdgeN, null, EastPanel(0.314f));
            kit.EditorSetPanel(DualGridPanelStyle.Wood, DualGridQuarter.EdgeN, null, EastPanel(0.237f));
            Assert.IsTrue(context.Map.PlaceTileObject(DualGridWall(kit), Cell, Direction.North, true, false, true, out _));
            TileSubSystem tiles = RegisterTiles(context.Map);
            TileCoord cell = new(context.Map.MapId, new Vector2Int((int)Cell.x, (int)Cell.z));
            GameObject panelled = new("EditModePanels");
            _objects.Add(panelled);
            WallPanels panels = panelled.AddComponent<WallPanels>();
            panels.ServerSetSides(WallPanelSides.With(0, 0b0010, panel));
            WallPanelSides.Register(cell, panels);
            try
            {
                (Transform mount, _) = Light(Cell, Direction.East);

                Refresh(mount);

                Assert.AreEqual(Cell.x + surface - WallMountStandoff.ClassicFaceDepth, mount.position.x, 1e-3f,
                    "A poster nearer than the panel's surface is hidden inside it");
            }
            finally
            {
                WallPanelSides.Unregister(cell, panels);
                SubSystems.Unregister(tiles);
            }
        }

        // Guards: the shipped kit's panels are where mounts are told they are
        [Test]
        public void SteelWallKit_KnowsHowFarItsPanelsReach()
        {
            DualGridWallKit kit = UnityEditor.AssetDatabase.LoadAssetAtPath<DualGridWallKit>(
                "Assets/Content/Data/TileMap/DualGridWallKits/DualGridSteelWallKit.asset");

            Assert.AreEqual(0.314f, kit.PanelDepth(DualGridPanelStyle.Steel), 0.002f);
            Assert.AreEqual(0.237f, kit.PanelDepth(DualGridPanelStyle.Wood), 0.002f);
            Assert.AreEqual(0f, kit.PanelDepth(DualGridPanelStyle.None));
        }

        // ------------------------------------------------------------------ helpers

        private const float VisualHeight = 2.3f;
        private const float ShortWallHeight = 1.7f;

        /// <summary>A panel shell whose east face stands <paramref name="surface"/> from the wall's centre.</summary>
        private Mesh EastPanel(float surface)
        {
            Mesh mesh = new()
            {
                vertices = new Vector3[] { new(surface, 0.4f, 0f), new(surface, 1.9f, 0f), new(surface - 0.12f, 0.4f, 0.5f) },
                triangles = new[] { 0, 1, 2 },
            };
            mesh.RecalculateBounds();
            _assets.Add(mesh);
            return mesh;
        }

        private static TileObjectSo Wall(string name)
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, name);
            so.genericType = TileObjectGenericType.Wall;
            so.specificType = TileObjectSpecificType.Steel;
            return so;
        }

        private static TileObjectSo Mount(string name, TileLayer layer)
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(layer, name);
            so.genericType = TileObjectGenericType.None;
            return so;
        }

        private TileObjectSo DualGridWall(DualGridWallKit kit)
        {
            GameObject prefab = new("EditModeDualGridWallPrefab");
            _objects.Add(prefab);
            prefab.AddComponent<PlacedTileObject>();
            DualGridWallConnector connector = prefab.AddComponent<DualGridWallConnector>();
            typeof(DualGridWallConnector).GetField("_kit", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(connector, kit);
            prefab.SetActive(false);
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "DualGridSteelWall", prefab, "edit-mode-dual-grid-wall");
            so.genericType = TileObjectGenericType.Wall;
            return so;
        }

        /// <summary>A light fixture facing <paramref name="facing"/> on <paramref name="cell"/>, its visual child modelled high up.</summary>
        private (Transform Light, Transform Visual) Light(Vector3 cell, Direction facing)
        {
            GameObject light = new("EditModeLight");
            _objects.Add(light);
            light.transform.SetPositionAndRotation(cell, Quaternion.Euler(0f, TileHelper.GetRotationAngle(facing), 0f));
            Transform visual = new GameObject("Fixture").transform;
            visual.SetParent(light.transform, false);
            visual.localPosition = new Vector3(0f, VisualHeight, 0.25f);
            light.AddComponent<ClassicWallHeight>().EditorSet(ClassicWallMode.Lower, visual, new Vector3(0f, ShortWallHeight, 0.25f));
            light.AddComponent<WallMountStandoff>();
            return (light.transform, visual);
        }

        /// <summary>What the mount does once it is placed (OnEnable and Start don't run in EditMode).</summary>
        private static void Refresh(Transform mount) =>
            typeof(WallMountStandoff).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(mount.GetComponent<WallMountStandoff>(), null);

        private TileSubSystem RegisterTiles(TileMap map)
        {
            GameObject host = new("EditModeTileSubSystem");
            _objects.Add(host);
            TileSubSystem tiles = host.AddComponent<TileSubSystem>();
            typeof(TileSubSystem).GetField("_currentMap", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(tiles, map);
            tiles.Maps.Add(map);
            SubSystems.Register(tiles);
            return tiles;
        }
    }
}
