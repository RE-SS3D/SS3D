using System.Runtime.CompilerServices;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Shoving;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// A loose item's side of the shove (<see cref="ShoveRules"/>): one velocity change away from the shover, smaller the
    /// heavier the item, with a little hop so it skids. Kept out of <see cref="Item"/>, which is at its size limit:
    /// <see cref="Append"/> is the one call it makes.
    /// </summary>
    public sealed class ItemShove : IShoveTarget
    {
        /// <summary>One shove entry per item, built at its first hover: outline probes ask on every hover.</summary>
        private static readonly ConditionalWeakTable<Item, ShoveInteraction> Entries = new();

        private readonly Item _item;

        private ItemShove(Item item)
        {
            _item = item;
        }

        public Transform Root => _item != null ? _item.transform : null;

        /// <summary>
        /// <paramref name="interactions"/> with the shove entry after them, for a loose item (in no hand, slot or
        /// container); as they are otherwise.
        /// </summary>
        public static IInteraction[] Append(Item item, IInteraction[] interactions)
        {
            if (item == null || !IsLoose(item))
            {
                return interactions;
            }

            IInteraction[] withShove = new IInteraction[interactions.Length + 1];
            interactions.CopyTo(withShove, 0);
            withShove[interactions.Length] = Entries.GetValue(item, owner => new ShoveInteraction(new ItemShove(owner)));
            return withShove;
        }

        /// <summary>
        /// Loose, on no rope and not fixed in place (<see cref="Item.Anchored"/>: an armed charge on a wall). Weight never refuses
        /// it: a heavy item just barely moves (owner, 2026-12-25). Nor does a prefab that rests kinematic, as the toolboxes do:
        /// <see cref="Item.ServerLaunch"/> sets it loose.
        /// </summary>
        public bool CanBeShovedBy(Transform shover)
        {
            return _item != null && shover != null && IsLoose(_item) && !_item.Dragged && !_item.Anchored
                && _item.TryGetComponent(out Rigidbody _);
        }

        public void ServerShove(Transform shover, Vector3 direction)
        {
            if (_item == null || !_item.TryGetComponent(out Rigidbody body))
            {
                return;
            }

            float speed = ShoveRules.ItemSpeed(body.mass);
            Vector3 change = (direction * speed) + (Vector3.up * (speed * ShoveRules.ItemLift));
            // A kinematic body has no velocity of its own to add to.
            Vector3 velocity = body.isKinematic ? Vector3.zero : body.linearVelocity;
            Vector3 spin = body.isKinematic ? Vector3.zero : body.angularVelocity;
            _item.ServerLaunch(velocity + change, spin);
        }

        private static bool IsLoose(Item item) => item.Holder.Kind == HolderKind.None;
    }
}
