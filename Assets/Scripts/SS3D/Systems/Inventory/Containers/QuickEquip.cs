using System;
using System.Linq;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Inputs;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.InputSystem;
using InputSubSystem = SS3D.Systems.Inputs.InputSubSystem;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// The owner's quick equip keys (inventory-storage.md §9; /tg/ <c>quick_equip</c>, <c>smart_equip_belt</c>,
    /// <c>smart_equip_bag</c>). One puts the held item where it belongs on the body; the other two put it in the belt or the
    /// bag, or with an empty hand take the last thing out. Each is the move a click on that slot makes
    /// (<see cref="HumanInventory.ClientTransferItem"/>), so the server sees nothing new.
    /// </summary>
    public sealed class QuickEquip
    {
        /// <summary>
        /// Owner: a key did nothing, with the line that says why and the item it is about. The action message system shows it;
        /// an event, so Inventory doesn't depend on it.
        /// </summary>
        [SessionScoped]
        public static event Action<string, NetworkObject> Refused;

        private readonly HumanInventory _inventory;
        private InputSubSystem _input;

        public QuickEquip(HumanInventory inventory) => _inventory = inventory;

        public void Listen()
        {
            if (_input != null || !SubSystems.TryGet(out InputSubSystem input) || input == null)
            {
                return;
            }

            _input = input;
            _input.QuickEquip.performed += HandleEquip;
            _input.QuickEquipBelt.performed += HandleBelt;
            _input.QuickEquipBag.performed += HandleBag;
        }

        public void StopListening()
        {
            if (_input == null)
            {
                return;
            }

            _input.QuickEquip.performed -= HandleEquip;
            _input.QuickEquipBelt.performed -= HandleBelt;
            _input.QuickEquipBag.performed -= HandleBag;
            _input = null;
        }

        /// <summary>Puts on or stows what the selected hand holds: the first slot that takes it, else the belt's or the bag's storage.</summary>
        public void Equip()
        {
            if (HandIsOnItsWay)
            {
                return;
            }

            Item held = Held;
            if (held == null)
            {
                Say(QuickEquipLines.Nothing);
                return;
            }

            foreach (ContainerType type in QuickEquipRules.SlotOrder)
            {
                foreach (AttachedContainer slot in _inventory.ContainersOnPlayer)
                {
                    if (slot != null && slot.Type == type && TryPut(held, slot))
                    {
                        return;
                    }
                }
            }

            foreach (ContainerType type in QuickEquipRules.StorageOrder)
            {
                if (TryStore(held, Worn(type)))
                {
                    return;
                }
            }

            Say(QuickEquipLines.Nowhere, held);
        }

        /// <summary>
        /// Puts the held item in the storage worn in <paramref name="slot"/> or, with an empty hand, takes the last thing out of
        /// it. With nothing worn there, the held item goes on instead if it can.
        /// </summary>
        /// <param name="missing">What to say with nothing worn there and nothing to put on.</param>
        public void UseWorn(ContainerType slot, string missing)
        {
            if (HandIsOnItsWay)
            {
                return;
            }

            Item held = Held;
            Item worn = Worn(slot);
            if (worn == null)
            {
                if (held == null)
                {
                    Say(missing);
                }
                else if (!_inventory.TryGetTypeContainer(slot, 0, out AttachedContainer empty) || !TryPut(held, empty))
                {
                    Say(QuickEquipLines.WontGo, held);
                }

                return;
            }

            bool stores = ItemStorage.TryGetStorageOn(worn, out AttachedContainer storage);
            if (held != null)
            {
                if (!TryStore(held, worn))
                {
                    bool full = stores && storage.ItemCount >= storage.Size.x * storage.Size.y;
                    Say(full ? QuickEquipLines.NoRoom : QuickEquipLines.WontTake, worn);
                }

                return;
            }

            if (!stores)
            {
                // A belt that holds nothing itself comes off.
                Take(worn);
            }
            else if (storage.Empty)
            {
                Say(QuickEquipLines.IsEmpty, worn);
            }
            else
            {
                Take(storage.Items.Last());
            }
        }

        /// <summary>
        /// The last move hasn't landed: the hand already counts as empty but the bag doesn't list the item yet, so the same key again
        /// would take out an older one.
        /// </summary>
        private bool HandIsOnItsWay => _inventory.Pending.Any;

        private Item Held => _inventory.HeldAfterPending(_inventory.Hands.SelectedHand);

        private Item Worn(ContainerType slot) =>
            _inventory.TryGetTypeContainer(slot, 0, out AttachedContainer container) ? container.Items.FirstOrDefault() : null;

        /// <summary>Into the first cell that takes it; one that holds its like takes a stack.</summary>
        private bool TryPut(Item held, AttachedContainer slot)
        {
            if (!slot.TryFindPositionFor(held, out Vector2Int position))
            {
                return false;
            }

            _inventory.ClientTransferItem(held, position, slot);
            return true;
        }

        private bool TryStore(Item held, Item storageItem)
        {
            if (!ItemStorage.TryFindStoreTarget(_inventory, held, storageItem, out AttachedContainer storage, out Vector2Int position))
            {
                return false;
            }

            _inventory.ClientTransferItem(held, position, storage);
            return true;
        }

        private void Take(Item item)
        {
            // Where the click sends it: a stack to its like in another hand, the rest to this one, which may be dragging somebody.
            Hand gathering = _inventory.Hands.GatheringHand(item);
            Hand hand = gathering != null ? gathering : _inventory.Hands.SelectedHand;
            if (!hand.Container.CanContainItem(item))
            {
                Say(QuickEquipLines.HandTaken);
                return;
            }

            _inventory.ClientInteractWithContainerSlot(item.Container, item.Container.PositionOf(item));
        }

        /// <summary>The action message system takes its handler off when the client stops.</summary>
        [SessionReset(StateScope.Session)]
        private static int DropSessionState()
        {
            int found = Refused?.GetInvocationList().Length ?? 0;
            Refused = null;
            return found;
        }

        private static void Say(string key, Item about = null) => Refused?.Invoke(key, about != null ? about.NetworkObject : null);

        private bool MayAct => _inventory != null && _inventory.IsOwner && _inventory.Hands != null && _inventory.Hands.SelectedHand != null
            && _inventory.Hands.SelectedHand.CanActNow() && !InputInterface.IsCapturingText;

        private void HandleEquip(InputAction.CallbackContext context)
        {
            if (MayAct)
            {
                Equip();
            }
        }

        private void HandleBelt(InputAction.CallbackContext context)
        {
            if (MayAct)
            {
                UseWorn(ContainerType.Belt, QuickEquipLines.NoBelt);
            }
        }

        private void HandleBag(InputAction.CallbackContext context)
        {
            if (MayAct)
            {
                UseWorn(ContainerType.Bag, QuickEquipLines.NoBag);
            }
        }
    }
}
