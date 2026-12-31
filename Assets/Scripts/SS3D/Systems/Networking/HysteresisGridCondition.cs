using FishNet.Component.Observing;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Networking
{
    /// <summary>
    /// FishNet's <see cref="GridCondition"/> with hysteresis. A client starts observing an object when it is within
    /// <see cref="ShowRadius"/> HashGrid cells of the client's body (FishNet's 3×3 window, unchanged) and stops only once it
    /// is more than <see cref="KeepRadius"/> cells away. Without the gap, every 16 m cell edge a player crossed spawned a
    /// strip of tile objects ahead and despawned one behind, and walking back over the edge did it again: on Firststation
    /// a median of 930 objects each way per crossing, whose allocations set off the GC pauses playtesters felt as
    /// 300–1000 ms hitches. The Boot scene's <c>GridCondition.asset</c>, which tile, door and machine prefabs reference,
    /// uses this class. A client without a body (<see cref="IObserverPaced"/>) sees none of it. What is built on a moving grid comes and goes with the whole grid instead (<see cref="NearGrids"/>).
    /// </summary>
    public sealed class HysteresisGridCondition : GridCondition
    {
        /// <summary>Cells (Chebyshev distance) within which a client starts observing an object.</summary>
        public const int ShowRadius = 1;

        /// <summary>Cells within which a client that already observes an object keeps it.</summary>
        public const int KeepRadius = 2;

        public override bool ConditionMet(NetworkConnection connection, bool currentlyAdded, out bool notProcessed)
        {
            notProcessed = false;
            NetworkObject body = connection.FirstObject;
            if (body == null)
            {
                return false;
            }

            // Asked of every object for every client: the lookup is only for what needs it.
            IObserverPaced viewer = null;
            ShuttleGrid grid = GridOf(NetworkObject);
            if (grid != null)
                body.TryGetComponent(out viewer);

            bool observed = grid != null
                ? viewer != null && viewer.ObserverPacer.IsNear(grid)
                : IsObserved(
                    TileObserverConstants.GetHashGridCell(body.transform.position),
                    TileObserverConstants.GetHashGridCell(NetworkObject.transform.position),
                    currentlyAdded);

            if (observed == currentlyAdded)
                return observed;

            // In the lobby the first object is the player's own Player, at the world's origin. That is no body to look out from:
            // whoever joined got the ~8,000 objects around the origin in one frame, a freeze of seconds.
            if (viewer == null && !body.TryGetComponent(out viewer))
                return false;

            // A change waits its turn (ObserverPacer): one newly in reach is in its queue, or is asked about again after it.
            return observed
                ? !viewer.ObserverPacer.Holds((NetworkObject.transform.position - body.transform.position).sqrMagnitude)
                : !viewer.ObserverPacer.TakeDrop();
        }

        /// <summary>The moving grid <paramref name="part"/> is built on, by itself or in another part; null on the station.</summary>
        public static ShuttleGrid GridOf(NetworkObject part)
        {
            while (part.RuntimeParentNetworkBehaviour == null && part.InitializedParentNetworkBehaviour != null)
                part = part.InitializedParentNetworkBehaviour.NetworkObject;

            return part.RuntimeParentNetworkBehaviour as ShuttleGrid;
        }

        /// <summary>Whether a client in <paramref name="viewerCell"/> observes an object in <paramref name="objectCell"/>.</summary>
        public static bool IsObserved(Vector2Int viewerCell, Vector2Int objectCell, bool currentlyObserved)
        {
            int radius = currentlyObserved ? KeepRadius : ShowRadius;
            return Mathf.Abs(viewerCell.x - objectCell.x) <= radius && Mathf.Abs(viewerCell.y - objectCell.y) <= radius;
        }
    }
}
