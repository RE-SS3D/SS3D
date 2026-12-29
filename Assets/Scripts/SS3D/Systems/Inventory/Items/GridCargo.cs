using System.Collections.Generic;
using FishNet.Component.Transforming;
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
    /// decides what is aboard (<see cref="ServerFollow"/>) and clients read the synced list. It only names an item's deck:
    /// <see cref="ItemPlacementApplier"/> parents the item, so whatever holds it wins.
    /// </summary>
    [RequireComponent(typeof(ShuttleGrid))]
    public sealed class GridCargo : NetworkBehaviour, IGridPassenger
    {
        /// <summary>
        /// How long after an item changes decks its pose is sent once more (seconds): well past the 0.1 s the list may wait to go
        /// out, and one resend of it.
        /// </summary>
        private const float PoseAgainSeconds = 0.5f;

        /// <summary>The object ids of the items aboard.</summary>
        private readonly SyncList<int> _aboard = new();

        /// <summary>Client: the items on the list that this deck was named for, by object id. The others aren't spawned here yet.</summary>
        private readonly Dictionary<int, Item> _taken = new();

        /// <summary>Server: the bodies of the items aboard, in the list's order.</summary>
        private readonly List<Rigidbody> _bodies = new();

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
                grid = ShuttleGrid.Near(item.transform.position);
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
                GridCargo cargo = from.GetComponent<GridCargo>();
                cargo.ServerForgetAt(cargo._bodies.IndexOf(body));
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

            // Its pose is against the new deck at once, but the list goes out later: a client that had the pose first took it for
            // one in the old place, and an item lying still is never sent again to put that right.
            if (item.TryGetComponent(out NetworkTransform sync) && sync.IsServerInitialized)
            {
                sync.ForceSend(sync.TimeManager.TimeToTicks(PoseAgainSeconds));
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

            // Aboard, a velocity is against the deck; without one it is the world's.
            foreach (Rigidbody body in _bodies)
            {
                if (body != null && !body.isKinematic && body.transform.parent == transform)
                {
                    body.linearVelocity += _grid.Shown.VelocityAt(body.position);
                }
            }

            // Items outlive the grid: they mustn't be destroyed with it.
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                if (transform.GetChild(i).TryGetComponent(out Item item))
                {
                    ItemPlacementApplier.SetDeck(item, null);
                    ItemPlacementApplier.LetGo(item, transform);
                }
            }

            _bodies.Clear();
            _taken.Clear();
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

            if (IsClientInitialized && !IsServerInitialized)
            {
                TakeLateItems();
            }
        }

        /// <summary>
        /// Client: an item that spawned after it was listed, or spawned again, came with the pose the server had for it, which is
        /// against the deck. One that another deck was named for has gone there, and this list's word of it is still on its way.
        /// </summary>
        private void TakeLateItems()
        {
            for (int i = 0; i < _aboard.Count; i++)
            {
                if (!_taken.TryGetValue(_aboard[i], out Item item) || item == null || item.Placement.Deck == null)
                {
                    Take(_aboard[i], keepWorldPose: false);
                }
            }
        }

        private void ServerAdd(Item item, Rigidbody body)
        {
            ItemPlacementApplier.SetDeck(item, transform);
            _bodies.Add(body);
            _aboard.Add(item.ObjectId);
        }

        private void ServerForgetAt(int index)
        {
            if (index < 0)
            {
                return;
            }

            Rigidbody body = _bodies[index];
            _rest.Forget(body);
            _bodies.RemoveAt(index);
            _aboard.RemoveAt(index);
            if (body != null && body.TryGetComponent(out Item item))
            {
                ItemPlacementApplier.SetDeck(item, null);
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
                    if (_taken.Remove(oldId, out Item item) && item != null && item.Placement.Deck == transform)
                    {
                        ItemPlacementApplier.SetDeck(item, null);
                    }

                    break;
            }
        }

        private void Take(int id, bool keepWorldPose)
        {
            if (ClientManager.Objects.Spawned.TryGetValue(id, out NetworkObject networkObject) && networkObject != null
                && networkObject.TryGetComponent(out Item item))
            {
                ItemPlacementApplier.SetDeck(item, transform, keepWorldPose);
                _taken[id] = item;
            }
        }
    }
}
