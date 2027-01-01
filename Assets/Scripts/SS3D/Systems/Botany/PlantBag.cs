using System.Collections.Generic;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>
    /// /tg/ <c>storage/bag/plants</c> (botany.md §7): it gathers produce, seeds and grafts and nothing else, a tray is harvested
    /// straight into it, and it empties into the machines that take what is in it.
    /// </summary>
    public sealed class PlantBag : MonoBehaviour, IGatherFilter
    {
        [SerializeField] private AttachedContainer _contents;

        public AttachedContainer Contents => _contents;

        /// <summary>Whether <paramref name="item"/> is produce, a packet of seeds or a graft.</summary>
        public static bool IsFromPlant(Item item) =>
            item.TryGetComponent(out Produce _) || item.TryGetComponent(out SeedPacket _) || item.TryGetComponent(out PlantGraft _);

        /// <summary>What in it is a <typeparamref name="T"/>.</summary>
        public List<T> Held<T>()
        {
            List<T> held = new();
            foreach (Item item in Contents.Items)
            {
                if (item != null && item.TryGetComponent(out T one))
                {
                    held.Add(one);
                }
            }

            return held;
        }

        public bool Takes(Item item) => IsFromPlant(item);
    }
}
