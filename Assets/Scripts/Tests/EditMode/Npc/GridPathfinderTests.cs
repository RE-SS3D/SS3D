using NUnit.Framework;
using SS3D.Systems.Navigation;
using SS3D.Systems.Tile;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace EditorTests.Npc
{
    public class GridPathfinderTests
    {
        /// <summary>
        /// A map drawn in text, top row = highest y: '#' wall, 'D' closed door, 'd' open door, 'W' window, 'F' window frame with no glass, '.' floor,
        /// 'L' solid furniture (a counter, a machine: <see cref="TileOccupancy.BlocksWalker"/>), 'T' a table (floor to a walker),
        /// ' ' space. With <see cref="BreaksThrough"/>, closed doors and windows pass at a cost, as for a hunting carp.
        /// <see cref="ExtraBlocked"/> stands in for the NPCs' furniture footprints, as <c>TileNavGrid</c> applies them.
        /// </summary>
        private sealed class TextGrid : INavGrid
        {
            private readonly string[] _rows;
            private readonly NavMode _mode;

            public TextGrid(NavMode mode, params string[] rows)
            {
                _rows = rows;
                _mode = mode;
            }

            public int Reads { get; private set; }

            public bool BreaksThrough { get; set; }

            public HashSet<Vector2Int> ExtraBlocked { get; } = new();

            public void BeginSearch() { }

            public bool IsPassable(Vector2Int cell)
            {
                Reads++;
                return Read(cell, out bool open, out bool breakable) && (open || (BreaksThrough && breakable));
            }

            public float BreakCost(Vector2Int cell) =>
                BreaksThrough && Read(cell, out bool open, out bool breakable) && !open && breakable ? TileNavGrid.BreakTileCost : 0f;

            private bool Read(Vector2Int cell, out bool open, out bool breakable)
            {
                open = false;
                breakable = false;
                int row = _rows.Length - 1 - cell.y;
                if (row < 0 || row >= _rows.Length || cell.x < 0 || cell.x >= _rows[row].Length)
                {
                    return false;
                }

                char c = _rows[row][cell.x];
                bool hasCell = c != ' ';
                TileOccupancy occupancy = new()
                {
                    HasPlenum = c is '.' or 'd' or 'D' or 'W' or 'F' or 'L' or 'T',
                    BlocksWalker = c == 'L',
                    BlocksRoller = c is 'L' or 'T',
                    HasWall = c is '#' or 'W' or 'F',
                    IsWindow = c is 'W' or 'F',
                    IsEmptyWindowFrame = c == 'F',
                    IsDoor = c is 'd' or 'D',
                    BlockedEdges = c is 'D' or 'W' ? (byte)0b1111 : (byte)0,
                };
                open = NavWalkability.IsPassable(hasCell, occupancy, _mode) && !ExtraBlocked.Contains(cell);
                breakable = NavWalkability.IsBreakable(hasCell, occupancy);
                return true;
            }
        }

        private readonly GridPathfinder _finder = new();
        private readonly List<Vector2Int> _path = new();

        [Test]
        public void GoesAroundAWall()
        {
            TextGrid grid = new(NavMode.Flyer,
                ".....",
                ".###.",
                ".....");
            Assert.AreEqual(NavResult.Found, _finder.FindPath(grid, new Vector2Int(0, 1), new Vector2Int(4, 1), _path));
            Assert.AreEqual(new Vector2Int(4, 1), _path[_path.Count - 1]);
            foreach (Vector2Int cell in _path)
            {
                Assert.IsTrue(grid.IsPassable(cell), $"path crosses {cell}");
            }
        }

        [Test]
        public void ClosedDoorBlocksAndOpenDoorDoesNot()
        {
            string[] closed = { "###", ".D.", "###" };
            string[] open = { "###", ".d.", "###" };
            Assert.AreEqual(NavResult.NoPath,
                _finder.FindPath(new TextGrid(NavMode.Flyer, closed), new Vector2Int(0, 1), new Vector2Int(2, 1), _path));
            Assert.AreEqual(NavResult.Found,
                _finder.FindPath(new TextGrid(NavMode.Flyer, open), new Vector2Int(0, 1), new Vector2Int(2, 1), _path));
        }

        [Test]
        public void AHunterBreaksThroughAClosedDoorOrWindowButNeverAWall()
        {
            string[] door = { "###", ".D.", "###" };
            string[] window = { "###", ".W.", "###" };
            string[] wall = { "###", ".#.", "###" };
            Assert.AreEqual(NavResult.Found, _finder.FindPath(Hunter(door), new Vector2Int(0, 1), new Vector2Int(2, 1), _path));
            Assert.AreEqual(new List<Vector2Int> { new(1, 1), new(2, 1) }, _path);
            Assert.AreEqual(NavResult.Found, _finder.FindPath(Hunter(window), new Vector2Int(0, 1), new Vector2Int(2, 1), _path));
            Assert.AreEqual(NavResult.NoPath, _finder.FindPath(Hunter(wall), new Vector2Int(0, 1), new Vector2Int(2, 1), _path));
        }

        [Test]
        public void AHunterGoesRoundRatherThanBreakWhenTheWayRoundIsShort()
        {
            // Round by the open floor below is 6 steps; through the window, 2 and a break.
            TextGrid grid = Hunter(
                ".#.",
                ".W.",
                ".#.",
                "...");
            Assert.AreEqual(NavResult.Found, _finder.FindPath(grid, new Vector2Int(0, 2), new Vector2Int(2, 2), _path));
            CollectionAssert.DoesNotContain(_path, new Vector2Int(1, 2));
        }

        [Test]
        public void AHunterNeverCutsACornerThroughSomethingItMustBreak()
        {
            // Diagonal from (0,0) to (1,1) would graze the window at (1,0): it goes by (0,1) instead.
            TextGrid grid = Hunter(
                "..",
                ".W");
            Assert.AreEqual(NavResult.Found, _finder.FindPath(grid, new Vector2Int(0, 0), new Vector2Int(1, 1), _path));
            Assert.AreEqual(new List<Vector2Int> { new(0, 1), new(1, 1) }, _path);
        }

        [Test]
        public void AFlyerPassesAWindowFrameWithNoGlass_AWalkerDoesnt()
        {
            string[] frame = { "###", ".F.", "###" };
            Assert.AreEqual(NavResult.Found,
                _finder.FindPath(new TextGrid(NavMode.Flyer, frame), new Vector2Int(0, 1), new Vector2Int(2, 1), _path));
            Assert.AreEqual(NavResult.NoPath,
                _finder.FindPath(new TextGrid(NavMode.Walker, frame), new Vector2Int(0, 1), new Vector2Int(2, 1), _path));
        }

        [Test]
        public void AWalkerGoesRoundSolidFurniture_AFlyerOverIt()
        {
            string[] counter = { "#####", ".LLL.", "....." };
            Assert.AreEqual(NavResult.Found,
                _finder.FindPath(new TextGrid(NavMode.Walker, counter), new Vector2Int(0, 1), new Vector2Int(4, 1), _path));
            CollectionAssert.DoesNotContain(_path, new Vector2Int(2, 1));
            Assert.AreEqual(NavResult.Found,
                _finder.FindPath(new TextGrid(NavMode.Flyer, counter), new Vector2Int(0, 1), new Vector2Int(4, 1), _path));
            Assert.AreEqual(4, _path.Count, "a flyer goes straight over the counter");
        }

        [Test]
        public void ARollerGoesRoundATable()
        {
            string[] table = { "#####", ".TTT.", "....." };
            Assert.AreEqual(NavResult.Found,
                _finder.FindPath(new TextGrid(NavMode.Roller, table), new Vector2Int(0, 1), new Vector2Int(4, 1), _path));
            CollectionAssert.DoesNotContain(_path, new Vector2Int(2, 1), "a MULEbot doesn't fit under it");
        }

        [Test]
        public void AWalkerPassesUnderATable()
        {
            string[] table = { "#####", ".TTT.", "#####" };
            Assert.AreEqual(NavResult.Found,
                _finder.FindPath(new TextGrid(NavMode.Walker, table), new Vector2Int(0, 1), new Vector2Int(4, 1), _path));
            Assert.AreEqual(4, _path.Count);
        }

        [Test]
        public void AWalkerGoesRoundAnExtraBlockedTile()
        {
            // A locker dragged into the room's middle: the tile map can't see it, the footprints can.
            TextGrid grid = new(NavMode.Walker, "...", "...", "...");
            grid.ExtraBlocked.Add(new Vector2Int(1, 1));
            Assert.AreEqual(NavResult.Found, _finder.FindPath(grid, new Vector2Int(0, 1), new Vector2Int(2, 1), _path));
            CollectionAssert.DoesNotContain(_path, new Vector2Int(1, 1));

            TextGrid corridor = new(NavMode.Walker, "#####", ".....", "#####");
            corridor.ExtraBlocked.Add(new Vector2Int(2, 1));
            Assert.AreEqual(NavResult.NoPath, _finder.FindPath(corridor, new Vector2Int(0, 1), new Vector2Int(4, 1), _path));
        }

        private static TextGrid Hunter(params string[] rows) => new(NavMode.Flyer, rows) { BreaksThrough = true };

        [Test]
        public void NeverCutsAWallCorner()
        {
            // The diagonal from (0,0) to (1,1) passes the corner of the wall at (1,0): not allowed.
            TextGrid grid = new(NavMode.Flyer,
                "..",
                ".#");
            Assert.AreEqual(NavResult.Found, _finder.FindPath(grid, new Vector2Int(0, 0), new Vector2Int(1, 1), _path));
            Assert.AreEqual(new List<Vector2Int> { new(0, 1), new(1, 1) }, _path);
        }

        [Test]
        public void NeverSqueezesBetweenTouchingCorners()
        {
            TextGrid grid = new(NavMode.Flyer,
                "#.",
                ".#");
            Assert.AreEqual(NavResult.NoPath, _finder.FindPath(grid, new Vector2Int(0, 0), new Vector2Int(1, 1), _path));
        }

        [Test]
        public void FlyersCrossSpaceAndWalkersDont()
        {
            string[] gap = { ".  ." };
            Assert.AreEqual(NavResult.Found,
                _finder.FindPath(new TextGrid(NavMode.Flyer, gap), new Vector2Int(0, 0), new Vector2Int(3, 0), _path));
            Assert.AreEqual(NavResult.NoPath,
                _finder.FindPath(new TextGrid(NavMode.Walker, gap), new Vector2Int(0, 0), new Vector2Int(3, 0), _path));
        }

        [Test]
        public void TakesDiagonalsOnOpenFloor()
        {
            TextGrid grid = new(NavMode.Flyer, ".....", ".....", ".....", ".....", ".....");
            Assert.AreEqual(NavResult.Found, _finder.FindPath(grid, new Vector2Int(0, 0), new Vector2Int(4, 4), _path));
            Assert.AreEqual(4, _path.Count);
        }

        [Test]
        public void AWalledOffGoalIsNoPath()
        {
            TextGrid grid = new(NavMode.Flyer, ".#.", ".#.", ".#.");
            Assert.AreEqual(NavResult.NoPath, _finder.FindPath(grid, new Vector2Int(0, 1), new Vector2Int(2, 1), _path));
            Assert.AreEqual(NavResult.NoPath, _finder.FindPath(grid, new Vector2Int(0, 1), new Vector2Int(1, 1), _path));
        }

        [Test]
        public void GivesUpOnAGoalTooFarAway()
        {
            string row = new('.', 200);
            TextGrid grid = new(NavMode.Flyer, row);
            Assert.AreEqual(NavResult.TooFar, _finder.FindPath(grid, new Vector2Int(0, 0), new Vector2Int(150, 0), _path));
            Assert.IsEmpty(_path);
        }

        [Test]
        public void AFarSearchGoes200Tiles_AndNoFurther()
        {
            TextGrid grid = new(NavMode.Roller, new string('.', 300));
            FarPathSearch far = new();
            Assert.AreEqual(NavResult.Found, FarResult(far, grid, new Vector2Int(200, 0), out _));
            Assert.AreEqual(200, _path.Count);
            Assert.AreEqual(NavResult.TooFar, FarResult(far, grid, new Vector2Int(201, 0), out _));
            Assert.IsEmpty(_path);
        }

        [Test]
        public void AFarSearchIsSpreadOverTicks_OneAtATime()
        {
            // The goal is walled off, so the whole 70 by 70 room is searched first.
            string[] rows = new string[72];
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = new string(i == 1 ? '#' : '.', 70);
            }

            TextGrid grid = new(NavMode.Roller, rows);
            FarPathSearch far = new();
            Vector2Int walledOff = new(0, 71);
            Assert.IsFalse(far.TryFindPath(grid, Vector2Int.zero, walledOff, _path, out _));
            Assert.IsFalse(far.TryFindPath(grid, Vector2Int.zero, Vector2Int.right, _path, out _), "another has to wait");
            Assert.AreEqual(NavResult.NoPath, FarResult(far, grid, walledOff, out int ticks));
            Assert.AreEqual(4900 / FarPathSearch.StepsPerTick, ticks, 1);
            Assert.AreEqual(NavResult.Found, FarResult(far, grid, Vector2Int.right, out _), "then it is its turn");
        }

        [Test]
        public void AFarAnswerNobodyComesFor_MakesRoom()
        {
            TextGrid grid = new(NavMode.Roller, new string('.', 300));
            FarPathSearch far = new();
            string[] rows = new string[40];
            Array.Fill(rows, new string('.', 40));
            rows[1] = new string('#', 40);
            Assert.IsFalse(far.TryFindPath(new TextGrid(NavMode.Roller, rows), Vector2Int.zero, new Vector2Int(0, 39), _path, out _));
            Assert.AreEqual(NavResult.Found, FarResult(far, grid, new Vector2Int(5, 0), out int ticks));
            Assert.Greater(ticks, FarPathSearch.UnclaimedTicks);
        }

        private NavResult FarResult(FarPathSearch far, INavGrid grid, Vector2Int goal, out int ticks)
        {
            NavResult result;
            for (ticks = 0; !far.TryFindPath(grid, Vector2Int.zero, goal, _path, out result); ticks++)
            {
                Assert.Less(ticks, 200, "no answer");
                far.Tick();
            }

            return result;
        }

        [Test]
        public void ASearchOverABigRoomStaysUnderAMillisecondish()
        {
            // A goal behind a wall right across the room opens the full node budget: the worst case the server pays.
            string[] rows = new string[200];
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = new string('.', 200);
            }

            rows[100] = new string('#', 200);
            TextGrid grid = new(NavMode.Flyer, rows);
            _finder.FindPath(grid, new Vector2Int(10, 10), new Vector2Int(190, 190), _path); // warm up
            // Best of five against a loose bound: a GitHub-hosted runner takes ~10 ms even on its fastest run,
            // so this only catches a several-fold slowdown per tile. The node-count assert bounds the work itself.
            NavResult result = NavResult.TooFar;
            double fastestMs = double.MaxValue;
            for (int run = 0; run < 5; run++)
            {
                Stopwatch watch = Stopwatch.StartNew();
                result = _finder.FindPath(grid, new Vector2Int(10, 10), new Vector2Int(190, 190), _path);
                watch.Stop();
                fastestMs = Math.Min(fastestMs, watch.Elapsed.TotalMilliseconds);
            }

            UnityEngine.Debug.Log($"[Nav] {result} after {_finder.LastNodesOpened} tiles, fastest of 5 in {fastestMs:F2} ms");
            Assert.LessOrEqual(_finder.LastNodesOpened, GridPathfinder.MaxNodes + 8);
            Assert.Less(fastestMs, 50.0, "editor timing is noisy: this only catches a blow-up");
        }
    }
}
