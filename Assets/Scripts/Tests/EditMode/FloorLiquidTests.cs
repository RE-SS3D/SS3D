using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The floor liquid's tiles on a hand-made station, with no map or physics: liquid is never made or lost in a closed
    /// room, it spreads out and settles, a wall or shut door keeps it to one side, and space takes what runs into it. Wind
    /// drives it downwind, film and all. Liquids mix and carry each other along, spread as far as they are thin, dry up or
    /// dry where they lie, a mopped tile is bare until a pool beside it runs back in, and only the tiles that changed are sent.
    /// </summary>
    public sealed class FloorLiquidTests
    {
        private const float Film = 1.2f;
        private const float Flow = 0.12f;

        // As blood, which is what the catalog's numbers are; thinner and quicker, and drying up; thick and slow; and more
        // that differ in nothing but their number.
        private const byte Blood = 1;
        private const byte Water = 2;
        private const byte Sludge = 3;
        private const byte Dye = 4;
        private const byte OtherDye = 5;

        private static readonly FloorLiquidTraits[] Kinds =
        {
            new(),
            new(1f, 1f, FloorLiquidDrying.Stains, 300f),
            new(0.5f, 1.3f, FloorLiquidDrying.DriesUp, 120f),
            new(1.7f, 0.3f),
            new(1f, 1f),
            new(1f, 1f),
        };

        private readonly List<FloorLiquidTileSnapshot> _changes = new();

        private FakeTerrain _terrain;
        private FloorLiquidTiles _tiles;

        [SetUp]
        public void SetUp()
        {
            _terrain = new FakeTerrain();
            _tiles = new FloorLiquidTiles(_terrain, Kinds, Film, Flow);
        }

        [Test]
        public void Pour_OnSpaceOrWall_IsRefused()
        {
            _terrain.Floor(0, 0, 0, 0);
            _terrain.Kinds[new Vector2Int(1, 0)] = FloorLiquidTileKind.Wall;

            Assert.That(Pour(Tile(5, 5), 1f), Is.False);
            Assert.That(Pour(Tile(1, 0), 1f), Is.False);
            Assert.That(Pour(Tile(0, 0), 1f), Is.True);
            Assert.That(_tiles.LitresAt(Tile(0, 0)), Is.EqualTo(1f).Within(1e-5f));
        }

        [Test]
        public void Spreading_InAClosedRoom_KeepsItsLitres()
        {
            _terrain.Floor(-3, -3, 3, 3);
            _terrain.WallRing(-4, -4, 4, 4);
            Pour(Tile(0, 0), 6f);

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
            Pour(Tile(0, 0), 4f);

            Settle();

            Assert.That(_tiles.IsSettled, Is.True);
            Assert.That(_tiles.Step(), Is.False, "a settled floor doesn't change");
        }

        [Test]
        public void Spreading_IsUneven()
        {
            _terrain.Floor(-5, -5, 5, 5);
            _terrain.WallRing(-6, -6, 6, 6);
            Pour(Tile(0, 0), 5f);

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
            Pour(Tile(0, 0), 8f);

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
            Pour(Tile(2, 0), 5f);

            Settle();

            Assert.That(_tiles.TotalLitres, Is.LessThan(5f));
            // It stops once too little runs in a step to count, a few millilitres over its film.
            Assert.That(_tiles.LitresAt(Tile(2, 0)), Is.LessThanOrEqualTo(Film + 0.01f));
        }

        // Owner, 2026-12-11: liquid running out into space should be seen going, so clients are told which way it runs off.
        [Test]
        public void ATileOpenToSpace_TellsClientsWhichWayItRunsOff()
        {
            _terrain.Floor(0, 0, 1, 0);
            _terrain.Kinds[new Vector2Int(0, 1)] = FloorLiquidTileKind.Wall;
            _terrain.Kinds[new Vector2Int(1, 1)] = FloorLiquidTileKind.Wall;
            _terrain.Kinds[new Vector2Int(0, -1)] = FloorLiquidTileKind.Wall;
            _terrain.Kinds[new Vector2Int(1, -1)] = FloorLiquidTileKind.Wall;
            _terrain.Kinds[new Vector2Int(-1, 0)] = FloorLiquidTileKind.Wall;
            Pour(Tile(1, 0), 0.5f);

            Assert.That(_tiles.TakeChanges(_changes), Is.True);
            FloorLiquidTileSnapshot edge = _changes.Find(change => change.Tile == new Vector2Int(1, 0));
            Assert.That(edge.Spill, Is.EqualTo(2), "off its +X side, into space");
            Assert.That(edge.Open, Is.EqualTo(8), "and on along the floor at −X");
        }

        [Test]
        public void Recheck_ATileThatLosesItsFloor_LosesItsLiquid()
        {
            _terrain.Floor(0, 0, 0, 0);
            Pour(Tile(0, 0), 1f);

            _terrain.Kinds.Remove(new Vector2Int(0, 0));

            Assert.That(_tiles.Recheck(), Is.True);
            Assert.That(_tiles.Count, Is.EqualTo(0));
        }

        // A door (1, 0) between two floors, shut on every side.
        private void ADoor()
        {
            _terrain.Floor(0, 0, 2, 0);
            _terrain.WallRing(-1, -1, 3, 1);
            for (int side = 0; side < 4; side++)
            {
                _terrain.Block(1, 0, side);
            }
        }

        [Test]
        public void Recheck_ADoorShutOnLiquid_PushesItOutToBothSides_MostWhereMostIs()
        {
            _terrain.Floor(0, 0, 2, 0);
            _terrain.WallRing(-1, -1, 3, 1);
            Pour(Tile(0, 0), 30f);
            Pour(Tile(1, 0), 20f);
            float before = _tiles.TotalLitres;
            ADoor();

            Assert.That(_tiles.Recheck(), Is.True);

            Assert.That(_tiles.LitresAt(Tile(1, 0)), Is.EqualTo(0f), "the shut door holds none");
            Assert.That(_tiles.TotalLitres, Is.EqualTo(before).Within(1e-3f));
            Assert.That(_tiles.LitresAt(Tile(2, 0)), Is.GreaterThan(0f), "the dry side takes some");
            Assert.That(_tiles.LitresAt(Tile(0, 0)) - 30f, Is.GreaterThan(_tiles.LitresAt(Tile(2, 0))), "most goes back to the wet side");
        }

        [Test]
        public void Pour_OnAShutDoor_LandsOnTheFloorOnTheSideItFellToward()
        {
            ADoor();

            Assert.That(_tiles.Pour(Tile(1, 0), new Vector2(0.2f, 0f), 0f, new FloorLiquidMix(Blood, 2f)), Is.True);

            Assert.That(_tiles.LitresAt(Tile(1, 0)), Is.EqualTo(0f));
            Assert.That(_tiles.LitresAt(Tile(2, 0)), Is.EqualTo(2f).Within(1e-5f));
            Assert.That(_tiles.LitresAt(Tile(0, 0)), Is.EqualTo(0f));
        }

        [Test]
        public void Recheck_AnOpenedEdge_LetsItRun()
        {
            _terrain.Floor(0, 0, 3, 0);
            _terrain.WallRing(-1, -1, 4, 1);
            _terrain.Block(1, 0, 1);
            Pour(Tile(0, 0), 6f);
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
            Pour(Tile(1, 0), 3f);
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
            Pour(Tile(0, 0), 3f);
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
            Pour(Tile(0, 0), 1f);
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
            Pour(Tile(0, 0), 1f);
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
            _tiles.Pour(Tile(0, 0), new Vector2(0.25f, -0.25f), 0.1f, new FloorLiquidMix(Blood, 1f));

            FloorLiquidTileSnapshot[] snapshot = _tiles.Snapshot();

            Assert.That(snapshot, Has.Length.EqualTo(1));
            Assert.That(snapshot[0].Tile, Is.EqualTo(new Vector2Int(0, 0)));
            Assert.That(snapshot[0].Litres, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(snapshot[0].FloorY, Is.EqualTo(0.1f).Within(1e-5f));
            Assert.That(snapshot[0].EntryX, Is.GreaterThan(0));
            Assert.That(snapshot[0].EntryZ, Is.LessThan(0));
            Assert.That(snapshot[0].Open, Is.EqualTo(1 << 1), "open toward the floor at +X only");
        }

        [Test]
        public void Water_CarriesTheBloodInIt()
        {
            _terrain.Floor(-3, -3, 3, 3);
            _terrain.WallRing(-4, -4, 4, 4);
            Pour(Tile(0, 0), 1f);
            Pour(Tile(0, 0), 5f, Water);

            Settle();

            FloorLiquidMix beside = _tiles.MixAt(Tile(1, 0));
            Assert.That(beside.LitresOf(Water), Is.GreaterThan(0f));
            Assert.That(beside.LitresOf(Blood), Is.GreaterThan(0f), "the blood ran on with the water");
            Assert.That(TotalOf(Blood, 4), Is.EqualTo(1f).Within(0.02f));
            Assert.That(TotalOf(Water, 4), Is.EqualTo(5f).Within(0.02f));
        }

        [Test]
        public void AThinLiquid_CoversMoreFloorThanAThickOne()
        {
            _terrain.Floor(-6, -6, 6, 6);
            _terrain.WallRing(-7, -7, 7, 7);

            Pour(Tile(0, 0), 6f, Water);
            Settle();
            int water = _tiles.Count;

            _tiles.Clear();
            Pour(Tile(0, 0), 6f, Sludge);
            Settle();

            Assert.That(water, Is.GreaterThan(_tiles.Count * 2), $"water {water} tiles, sludge {_tiles.Count}");
        }

        [Test]
        public void AFifthKind_CountsAsTheMain_AndNoLitresAreLost()
        {
            FloorLiquidMix mix = new(Water, 2f);
            mix.Add(Blood, 1f);
            mix.Add(Sludge, 1f);
            mix.Add(Dye, 1f);
            mix.Add(OtherDye, 1f);

            Assert.That(mix.Total, Is.EqualTo(6f).Within(1e-5f));
            Assert.That(mix.LitresOf(OtherDye), Is.EqualTo(0f));
            Assert.That(mix.LitresOf(Water), Is.EqualTo(3f).Within(1e-5f));
            Assert.That(mix.Main, Is.EqualTo(Water));
        }

        [Test]
        public void ATrace_GivesUpItsPlace()
        {
            FloorLiquidMix mix = new(Water, 1f);
            mix.Add(Blood, 0.0001f);

            mix.Tidy();

            Assert.That(mix.LitresOf(Blood), Is.EqualTo(0f));
            Assert.That(mix.Total, Is.EqualTo(1.0001f).Within(1e-6f));
        }

        [Test]
        public void Water_DriesUp_SoonerTheLessOfItThereIs()
        {
            float film = Film * Kinds[Water].Thickness;
            float splash = SecondsToDry(0.1f);
            float full = SecondsToDry(film);

            Assert.That(splash, Is.InRange(15f, 60f));
            Assert.That(full, Is.InRange(105f, 121f), "a full film takes its DrySeconds, less the last drops");
        }

        [Test]
        public void Water_DriesOffItsSurface_SoADeepPoolLasts()
        {
            float film = Film * Kinds[Water].Thickness;
            _terrain.Floor(0, 0, 0, 0);
            _terrain.WallRing(-1, -1, 1, 1);
            Pour(Tile(0, 0), film * 10f, Water);

            AgeBy(Kinds[Water].DrySeconds);

            Assert.That(_tiles.LitresAt(Tile(0, 0)), Is.GreaterThan(film * 7f), "it dries off its surface, not its whole depth");
        }

        [Test]
        public void Blood_DriesWhereItLies_AndRunsNowhere()
        {
            _terrain.Floor(0, 0, 1, 0);
            _terrain.WallRing(-1, -1, 2, 1);
            _terrain.Block(0, 0, 1);
            Pour(Tile(0, 0), 3f);

            AgeBy(150f);
            Assert.That(_tiles.DrynessAt(Tile(0, 0)), Is.EqualTo(0.5f).Within(0.02f));

            AgeBy(200f);
            Assert.That(_tiles.DrynessAt(Tile(0, 0)), Is.EqualTo(1f).Within(1e-3f));
            Assert.That(_tiles.LitresAt(Tile(0, 0)), Is.EqualTo(3f).Within(1e-4f), "none of it went");

            // Neither downhill nor downwind.
            _terrain.Blocked.Clear();
            _terrain.Wind = new Vector2(4f, 0f);
            _tiles.Recheck();
            Steps(50);
            Assert.That(_tiles.LitresAt(Tile(1, 0)), Is.EqualTo(0f));
        }

        [Test]
        public void WaterOnDriedBlood_WetsIt_AndLeavesItBehind()
        {
            _terrain.Floor(0, 0, 0, 0);
            _terrain.WallRing(-1, -1, 1, 1);
            Pour(Tile(0, 0), 0.5f);
            AgeBy(400f);

            Pour(Tile(0, 0), 0.5f, Water);
            Assert.That(_tiles.DrynessAt(Tile(0, 0)), Is.EqualTo(0.5f).Within(1e-3f));

            AgeBy(600f);
            Assert.That(_tiles.MixAt(Tile(0, 0)).LitresOf(Water), Is.EqualTo(0f));
            Assert.That(_tiles.LitresAt(Tile(0, 0)), Is.EqualTo(0.5f).Within(0.002f));
            Assert.That(_tiles.DrynessAt(Tile(0, 0)), Is.EqualTo(1f).Within(1e-3f));
        }

        [Test]
        public void TakeChanges_SendsATileOnlyWhenItChanged()
        {
            _terrain.Floor(-3, -3, 3, 3);
            _terrain.WallRing(-4, -4, 4, 4);
            Pour(Tile(-3, -3), 0.5f, Dye);
            Assert.That(_tiles.TakeChanges(_changes), Is.True);
            Assert.That(_changes, Has.Count.EqualTo(1));
            Assert.That(_tiles.TakeChanges(_changes), Is.False, "nothing happened since");

            Pour(Tile(2, 2), 0.5f, Dye);
            Assert.That(_tiles.TakeChanges(_changes), Is.True);
            Assert.That(_changes, Has.Count.EqualTo(1), "the pool that lay still isn't sent again");
            Assert.That(_changes[0].Tile, Is.EqualTo(new Vector2Int(2, 2)));
        }

        [Test]
        public void TakeChanges_KeepsAClientWithinWhatShows()
        {
            _terrain.Floor(-3, -3, 3, 3);
            _terrain.WallRing(-4, -4, 4, 4);
            Dictionary<Vector2Int, FloorLiquidTileSnapshot> client = new();
            Pour(Tile(0, 0), 2f);
            Pour(Tile(0, 0), 4f, Water);
            for (int step = 1; step <= 1500; step++)
            {
                _tiles.Step();
                if (step % 5 == 0)
                {
                    _tiles.Age(1f);
                }

                _tiles.TakeChanges(_changes);
                foreach (FloorLiquidTileSnapshot tile in _changes)
                {
                    client.Remove(tile.Tile);
                    if (tile.Litres > 0f)
                    {
                        client.Add(tile.Tile, tile);
                    }
                }
            }

            FloorLiquidTileSnapshot[] truth = _tiles.Snapshot();
            Assert.That(client, Has.Count.EqualTo(truth.Length));
            foreach (FloorLiquidTileSnapshot tile in truth)
            {
                Assert.That(client[tile.Tile].Litres, Is.EqualTo(tile.Litres).Within(Mathf.Max(0.011f, tile.Litres * 0.06f)));
                Assert.That(client[tile.Tile].Kinds, Is.EqualTo(tile.Kinds));
            }
        }

        [Test]
        public void TakeChanges_TellsThatATileDried()
        {
            _terrain.Floor(0, 0, 0, 0);
            Pour(Tile(0, 0), 0.05f, Water);
            _tiles.TakeChanges(_changes);

            AgeBy(60f);

            Assert.That(_tiles.TakeChanges(_changes), Is.True);
            Assert.That(_changes, Has.Count.EqualTo(1));
            Assert.That(_changes[0].Litres, Is.EqualTo(0f));
        }

        [Test]
        public void Take_LeavesTheTileBare_AndAPoolBesideItRunsBackIn()
        {
            _terrain.Floor(0, 0, 1, 0);
            _terrain.WallRing(-1, -1, 2, 1);
            Pour(Tile(0, 0), 8f);
            Settle();
            Assert.That(_tiles.LitresAt(Tile(1, 0)), Is.GreaterThan(Film), "deep enough to run");
            float beside = _tiles.LitresAt(Tile(0, 0));

            Assert.That(_tiles.Take(Tile(1, 0)), Is.True);
            Assert.That(_tiles.LitresAt(Tile(1, 0)), Is.EqualTo(0f));
            Assert.That(_tiles.LitresAt(Tile(0, 0)), Is.EqualTo(beside).Within(1e-4f), "only the mopped tile's liquid went");

            Settle();
            Assert.That(_tiles.LitresAt(Tile(1, 0)), Is.GreaterThan(0f));
            Assert.That(_tiles.Take(Tile(1, 1)), Is.False, "nothing there to take");
        }

        [Test]
        public void Scoop_TakesWhatFits_InTheShareItsMixed_AndLeavesTheRest()
        {
            _terrain.Floor(0, 0, 0, 0);
            _terrain.WallRing(-1, -1, 1, 1);
            Pour(Tile(0, 0), 3f);
            Pour(Tile(0, 0), 1f, Water);

            FloorLiquidMix scooped = _tiles.Scoop(Tile(0, 0), 2f);

            Assert.That(scooped.Total, Is.EqualTo(2f).Within(1e-4f));
            Assert.That(scooped.LitresOf(Blood), Is.EqualTo(1.5f).Within(1e-3f));
            Assert.That(scooped.LitresOf(Water), Is.EqualTo(0.5f).Within(1e-3f));
            Assert.That(_tiles.LitresAt(Tile(0, 0)), Is.EqualTo(2f).Within(1e-4f));
            Assert.That(_tiles.Scoop(Tile(0, 0), 10f).Total, Is.EqualTo(2f).Within(1e-4f), "a big enough scoop takes it all");
            Assert.That(_tiles.LitresAt(Tile(0, 0)), Is.EqualTo(0f));
        }

        // As in /tg/: a dried stain "isn't thick enough to scoop up".
        [Test]
        public void Scoop_LeavesWhatHasDried()
        {
            _terrain.Floor(0, 0, 0, 0);
            _terrain.WallRing(-1, -1, 1, 1);
            Pour(Tile(0, 0), 3f);

            AgeBy(150f);
            Assert.That(_tiles.Scoop(Tile(0, 0), 10f).Total, Is.EqualTo(1.5f).Within(0.1f), "half dried, half wet");
            Assert.That(_tiles.DrynessAt(Tile(0, 0)), Is.EqualTo(1f).Within(0.05f), "the stain stays");

            AgeBy(400f);
            Assert.That(_tiles.Scoop(Tile(0, 0), 10f).Total, Is.EqualTo(0f));
            Assert.That(_tiles.Scoop(Tile(3, 3), 10f).Total, Is.EqualTo(0f), "nothing there");
        }

        [Test]
        public void ASnapshot_CarriesTheMix()
        {
            FloorLiquidMix mix = new(Water, 3f);
            mix.Add(Blood, 1f);
            FloorLiquidTileSnapshot snapshot = default;

            snapshot.SetMix(mix);
            FloorLiquidMix read = snapshot.GetMix();

            Assert.That(read.Total, Is.EqualTo(4f).Within(1e-4f));
            Assert.That(read.LitresOf(Water), Is.EqualTo(3f).Within(0.02f));
            Assert.That(read.LitresOf(Blood), Is.EqualTo(1f).Within(0.02f));
        }

        private static TileCoord Tile(int x, int y)
        {
            return new TileCoord(0, x, y);
        }

        // WALL | B
        // A    | WALL: the walls meet only corner to corner, and liquid runs through the gap between them.
        [Test]
        public void Liquid_RunsThroughAPinchBetweenTwoWalls_ButNotPastOneWall()
        {
            _terrain.WallRing(-1, -1, 2, 2);
            _terrain.Floor(0, 0, 0, 0);
            _terrain.Floor(1, 1, 1, 1);
            _terrain.Kinds[new Vector2Int(1, 0)] = FloorLiquidTileKind.Wall;
            _terrain.Kinds[new Vector2Int(0, 1)] = FloorLiquidTileKind.Wall;

            // The same corner with a window edge, not a wall, on one side of it.
            _terrain.WallRing(3, -1, 6, 2);
            _terrain.Floor(4, 0, 4, 1);
            _terrain.Floor(5, 1, 5, 1);
            _terrain.Kinds[new Vector2Int(5, 0)] = FloorLiquidTileKind.Wall;
            _terrain.Block(4, 0, 0);
            _terrain.Block(4, 1, 1);
            Pour(Tile(0, 0), 6f);
            Pour(Tile(4, 0), 6f);
            Settle();

            Assert.That(_tiles.LitresAt(Tile(1, 1)), Is.GreaterThan(1f), "it ran through the pinch");
            Assert.That(_tiles.LitresAt(Tile(0, 0)) + _tiles.LitresAt(Tile(1, 1)), Is.EqualTo(6f).Within(1e-3f), "none was lost");
            Assert.That(_tiles.LitresAt(Tile(5, 1)), Is.EqualTo(0f), "with only one wall at the corner it doesn't cut across");
        }

        private bool Pour(TileCoord tile, float litres, byte kind = Blood)
        {
            return _tiles.Pour(tile, Vector2.zero, 0f, new FloorLiquidMix(kind, litres));
        }

        private float TotalOf(byte kind, int reach)
        {
            float litres = 0f;
            for (int y = -reach; y <= reach; y++)
            {
                for (int x = -reach; x <= reach; x++)
                {
                    litres += _tiles.MixAt(Tile(x, y)).LitresOf(kind);
                }
            }

            return litres;
        }

        private void AgeBy(float seconds)
        {
            for (float passed = 0f; passed < seconds; passed++)
            {
                _tiles.Age(1f);
            }
        }

        private float SecondsToDry(float litres)
        {
            _terrain.Floor(0, 0, 0, 0);
            _terrain.WallRing(-1, -1, 1, 1);
            _tiles.Clear();
            Pour(Tile(0, 0), litres, Water);
            float seconds = 0f;
            while (_tiles.Count > 0 && seconds < 1000f)
            {
                _tiles.Age(1f);
                seconds++;
            }

            return seconds;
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
