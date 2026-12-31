using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Marks a worn item that shields the eyes from a flash or the ears from a bang (health.md, "Senses"), on /tg/'s scale:
    /// 1 for sunglasses and a security headset, 2 for a welding mask or a hardsuit's helmet.
    /// </summary>
    public sealed class SenseProtectionItemExtension : MonoBehaviour
    {
        // Where such a thing works. In a hand, a pocket or a bag it does nothing.
        private static readonly ContainerType[] Slots =
        {
            ContainerType.Glasses, ContainerType.Mask, ContainerType.Head, ContainerType.EarLeft, ContainerType.EarRight,
        };

        [SerializeField, Range(0, 3)] private int _eyes;
        [SerializeField, Range(0, 3)] private int _ears;

        public int Eyes => _eyes;

        public int Ears => _ears;

        /// <summary>The best <paramref name="inventory"/> wears for the eyes and for the ears: two don't add up. 0 for a body with no inventory.</summary>
        public static (int Eyes, int Ears) Worn(HumanInventory inventory)
        {
            int eyes = 0;
            int ears = 0;
            for (int i = 0; inventory != null && i < Slots.Length; i++)
            {
                if (!inventory.TryGetTypeContainer(Slots[i], 0, out AttachedContainer slot))
                {
                    continue;
                }

                foreach (Item item in slot.Items)
                {
                    if (item != null && item.TryGetComponent(out SenseProtectionItemExtension protection))
                    {
                        eyes = Mathf.Max(eyes, protection._eyes);
                        ears = Mathf.Max(ears, protection._ears);
                    }
                }
            }

            return (eyes, ears);
        }
    }
}
