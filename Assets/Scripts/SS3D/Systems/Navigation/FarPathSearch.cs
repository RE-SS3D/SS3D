using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Navigation
{
    /// <summary>
    /// Long searches, across the station, one at a time and a part every tick, so none of them costs a tick more than
    /// <see cref="StepsPerTick"/> tiles. Who asks keeps asking, each tick, until the answer is there. Main thread only.
    /// </summary>
    public sealed class FarPathSearch
    {
        /// <summary>/tg/ <c>AI_MULEBOT_PATH_LENGTH</c>.</summary>
        public const int MaxPathLength = 200;

        /// <summary>Well past the floor of a whole station; a search that has to read all of it takes about a second.</summary>
        public const int MaxNodes = 12000;

        /// <summary>A little under a millisecond: 3000 tiles measured 6 ms in the editor (GridPathfinderTests).</summary>
        public const int StepsPerTick = 400;

        /// <summary>An answer nobody came for is thrown away after this long, so it doesn't hold up the next one.</summary>
        public const int UnclaimedTicks = 60;

        private readonly GridPathfinder _finder = new(MaxNodes, MaxPathLength);
        private readonly List<Vector2Int> _found = new();
        private INavGrid _grid;
        private Vector2Int _start;
        private Vector2Int _goal;
        private NavResult _result;
        private bool _isOver;
        private int _steps = StepsPerTick;
        private int _unclaimed;

        /// <summary>Once a tick: searches on.</summary>
        public void Tick()
        {
            _steps = StepsPerTick;
            if (_grid == null)
            {
                return;
            }

            if (_isOver && ++_unclaimed > UnclaimedTicks)
            {
                Reset();
                return;
            }

            Advance();
        }

        /// <summary>
        /// The answer, once it is there. False while it is being searched, or while someone else's search runs: ask again next
        /// tick, from the same tile.
        /// </summary>
        public bool TryFindPath(INavGrid grid, Vector2Int start, Vector2Int goal, List<Vector2Int> path, out NavResult result)
        {
            if (_grid == null)
            {
                _grid = grid;
                _start = start;
                _goal = goal;
                _unclaimed = 0;
                _finder.Begin(grid, start, goal);
                Advance();
            }

            result = _result;
            if (!_isOver || _grid != grid || _start != start || _goal != goal)
            {
                return false;
            }

            path.Clear();
            path.AddRange(_found);
            Reset();
            return true;
        }

        /// <summary>Drops the search: its map is gone.</summary>
        public void Reset()
        {
            _grid = null;
            _isOver = false;
        }

        private void Advance()
        {
            if (!_isOver)
            {
                _isOver = _finder.Continue(ref _steps, _found, out _result);
            }
        }
    }
}
