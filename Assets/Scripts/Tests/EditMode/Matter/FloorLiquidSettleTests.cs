using System.Diagnostics;
using NUnit.Framework;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// A deep flood comes to rest (2026-12_matter-model.md, phase 7): tiles within <see cref="FloorLiquidStepJob.LevelShare"/> of
    /// each other's depth are level, so nothing runs between them and they sleep. Let out again, it runs as one that never
    /// slept.
    /// </summary>
    public sealed class FloorLiquidSettleTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";
        private const float Deep = 30f;

        private FloorLiquidKinds _kinds;
        private FakeFloorTerrain _terrain;
        private FloorLiquidTiles _tiles;

        [SetUp]
        public void SetUp()
        {
            var registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            _kinds = new FloorLiquidKinds(registry.Definitions);
            _terrain = new FakeFloorTerrain();
            _tiles = new FloorLiquidTiles(_terrain, new FakeFloorLiquidGrid(_terrain), _kinds.Traits, catalog.FilmLitres, catalog.Flow, catalog.WindFrom, catalog.WindPull);
        }

        [TearDown]
        public void TearDown() => _tiles.Dispose();

        [Test]
        public void ADeepFloodWithADryCorner_ComesToRestLevel([Values(21, 71)] int side)
        {
            _terrain.Floor(0, 0, side - 1, side - 1);
            _terrain.WallRing(-1, -1, side, side);
            float poured = 0f;
            for (int x = 0; x < side; x++)
            {
                for (int y = 0; y < side; y++)
                {
                    if (x + y >= 4)
                    {
                        _tiles.Pour(Tile(x, y), Vector2.zero, 0f, Water(Deep));
                        poured += Deep;
                    }
                }
            }

            int steps = 0;
            var clock = Stopwatch.StartNew();
            for (; !_tiles.IsSettled && steps < 3000; steps++)
            {
                Step();
            }

            float least = float.PositiveInfinity;
            float most = 0f;
            for (int x = 0; x < side; x++)
            {
                for (int y = 0; y < side; y++)
                {
                    least = Mathf.Min(least, _tiles.LitresAt(Tile(x, y)));
                    most = Mathf.Max(most, _tiles.LitresAt(Tile(x, y)));
                }
            }

            UnityEngine.Debug.Log($"[Settle] side {side}: {steps * FloorLiquidTiles.StepSeconds:F1} s, {clock.Elapsed.TotalMilliseconds / Mathf.Max(steps, 1):F2} ms a step, {least:F3} to {most:F3} L, settled {_tiles.IsSettled}");
            Assert.That(_tiles.TotalLitres, Is.EqualTo(poured).Within(0.01f).Percent);
            Assert.That(_tiles.IsSettled, Is.True, "it comes to rest");
            Assert.That(steps * FloorLiquidTiles.StepSeconds, Is.LessThan(30f));
            // A litre stands a millimetre deep on a tile: no slope anyone sees, from one end of the room to the other.
            Assert.That(most - least, Is.LessThan(1.2f), "level to about a millimetre");
        }

        // The same flooded room let out through its door, once at once and once after it has slept.
        [Test]
        public void AFloodThatSlept_LetOut_RunsAsOneThatDidNot()
        {
            (int front, float through) awake = LetOut(0);
            TearDown();
            SetUp();
            (int front, float through) slept = LetOut(200);
            UnityEngine.Debug.Log($"[Settle] let out: awake {awake}, slept {slept}");
            Assert.That(slept.front, Is.EqualTo(awake.front));
            Assert.That(slept.through, Is.EqualTo(awake.through).Within(3f).Percent);
        }

        private (int Front, float Through) LetOut(int restSteps)
        {
            const int Room = 12;
            const int Hall = 40;
            _terrain.Floor(0, 0, Room + Hall, Room - 1);
            _terrain.WallRing(-1, -1, Room + Hall + 1, Room);
            for (int y = 0; y < Room; y++)
            {
                if (y != 5)
                {
                    _terrain.Kinds[new Vector2Int(Room, y)] = FloorLiquidTileKind.Wall;
                }
            }

            for (int side = 0; side < 4; side++)
            {
                _terrain.Block(Room, 5, side);
            }

            for (int x = 0; x < Room; x++)
            {
                for (int y = 0; y < Room; y++)
                {
                    _tiles.Pour(Tile(x, y), Vector2.zero, 0f, Water(Deep));
                }
            }

            for (int step = 0; step < restSteps; step++)
            {
                Step();
            }

            Assert.That(restSteps == 0 || _tiles.IsSettled, Is.True, "shut in, it sleeps");
            _terrain.Blocked.Clear();
            _tiles.Recheck();
            for (int step = 0; step < 25; step++)
            {
                Step();
            }

            int front = 0;
            float through = 0f;
            for (int x = Room + 1; x <= Room + Hall; x++)
            {
                for (int y = 0; y < Room; y++)
                {
                    float litres = _tiles.LitresAt(Tile(x, y));
                    through += litres;
                    front = litres >= FloorLiquidTiles.DryLitres ? x - Room : front;
                }
            }

            return (front, through);
        }

        private static TileCoord Tile(int x, int y) => new(0, x, y);

        private FloorLiquidMix Water(float litres)
        {
            Assert.That(_kinds.TryGetKind("water", out byte kind), Is.True);
            return new FloorLiquidMix(kind, litres);
        }

        private void Step()
        {
            _tiles.Step();
            FloorLiquidSurge.Spread(_tiles);
        }
    }
}
