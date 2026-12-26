using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The footprints, drips and mopped films on the floors, as the server keeps them: the oldest give way to the newest, on a
    /// tile and in the station, water's dry up and blood's stay, a tile that is no floor any more or is mopped has none, and a
    /// client is sent what changed or, joining, all there are.
    /// </summary>
    public sealed class FloorMarksTests
    {
        private const byte Blood = 1;
        private const byte Water = 2;

        private static readonly FloorLiquidTraits[] Kinds =
        {
            new(),
            new(1f, 1f, FloorLiquidDrying.Stains, 300f),
            new(0.5f, 1.3f, FloorLiquidDrying.DriesUp, 120f),
        };

        private readonly List<FloorMark> _changes = new();

        private FloorMarks _marks;

        [SetUp]
        public void SetUp() => _marks = new FloorMarks(Kinds);

        [Test]
        public void At_KeepsWhereAndWhichWay()
        {
            FloorMark mark = FloorMark.At(new Vector3(-3.21f, 1.5f, 7.04f), -90f, FloorMarkShape.ShoeLeft, 0.3f, 0.5f, new FloorLiquidMix(Blood, 1f));

            Assert.That(Vector3.Distance(mark.Position, new Vector3(-3.21f, 1.5f, 7.04f)), Is.LessThan(0.001f));
            Assert.That(mark.Yaw, Is.EqualTo(270f).Within(1f));
            Assert.That(mark.Tile, Is.EqualTo(new TileCoord(0, -3, 7)));
            Assert.That(FloorLiquidMix.Unpack(mark.Kinds, mark.Shares, 1f).Main, Is.EqualTo(Blood));
        }

        [Test]
        public void Add_PastATilesShare_TakesItsOldestPlace()
        {
            for (int i = 0; i < FloorMarks.MostOnTile + 5; i++)
            {
                _marks.Add(Print(0, Blood), i);
            }

            _marks.Add(Print(4, Blood), 100f);

            Assert.That(_marks.Count, Is.EqualTo(FloorMarks.MostOnTile + 1), "another tile has a share of its own");
        }

        [Test]
        public void Add_PastTheStationsShare_TakesTheOldestPlace()
        {
            for (int i = 0; i < FloorMarks.Most + 3; i++)
            {
                _marks.Add(Print(i / 10, Blood), i);
            }

            Assert.That(_marks.Count, Is.EqualTo(FloorMarks.Most));
            Assert.That(_marks.Snapshot(0f).Count(mark => mark.Tile.Grid.x == 0), Is.EqualTo(7), "the first three laid are gone");
        }

        [Test]
        public void Recheck_DriesUpWatersMarks_AndLeavesBloods()
        {
            _marks.Add(Print(0, Water), 0f);
            _marks.Add(Print(0, Blood), 0f);

            _marks.Recheck(20f, _ => true);
            Assert.That(_marks.Count, Is.EqualTo(2), "still wet");

            _marks.Recheck(10000f, _ => true);
            Assert.That(_marks.Count, Is.EqualTo(1));
            Assert.That(FloorLiquidMix.Unpack(_marks.Snapshot(0f)[0].Kinds, _marks.Snapshot(0f)[0].Shares, 1f).Main, Is.EqualTo(Blood));
        }

        [Test]
        public void Recheck_WhereTheFloorIsGone_TakesItsMarks()
        {
            _marks.Add(Print(0, Blood), 0f);
            _marks.Add(Print(1, Blood), 0f);

            _marks.Recheck(1f, tile => tile.Grid.x != 0);

            Assert.That(_marks.Snapshot(1f).Single().Tile.Grid.x, Is.EqualTo(1));
        }

        [Test]
        public void TakeChanges_SendsOnlyWhatChanged_AndEmptiesWhatLeft()
        {
            _marks.Add(Print(0, Blood), 0f);
            Assert.That(_marks.TakeChanges(_changes, 3f), Is.True);
            Assert.That(_changes.Single().Age, Is.EqualTo(3));
            Assert.That(_marks.TakeChanges(_changes, 3f), Is.False);

            ushort slot = _marks.Snapshot(3f)[0].Slot;
            _marks.Recheck(4f, _ => false);

            Assert.That(_marks.TakeChanges(_changes, 4f), Is.True);
            Assert.That(_changes.Single().Slot, Is.EqualTo(slot));
            Assert.That(_changes.Single().Strength, Is.EqualTo(0));
        }

        [Test]
        public void DripsOn_CountsOnlyDrips()
        {
            _marks.Add(Print(0, Blood), 0f);
            _marks.Add(Film(0, Water), 0f);
            _marks.Add(FloorMark.At(Vector3.zero, 0f, FloorMarkShape.Drip, 0.1f, 1f, new FloorLiquidMix(Blood, 0.02f)), 0f);

            Assert.That(_marks.DripsOn(new TileCoord(0, 0, 0)), Is.EqualTo(1));
        }

        [Test]
        public void Wipe_TakesAllOfATilesMarks_AndTellsClients()
        {
            _marks.Add(Print(0, Blood), 0f);
            _marks.Add(Film(0, Blood), 0f);
            _marks.Add(Print(1, Blood), 0f);
            _marks.TakeChanges(_changes, 0f);

            Assert.That(_marks.Wipe(new TileCoord(0, 0, 0)), Is.True);

            Assert.That(_marks.Snapshot(0f).Single().Tile.Grid.x, Is.EqualTo(1));
            Assert.That(_marks.TakeChanges(_changes, 0f), Is.True);
            Assert.That(_changes.Select(mark => mark.Strength), Is.EqualTo(new byte[] { 0, 0 }));
            Assert.That(_marks.Wipe(new TileCoord(0, 0, 0)), Is.False, "nothing left on it");
        }

        [Test]
        public void TryGetFilm_FindsTheMoppedTile_AndHowDryItIs()
        {
            _marks.Add(Print(0, Blood), 0f);
            Assert.That(_marks.TryGetFilm(new TileCoord(0, 0, 0), 0f, out _, out _), Is.False, "a print is no film");

            _marks.Add(Film(0, Water), 10f);

            Assert.That(_marks.TryGetFilm(new TileCoord(0, 0, 0), 10f, out FloorLiquidMix mix, out float fresh), Is.True);
            Assert.That(mix.Main, Is.EqualTo(Water));
            Assert.That(fresh, Is.EqualTo(0f));
            Assert.That(_marks.TryGetFilm(new TileCoord(0, 0, 0), 20f, out _, out float later), Is.True);
            Assert.That(later, Is.GreaterThan(0f));
            Assert.That(_marks.TryGetFilm(new TileCoord(0, 1, 0), 10f, out _, out _), Is.False);
        }

        [Test]
        public void Recheck_AFilmOfWater_DriesUp()
        {
            _marks.Add(Film(0, Water), 0f);

            _marks.Recheck(10000f, _ => true);

            Assert.That(_marks.Count, Is.EqualTo(0));
        }

        // Water's film takes 30 s here: 5 mL more adds half of that, and any more 0.6 of it, up to fifteen films' time.
        [TestCase(5f, 1, 15f)]
        [TestCase(70f, 1, 18f)]
        [TestCase(70f, 100, 420f)]
        public void Add_CoatsOfAFilm_DryOneAfterAnother(float millilitres, int coats, float waits)
        {
            _marks.Add(Film(0, Water), 0f, millilitres);
            for (int i = 0; i < coats; i++)
            {
                _marks.Add(Film(0, Water), 0f, millilitres);
            }

            Assert.That(_marks.Count, Is.EqualTo(1), "one film");
            Assert.That(_marks.Snapshot(0f).Single().Age, Is.EqualTo(-waits));
            Assert.That(_marks.TryGetFilm(new TileCoord(0, 0, 0), waits, out _, out float dryness), Is.True);
            Assert.That(dryness, Is.EqualTo(0f).Within(0.001f), "wet while a coat is left over the last");
            _marks.Recheck(waits + 29f, _ => true);
            Assert.That(_marks.Count, Is.EqualTo(1));
            _marks.Recheck(waits + 31f, _ => true);
            Assert.That(_marks.Count, Is.EqualTo(0));
        }

        [Test]
        public void Add_ACoatOverADryingFilm_IsNeverLessThanAFreshOne()
        {
            _marks.Add(Film(0, Water), 0f, 1f);
            _marks.Add(Film(0, Water), 29f, 1f);

            Assert.That(_marks.TryGetFilm(new TileCoord(0, 0, 0), 29f, out _, out float dryness), Is.True);
            Assert.That(dryness, Is.EqualTo(0f));
            Assert.That(_marks.Snapshot(29f).Single().Age, Is.EqualTo(0));
        }

        [Test]
        public void Wipe_ByAMopWetWithTheSame_LeavesItsFilmForAnotherCoat()
        {
            _marks.Add(Print(0, Blood), 0f);
            _marks.Add(Film(0, Water), 0f);

            _marks.Wipe(new TileCoord(0, 0, 0), Water);
            Assert.That(_marks.Snapshot(0f).Single().IsFilm, Is.True, "the print goes, the film stays");
            _marks.Wipe(new TileCoord(0, 0, 0), Blood);
            Assert.That(_marks.Count, Is.EqualTo(0));
        }

        [Test]
        public void TheSameCellOfTwoMaps_IsTwoTiles()
        {
            FloorMark aboard = FloorMark.At(Vector3.zero, 0f, FloorMarkShape.Drip, 0.1f, 1f, new FloorLiquidMix(Blood, 0.02f), 7);
            _marks.Add(aboard, 0f);
            _marks.Add(Print(0, Blood), 0f);

            Assert.That(_marks.DripsOn(new TileCoord(7, 0, 0)), Is.EqualTo(1));
            Assert.That(_marks.DripsOn(new TileCoord(0, 0, 0)), Is.EqualTo(0));
            Assert.That(_marks.Wipe(new TileCoord(7, 0, 0)), Is.True);
            Assert.That(_marks.Snapshot(0f).Single().Tile, Is.EqualTo(new TileCoord(0, 0, 0)), "the station's stays");
        }

        private static FloorMark Print(int x, byte kind) =>
            FloorMark.At(new Vector3(x, 0f, 0f), 0f, FloorMarkShape.ShoeRight, 0.3f, 1f, new FloorLiquidMix(kind, 1f));

        private static FloorMark Film(int x, byte kind) =>
            FloorMark.At(new Vector3(x, 0f, 0f), 0f, FloorMarkShape.Film, 1.1f, 0.45f, new FloorLiquidMix(kind, 1f));
    }
}
