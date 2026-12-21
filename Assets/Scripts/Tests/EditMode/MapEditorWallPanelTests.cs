using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems;
using SS3D.Systems.Construction;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections.DualGrid;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.Commands;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Tests.EditMode
{
    /// <summary>Upper › Wall Panels: its catalog keys, which kinds each wall set offers, how a stroke sets sides, how a click widens to the faces a panel covers, and which side a crowbar takes.</summary>
    public sealed class MapEditorWallPanelTests
    {
        [Test]
        public void Keys_RoundTripEveryKind()
        {
            foreach (WallPanelKind kind in MapEditorWallPanelCatalog.Kinds)
            {
                Assert.IsTrue(MapEditorWallPanelCatalog.TryDecode(MapEditorWallPanelCatalog.Encode(kind), out WallPanelKind decoded), kind.ToString());
                Assert.AreEqual(kind, decoded);
            }
        }

        [TestCase("wall-panel:None")]
        [TestCase("wall-panel:Brick")]
        [TestCase("floor-paint:3")]
        [TestCase("")]
        public void Keys_RefuseWhatIsNotAPanel(string key)
        {
            Assert.IsFalse(MapEditorWallPanelCatalog.TryDecode(key, out _));
        }

        [TestCase(WallPanelKind.Metal, true, true)]
        [TestCase(WallPanelKind.Wood, true, true)]
        [TestCase(WallPanelKind.Dark, true, false)]
        [TestCase(WallPanelKind.LightSplit, true, false)]
        [TestCase(WallPanelKind.Dark, false, true)]
        public void DualGridMaps_OfferMetalAndWoodOnly(WallPanelKind kind, bool experimentalWalls, bool offered)
        {
            Assert.AreEqual(offered, MapEditorWallPanelCatalog.AllowedOn(kind, experimentalWalls));
        }

        [Test]
        public void With_SetsOnlyTheMaskedSides()
        {
            uint sides = WallPanelSides.With(0, 0b0101, WallPanelKind.Wood);

            Assert.AreEqual(WallPanelKind.Wood, WallPanelSides.KindOn(sides, 0));
            Assert.AreEqual(WallPanelKind.None, WallPanelSides.KindOn(sides, 1));
            Assert.AreEqual(WallPanelKind.Wood, WallPanelSides.KindOn(sides, 2));

            sides = WallPanelSides.With(sides, 0b0001, WallPanelKind.None);
            Assert.AreEqual(WallPanelKind.None, WallPanelSides.KindOn(sides, 0));
            Assert.AreEqual(WallPanelKind.Wood, WallPanelSides.KindOn(sides, 2));
        }

        // Connection bits as WallPanels reads them: side n joins another wall when bit 2n is set (0 north, 1 east, 2 south, 3 west).
        private const byte Pillar = 0, StraightNorthSouthFaces = (1 << 2) | (1 << 6), EndFacingNorth = 1 << 4;

        [TestCase(Pillar, 0b1111)]
        [TestCase(StraightNorthSouthFaces, 0b0001)]
        [TestCase(EndFacingNorth, 0b1011)]
        public void ClassicWall_OnePanelCoversItsWholeWrap(byte connections, int expected)
        {
            WallPanels wall = Panels(connections, dualGrid: false, out GameObject go);
            try
            {
                Assert.AreEqual(expected, wall.PanelGroup(0));
                Assert.AreEqual(expected, WallPanelSides.Widen(wall, 0b0001), "one click panels the wrap the wall draws");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [TestCase(Pillar, 0b0100)]
        [TestCase(EndFacingNorth, 0)]
        public void DualGridWall_TakesEachFaceAlone(byte connections, int south)
        {
            WallPanels wall = Panels(connections, dualGrid: true, out GameObject go);
            try
            {
                Assert.AreEqual(0b0001, wall.PanelGroup(0), "each quarter draws its own face's panel");
                Assert.AreEqual(south, wall.PanelGroup(2), "a joined side takes no panel");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // A wall with open faces north (0) and south (2); east (1) is covered by a neighbour.
        [TestCase(0b0001, 0f, 1f, 0)]
        [TestCase(0b0101, 0f, -1f, 2)] // both faces panelled: the clicked one
        [TestCase(0b0001, 0f, -1f, 0)] // the clicked face is bare
        [TestCase(0b0011, 1f, 0f, 0)] // an open face before a covered one
        [TestCase(0b0010, 0f, 1f, 1)] // only a covered face, panelled before the neighbour went up
        [TestCase(0, 0f, 1f, -1)]
        public void Crowbar_TakesAnyPanelledSide_TheClickedOneFirst(int panelled, float clickX, float clickZ, int expected)
        {
            WallPanels wall = Panels(StraightNorthSouthFaces, dualGrid: true, out GameObject go);
            try
            {
                wall.ServerSetSides(WallPanelSides.With(0, panelled, WallPanelKind.Metal));

                Assert.AreEqual(expected, wall.PrySide(new Vector3(clickX, 0f, clickZ)));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // Completing a pry asks the same question as offering it, so a panel gone mid-pry is not handed out twice.
        [Test]
        public void Crowbar_RefusesOnceThePanelsAreGone()
        {
            WallPanels wall = Panels(StraightNorthSouthFaces, dualGrid: true, out GameObject go);
            GameObject handObject = new("Hand");
            GameObject origin = new("InteractionOrigin");
            GameObject crowbarObject = new("Crowbar");
            try
            {
                AttachedContainer container = handObject.AddComponent<AttachedContainer>();
                container.Init(new Vector2Int(1, 1), null);
                SetField(container, "_type", ContainerType.Hand);
                Hand hand = handObject.AddComponent<Hand>();
                hand.Container = container;
                origin.transform.position = new Vector3(0f, 1f, 1.2f);
                SetField(hand, "_interactionOrigin", origin.transform);

                Item crowbar = crowbarObject.AddComponent<Item>();
                crowbar.Init("Crowbar", 1f, new List<Trait>());
                SetField(crowbarObject.AddComponent<ConstructionTool>(), "_kind", ConstructionToolKind.Crowbar);
                Assert.IsTrue(container.AddItem(crowbar));
                crowbar.Source = hand;

                InteractionEvent click = new(crowbar, wall, new Vector3(0f, 1f, 0.5f), Vector3.forward);
                IInteraction pry = Array.Find(wall.CreateTargetInteractions(click), i => i.GetGenericName() == "WallPanelPry");
                wall.ServerSetSides(WallPanelSides.With(0, 0b0001, WallPanelKind.Metal));
                Assert.IsTrue(pry.CanInteract(click));

                wall.ServerSetSides(0);
                Assert.IsFalse(pry.CanInteract(click));
            }
            finally
            {
                Object.DestroyImmediate(crowbarObject);
                Object.DestroyImmediate(origin);
                Object.DestroyImmediate(handObject);
                Object.DestroyImmediate(go);
            }
        }

        private static void SetField(object target, string name, object value) =>
            target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(target, value);

        [Test]
        public void Server_WidensAClickToTheWrapAndDropsJoinedSides()
        {
            Vector2Int cell = new(901, 902);
            FakeWall wall = new() { Groups = { [0] = 0b0011, [1] = 0b0011, [2] = 0, [3] = 0b1000 } };
            WallPanelSides.Register(new TileCoord(0, cell), wall);
            try
            {
                Assert.AreEqual(0b0011, Create(cell, 0b0001, WallPanelKind.Metal), "a corner panelled from one face covers both");
                Assert.AreEqual(0b1011, Create(cell, 0xFF, WallPanelKind.Metal), "every open face, the joined one dropped");
                Assert.AreEqual(-1, Create(cell, 0b0100, WallPanelKind.Metal), "only a joined face: nothing to panel");
                Assert.AreEqual(-1, Create(cell, 0b0001, (WallPanelKind)200), "not a panel kind");
                Assert.AreEqual(-1, Create(cell + Vector2Int.one, 0b0001, WallPanelKind.Metal), "no wall there");
            }
            finally
            {
                WallPanelSides.Unregister(new TileCoord(0, cell), wall);
            }
        }

        /// <summary>The mask of the command the server builds for a click, or -1 when it refuses.</summary>
        private static int Create(Vector2Int cell, int sides, WallPanelKind kind)
        {
            MapEditorCommandDto dto = new()
            {
                Kind = MapEditorCommandKind.SetWallPanels,
                Position = new Vector3(cell.x, 0f, cell.y),
                PanelSides = (byte)sides,
                PanelKind = (byte)kind,
            };
            List<IMapEditorCommand> into = new();
            if (!MapEditorCommandFactory.TryCreatePlaceCommands(dto, null, into))
                return -1;

            Assert.AreEqual(1, into.Count);
            return ((SetWallPanelsCommand)into[0]).ToDto().PanelSides;
        }

        /// <summary>A wall's panels with its connections set directly, without the network or a rebuild.</summary>
        private static WallPanels Panels(byte connections, bool dualGrid, out GameObject go)
        {
            go = new GameObject("PanelledWall");
            if (dualGrid)
                go.AddComponent<DualGridWallConnector>();
            WallPanels wall = go.AddComponent<WallPanels>();
            typeof(WallPanels).GetField("_connections", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(wall, connections);
            return wall;
        }

        private sealed class FakeWall : IWallPanelSides
        {
            public readonly Dictionary<int, int> Groups = new();

            public uint Sides => 0;

            public Transform transform => null;

            public WallPanelKind Get(int side) => WallPanelKind.None;

            public bool IsOpen(int side) => Groups.TryGetValue(side, out int group) && group != 0;

            public int PanelGroup(int side) => Groups.TryGetValue(side, out int group) ? group : 0;

            public int SideToward(Vector3 from) => -1;

            public void ServerSetSides(uint sides)
            {
            }

            public void SetPreview(uint sides)
            {
            }

            public void ClearPreview()
            {
            }
        }
    }
}
