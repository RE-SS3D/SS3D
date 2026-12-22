using SS3D.Systems.Entities;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Who signs an all-station announcement (comms.md §6; owner, 2026-12-16): a player's banner closes with their name
    /// and the job on the ID they present (<see cref="PresentedIdentity"/>, as examine and speech name them), so whoever
    /// holds the captain's card announces as the captain. A station message (<see cref="StationSender"/>) is unsigned.
    /// </summary>
    public static class AnnouncementSignature
    {
        /// <summary>The sender of an announcement the station itself makes (round start, the nuke): no signature.</summary>
        public const string StationSender = "Server";

        /// <summary>Who signs an admin's announcement made without a living body, so a ghost's character isn't named.</summary>
        public const string CentralCommandSender = "Central Command";

        /// <summary>Server: adds the job and department <paramref name="speaker"/> presents to <paramref name="message"/>.</summary>
        public static CommsMessage Sign(CommsMessage message, Entity speaker)
        {
            HumanInventory inventory = speaker != null ? speaker.GetComponent<HumanInventory>() : null;
            if (inventory != null && PresentedIdentity.TryResolve(inventory, out PresentedIdentity identity))
            {
                message.SenderJob = identity.Job;
                message.SenderDepartment = identity.Department;
            }

            return message;
        }

        /// <summary>The name a banner is signed with: empty for a station message.</summary>
        public static string SignerOf(CommsMessage message) =>
            message.Sender == StationSender ? string.Empty : message.Sender ?? string.Empty;
    }
}
