using SS3D.Logging;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// An item that never leaves the station (/tg/ <c>datums/components/stationloving.dm</c>), such as the nuke disk:
    /// what would destroy it, like the supermatter, moves it to a random floor tile on the station instead
    /// (electricity.md §2). Callers that destroy items ask <see cref="TryRescue"/> first.
    /// </summary>
    [RequireComponent(typeof(Item))]
    public sealed class StationBound : MonoBehaviour
    {
        private static readonly System.Random Random = new();

        /// <summary>
        /// Server: if <paramref name="item"/> is station-bound, takes it out of whatever holds it and puts it on a random
        /// station floor tile. Returns true when the item was station-bound, so it must not be destroyed.
        /// </summary>
        public static bool TryRescue(Item item)
        {
            if (item == null || !item.TryGetComponent(out StationBound _))
                return false;

            if (item.Container != null)
                item.Container.RemoveItem(item);

            if (StationLandingTiles.TryPick(Random, out Vector3 deck))
            {
                ItemUtility.Place(item, deck + Vector3.up * 0.1f, item.transform.rotation);
                Log.Information(item, "{Item} refused destruction and moved to {Position}", Logs.ServerOnly, item.name, deck);
            }

            return true;
        }
    }
}
