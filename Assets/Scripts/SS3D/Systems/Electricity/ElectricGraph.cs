using QuikGraph;
using QuikGraph.Algorithms;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Which placed objects are electrically joined: a vertex per object (by its tile, layer and facing), an edge to each
    /// neighbour its connector reports. <see cref="ElectricitySubSystem"/> rebuilds it and makes a <see cref="Circuit"/> of
    /// each joined group.
    /// </summary>
    internal sealed class ElectricGraph
    {
        private record VerticeCoordinates(short X, short Y, byte Layer, byte Direction);

        private readonly UndirectedGraph<VerticeCoordinates, Edge<VerticeCoordinates>> _graph = new();

        public void Clear() => _graph.Clear();

        /// <summary>Adds <paramref name="tileObject"/> and joins it to its connector's neighbours.</summary>
        public void Add(PlacedTileObject tileObject)
        {
            if (tileObject == null)
                return;

            VerticeCoordinates deviceCoordinates = ToCoordinates(tileObject);

            if (!_graph.ContainsVertex(deviceCoordinates))
            {
                _graph.AddVertex(deviceCoordinates);
            }

            List<PlacedTileObject> neighbours = tileObject.Connector?.GetNeighbours();
            if (neighbours == null)
            {
                return;
            }

            foreach (PlacedTileObject neighbour in neighbours)
            {
                if (neighbour == null)
                    continue;

                VerticeCoordinates neighbourCoordinates = ToCoordinates(neighbour);
                if (!_graph.ContainsVertex(neighbourCoordinates))
                {
                    _graph.AddVertex(neighbourCoordinates);
                }

                if (!_graph.TryGetEdge(deviceCoordinates, neighbourCoordinates, out _))
                {
                    _graph.AddEdge(new(deviceCoordinates, neighbourCoordinates));
                }
            }
        }

        /// <summary>The electric devices of each joined group, looked up on <paramref name="map"/>. Without a map, the groups are empty.</summary>
        public List<List<IElectricDevice>> JoinedDevices(TileMap map)
        {
            Dictionary<VerticeCoordinates, int> components = new();
            _graph.ConnectedComponents(components);

            List<List<IElectricDevice>> groups = new();
            foreach (IGrouping<int, KeyValuePair<VerticeCoordinates, int>> component in components.GroupBy(pair => pair.Value))
            {
                List<IElectricDevice> devices = new();
                groups.Add(devices);
                if (map == null)
                    continue;

                foreach (VerticeCoordinates coord in component.Select(pair => pair.Key))
                {
                    ITileLocation location = map.GetTileLocation(
                        (TileLayer)coord.Layer,
                        new(coord.X, 0f, coord.Y));

                    if (location.TryGetPlacedObject(out PlacedTileObject placedObject, (Direction)coord.Direction)
                        && placedObject.TryGetComponent(out IElectricDevice device))
                    {
                        devices.Add(device);
                    }
                }
            }

            return groups;
        }

        private static VerticeCoordinates ToCoordinates(PlacedTileObject tileObject) =>
            new((short)tileObject.WorldOrigin.x, (short)tileObject.WorldOrigin.y,
                (byte)tileObject.Layer, (byte)tileObject.Direction);
    }
}
