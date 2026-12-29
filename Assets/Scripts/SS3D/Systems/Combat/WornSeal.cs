using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>Server: what the suit and helmet a body wears keep out of the air round it (Documents/design/armor.md §3).</summary>
    public static class WornSeal
    {
        /// <summary>
        /// Suit and helmet seal together; a missing or breached piece breaks the whole seal, and a
        /// breached pair keeps most of its cold protection (armor.md §3).
        /// </summary>
        public static HealthEnvironmentState Apply(HumanInventory inventory, HealthEnvironmentState env)
        {
            SealedGearItemExtension suit = Find(inventory, ContainerType.ExoSuit);
            SealedGearItemExtension helmet = Find(inventory, ContainerType.Head);

            env.IsBreached = (suit != null && suit.IsBreached) || (helmet != null && helmet.IsBreached);
            if (suit != null && helmet != null)
            {
                env.IsSealed = !env.IsBreached;
                env.HeatProtection = env.IsSealed ? Mathf.Min(suit.HeatProtection, helmet.HeatProtection) : 0f;
                env.ColdProtection = env.IsSealed ? 0f : Mathf.Min(suit.BreachedColdProtection, helmet.BreachedColdProtection);
            }

            return env;
        }

        private static SealedGearItemExtension Find(HumanInventory inventory, ContainerType slot)
        {
            if (inventory == null)
            {
                return null;
            }

            // TryGetTypeContainer, not Containers: that copies the list, and this runs for every body every tick.
            for (int i = 0; inventory.TryGetTypeContainer(slot, i, out AttachedContainer container); i++)
            {
                foreach (Item item in container.Items)
                {
                    if (item.TryGetComponent(out SealedGearItemExtension seal))
                    {
                        return seal;
                    }
                }
            }

            return null;
        }
    }
}
