using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Computers
{
    /// <summary>
    /// The held item goes into the slot it goes with. Offered for a power cell that won't go in too, so the server can say why;
    /// anything a device has no slot for is left to the click's usual meaning.
    /// </summary>
    public sealed class InsertIntoDeviceInteraction : IHeldItemInteraction, IInteraction, IClientInteractionSource
    {
        private readonly DeviceSlots _device;

        public InsertIntoDeviceInteraction(DeviceSlots device) => _device = device;

        /// <summary>Above putting the item down and picking the device up; on a machine, above opening its screen too.</summary>
        public int Priority => _device.Item != null ? 40 : 70;

        public string GetName(InteractionEvent interactionEvent)
        {
            if (_device.TakesCash(HeldItems.GetHeldItem(interactionEvent)))
            {
                return "Deposit cash";
            }

            if (!_device.TryGetKind(HeldItems.GetHeldItem(interactionEvent), out DeviceSlotKind kind))
            {
                return "Insert";
            }

            return kind switch
            {
                DeviceSlotKind.Cell => "Insert power cell",
                DeviceSlotKind.Card => _device.ItemIn(kind) == null ? "Insert ID card" : "Swap ID card",
                DeviceSlotKind.Disk => _device.ItemIn(kind) == null ? "Insert data disk" : "Swap data disk",
                _ => _device.ItemIn(kind) == null ? "Insert pen" : "Swap pen",
            };
        }

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.ContainerStore;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _device != null && HeldItems.GetHeldItem(interactionEvent) is { } held && (_device.TakesCash(held) || _device.TryGetKind(held, out _))
            && _device.CanReach(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _device.ServerInsert(HeldItems.GetHeldItem(interactionEvent), HeldItems.GetActingHand(interactionEvent));
            return false;
        }
    }

    /// <summary>The card, the pen or the disk comes out. Only from the menu, so a click never empties a slot.</summary>
    public sealed class TakeOutOfDeviceInteraction : IInteraction, IMenuOnlyInteraction, IClientInteractionSource
    {
        private readonly DeviceSlots _device;
        private readonly DeviceSlotKind _kind;

        public TakeOutOfDeviceInteraction(DeviceSlots device, DeviceSlotKind kind)
        {
            _device = device;
            _kind = kind;
        }

        public InteractionId Id => InteractionId.Of<TakeOutOfDeviceInteraction>(_kind switch
        {
            DeviceSlotKind.Card => "EjectCard",
            DeviceSlotKind.Disk => "EjectDisk",
            _ => "TakeOutPen",
        });

        public int Priority => 15;

        public string GetName(InteractionEvent interactionEvent)
        {
            Item item = _device.ItemIn(_kind);
            return _kind switch
            {
                DeviceSlotKind.Disk => "Eject data disk",
                DeviceSlotKind.Pen when item != null => $"Take out {item.Name}",
                _ => "Eject ID card",
            };
        }

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _device != null && _device.ItemIn(_kind) != null && _device.CanReach(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _device.ServerTakeOut(_kind, HeldItems.GetActingHand(interactionEvent));
            return false;
        }
    }

    /// <summary>A screwdriver used on the device drops its power cell (/tg/ <c>screwdriver_act</c>).</summary>
    public sealed class RemoveDeviceCellInteraction : IToolInteraction, IClientInteractionSource
    {
        private readonly DeviceSlots _device;

        public RemoveDeviceCellInteraction(DeviceSlots device) => _device = device;

        /// <summary>As the stun baton's: a tool verb on an item, above the plain ones.</summary>
        public int Priority => 62;

        public string GetName(InteractionEvent interactionEvent) => "Remove power cell";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _device != null && _device.Cell != null && HeldItems.Holds(interactionEvent, Items.ScrewdriverBlue)
            && _device.CanReach(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _device.ServerTakeOut(DeviceSlotKind.Cell, HeldItems.GetActingHand(interactionEvent));
            return false;
        }
    }
}
