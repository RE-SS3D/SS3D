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
        /// <summary>Everyone who hears a line on <paramref name="channel"/>, from a player or a station device.</summary>
        public static HashSet<NetworkConnection> Radio(CommsChannel channel)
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

                if (HearsRadio(GhostObserverCondition.ConnectionIsGhost(client), inventory, channel))
                {
                    listeners.Add(client);
                }
            }

            return listeners;
        }

        /// <summary>Everyone with a spawned body or ghost.</summary>
        public static HashSet<NetworkConnection> Announcement()
        {
            HashSet<NetworkConnection> crew = new();
            if (!SubSystems.TryGet(out EntitySubSystem entities))
            {
                return crew;
            }

            foreach (NetworkConnection client in InstanceFinder.ServerManager.Clients.Values)
            {
                if (entities.TryGetSpawnedEntity(client, out _))
                {
                    crew.Add(client);
                }
            }

            return crew;
        }

        /// <summary>A ghost hears every radio channel; anyone else needs a worn headset that carries it.</summary>
        public static bool HearsRadio(bool isGhost, HumanInventory inventory, CommsChannel channel) =>
            isGhost || HeadsetRadio.Carries(inventory, channel);
    }
}
