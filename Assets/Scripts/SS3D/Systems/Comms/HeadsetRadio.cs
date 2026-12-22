using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using System.Collections.Generic;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Which radio channels a character's headset carries (comms.md §6): a headset worn on either ear that has the
    /// channel's <see cref="CommsChannel.RequiredTraitInHeadset"/>. One in a pocket, bag or hand does not count. A
    /// headset with several traits carries several channels.
    /// </summary>
    public static class HeadsetRadio
    {
        private static readonly ContainerType[] EarSlots = { ContainerType.EarLeft, ContainerType.EarRight };

        /// <summary>Whether <paramref name="entity"/> wears a headset for <paramref name="channel"/>. A body without an inventory never does.</summary>
        public static bool Carries(Entity entity, CommsChannel channel) =>
            entity != null && Carries(entity.GetComponent<HumanInventory>(), channel);

        /// <summary>The channels of <paramref name="channels"/> that a headset worn in <paramref name="inventory"/> carries, in the same order.</summary>
        public static List<CommsChannel> CarriedOf(HumanInventory inventory, IEnumerable<CommsChannel> channels)
        {
            List<CommsChannel> carried = new();
            foreach (CommsChannel channel in channels)
            {
                if (Carries(inventory, channel))
                {
                    carried.Add(channel);
                }
            }

            return carried;
        }

        /// <summary>What the server tells a player whose headset doesn't carry <paramref name="channel"/>.</summary>
        public static string RefusalNotice(CommsChannel channel)
        {
            string name = channel.RequiredTraitInHeadset != null ? channel.RequiredTraitInHeadset.Name : channel.name;
            return $"You need a headset with the {name} channel to use it.";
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