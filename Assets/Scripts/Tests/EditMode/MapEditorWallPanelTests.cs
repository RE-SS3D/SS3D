using NUnit.Framework;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;

namespace SS3D.Tests.EditMode
{
    /// <summary>Upper › Wall Panels: its catalog keys, which kinds each wall set offers, and how a stroke sets sides.</summary>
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
    }
}
