using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// The loose items aboard a grid: children of its root on every peer, so they go where it goes without a word on the
    /// wire. An item's <c>NetworkTransform</c> sends its local pose, so one at rest on a moving deck sends nothing. The server
    /// decides what is aboard (<see cref="ServerFollow"/>), and clients parent from the synced list.
    /// </summary>
    [RequireComponent(typeof(ShuttleGrid))]
    public sealed class GridCargo : NetworkBehaviour, IGridPassenger
    {
        /// <summary>The object ids of the items aboard.</summary>
        private readonly SyncList<int> _aboard = new();

        /// <summary>Client: items on the list that aren't spawned here yet.</summary>
        private readonly List<int> _awaited = new();

        /// <summary>Server: the bodies of the items aboard, in the list's order.</summary>
        private readonly List<Rigidbody> _bodies = new();

        /// <summary>Server: what each of them was a child of before (the map, for one it keeps), in the list's order.</summary>
        private readonly List<Transform> _homes = new();

        private readonly GridRest _rest = new();
        private ShuttleGrid _grid;

        /// <summary>
        /// Server: a loose item goes aboard the grid whose deck is under it, or leaves one it is no longer over. Its
        /// velocity goes with it: aboard, it is against the deck.
        /// </summary>
        public static void ServerFollow(Item item, Rigidbody body)
        {
            Transform parent = item.transform.parent;
            ShuttleGrid grid = ShuttleGrid.At(item.transform.position);

            // A charge stuck to the outside of a hull has none of its deck under it.
            if (grid == null && (item.Holds & ItemHolds.WallMount) != 0)
            {
                ShuttleGrid.TryGet((ushort)MapPoint.Near(item.transform.position).Tile.MapId, out grid);
            }

            ShuttleGrid from = parent != null && parent.TryGetComponent(out ShuttleGrid on) ? on : null;
            if (grid == from || (parent != null && from == null && !parent.TryGetComponent(out TileMap _)))
            {
                return;
            }

            Vector3 at = item.transform.position;
            Vector3 change = Vector3.zero;
            if (from != null)
            {
                from.GetComponent<GridCargo>().ServerRemove(item, body);
                change += from.Shown.VelocityAt(at);
            }

            if (grid != null)
            {
                grid.GetComponent<GridCargo>().ServerAdd(item, body);
                change -= grid.Shown.VelocityAt(at);
            }

            if (!body.isKinematic)
            {
                body.linearVelocity += change;
            }
        }

        private void Awake()
        {
            _grid = GetComponent<ShuttleGrid>();
            _aboard.OnChange += OnAboardChanged;
        }

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            _grid.AddPassenger(this);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (IsServerInitialized)
            {
                return;
            }

            foreach (int id in _aboard)
            {
                Take(id, keepWorldPose: false);
            }
        }

        public override void OnStopNetwork()
        {
            Leave();
            base.OnStopNetwork();
        }

        /// <summary>The grid moved, and its children with it.</summary>
        public void Carry(in GridShift shift) => _rest.Carry(_bodies, shift);

        public void Rest() => _rest.Rest();

        public void Leave()
        {
            _grid.RemovePassenger(this);

            // Items outlive the grid: they mustn't be destroyed with it.
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                if (transform.GetChild(i).TryGetComponent(out Item item))
                {
                    item.transform.SetParent(null, true);
                }
            }

            _bodies.Clear();
            _homes.Clear();
            _awaited.Clear();
            _rest.Clear();
        }

        private void Update()
        {
            for (int i = _bodies.Count - 1; i >= 0; i--)
            {
                if (_bodies[i] == null || _bodies[i].transform.parent != transform)
                {
                    // Picked up, stored or gone: whatever took it has it now.
                    ServerForgetAt(i);
                }
            }

            for (int i = _awaited.Count - 1; i >= 0; i--)
            {
                if (TryFind(_awaited[i], out Transform item))
                {
                    // It spawned with the pose the server had for it, which is against the deck.
                    item.SetParent(transform, false);
                    _awaited.RemoveAt(i);
                }
            }
        }

        private void ServerAdd(Item item, Rigidbody body)
        {
            _homes.Add(item.transform.parent);
            item.transform.SetParent(transform, true);
            _bodies.Add(body);
            _aboard.Add(item.ObjectId);
        }

        private void ServerRemove(Item item, Rigidbody body)
        {
            int index = _bodies.IndexOf(body);
            item.transform.SetParent(index >= 0 ? _homes[index] : null, true);
            ServerForgetAt(index);
        }

        private void ServerForgetAt(int index)
        {
            if (index >= 0)
            {
                _rest.Forget(_bodies[index]);
                _bodies.RemoveAt(index);
                _homes.RemoveAt(index);
                _aboard.RemoveAt(index);
            }
        }

        private void OnAboardChanged(SyncListOperation op, int index, int oldId, int newId, bool asServer)
        {
            if (asServer || IsServerInitialized || !IsClientInitialized)
            {
                return;
            }

            switch (op)
            {
                case SyncListOperation.Add:
                    Take(newId, keepWorldPose: true);
                    break;
                case SyncListOperation.RemoveAt:
                    _awaited.Remove(oldId);
                    if (TryFind(oldId, out Transform item) && item.parent == transform)
                    {
                        item.SetParent(null, true);
                    }

                    break;
            }
        }

        private void Take(int id, bool keepWorldPose)
        {
            if (TryFind(id, out Transform item))
            {
                item.SetParent(transform, keepWorldPose);
            }
            else if (!_awaited.Contains(id))
            {
                _awaited.Add(id);
            }
        }

        private bool TryFind(int id, out Transform item)
        {
            bool found = ClientManager.Objects.Spawned.TryGetValue(id, out NetworkObject networkObject) && networkObject != null;
            item = found ? networkObject.transform : null;
            return found;
        }
    }
}
