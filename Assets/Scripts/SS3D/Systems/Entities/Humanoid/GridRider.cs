using System;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Which grid a body is on, on every peer, put on it at run time so it outlives the components a death destroys. The grid
    /// carries it along each frame. A stepped body follows the rule in its step, on its owner and on the server
    /// (<see cref="Follow"/>); a watcher takes the grid its samples name (<see cref="Adopt"/>).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GridRider : MonoBehaviour, IGridPassenger, IStandsOnGround
    {
        /// <summary>
        /// A body that steps off keeps the grid's frame this far from the deck (metres). Changing frames shows the owner its
        /// body moved by the grid's speed times the latency, so it happens away from the hull, not at its edge.
        /// </summary>
        public const float KeepMetres = 4f;

        /// <summary>The grid is about to move the body: a bone drawn anywhere but where physics has it goes back there first.</summary>
        public event Action Carrying;

        /// <summary>The grid moved the body: what else is kept in world terms moves with it.</summary>
        public event Action<GridShift> Carried;

        /// <summary>The grid the body is on, or null.</summary>
        public ShuttleGrid Grid { get; private set; }

        public Transform Ground => Grid != null ? Grid.transform : null;

        /// <summary>When the body last changed grids (<see cref="Time.time"/>).</summary>
        public float ChangedAt { get; private set; } = float.NegativeInfinity;

        private readonly GridRest _rest = new();
        private Rigidbody[] _bones;

        private Rigidbody[] Bones => _bones ??= Array.ConvertAll(GetComponentsInChildren<RagdollPart>(true), part => part.GetComponent<Rigidbody>());

        public ushort GridId => Grid != null ? Grid.Id : ShuttleGrid.NoGrid;

        /// <summary>The frame the body is stepped and sent in: the grid's as shown here, or the world's.</summary>
        public GridFrame Frame => Grid != null ? Grid.Shown : default;

        public static GridRider Of(GameObject body) => body.TryGetComponent(out GridRider rider) ? rider : body.AddComponent<GridRider>();

        /// <param name="carried">Told of every <see cref="Carried"/>, once however often it asks.</param>
        public static GridRider Of(GameObject body, Action<GridShift> carried)
        {
            GridRider rider = Of(body);
            rider.Carried -= carried;
            rider.Carried += carried;
            return rider;
        }

        /// <summary>
        /// The grid a body at <paramref name="world"/> belongs to: the one whose deck is under it; failing that, the one it was
        /// on while it is near and has no station deck under it.
        /// </summary>
        public ShuttleGrid GridFor(Vector3 world)
        {
            ShuttleGrid under = ShuttleGrid.At(world);
            if (under != null || Grid == null)
            {
                return under;
            }

            bool overStation = HumanoidSpaceSupport.GetDeckAt(world) == HumanoidSupportState.Supported;
            return !overStation && Grid.DistanceFromDeck(world) < KeepMetres ? Grid : null;
        }

        /// <summary>Moves the body to the grid <see cref="GridFor"/> says; the velocity to add to one kept against its grid.</summary>
        public Vector3 Follow(Vector3 world)
        {
            ShuttleGrid next = GridFor(world);
            if (next == Grid)
            {
                return Vector3.zero;
            }

            Vector3 change = Frame.VelocityAt(world);
            Board(next);
            return change - Frame.VelocityAt(world);
        }

        /// <summary>Takes the grid the server named. False, changing nothing, when this peer doesn't have it (yet).</summary>
        public bool Adopt(ushort id)
        {
            ShuttleGrid grid = null;
            if (id != ShuttleGrid.NoGrid && !ShuttleGrid.TryGet(id, out grid))
            {
                return false;
            }

            Board(grid);
            return true;
        }

        /// <summary>Server, after a tick, for a body no step moves (a ragdoll, one nobody owns): its bones keep their way.</summary>
        public void ServerFollowLoose()
        {
            Vector3 change = Follow(transform.position);
            if (change != Vector3.zero)
            {
                foreach (Rigidbody bone in Bones)
                {
                    if (Swings(bone))
                    {
                        bone.linearVelocity += change;
                    }
                }
            }
        }

        public void Leave() => Board(null);

        public void Carry(in GridShift shift)
        {
            Carrying?.Invoke();
            transform.SetPositionAndRotation(shift.Point(transform.position), shift.Rotation(transform.rotation));
            _rest.Carry(Bones, shift);
            Carried?.Invoke(shift);
        }

        public void Rest() => _rest.Rest();

        private static bool Swings(Rigidbody bone) => bone != null && !bone.isKinematic && !bone.IsSleeping();

        private void Board(ShuttleGrid grid)
        {
            if (ReferenceEquals(grid, Grid))
            {
                return;
            }

            if (!ReferenceEquals(Grid, null))
            {
                Grid.RemovePassenger(this);
            }

            _rest.Clear();
            Grid = grid;
            ChangedAt = Time.time;
            if (grid != null)
            {
                grid.AddPassenger(this);
            }
        }

        private void OnDestroy() => Leave();
    }
}
