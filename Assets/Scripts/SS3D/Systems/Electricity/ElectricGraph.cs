using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Which placed objects are electrically joined: a vertex per object (by its tile, layer and facing), joined to each
    /// neighbour its connector reports. <see cref="ElectricitySubSystem"/> rebuilds it and makes a <see cref="Circuit"/> of
    /// each joined group. Only the groups are ever asked for, so it keeps a union-find, not edges: every device on a cable
    /// run lists every other, and storing those as graph edges cost ~10 ms of a Firststation rebuild.
    /// </summary>
    internal sealed class ElectricGraph
    {
        private readonly Dictionary<long, int> _indexByKey = new();
        private readonly List<long> _keys = new();
        private readonly List<int> _parent = new();
        private readonly List<int> _size = new();

        // The objects being joined, so the floors and pipes around a device are not each asked for their components.
        private readonly HashSet<PlacedTileObject> _devices = new();
        // The vertex each cable run was joined to: its other devices join that one, not each other.
        private readonly Dictionary<List<PlacedTileObject>, int> _vertexByRun = new();
        private readonly List<PlacedTileObject> _near = new();

        public void Clear()
        {
            _indexByKey.Clear();
            _keys.Clear();
            _parent.Clear();
            _size.Clear();
            _devices.Clear();
            _vertexByRun.Clear();
            _near.Clear();
        }

        /// <summary>
        /// Starts over with <paramref name="devices"/>, every device on the grid, each joined to those near it and on its
        /// cable run: the groups their connectors' <c>GetNeighbours</c> give, without building that list for each of a
        /// station's 2000 devices.
        /// </summary>
        public void Rebuild(TileMap map, IReadOnlyList<PlacedTileObject> devices)
        {
            Clear();
            _devices.UnionWith(devices);
            for (int i = 0; i < devices.Count; i++)
                Add(map, devices[i]);
        }

        private void Add(TileMap map, PlacedTileObject tileObject)
        {
            int device = IndexOf(Key(tileObject));
            if (tileObject.Connector is not (ElectricAdjacencyConnector or CablesAdjacencyConnector))
            {
                JoinConnectorNeighbours(device, tileObject);
                return;
            }

            _near.Clear();
            ElectricNeighbourLookup.AddObjectsNear(tileObject, _near);
            JoinAll(device, _near);

            List<PlacedTileObject> run = ElectricCableConnectivity.GetRunDevices(map, tileObject);
            if (run == null)
                return;

            if (_vertexByRun.TryGetValue(run, out int joined))
            {
                Union(device, joined);
                return;
            }

            _vertexByRun[run] = device;
            JoinAll(device, run);
        }

        // A device with another connector (an airlock, a vent) joins what that one calls its neighbours, electric or not.
        private void JoinConnectorNeighbours(int device, PlacedTileObject tileObject)
        {
            List<PlacedTileObject> neighbours = tileObject.Connector?.GetNeighbours();
            if (neighbours == null)
                return;

            foreach (PlacedTileObject neighbour in neighbours)
            {
                if (neighbour != null)
                    Union(device, IndexOf(Key(neighbour)));
            }
        }

        private void JoinAll(int device, List<PlacedTileObject> others)
        {
            foreach (PlacedTileObject other in others)
            {
                if (_devices.Contains(other))
                    Union(device, IndexOf(Key(other)));
            }
        }

        /// <summary>
        /// The electric devices of each joined group, looked up on <paramref name="map"/>, in the order their first object
        /// was added. Without a map, the groups are empty.
        /// </summary>
        public List<List<IElectricDevice>> JoinedDevices(TileMap map)
        {
            var groups = new List<List<IElectricDevice>>();
            var groupByRoot = new Dictionary<int, List<IElectricDevice>>();
            for (int i = 0; i < _keys.Count; i++)
            {
                int root = Find(i);
                if (!groupByRoot.TryGetValue(root, out List<IElectricDevice> devices))
                {
                    devices = new List<IElectricDevice>();
                    groupByRoot[root] = devices;
                    groups.Add(devices);
                }

                if (map == null)
                    continue;

                long key = _keys[i];
                ITileLocation location = map.GetTileLocation(LayerOf(key), new Vector3(XOf(key), 0f, YOf(key)));
                if (location.TryGetPlacedObject(out PlacedTileObject placedObject, DirectionOf(key))
                    && placedObject.TryGetComponent(out IElectricDevice device))
                {
                    devices.Add(device);
                }
            }

            return groups;
        }

        private int IndexOf(long key)
        {
            if (_indexByKey.TryGetValue(key, out int index))
                return index;

            index = _keys.Count;
            _indexByKey[key] = index;
            _keys.Add(key);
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

        // A vertex packed in a long: x and y as 16 bits each (the old short coordinates), then layer and facing.
        private static long Key(PlacedTileObject tileObject) =>
            ((long)(ushort)(short)tileObject.WorldOrigin.x << 32)
            | ((long)(ushort)(short)tileObject.WorldOrigin.y << 16)
            | ((long)(byte)tileObject.Layer << 8)
            | (byte)tileObject.Direction;

        private static short XOf(long key) => (short)(ushort)(key >> 32);

        private static short YOf(long key) => (short)(ushort)(key >> 16);

        private static TileLayer LayerOf(long key) => (TileLayer)(byte)(key >> 8);

        private static Direction DirectionOf(long key) => (Direction)(byte)key;
    }
}
