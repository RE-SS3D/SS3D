using FishNet;
using FishNet.Connection;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Observing;
using SS3D.Systems.Inventory.Containers;
using System.Collections.Generic;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Server-only: which connections receive an in-world comms message (comms.md §6, §8). Players in the lobby
    /// receive none.
    /// </summary>
    public static class CommsAudience
    {
        /// <summary>Everyone who hears <paramref name="channel"/>: radio or announcements, from a player, a device or the station.</summary>
        public static HashSet<NetworkConnection> Of(CommsChannel channel)
        {
            HashSet<NetworkConnection> listeners = new();
            SubSystems.TryGet(out EntitySubSystem entities);
            foreach (NetworkConnection client in InstanceFinder.ServerManager.Clients.Values)
            {
                HumanInventory inventory = null;
                if (entities != null && entities.TryGetSpawnedEntity(client, out Entity body))
                {
                    inventory = body.GetComponent<HumanInventory>();
                }

                if (Hears(GhostObserverCondition.ConnectionIsGhost(client), inventory, channel))
                {
                    listeners.Add(client);
                }
            }

            return listeners;
        }

        /// <summary>A ghost hears every channel; anyone else needs a worn headset that carries it.</summary>
        public static bool Hears(bool isGhost, HumanInventory inventory, CommsChannel channel) =>
            isGhost || HeadsetRadio.Carries(inventory, channel);
    }
}
