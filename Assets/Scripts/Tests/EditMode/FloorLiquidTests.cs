using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The floor liquid's tiles on a hand-made station, with no map or physics: liquid is never made or lost in a closed
    /// room, it spreads out and settles, a wall or shut door keeps it to one side, and space takes what runs into it. Wind
    /// drives it downwind, film and all.
    /// </summary>
    public sealed class FloorLiquidTests
    {
        private const float Film = 1.2f;
        private const float Flow = 0.12f;

        private FakeTerrain _terrain;
        private FloorLiquidTiles _tiles;

        [SetUp]
        public void SetUp()
        {
            _terrain = new FakeTerrain();
            _tiles = new FloorLiquidTiles(_terrain, Film, Flow);
        }

        [Test]
        public void Pour_OnSpaceOrWall_IsRefused()
        {
            _terrain.Floor(0, 0, 0, 0);
            _terrain.Kinds[new Vector2Int(1, 0)] = FloorLiquidTileKind.Wall;

            Assert.That(_tiles.Pour(Tile(5, 5), Vector2.zero, 0f, 1f), Is.False);
            Assert.That(_tiles.Pour(Tile(1, 0), Vector2.zero, 0f, 1f), Is.False);
            Assert.That(_tiles.Pour(Tile(0, 0), Vector2.zero, 0f, 1f), Is.True);
            Assert.That(_tiles.LitresAt(Tile(0, 0)), Is.EqualTo(1f).Within(1e-5f));
        }

        [Test]
        public void Spreading_InAClosedRoom_KeepsItsLitres()
        {
            _terrain.Floor(-3, -3, 3, 3);
            _terrain.WallRing(-4, -4, 4, 4);
            _tiles.Pour(Tile(0, 0), Vector2.zero, 0f, 6f);

            Settle();

            Assert.That(_tiles.TotalLitres, Is.EqualTo(6f).Within(1e-3f));
            Assert.That(_tiles.Count, Is.GreaterThan(1), "it spread");
            Assert.That(_tiles.LitresAt(Tile(0, 0)), Is.LessThan(6f));
        }

        [Test]
        public void Spreading_Settles()
        {
            _terrain.Floor(-5, -5, 5, 5);
            _terrain.WallRing(-6, -6, 6, 6);
            _tiles.Pour(Tile(0, 0), Vector2.zero, 0f, 4f);

            Settle();

            Assert.That(_tiles.IsSettled, Is.True);
            Assert.That(_tiles.Step(), Is.False, "a settled floor doesn't change");
        }

        [Test]
        public void Spreading_IsUneven()
        {
            _terrain.Floor(-5, -5, 5, 5);
            _terrain.WallRing(-6, -6, 6, 6);
            _tiles.Pour(Tile(0, 0), Vector2.zero, 0f, 5f);

            for (int step = 0; step < 4; step++)
            {
                _tiles.Step();
            }

            float north = _tiles.LitresAt(Tile(0, 1));
            float east = _tiles.LitresAt(Tile(1, 0));
            float south = _tiles.LitresAt(Tile(0, -1));
            float west = _tiles.LitresAt(Tile(-1, 0));
            float most = Mathf.Max(Mathf.Max(north, east), Mathf.Max(south, west));
            float least = Mathf.Min(Mathf.Min(north, east), Mathf.Min(south, west));
            Assert.That(most - least, Is.GreaterThan(0.01f), "each edge runs at its own pace");
        }

        [Test]
        public void AClosedEdge_KeepsItToOneSide()
        {
            _terrain.Floor(0, 0, 6, 0);
            _terrain.WallRing(-1, -1, 7, 1);

            // Shut between x 2 and 3, as a door is.
            _terrain.Block(2, 0, 1);
            _tiles.Pour(Tile(0, 0), Vector2.zero, 0f, 8f);

            Settle();

            Assert.That(_tiles.LitresAt(Tile(2, 0)), Is.GreaterThan(0f));
            for (int x = 3; x <= 6; x++)
            {
                Assert.That(_tiles.LitresAt(Tile(x, 0)), Is.EqualTo(0f), $"tile {x} is past the shut edge");
            }

            Assert.That(_tiles.TotalLitres, Is.EqualTo(8f).Within(1e-3f));
        }

        [Test]
        public void Space_TakesWhatRunsIntoIt()
        {
            // A strip of floor open to space at its +X end.
            _terrain.Floor(0, 0, 2, 0);
            _terrain.Kinds[new Vector2Int(0, 1)] = FloorLiquidTileKind.Wall;
            _terrain.Kinds[new Vector2Int(1, 1)] = FloorLiquidTileKind.Wall;
            _terrain.Kinds[new Vector2Int(2, 1)] = FloorLiquidTileKind.Wall;
            _terrain.Kinds[new Vector2Int(0, -1)] = FloorLiquidTileKind.Wall;
            _terrain.Kinds[new Vector2Int(1, -1)] = FloorLiquidTileKind.Wall;
            _terrain.Kinds[new Vector2Int(2, -1)] = FloorLiquidTileKind.Wall;
            _terrain.Kinds[new Vector2Int(-1, 0)] = FloorLiquidTileKind.Wall;
            _tiles.Pour(Tile(2, 0), Vector2.zero, 0f, 5f);

            Settle();

            Assert.That(_tiles.TotalLitres, Is.LessThan(5f));
            // It stops once too little runs in a step to count, a few millilitres over its film.
            Assert.That(_tiles.LitresAt(Tile(2, 0)), Is.LessThanOrEqualTo(Film + 0.01f));
        }

        [Test]
        public void Recheck_ATileThatLosesItsFloor_LosesItsLiquid()
        {
            _terrain.Floor(0, 0, 0, 0);
            _tiles.Pour(Tile(0, 0), Vector2.zero, 0f, 1f);

            _terrain.Kinds.Remove(new Vector2Int(0, 0));

            Assert.That(_tiles.Recheck(), Is.True);
            Assert.That(_tiles.Count, Is.EqualTo(0));
        }

        [Test]
        public void Recheck_AnOpenedEdge_LetsItRun()
        {
            _terrain.Floor(0, 0, 3, 0);
            _terrain.WallRing(-1, -1, 4, 1);
            _terrain.Block(1, 0, 1);
            _tiles.Pour(Tile(0, 0), Vector2.zero, 0f, 6f);
            Settle();
            Assert.That(_tiles.LitresAt(Tile(2, 0)), Is.EqualTo(0f));

            _terrain.Blocked.Clear();
            _tiles.Recheck();
            Settle();

            Assert.That(_tiles.LitresAt(Tile(2, 0)), Is.GreaterThan(0f));
        }

        [Test]
        public void Wind_DrivesAPoolOutToSpace_FilmAndAll()
        {
            // A corridor open to space at its +X end.
            _terrain.Floor(0, 0, 5, 0);
            for (int x = 0; x <= 5; x++)
            {
                _terrain.Kinds[new Vector2Int(x, 1)] = FloorLiquidTileKind.Wall;
                _terrain.Kinds[new Vector2Int(x, -1)] = FloorLiquidTileKind.Wall;
            }

            _terrain.Kinds[new Vector2Int(-1, 0)] = FloorLiquidTileKind.Wall;
            _tiles.Pour(Tile(1, 0), Vector2.zero, 0f, 3f);
            Settle();
            float lying = _tiles.TotalLitres;

            _terrain.Wind = new Vector2(4f, 0f);
            Assert.That(_tiles.Step(), Is.True, "wind wakes a settled pool");

            Steps(10);
            Assert.That(_tiles.LitresAt(Tile(0, 0)), Is.LessThan(_tiles.LitresAt(Tile(4, 0))), "its upwind end empties first");

            Steps(100);
            Assert.That(_tiles.TotalLitres, Is.LessThan(lying * 0.05f));
        }

        [Test]
        public void Wind_InAClosedRoom_PilesItUpAgainstTheWall()
        {
            _terrain.Floor(0, 0, 4, 0);
            _terrain.WallRing(-1, -1, 5, 1);
            _tiles.Pour(Tile(0, 0), Vector2.zero, 0f, 3f);
            _terrain.Wind = new Vector2(4f, 0f);

            Steps(200);

            // A tile that dries out takes its last drops with it.
            Assert.That(_tiles.TotalLitres, Is.EqualTo(3f).Within(5 * FloorLiquidTiles.DryLitres));
            Assert.That(_tiles.LitresAt(Tile(4, 0)), Is.GreaterThan(_tiles.LitresAt(Tile(2, 0))));
            Assert.That(_tiles.LitresAt(Tile(0, 0)), Is.LessThan(FloorLiquidTiles.DryLitres));
        }

        [Test]
        public void ABreeze_LeavesItWhereItLies()
        {
            _terrain.Floor(-3, -3, 3, 3);
            _terrain.WallRing(-4, -4, 4, 4);
            _tiles.Pour(Tile(0, 0), Vector2.zero, 0f, 1f);
            Settle();

            _terrain.Wind = new Vector2(0.3f, 0f);

            Assert.That(_tiles.Step(), Is.False);
            Assert.That(_tiles.IsSettled, Is.True);
        }

        [Test]
        public void Snapshot_CarriesTheWindsRun_AndItsEnd()
        {
            _terrain.Floor(0, 0, 0, 0);
            _terrain.WallRing(-1, -1, 1, 1);
            _tiles.Pour(Tile(0, 0), Vector2.zero, 0f, 1f);
            _terrain.Wind = new Vector2(0f, -4f);
            Steps(10);

            FloorLiquidTileSnapshot blown = _tiles.Snapshot()[0];
            Assert.That(blown.RunZ, Is.LessThan(0));
            Assert.That(blown.RunX, Is.EqualTo(0));
            Assert.That(blown.EntryZ, Is.LessThan(0), "it slid downwind");
            Assert.That(blown.Litres, Is.EqualTo(1f).Within(1e-4f));

            _terrain.Wind = Vector2.zero;
            Assert.That(_tiles.Step(), Is.True, "clients hear that the wind died");
            Assert.That(_tiles.Snapshot()[0].RunZ, Is.EqualTo(0));
        }

        [Test]
        public void Pace_IsTheSameBothWays()
        {
            Assert.That(FloorLiquidTiles.Pace(Tile(3, 4), Tile(4, 4)),
                Is.EqualTo(FloorLiquidTiles.Pace(Tile(4, 4), Tile(3, 4))));
            Assert.That(FloorLiquidTiles.Pace(Tile(3, 4), Tile(4, 4)), Is.InRange(0.5f, 1.5f));
        }

        [Test]
        public void Snapshot_CarriesEveryWetTile()
        {
            _terrain.Floor(0, 0, 1, 0);
            _tiles.Pour(Tile(0, 0), new Vector2(0.25f, -0.25f), 0.1f, 1f);

            FloorLiquidTileSnapshot[] snapshot = _tiles.Snapshot();

            Assert.That(snapshot, Has.Length.EqualTo(1));
            Assert.That(snapshot[0].Tile, Is.EqualTo(new Vector2Int(0, 0)));
            Assert.That(snapshot[0].Litres, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(snapshot[0].FloorY, Is.EqualTo(0.1f).Within(1e-5f));
            Assert.That(snapshot[0].EntryX, Is.GreaterThan(0));
            Assert.That(snapshot[0].EntryZ, Is.LessThan(0));
            Assert.That(snapshot[0].Open, Is.EqualTo(1 << 1), "open toward the floor at +X only");
        }

        private static TileCoord Tile(int x, int y)
        {
            return new TileCoord(0, x, y);
        }

        private void Steps(int count)
        {
            for (int step = 0; step < count; step++)
            {
                _tiles.Step();
            }
        }

        private void Settle()
        {
            for (int step = 0; step < 2000 && !_tiles.IsSettled; step++)
            {
                _tiles.Step();
            }

            Assert.That(_tiles.IsSettled, Is.True, "it settled within 2000 steps");
        }

        private sealed class FakeTerrain : IFloorLiquidTerrain
        {
            public readonly Dictionary<Vector2Int, FloorLiquidTileKind> Kinds = new();

            // A tile and side whose edge is shut.
            public readonly HashSet<(Vector2Int Tile, int Side)> Blocked = new();

            // The same wind over every tile.
            public Vector2 Wind;

            public Vector2 WindAt(TileCoord tile) => Wind;

            public void Floor(int minX, int minY, int maxX, int maxY)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        Kinds[new Vector2Int(x, y)] = FloorLiquidTileKind.Floor;
                    }
                }
            }

            public void WallRing(int minX, int minY, int maxX, int maxY)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Kinds[new Vector2Int(x, minY)] = FloorLiquidTileKind.Wall;
                    Kinds[new Vector2Int(x, maxY)] = FloorLiquidTileKind.Wall;
                }

                for (int y = minY; y <= maxY; y++)
                {
                    Kinds[new Vector2Int(minX, y)] = FloorLiquidTileKind.Wall;
                    Kinds[new Vector2Int(maxX, y)] = FloorLiquidTileKind.Wall;
                }
            }

            public void Block(int x, int y, int side)
            {
                Blocked.Add((new Vector2Int(x, y), side));
            }

            public FloorLiquidTileKind KindAt(TileCoord tile)
            {
                return Kinds.TryGetValue(tile.Grid, out FloorLiquidTileKind kind) ? kind : FloorLiquidTileKind.Space;
            }

            public bool IsOpen(TileCoord tile, int side)
            {
                TileCoord next = FloorLiquidTiles.Beside(tile, side);
                return !Blocked.Contains((tile.Grid, side)) && !Blocked.Contains((next.Grid, (side + 2) % 4));
            }
        }
    }
}
