using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Which placed objects are electrically joined: a vertex per object, joined to the devices on its tile and beside it.
    /// <see cref="ElectricitySubSystem"/> rebuilds it and makes a <see cref="Circuit"/> of each joined group. Only the groups
    /// are ever asked for, so it keeps a union-find, not edges.
    /// </summary>
    /// <remarks>
    /// It works from the devices' own tiles and never searches the map. Cable runs need no walk: each cable is a device too,
    /// so it joins the cables beside it and whatever stands on its tile. A tile is a map's: a shuttle's circuits never touch the
    /// station's.
    /// </remarks>
    internal sealed class ElectricGraph
    {
        private const int None = -1;

        private readonly Dictionary<PlacedTileObject, int> _indexByObject = new();
        private readonly List<PlacedTileObject> _objects = new();
        private readonly List<int> _parent = new();
        private readonly List<int> _size = new();

        // The devices covering each tile, as a chain through _standing: a station has thousands of tiles with one or two.
        private readonly CellMap<int> _firstStanding = new();
        private readonly List<Standing> _standing = new();

        private readonly struct Standing
        {
            public readonly int Device;
            public readonly TileLayer Layer;
            public readonly int Next;

            public Standing(int device, TileLayer layer, int next)
            {
                Device = device;
                Layer = layer;
                Next = next;
            }
        }

        public void Clear()
        {
            _indexByObject.Clear();
            _objects.Clear();
            _parent.Clear();
            _size.Clear();
            _firstStanding.Clear();
            _standing.Clear();
        }

        /// <summary>
        /// Starts over with <paramref name="devices"/>, every device on the grid: the groups their connectors'
        /// <c>GetNeighbours</c> give, without building that list for each of a station's 2000 devices.
        /// </summary>
        public void Rebuild(IReadOnlyList<PlacedTileObject> devices)
        {
            Clear();
            for (int i = 0; i < devices.Count; i++)
                Stand(IndexOf(devices[i]), devices[i]);

            for (int i = 0; i < devices.Count; i++)
                Join(devices[i]);
        }

        private void Stand(int device, PlacedTileObject tileObject)
        {
            if (tileObject.tileObjectSO is not { IsMultiTile: true })
            {
                StandOn(new TileCoord(tileObject.MapId, tileObject.WorldOrigin), device, tileObject.Layer);
                return;
            }

            foreach (Vector2Int cell in TileFootprint.WorldCells(tileObject))
                StandOn(new TileCoord(tileObject.MapId, cell), device, tileObject.Layer);
        }

        private void StandOn(TileCoord cell, int device, TileLayer layer)
        {
            int next = _firstStanding.TryGetValue(cell, out int first) ? first : None;
            _firstStanding[cell] = _standing.Count;
            _standing.Add(new Standing(device, layer, next));
        }

        private void Join(PlacedTileObject tileObject)
        {
            int device = IndexOf(tileObject);
            if (tileObject.Connector is not (ElectricAdjacencyConnector or CablesAdjacencyConnector))
            {
                JoinConnectorNeighbours(device, tileObject);
                return;
            }

            // The rule of ElectricNeighbourLookup.AddObjectsNear.
            TileCoord cell = new(tileObject.MapId, tileObject.WorldOrigin);
            for (int i = FirstOn(cell); i != None; i = _standing[i].Next)
                Union(device, _standing[i].Device);

            JoinBeside(device, tileObject.Layer, cell.Offset(Vector2Int.up));
            JoinBeside(device, tileObject.Layer, cell.Offset(Vector2Int.right));
            JoinBeside(device, tileObject.Layer, cell.Offset(Vector2Int.down));
            JoinBeside(device, tileObject.Layer, cell.Offset(Vector2Int.left));
        }

        private void JoinBeside(int device, TileLayer layer, TileCoord cell)
        {
            for (int i = FirstOn(cell); i != None; i = _standing[i].Next)
            {
                if (ElectricNeighbourLookup.JoinsBeside(layer, _standing[i].Layer))
                    Union(device, _standing[i].Device);
            }
        }

        private int FirstOn(TileCoord cell) => _firstStanding.TryGetValue(cell, out int first) ? first : None;

        // A device with another connector (an airlock, a vent) joins what that one calls its neighbours, electric or not.
        private void JoinConnectorNeighbours(int device, PlacedTileObject tileObject)
        {
            List<PlacedTileObject> neighbours = tileObject.Connector?.GetNeighbours();
            if (neighbours == null)
                return;

            foreach (PlacedTileObject neighbour in neighbours)
            {
                if (neighbour != null)
                    Union(device, IndexOf(neighbour));
            }
        }

        /// <summary>The electric devices of each joined group, in the order their first object was added.</summary>
        public List<List<IElectricDevice>> JoinedDevices()
        {
            var groups = new List<List<IElectricDevice>>();
            var groupByRoot = new Dictionary<int, List<IElectricDevice>>();
            for (int i = 0; i < _objects.Count; i++)
            {
                int root = Find(i);
                if (!groupByRoot.TryGetValue(root, out List<IElectricDevice> devices))
                {
                    devices = new List<IElectricDevice>();
                    groupByRoot[root] = devices;
                    groups.Add(devices);
                }

                if (_objects[i].TryGetComponent(out IElectricDevice device))
                    devices.Add(device);
            }

            return groups;
        }

        private int IndexOf(PlacedTileObject tileObject)
        {
            if (_indexByObject.TryGetValue(tileObject, out int index))
                return index;

            index = _objects.Count;
            _indexByObject[tileObject] = index;
            _objects.Add(tileObject);
            _parent.Add(index);
            _size.Add(1);
            return index;
        }

        private int Find(int index)
        {
            int root = index;
            while (_parent[root] != root)
                root = _parent[root];

            // Path compression: everything walked now points straight at the root.
            while (_parent[index] != root)
            {
                int next = _parent[index];
                _parent[index] = root;
                index = next;
            }

            return root;
        }

        private void Union(int a, int b)
        {
            int rootA = Find(a);
            int rootB = Find(b);
            if (rootA == rootB)
                return;

            if (_size[rootA] < _size[rootB])
                (rootA, rootB) = (rootB, rootA);

            _parent[rootB] = rootA;
            _size[rootA] += _size[rootB];
        }
    }
}
