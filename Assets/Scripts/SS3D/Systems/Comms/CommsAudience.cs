using FishNet;
using FishNet.Connection;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Observing;
using SS3D.Systems.Health;
using System.Collections.Generic;
using UnityEngine;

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
                GameObject body = null;
                if (entities != null && entities.TryGetSpawnedEntity(client, out Entity entity))
                {
                    body = entity.gameObject;
                }

                if (Hears(GhostObserverCondition.ConnectionIsGhost(client), body, channel))
                {
                    listeners.Add(client);
                }
            }

            return listeners;
        }

        /// <summary>A ghost hears every channel; anyone else needs it on a worn headset or built in, and a body that hears.</summary>
        public static bool Hears(bool isGhost, GameObject body, CommsChannel channel) =>
            isGhost || (HeadsetRadio.Carries(body, channel) && CanHear(body));

        /// <summary>Speech's rule (<see cref="LocalSpeechListener.HearingCap"/>): nothing while unconscious, in cardiac arrest, dead or deafened.</summary>
        private static bool CanHear(GameObject body) => !body.TryGetComponent(out HumanHealthController health)
            || LocalSpeechListener.HearingCap(health.Snapshot) != AudibilityTier.Inaudible;
    }
}
