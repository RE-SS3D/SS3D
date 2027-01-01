using SS3D.Systems.Entities;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Which radio channels a character has (comms.md §6): those of a robot's <see cref="BuiltInRadio"/>, and those of
    /// a headset worn on either ear that has the channel's <see cref="CommsChannel.RequiredTraitInHeadset"/>. One in a
    /// pocket, bag or hand does not count. A headset with several traits carries several channels.
    /// </summary>
    public static class HeadsetRadio
    {
        /// <summary>Who someone with no ID on is over the radio.</summary>
        public const string UnknownSender = "Unknown";

        private static readonly ContainerType[] EarSlots = { ContainerType.EarLeft, ContainerType.EarRight };

        /// <summary>
        /// Who <paramref name="speaker"/> is over the radio (comms.md §6): the name on the ID they present, as in person, but
        /// <see cref="UnknownSender"/> without one, since listeners can't see how they look. A robot goes by its own name.
        /// </summary>
        public static string SenderName(Entity speaker)
        {
            if (!speaker.TryGetComponent(out HumanInventory inventory))
            {
                return LocalSpeechChipText.ResolveSpeakerName(speaker);
            }

            return PresentedIdentity.TryResolve(inventory, out PresentedIdentity identity) ? identity.Name : UnknownSender;
        }

        /// <summary>Whether <paramref name="body"/> has <paramref name="channel"/>, built in or on a worn headset.</summary>
        public static bool Carries(GameObject body, CommsChannel channel) =>
            body != null && ((body.TryGetComponent(out BuiltInRadio radio) && radio.Carries(channel))
                || Carries(body.GetComponent<HumanInventory>(), channel));

        /// <summary>The channels of <paramref name="channels"/> that <paramref name="body"/> has, in the same order.</summary>
        public static List<CommsChannel> CarriedOf(GameObject body, IEnumerable<CommsChannel> channels)
        {
            List<CommsChannel> carried = new();
            foreach (CommsChannel channel in channels)
            {
                if (Carries(body, channel))
                {
                    carried.Add(channel);
                }
            }

            return carried;
        }

        /// <summary>What the server tells a player who doesn't have <paramref name="channel"/>. One with no trait is on no headset, only built in.</summary>
        public static string RefusalNotice(CommsChannel channel)
        {
            string name = channel.ResolveRadioHeader();
            return channel.RequiredTraitInHeadset != null
                ? $"You need a headset with the {name} channel to use it."
                : $"Only robots and the AI can use the {name} channel.";
        }

        /// <summary>Whether a headset worn in <paramref name="inventory"/> carries <paramref name="channel"/>. A channel that names no trait is carried by none.</summary>
        public static bool Carries(HumanInventory inventory, CommsChannel channel)
        {
            if (inventory == null || channel == null || channel.RequiredTraitInHeadset == null)
            {
                return false;
            }

            foreach (ContainerType slot in EarSlots)
            {
                if (!inventory.TryGetTypeContainer(slot, 0, out AttachedContainer ear))
                {
                    continue;
                }

                foreach (Item item in ear.Items)
                {
                    if (item != null && item.HasTrait(channel.RequiredTraitInHeadset))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}