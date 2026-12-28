using System;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Shuttles
{
    /// <summary>What a shuttle's engines are doing.</summary>
    public enum ShuttleDriveState : byte
    {
        Off,

        /// <summary>They push it along in ordinary space.</summary>
        Thrust,

        /// <summary>It holds still and they build up to a jump.</summary>
        Charging,
        Hyperspace,
    }

    /// <summary>
    /// A moving grid's engines, for whoever sees or rides it: the server says what they do, and every client lights them
    /// (<see cref="ShuttleEngineGlow"/>) and shows a rider the ride (<c>ShuttleDriveView</c>). It moves nothing: who flies the
    /// grid sets both.
    /// </summary>
    [RequireComponent(typeof(ShuttleGrid))]
    public sealed class ShuttleDrive : NetworkBehaviour
    {
        /// <summary>How long the engines take to charge.</summary>
        public const float ChargeSeconds = 5.5f;

        private readonly SyncVar<ShuttleDriveState> _state = new();
        private readonly SyncVar<Direction> _nose = new(Direction.North);

        /// <summary>Client: they went from one state to another.</summary>
        public event Action<ShuttleDriveState, ShuttleDriveState> Changed;

        public ShuttleDriveState State => _state.Value;

        public ShuttleGrid Grid { get; private set; }

        /// <summary>Which way it flies, in the world.</summary>
        public Vector3 Heading
        {
            get
            {
                Vector2Int nose = TileHelper.CoordinateDifferenceInFrontFacingDirection(_nose.Value);
                return Grid.Shown.DirectionToWorld(new Vector3(nose.x, 0f, nose.y));
            }
        }

        /// <summary>Whether going from <paramref name="before"/> to <paramref name="now"/> takes it into hyperspace or out of it.</summary>
        public static bool IsJump(ShuttleDriveState before, ShuttleDriveState now) => (before == ShuttleDriveState.Hyperspace) != (now == ShuttleDriveState.Hyperspace);

        /// <summary>Server: which way its nose points, on its own map.</summary>
        public void ServerSetNose(Direction nose)
        {
            if (this.RefuseOnClient()) return;
            _nose.Value = nose;
        }

        public void ServerSet(ShuttleDriveState state)
        {
            if (this.RefuseOnClient()) return;
            _state.Value = state;
        }

        private void Awake()
        {
            Grid = GetComponent<ShuttleGrid>();
            _state.OnChange += HandleStateChanged;
        }

        private void HandleStateChanged(ShuttleDriveState before, ShuttleDriveState now, bool asServer)
        {
            // A host is told once, as the server.
            if (IsClientStarted && before != now)
            {
                Changed?.Invoke(before, now);
            }
        }
    }
}
