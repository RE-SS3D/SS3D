using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Navigation
{
    /// <summary>
    /// A* over tiles, 8-connected. A diagonal step needs both tiles beside it open, so a path never cuts a wall's
    /// corner or squeezes between two walls that touch at a corner (the blast spread's rule). Reuses its buffers between
    /// searches, so keep one per caller. Main thread only.
    /// </summary>
    public sealed class GridPathfinder
    {
        /// <summary>
        /// Tiles a search may open before it gives up: a 38×38 area, well past a carp's 14-tile leash. A full 3000-tile
        /// search measured 6 ms in the editor (GridPathfinderTests), too much for a server tick.
        /// </summary>
        public const int MaxNodes = 1500;

        /// <summary>The longest path, in tiles, a search returns.</summary>
        public const int MaxPathLength = 80;

        private const float Diagonal = 1.41421356f;

        private static readonly Vector2Int[] Steps =
        {
            new(0, 1), new(1, 0), new(0, -1), new(-1, 0),
            new(1, 1), new(1, -1), new(-1, -1), new(-1, 1),
        };

        private readonly Dictionary<Vector2Int, int> _index = new();
        private readonly List<Node> _nodes = new();
        private readonly OpenHeap _open = new();
        private readonly int _maxNodes;
        private readonly int _maxPathLength;
        private INavGrid _grid;
        private Vector2Int _goal;
        private NavResult? _outcome;

        public GridPathfinder(int maxNodes = MaxNodes, int maxPathLength = MaxPathLength)
        {
            _maxNodes = maxNodes;
            _maxPathLength = maxPathLength;
        }

        /// <summary>Tiles opened by the last search; for tests and perf logs.</summary>
        public int LastNodesOpened => _nodes.Count;

        /// <summary>
        /// Fills <paramref name="path"/> with the tiles from the one after <paramref name="start"/> to
        /// <paramref name="goal"/>. The start tile itself need not be passable: a mover pushed into a doorway must still
        /// find its way out.
        /// </summary>
        public NavResult FindPath(INavGrid grid, Vector2Int start, Vector2Int goal, List<Vector2Int> path)
        {
            Begin(grid, start, goal);
            int steps = int.MaxValue;
            Continue(ref steps, path, out NavResult result);
            return result;
        }

        /// <summary>Starts a search that <see cref="Continue"/> carries out in parts; it ends the one before.</summary>
        public void Begin(INavGrid grid, Vector2Int start, Vector2Int goal)
        {
            _grid = grid;
            _goal = goal;
            _outcome = null;
            _index.Clear();
            _nodes.Clear();
            _open.Clear();
            grid.BeginSearch();

            if (start == goal)
            {
                _outcome = NavResult.Found;
            }
            else if (!grid.IsPassable(goal))
            {
                _outcome = NavResult.NoPath;
            }
            else
            {
                Open(start, -1, 0f, goal);
            }
        }

        /// <summary>
        /// Searches on for at most <paramref name="steps"/> tiles and takes off what it used. True when the search is over;
        /// <paramref name="path"/> and <paramref name="result"/> then are as <see cref="FindPath"/> gives them.
        /// </summary>
        public bool Continue(ref int steps, List<Vector2Int> path, out NavResult result)
        {
            path.Clear();
            _outcome ??= Search(ref steps, path);
            result = _outcome ?? NavResult.NoPath;
            return _outcome.HasValue;
        }

        /// <summary>Null when the steps ran out first.</summary>
        private NavResult? Search(ref int steps, List<Vector2Int> path)
        {
            while (_open.Count > 0)
            {
                if (steps <= 0)
                {
                    return null;
                }

                int current = _open.Pop();
                Node node = _nodes[current];
                if (node.Closed)
                {
                    continue;
                }

                steps--;
                node.Closed = true;
                _nodes[current] = node;
                if (node.Cell == _goal)
                {
                    return BuildPath(current, path);
                }

                if (_nodes.Count >= _maxNodes)
                {
                    return NavResult.TooFar;
                }

                Expand(_grid, current, node, _goal);
            }

            return NavResult.NoPath;
        }

        private void Expand(INavGrid grid, int current, Node node, Vector2Int goal)
        {
            for (int i = 0; i < Steps.Length; i++)
            {
                Vector2Int step = Steps[i];
                Vector2Int next = node.Cell + step;
                bool diagonal = step.x != 0 && step.y != 0;
                if (!grid.IsPassable(next)
                    || (diagonal ? !IsOpenDiagonal(grid, node.Cell, next) : grid.IsSealedBetween(node.Cell, next)))
                {
                    continue;
                }

                float cost = node.Cost + (diagonal ? Diagonal : 1f) + grid.BreakCost(next);
                if (_index.TryGetValue(next, out int existing))
                {
                    Node known = _nodes[existing];
                    if (known.Closed || known.Cost <= cost)
                    {
                        continue;
                    }

                    known.Cost = cost;
                    known.Parent = current;
                    _nodes[existing] = known;
                    _open.Push(existing, cost + Heuristic(next, goal));
                    continue;
                }

                Open(next, current, cost, goal);
            }
        }

        /// <summary>All three tiles open, and no pane on either way round the corner.</summary>
        private static bool IsOpenDiagonal(INavGrid grid, Vector2Int cell, Vector2Int next)
        {
            Vector2Int sideX = new(next.x, cell.y);
            Vector2Int sideY = new(cell.x, next.y);
            return IsOpen(grid, next) && IsOpen(grid, sideX) && IsOpen(grid, sideY)
                && !grid.IsSealedBetween(cell, sideX) && !grid.IsSealedBetween(sideX, next)
                && !grid.IsSealedBetween(cell, sideY) && !grid.IsSealedBetween(sideY, next);
        }

        /// <summary>Passable without breaking anything. Diagonal steps need it on all three tiles: no cutting a corner through a door.</summary>
        private static bool IsOpen(INavGrid grid, Vector2Int cell) => grid.IsPassable(cell) && grid.BreakCost(cell) <= 0f;

        private void Open(Vector2Int cell, int parent, float cost, Vector2Int goal)
        {
            int id = _nodes.Count;
            _nodes.Add(new Node { Cell = cell, Parent = parent, Cost = cost });
            _index[cell] = id;
            _open.Push(id, cost + Heuristic(cell, goal));
        }

        private NavResult BuildPath(int goalNode, List<Vector2Int> path)
        {
            for (int i = goalNode; _nodes[i].Parent >= 0; i = _nodes[i].Parent)
            {
                path.Add(_nodes[i].Cell);
            }

            path.Reverse();
            if (path.Count > _maxPathLength)
            {
                path.Clear();
                return NavResult.TooFar;
            }

            return NavResult.Found;
        }

        /// <summary>Octile distance: exact on an empty grid with diagonal steps.</summary>
        private static float Heuristic(Vector2Int from, Vector2Int to)
        {
            int dx = Mathf.Abs(from.x - to.x);
            int dy = Mathf.Abs(from.y - to.y);
            return Mathf.Max(dx, dy) + (Diagonal - 1f) * Mathf.Min(dx, dy);
        }

        private struct Node
        {
            public Vector2Int Cell;
            public int Parent;
            public float Cost;
            public bool Closed;
        }

        /// <summary>Min-heap of node ids on their estimated total cost. Stale entries are skipped when popped.</summary>
        private sealed class OpenHeap
        {
            private readonly List<(int Node, float Score)> _items = new();

            public int Count => _items.Count;

            public void Clear() => _items.Clear();

            public void Push(int node, float score)
            {
                _items.Add((node, score));
                int i = _items.Count - 1;
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (_items[parent].Score <= _items[i].Score)
                    {
                        break;
                    }

                    (_items[parent], _items[i]) = (_items[i], _items[parent]);
                    i = parent;
                }
            }

            public int Pop()
            {
                int top = _items[0].Node;
                int last = _items.Count - 1;
                _items[0] = _items[last];
                _items.RemoveAt(last);
                int i = 0;
                while (true)
                {
                    int left = i * 2 + 1, right = left + 1, smallest = i;
                    if (left < _items.Count && _items[left].Score < _items[smallest].Score) smallest = left;
                    if (right < _items.Count && _items[right].Score < _items[smallest].Score) smallest = right;
                    if (smallest == i)
                    {
                        break;
                    }

                    (_items[smallest], _items[i]) = (_items[i], _items[smallest]);
                    i = smallest;
                }

                return top;
            }
        }
    }
}
