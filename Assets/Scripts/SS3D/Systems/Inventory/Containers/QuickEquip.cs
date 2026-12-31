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
    /// bag, or with an empty hand take the last thing out. Each is the click on the slot it picks
    /// (<see cref="HumanInventory.ClientInteractWithContainerSlot"/>), so the server sees nothing new.
    /// </summary>
    internal sealed class QuickEquip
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
                    if (slot != null && slot.Type == type && TryClick(slot, held))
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
            Item held = Held;
            Item worn = Worn(slot);
            if (worn == null)
            {
                if (held == null || !_inventory.TryGetTypeContainer(slot, 0, out AttachedContainer empty) || !TryClick(empty, held))
                {
                    Say(missing);
                }

                return;
            }

            if (held != null)
            {
                if (!TryStore(held, worn))
                {
                    Say(QuickEquipLines.NoRoom, worn);
                }

                return;
            }

            if (!ItemStorage.TryGetStorageOn(worn, out AttachedContainer storage))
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

        private Item Held => _inventory.HeldAfterPending(_inventory.Hands.SelectedHand);

        private Item Worn(ContainerType slot) =>
            _inventory.TryGetTypeContainer(slot, 0, out AttachedContainer container) ? container.Items.FirstOrDefault() : null;

        private bool TryClick(AttachedContainer slot, Item held)
        {
            if (!slot.TryFindPositionFor(held, out Vector2Int position))
            {
                return false;
            }

            _inventory.ClientInteractWithContainerSlot(slot, position);
            return true;
        }

        private bool TryStore(Item held, Item storageItem)
        {
            if (!ItemStorage.TryFindStoreTarget(_inventory, held, storageItem, out AttachedContainer storage, out Vector2Int position))
            {
                return false;
            }

            _inventory.ClientInteractWithContainerSlot(storage, position);
            return true;
        }

        private void Take(Item item) => _inventory.ClientInteractWithContainerSlot(item.Container, item.Container.PositionOf(item));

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
