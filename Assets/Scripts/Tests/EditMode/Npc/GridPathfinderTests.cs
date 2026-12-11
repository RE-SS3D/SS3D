using NUnit.Framework;
using SS3D.Systems.Navigation;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace EditorTests.Npc
{
    public class GridPathfinderTests
    {
        /// <summary>A map drawn in text, top row = highest y: '#' wall, 'D' closed door, 'd' open door, '.' floor, ' ' space.</summary>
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

            public void BeginSearch() { }

            public bool IsPassable(Vector2Int cell)
            {
                Reads++;
                int row = _rows.Length - 1 - cell.y;
                if (row < 0 || row >= _rows.Length || cell.x < 0 || cell.x >= _rows[row].Length)
                {
                    return false;
                }

                char c = _rows[row][cell.x];
                bool hasCell = c != ' ';
                TileOccupancy occupancy = new()
                {
                    HasPlenum = c is '.' or 'd' or 'D',
                    HasWall = c == '#',
                    IsDoor = c is 'd' or 'D',
                    BlockedEdges = c == 'D' ? (byte)0b1111 : (byte)0,
                };
                return NavWalkability.IsPassable(hasCell, occupancy, _mode);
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
            Stopwatch watch = Stopwatch.StartNew();
            NavResult result = _finder.FindPath(grid, new Vector2Int(10, 10), new Vector2Int(190, 190), _path);
            watch.Stop();
            UnityEngine.Debug.Log($"[Nav] {result} after {_finder.LastNodesOpened} tiles in {watch.Elapsed.TotalMilliseconds:F2} ms");
            Assert.LessOrEqual(_finder.LastNodesOpened, GridPathfinder.MaxNodes + 8);
            Assert.Less(watch.Elapsed.TotalMilliseconds, 10.0, "editor timing is noisy: this only catches a blow-up");
        }
    }
}
