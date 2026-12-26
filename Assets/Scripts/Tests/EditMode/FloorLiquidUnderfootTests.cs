using NUnit.Framework;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.Tests.EditMode.Matter;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>A pool counts underfoot as far as it is drawn, onto the tile beside it too, and no further (cleaning.md §2).</summary>
    public sealed class FloorLiquidUnderfootTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        private FakeFloorTerrain _terrain;
        private FloorLiquidTiles _tiles;

        [SetUp]
        public void SetUp()
        {
            FloorLiquidKinds kinds = new(AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath).Definitions);
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            _terrain = new FakeFloorTerrain();
            _terrain.Floor(0, 0, 3, 0);
            _tiles = new FloorLiquidTiles(_terrain, new FakeFloorLiquidGrid(_terrain), kinds.Traits, catalog.FilmLitres, catalog.Flow);
            _tiles.Pour(new TileCoord(0, 0, 0), Vector2.zero, 0f, new FloorLiquidMix(1, 1f));
        }

        [TearDown]
        public void TearDown() => _tiles.Dispose();

        [Test]
        public void InItsMiddle_ItIsUnderfoot()
        {
            Assert.IsTrue(At(0f, 0f, out FloorLiquidMix mix));
            Assert.AreEqual(1, mix.Main);
        }

        [Test]
        public void FarFromIt_OrWellAboveIt_NothingIs()
        {
            Assert.IsFalse(At(3f, 0f, out _), "Three tiles away");
            Assert.IsFalse(At(0f, 1f, out _), "A foot a metre over it");
        }

        [Test]
        public void AFootBesideIt_IsInIt_OnlyAsFarAsItIsDrawn()
        {
            Assert.IsTrue(_tiles.TryGetPool(new TileCoord(0, 0, 0), out FloorLiquidPool pool));
            float reach = FloorLiquidMound.Reach(FloorLiquidCatalog.Instance, pool.Litres, pool.Thickness);

            Assert.IsFalse(At(reach + 0.6f, 0f, out _), "Past its edge, however it lies on its tile");
        }

        private bool At(float x, float y, out FloorLiquidMix mix)
        {
            Vector3 point = new(x, y, 0f);
            return FloorLiquidUnderfoot.TryAt(_tiles, FloorLiquidCatalog.Instance, TileCoord.At(point), point, out mix, out _);
        }
    }
}
