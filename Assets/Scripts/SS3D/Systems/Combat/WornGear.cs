using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// What a body wears, outermost first, read from its own slots. Not from <see cref="HumanInventory"/>, which a dead
    /// player's body loses (<see cref="Entities.Human"/>) while its armor and suit go on covering it.
    /// </summary>
    public sealed class WornGear
    {
        private readonly GameObject _body;
        private AttachedContainer[] _slots;

        public WornGear(GameObject body)
        {
            _body = body;
        }

        /// <summary>The worn pieces with a <typeparamref name="T"/> on them, outermost first.</summary>
        public IEnumerable<T> With<T>()
            where T : Component
        {
            foreach (AttachedContainer slot in _slots ??= FindSlots())
            {
                if (slot == null)
                {
                    continue;
                }

                foreach (Item item in slot.Items)
                {
                    if (item != null && item.TryGetComponent(out T piece))
                    {
                        yield return piece;
                    }
                }
            }
        }

        /// <summary>The first piece with a <typeparamref name="T"/> in the slots of this type, or null.</summary>
        public T In<T>(ContainerType type)
            where T : Component
        {
            foreach (AttachedContainer slot in _slots ??= FindSlots())
            {
                if (slot == null || slot.Type != type)
                {
                    continue;
                }

                foreach (Item item in slot.Items)
                {
                    if (item != null && item.TryGetComponent(out T piece))
                    {
                        return piece;
                    }
                }
            }

            return null;
        }

        // The body's own, which it has from the start: a slot that worn gear brings, such as a suit's storage, holds no armor.
        private AttachedContainer[] FindSlots() => _body.GetComponentsInChildren<AttachedContainer>(true)
            .Where(slot => slot.Type.IsWornSlot() && slot.GetComponentInParent<Item>(true) == null)
            .OrderBy(slot => ArmorSimulation.LayerRank(slot.Type))
            .ToArray();
    }
}
