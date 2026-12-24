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
        /// Loose and on no rope. On the server, not held in place either (kinematic while loose: an item fixed to a
        /// table or a wall); a client can't tell, as it keeps every item kinematic, so the server asks again.
        /// </summary>
        public bool CanBeShovedBy(Transform shover)
        {
            if (_item == null || shover == null || !IsLoose(_item) || _item.Dragged)
            {
                return false;
            }

            return !_item.IsServerInitialized || (_item.TryGetComponent(out Rigidbody body) && !body.isKinematic);
        }

        public void ServerShove(Transform shover, Vector3 direction)
        {
            if (_item == null || !_item.TryGetComponent(out Rigidbody body) || body.isKinematic)
            {
                return;
            }

            float speed = ShoveRules.ItemSpeed(body.mass);
            Vector3 change = (direction * speed) + (Vector3.up * (speed * ShoveRules.ItemLift));
            _item.ServerLaunch(body.linearVelocity + change, body.angularVelocity);
        }

        private static bool IsLoose(Item item) => item.Holder.Kind == HolderKind.None;
    }
}
