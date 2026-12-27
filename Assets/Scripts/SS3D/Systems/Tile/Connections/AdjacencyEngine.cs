using SS3D.Systems.Tile.Connections.AdjacencyTypes;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Tile.Connections
{
    /// <summary>
    /// Server-side adjacency recompute queue. Replaces recursive neighbour ping-pong for engine-driven connectors.
    /// </summary>
    public sealed class AdjacencyEngine
    {
        /// <summary>
        /// What a load's placing and refresh take of a frame. In one go the refresh froze a 54,000-object station for over a second;
        /// placing a fixed 64 objects a frame instead left the server waiting for its 60 fps cap, 14 of the load's 17 s.
        /// </summary>
        public const float LoadFrameMilliseconds = 16f;

        private readonly TileMap _map;
        private bool _holdQueue;
        private readonly Queue<PlacedTileObject> _queue = new();
        private readonly HashSet<PlacedTileObject> _enqueued = new();

        public AdjacencyEngine(TileMap map)
        {
            _map = map;
        }

        public void QueueUpdate(PlacedTileObject tile)
        {
            if (tile == null || !_enqueued.Add(tile))
                return;

            _queue.Enqueue(tile);
        }

        public void QueueCascadeFrom(PlacedTileObject tile)
        {
            if (tile == null)
                return;

            QueueUpdate(tile);
            if (tile.tileObjectSO == null || !tile.tileObjectSO.IsMultiTile)
            {
                QueueNeighbours(tile.Layer, TileFootprint.Position(_map, tile));
                return;
            }

            foreach (Vector2Int cell in TileFootprint.WorldCells(tile))
                QueueNeighbours(tile.Layer, new Vector3(cell.x, 0f, cell.y));
        }

        /// <summary>
        /// Queues what surrounds a tile, which needs no object there: a removed one is already gone.
        /// </summary>
        public void QueueNeighbours(TileLayer layer, Vector3 worldPosition)
        {
            PlacedTileObject[] neighbours = _map.GetNeighbourPlacedObjects(layer, worldPosition);
            foreach (PlacedTileObject neighbour in neighbours)
            {
                if (neighbour != null && neighbour.TryGetComponent<IEngineDrivenAdjacency>(out _))
                    QueueUpdate(neighbour);
            }
        }

        /// <summary>
        /// Queues the FurnitureBase connectors on and around a Turf cell that join the Turf beside them
        /// (<see cref="IFollowsTurfNeighbours"/>), after a Turf object there was placed or cleared.
        /// </summary>
        public void QueueTurfFollowers(Vector3 worldPosition)
        {
            PlacedTileObject[] neighbours = _map.GetNeighbourPlacedObjects(TileLayer.FurnitureBase, worldPosition);
            foreach (PlacedTileObject neighbour in neighbours)
            {
                if (neighbour != null && neighbour.TryGetComponent<IFollowsTurfNeighbours>(out _))
                    QueueUpdate(neighbour);
            }

            // The grille under a window joins what the window joins.
            if (_map.TryGetTileLocation(TileLayer.FurnitureBase, worldPosition, out ITileLocation under)
                && under.TryGetPlacedObject(out PlacedTileObject own) && own != null
                && own.TryGetComponent<IFollowsTurfNeighbours>(out _))
                QueueUpdate(own);
        }

        /// <summary>Queues the hull walls around a cell whose plating came or went: it is what tells them their outside (<see cref="DualGrid.DualGridOutside"/>).</summary>
        public void QueueHullWalls(Vector3 worldPosition)
        {
            foreach (PlacedTileObject neighbour in _map.GetNeighbourPlacedObjects(TileLayer.Turf, worldPosition))
            {
                if (neighbour != null && ShuttleHullRules.IsHull(neighbour))
                    QueueUpdate(neighbour);
            }
        }

        /// <summary>
        /// Refreshes every tile of the map, about this long a frame. Each gets a turn of its own, so none queues its neighbours,
        /// and a pipe port has nothing to do: its pipes redraw themselves.
        /// </summary>
        public IEnumerator RefreshAll(float frameMilliseconds)
        {
            Stopwatch frame = Stopwatch.StartNew();
            foreach (TileChunk chunk in _map.GetAllChunks().ToList())
            {
                foreach (PlacedTileObject tile in chunk.GetAllTilePlacedObjects())
                {
                    if (tile == null || !tile.HasAdjacencyConnector)
                        continue;

                    if (tile.TryGetComponent<IEngineDrivenAdjacency>(out _))
                        QueueUpdate(tile);
                    else if (!tile.TryGetComponent<IPipePortDevice>(out _))
                    {
                        // A bin or chute works the queue off to see its pipe redrawn. Here the pipe gets its turn like the rest.
                        _holdQueue = true;
                        try
                        {
                            tile.UpdateAdjacencies();
                        }
                        finally
                        {
                            _holdQueue = false;
                        }
                    }
                }

                if (frame.Elapsed.TotalMilliseconds < frameMilliseconds)
                    continue;

                yield return null;
                frame.Restart();
            }

            while (ProcessFor(frameMilliseconds))
                yield return null;
        }

        public void ProcessQueue()
        {
            if (!_holdQueue)
                ProcessFor(float.MaxValue);
        }

        /// <summary>Works on the queue for about this long. True while some of it is left.</summary>
        public bool ProcessFor(float milliseconds)
        {
            Stopwatch spent = Stopwatch.StartNew();
            while (_queue.Count > 0)
            {
                if (spent.Elapsed.TotalMilliseconds >= milliseconds)
                    return true;

                PlacedTileObject tile = _queue.Dequeue();
                _enqueued.Remove(tile);

                if (tile == null)
                    continue;

                UpdateTile(tile);
            }

            return false;
        }

        private void UpdateTile(PlacedTileObject tile)
        {
            if (!tile.TryGetComponent(out IEngineDrivenAdjacency engineDriven))
                return;

            if (engineDriven is ICustomAdjacencyRecompute custom)
            {
                custom.RecomputeAdjacency(_map);
                return;
            }

            IConnectionRule rule = engineDriven.ConnectionRule;
            if (rule == null)
                return;

            AdjacencyMap adjacencyMap = ComputeAdjacencyMap(tile, rule, _map);
            engineDriven.SetAdjacencyConnections(adjacencyMap.SerializeToByte());
        }

        public static AdjacencyMap ComputeAdjacencyMap(PlacedTileObject tile, IConnectionRule rule, TileMap map)
        {
            if (tile.tileObjectSO != null && tile.tileObjectSO.IsMultiTile)
                return ComputeFootprintAdjacencyMap(tile, rule, map);

            AdjacencyMap adjacencyMap = new();
            PlacedTileObject[] neighbours = map.GetNeighbourPlacedObjects(tile.Layer, TileFootprint.Position(map, tile));

            for (Direction direction = Direction.North; direction <= Direction.NorthWest; direction++)
            {
                bool connected = ConnectsToward(tile, neighbours[(int)direction], rule, map, direction);
                adjacencyMap.SetConnection(direction,
                    new AdjacencyData(TileObjectGenericType.None, TileObjectSpecificType.None, connected));
            }

            return adjacencyMap;
        }

        /// <summary>
        /// <see cref="ComputeAdjacencyMap"/>'s four sides as bits (0 north, then clockwise), with nothing allocated for a
        /// one-cell object: what stands on a tile is asked every tick (firelocks, a flood's edges).
        /// </summary>
        public static byte CardinalConnections(PlacedTileObject tile, IConnectionRule rule, TileMap map)
        {
            bool isMultiTile = tile.tileObjectSO != null && tile.tileObjectSO.IsMultiTile;
            AdjacencyMap footprint = isMultiTile ? ComputeFootprintAdjacencyMap(tile, rule, map) : null;
            Vector3 position = TileFootprint.Position(map, tile);
            byte connections = 0;
            for (int side = 0; side < 4; side++)
            {
                Direction direction = (Direction)(side * 2);
                bool connected = isMultiTile
                    ? footprint.HasConnection(direction)
                    : ConnectsToward(tile, TileNeighbours.Of(map, tile.Layer, position, direction), rule, map, direction);
                if (connected)
                    connections |= (byte)(1 << side);
            }

            return connections;
        }

        private static bool ConnectsToward(PlacedTileObject tile, PlacedTileObject neighbour, IConnectionRule rule, TileMap map, Direction direction) =>
            rule.IsConnected(tile, neighbour)
                || (rule is ICrossLayerConnectionRule crossLayer && crossLayer.IsConnectedAcrossLayers(tile, direction, map));

        /// <summary>
        /// A multi-cell object connects toward a direction when anything outside its footprint, next to any of its
        /// cells that way, does: a wide door has a wall at each end, each beside a different cell.
        /// </summary>
        private static AdjacencyMap ComputeFootprintAdjacencyMap(PlacedTileObject tile, IConnectionRule rule, TileMap map)
        {
            AdjacencyMap adjacencyMap = new();
            List<Vector2Int> cells = TileFootprint.WorldCells(tile);
            bool[] connected = new bool[8];

            foreach (Vector2Int cell in cells)
            {
                PlacedTileObject[] neighbours = map.GetNeighbourPlacedObjects(tile.Layer, new Vector3(cell.x, 0f, cell.y));
                for (Direction direction = Direction.North; direction <= Direction.NorthWest; direction++)
                {
                    var step = TileHelper.ToCardinalVector(direction);
                    if (connected[(int)direction] || cells.Contains(cell + new Vector2Int(step.Item1, step.Item2)))
                        continue;

                    connected[(int)direction] = rule.IsConnected(tile, neighbours[(int)direction]);
                }
            }

            for (Direction direction = Direction.North; direction <= Direction.NorthWest; direction++)
            {
                adjacencyMap.SetConnection(direction,
                    new AdjacencyData(TileObjectGenericType.None, TileObjectSpecificType.None, connected[(int)direction]));
            }

            return adjacencyMap;
        }
    }
}
