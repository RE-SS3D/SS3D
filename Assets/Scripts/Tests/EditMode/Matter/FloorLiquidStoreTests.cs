using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// Floor liquid kept by cell (phase 4 of 2026-12_matter-model.md, Decisions 46, 52 and 57): a grown grid keeps every
    /// tile where it was, a new grid source moves them over by tile and drops one it has no cell for, the wet and awake
    /// lists hold together as cells leave them, and the store frees its memory.
    /// </summary>
    public sealed class FloorLiquidStoreTests
    {
        private const byte Water = 1;

        private static readonly FloorLiquidTraits[] Kinds = { new(), new(0.5f, 1.3f) };

        private FakeFloorTerrain _terrain;
        private FloorLiquidTiles _tiles;

        [SetUp]
        public void SetUp()
        {
            _terrain = new FakeFloorTerrain();
            _tiles = new FloorLiquidTiles(_terrain, new FakeFloorLiquidGrid(_terrain), Kinds, 1.2f, 0.12f);
        }

        [TearDown]
        public void TearDown() => _tiles.Dispose();

        [Test]
        public void AGrownGrid_KeepsEveryTileWhereItWas()
        {
            _terrain.Floor(0, 0, 2, 0);
            _terrain.WallRing(-1, -1, 3, 1);
            Assert.That(_tiles.Pour(Tile(1, 0), Vector2.zero, 0f, new FloorLiquidMix(Water, 3f)), Is.True);

            _terrain.Floor(40, 40, 60, 60);

            Assert.That(_tiles.LitresAt(Tile(1, 0)), Is.EqualTo(3f).Within(1e-5f));
            Assert.That(_tiles.Pour(Tile(50, 50), Vector2.zero, 0f, new FloorLiquidMix(Water, 2f)), Is.True, "the new cells take liquid");
            Assert.That(_tiles.Count, Is.EqualTo(2));
        }

        [Test]
        public void ANewGrid_MovesTheLiquidOverByTile_AndDropsWhatItHasNoCellFor()
        {
            _terrain.Floor(0, 0, 4, 0);
            _terrain.WallRing(-1, -1, 5, 1);
            _terrain.Floor(20, 0, 20, 0);
            _tiles.Pour(Tile(0, 0), Vector2.zero, 0f, new FloorLiquidMix(Water, 1f));
            _tiles.Pour(Tile(4, 0), Vector2.zero, 0f, new FloorLiquidMix(Water, 2f));
            _tiles.Pour(Tile(20, 0), Vector2.zero, 0f, new FloorLiquidMix(Water, 0.5f));
            var changes = new List<FloorLiquidTileSnapshot>();
            _tiles.TakeChanges(changes);

            // The same room numbered the other way round, and no cell for the tile out at x 20.
            List<Vector2Int> named = _terrain.Kinds.Keys.Where(tile => tile.x < 10).Reverse().ToList();
            _tiles.Grid = new FakeFloorLiquidGrid(named, null);

            Assert.That(_tiles.LitresAt(Tile(0, 0)), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(_tiles.LitresAt(Tile(4, 0)), Is.EqualTo(2f).Within(1e-5f));
            Assert.That(_tiles.LitresAt(Tile(20, 0)), Is.EqualTo(0f));
            Assert.That(_tiles.Count, Is.EqualTo(2));
            Assert.That(_tiles.TakeChanges(changes), Is.True);
            Assert.That(changes.Any(sent => sent.Tile == new Vector2Int(20, 0) && sent.Litres == 0f), Is.True,
                "clients hear the dropped tile dried");
            Assert.That(_tiles.Step(), Is.True, "what moved wakes, and runs on the new cells");
        }

        [Test]
        public void TheWetAndAwakeLists_HoldTogether_AsCellsLeave()
        {
            var terrain = new FakeFloorTerrain();
            terrain.Floor(0, 0, 9, 0);
            var grid = new FakeFloorLiquidGrid(terrain);
            using var store = new FloorLiquidStore();
            store.Sync(grid);
            var cells = new int[10];
            for (int x = 0; x < 10; x++)
            {
                Assert.That(grid.TryGetIndex(Tile(x, 0), out cells[x]), Is.True);
                store.AddWet(cells[x]);
                store.Wake(cells[x]);
            }

            store.RemoveWet(cells[0]);
            store.RemoveWet(cells[5]);
            store.Sleep(cells[9]);
            store.Sleep(cells[9]);
            store.Wake(cells[0]);

            Assert.That(store.WetCount, Is.EqualTo(8));
            Assert.That(store.Awake.Length, Is.EqualTo(7));
            for (int x = 0; x < 10; x++)
            {
                bool wet = x != 0 && x != 5;
                Assert.That(store.IsWet(cells[x]), Is.EqualTo(wet), $"x {x} wet");
                Assert.That(store.IsAwake(cells[x]), Is.EqualTo(wet && x != 9), $"x {x} awake");
            }

            for (int i = 0; i < store.Wet.Length; i++)
            {
                Assert.That(store.IsWet(store.Wet[i]), Is.True);
            }
        }

        [Test]
        public void Dispose_FreesTheStore_AndClear_DriesItButKeepsTheGrid()
        {
            _terrain.Floor(0, 0, 0, 0);
            _tiles.Pour(Tile(0, 0), Vector2.zero, 0f, new FloorLiquidMix(Water, 1f));

            _tiles.Clear();

            Assert.That(_tiles.Count, Is.EqualTo(0));
            Assert.That(_tiles.Pour(Tile(0, 0), Vector2.zero, 0f, new FloorLiquidMix(Water, 1f)), Is.True);

            var store = new FloorLiquidStore();
            store.Dispose();
            Assert.That(store.IsDisposed, Is.True);
            Assert.DoesNotThrow(store.Dispose, "twice is harmless");
        }

        private static TileCoord Tile(int x, int y) => new(0, x, y);
    }
}
