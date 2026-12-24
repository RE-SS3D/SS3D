using FishNet.Component.Observing;
using FishNet.Connection;
using FishNet.Object;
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
    /// uses this class.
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

            bool observed = IsObserved(
                TileObserverConstants.GetHashGridCell(body.transform.position),
                TileObserverConstants.GetHashGridCell(NetworkObject.transform.position),
                currentlyAdded);

            if (observed == currentlyAdded || !body.TryGetComponent(out IObserverPaced viewer))
                return observed;

            // A change waits its turn (ObserverPacer): one newly in reach is in its queue, or is asked about again after it.
            return observed
                ? !viewer.ObserverPacer.Holds((NetworkObject.transform.position - body.transform.position).sqrMagnitude)
                : !viewer.ObserverPacer.TakeDrop();
        }

        /// <summary>Whether a client in <paramref name="viewerCell"/> observes an object in <paramref name="objectCell"/>.</summary>
        public static bool IsObserved(Vector2Int viewerCell, Vector2Int objectCell, bool currentlyObserved)
        {
            int radius = currentlyObserved ? KeepRadius : ShowRadius;
            return Mathf.Abs(viewerCell.x - objectCell.x) <= radius && Mathf.Abs(viewerCell.y - objectCell.y) <= radius;
        }
    }
}
