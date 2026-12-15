using NUnit.Framework;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// How floor liquid spreads today, pinned before phase 4 of 2026-12_matter-model.md moves its step onto the atmos index:
    /// a spill's settle time and reach, a flooded room let out through a door, and a breached room drained by the wind. Each
    /// steps as the server does (a step, then the surge's extra spreads) and uses only what the tiles' facade keeps. The new
    /// path must land within 10 % of each (owner question 3; Documents/architecture/2026-12_matter-model.md, Phase 4).
    /// </summary>
    public sealed class MatterBaselineSpreadTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";
        private const float Tolerance = 10f;
        private const int MostSteps = 3000;

        private FloorLiquidKinds _kinds;
        private FakeFloorTerrain _terrain;
        private FloorLiquidTiles _tiles;

        [SetUp]
        public void SetUp()
        {
            var registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            Assert.That(registry, Is.Not.Null);
            Assert.That(catalog, Is.Not.Null);
            _kinds = new FloorLiquidKinds(registry.Definitions);
            _terrain = new FakeFloorTerrain();
            _tiles = new FloorLiquidTiles(_terrain, new FakeFloorLiquidGrid(_terrain), _kinds.Traits, catalog.FilmLitres, catalog.Flow, catalog.WindFrom, catalog.WindPull);
        }

        [TearDown]
        public void TearDown() => _tiles.Dispose();

        // 10 L poured in the middle of a wide sealed room: the seconds until every tile sleeps, and the tiles it covers.
        [TestCase("water", 7.6f, 22)]
        [TestCase("blood", 6.4f, 13)]
        public void ATenLitreSpill_SettlesAsItDoesToday(string id, float seconds, int tiles)
        {
            _terrain.Floor(-20, -20, 20, 20);
            _terrain.WallRing(-21, -21, 21, 21);
            Assert.That(_tiles.Pour(Tile(0, 0), Vector2.zero, 0f, Mix(id, 10f)), Is.True);

            int steps = 0;
            while (!_tiles.IsSettled && steps < MostSteps)
            {
                Step();
                steps++;
            }

            Assert.That(_tiles.IsSettled, Is.True, "it settles");
            MatterPin.NearAll(Tolerance,
                ($"spread.{id}.settle_seconds", steps * FloorLiquidTiles.StepSeconds, seconds),
                ($"spread.{id}.covered_tiles", _tiles.Count, tiles));
            Assert.That(_tiles.TotalLitres, Is.EqualTo(10f).Within(0.01f).Percent);
        }

        // A 6 x 6 room flooded 10 L a tile, its door into a long hall opened: how far the front got and how much went
        // through after 2 s, the surge running.
        [Test]
        public void AFloodedRoomLetOut_RunsAsItDoesToday()
        {
            _terrain.Floor(0, 0, 26, 5);
            _terrain.WallRing(-1, -1, 27, 6);
            for (int y = 0; y <= 5; y++)
            {
                if (y != 2)
                {
                    _terrain.Kinds[new Vector2Int(6, y)] = FloorLiquidTileKind.Wall;
                }
            }

            for (int side = 0; side < 4; side++)
            {
                _terrain.Block(6, 2, side);
            }

            for (int y = 0; y <= 5; y++)
            {
                for (int x = 0; x <= 5; x++)
                {
                    Assert.That(_tiles.Pour(Tile(x, y), Vector2.zero, 0f, Mix("water", 10f)), Is.True);
                }
            }

            _terrain.Blocked.Clear();
            _tiles.Recheck();
            for (int step = 0; step < 10; step++)
            {
                Step();
            }

            int front = 6;
            float through = 0f;
            for (int x = 7; x <= 26; x++)
            {
                for (int y = 0; y <= 5; y++)
                {
                    float litres = _tiles.LitresAt(Tile(x, y));
                    through += litres;
                    if (litres >= FloorLiquidTiles.DryLitres)
                    {
                        front = Mathf.Max(front, x);
                    }
                }
            }

            MatterPin.NearAll(Tolerance,
                ("spread.door.front_tiles", front - 6, 5f),
                ("spread.door.through_litres", through, 21.89f));
            Assert.That(_tiles.TotalLitres, Is.EqualTo(360f).Within(0.01f).Percent);
        }

        // A 3 x 3 room flooded 5 L a tile, the middle of one wall gone to space and a 4 m/s wind toward the hole: the seconds
        // until half of it has gone, and what is left after 30 s. The corners beside the hole keep their film against the
        // wall for good, as today.
        [Test]
        public void ABreachedRoom_DrainsAsItDoesToday()
        {
            _terrain.Floor(0, 0, 2, 2);
            _terrain.WallRing(-1, -1, 3, 3);
            _terrain.Kinds[new Vector2Int(3, 1)] = FloorLiquidTileKind.Space;
            for (int y = 0; y <= 2; y++)
            {
                for (int x = 0; x <= 2; x++)
                {
                    Assert.That(_tiles.Pour(Tile(x, y), Vector2.zero, 0f, Mix("water", 5f)), Is.True);
                }
            }

            _terrain.Wind = new Vector2(4f, 0f);
            int half = 0;
            for (int step = 1; step <= 150; step++)
            {
                Step();
                if (half == 0 && _tiles.TotalLitres <= 22.5f)
                {
                    half = step;
                }
            }

            MatterPin.NearAll(Tolerance,
                ("spread.breach.half_seconds", half * FloorLiquidTiles.StepSeconds, 2.6f),
                ("spread.breach.left_litres_30s", _tiles.TotalLitres, 1.234f));
        }

        private static TileCoord Tile(int x, int y) => new(0, x, y);

        private FloorLiquidMix Mix(string id, float litres)
        {
            Assert.That(_kinds.TryGetKind(id, out byte kind), Is.True, id);
            return new FloorLiquidMix(kind, litres);
        }

        private void Step()
        {
            _tiles.Step();
            FloorLiquidSurge.Spread(_tiles);
        }
    }
}
