using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Assembly;
using SS3D.Systems.Electricity;
using SS3D.Systems.Economy;
using SS3D.Systems.Entities;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using UnityEngine;

namespace SS3D.Systems.Computers
{
    /// <summary>
    /// The slots of a computer (pda.md §2; /tg/ <c>/obj/item/modular_computer</c>): one for a card, one for a pen, one for a
    /// power cell, one for a data disk; a station computer has only the card's and the disk's. The device isn't storage. A
    /// held item goes in with a click, in the world or in the inventory, or by dragging it onto the device; a card, a pen or a
    /// disk takes the place of the one in the slot. Eject and Take out are in the device's menu, and a screwdriver drops the
    /// cell.
    /// </summary>
    public sealed class DeviceSlots : InteractionTargetNetworkBehaviour, IStorageAccessGate, IExamineContentProvider,
        IInventoryDropTarget, IItemPresenter
    {
        [SerializeField]
        [Tooltip("The 1x1 slot for the card. On the device itself, so a saved map keeps the card.")]
        private AttachedContainer _cardSlot;

        [SerializeField]
        [Tooltip("The 1x1 slot for a pen, or anything of a pen's shape.")]
        private AttachedContainer _penSlot;

        [SerializeField]
        [Tooltip("The 1x1 hidden slot for the power cell.")]
        private AttachedContainer _cellSlot;

        [SerializeField]
        [Tooltip("The 1x1 hidden slot for a data disk, or none.")]
        private AttachedContainer _diskSlot;

        [SerializeField]
        [Tooltip("Where the card sits and how much it shrinks: the card is longer than the case, and only its top edge shows.")]
        private Transform _cardPoint;

        [SerializeField]
        private GameObject _startingPen;

        [SerializeField]
        private GameObject _startingCell;

        private IInteraction[] _interactions;
        private Item _item;

        // Its slots move only through its own verbs: the inventory's commands would skip the fit rules and the messages.
        public bool AllowsStorageAccess => false;

        /// <summary>The device as an item; null for a machine.</summary>
        public Item Item => _item != null ? _item : _item = GetComponent<Item>();

        /// <summary>The power cell in it, or null.</summary>
        public PowerCellItem Cell => SingleSlotOps.ItemIn<PowerCellItem>(_cellSlot);

        /// <summary>The data disk in it, or null.</summary>
        public DataDisk Disk => SingleSlotOps.ItemIn<DataDisk>(_diskSlot);

        // Offline (EditMode) the object owns itself; spawned, only the server writes.
        private bool CanWriteState => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;

        /// <summary>Whether the hand acting can get at the device: a machine in reach, or an item wherever it is.</summary>
        public bool CanReach(InteractionEvent interactionEvent) => Item != null
            ? HeldBy.CanReach(interactionEvent, Item)
            : HeldItems.GetActingHand(interactionEvent) is { } hand && hand.CanActNow() && InteractionExtensions.RangeCheck(interactionEvent);

        public AttachedContainer Slot(DeviceSlotKind kind) => kind switch
        {
            DeviceSlotKind.Card => _cardSlot,
            DeviceSlotKind.Pen => _penSlot,
            DeviceSlotKind.Disk => _diskSlot,
            _ => _cellSlot,
        };

        public Item ItemIn(DeviceSlotKind kind) => SingleSlotOps.ItemIn<Item>(Slot(kind));

        /// <summary>The slot <paramref name="item"/> goes with, whether or not that slot takes it now; false when none does.</summary>
        public bool TryGetKind(Item item, out DeviceSlotKind kind)
        {
            kind = DeviceSlotKind.Cell;
            if (item == null || item == Item)
            {
                return false;
            }

            if (item.TryGetComponent(out PowerCellItem _))
            {
                return _cellSlot != null;
            }

            if (item.TryGetComponent(out DataDisk _))
            {
                kind = DeviceSlotKind.Disk;
                return _diskSlot != null;
            }

            foreach (DeviceSlotKind candidate in new[] { DeviceSlotKind.Card, DeviceSlotKind.Pen })
            {
                AttachedContainer slot = Slot(candidate);
                if (slot != null && FitsSlot(slot, item))
                {
                    kind = candidate;
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether <paramref name="item"/> is money, and there is a card in here for it to go to.</summary>
        public bool TakesCash(Item item) =>
            item != null && item.TryGetComponent(out ICash _) && ItemIn(DeviceSlotKind.Card) is IDCard;

        /// <summary>Whether <paramref name="item"/> would go in: money with a card in here, a card, a pen or a disk always, a small power cell into an empty slot.</summary>
        public bool TakesDrop(Item item) =>
            TakesCash(item) || (TryGetKind(item, out DeviceSlotKind kind) && (kind != DeviceSlotKind.Cell || CellRefusal(item) == null));

        public void ClientDrop(Item item)
        {
            if (this.RefuseOffClient()) return;
            if (item != null)
            {
                CmdInsert(item);
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            Pack(_startingPen, _penSlot);
            Pack(_startingCell, _cellSlot);
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                new InsertIntoDeviceInteraction(this),
                new TakeOutOfDeviceInteraction(this, DeviceSlotKind.Card),
                new TakeOutOfDeviceInteraction(this, DeviceSlotKind.Pen),
                new TakeOutOfDeviceInteraction(this, DeviceSlotKind.Disk),
                new RemoveDeviceCellInteraction(this),
            };

        /// <summary>
        /// Server: puts <paramref name="item"/> in the slot it goes with. A card, pen or disk already there comes back to where the
        /// new one was. Money goes to the account of the card in here. False, and <paramref name="hand"/>'s owner is told why, when it won't go in.
        /// </summary>
        public bool ServerInsert(Item item, Hand hand)
        {
            if (!CanWriteState || item == null)
            {
                return false;
            }

            if (item.TryGetComponent(out ICash cash))
            {
                IDCard card = ItemIn(DeviceSlotKind.Card) as IDCard;
                if (card != null && cash.ServerDeposit(card))
                {
                    return true;
                }

                Warn(card != null ? ActionMessageKeys.CashNoAccount : ActionMessageKeys.CashNoCard, hand, item);
                return false;
            }

            if (!TryGetKind(item, out DeviceSlotKind kind))
            {
                Warn(ActionMessageKeys.DeviceNoFit, hand, item);
                return false;
            }

            string refusal = kind == DeviceSlotKind.Cell ? CellRefusal(item) : null;
            if (refusal != null)
            {
                Warn(refusal, hand, item);
                return false;
            }

            Item old = ItemIn(kind);
            bool inserted = old == null ? SingleSlotOps.Insert(Slot(kind), item) : DeviceSlotSwap.TrySwap(Slot(kind), old, item, hand);
            if (!inserted)
            {
                return false;
            }

            DeviceAudio.ServerPlay(this, kind, inserting: true);
            Tell(old == null ? ActionMessageKeys.DeviceInserted : ActionMessageKeys.DeviceSwapped, hand, item);
            return true;
        }

        /// <summary>
        /// Server: the card, pen or disk out into a free hand, <paramref name="hand"/> first, or onto the floor when both are
        /// full; the cell always onto the floor.
        /// </summary>
        public bool ServerTakeOut(DeviceSlotKind kind, Hand hand)
        {
            Item item = ItemIn(kind);
            if (!CanWriteState || item == null || !Slot(kind).CanRemoveItem(item))
            {
                return false;
            }

            if (kind == DeviceSlotKind.Cell)
            {
                ItemLifecycle.ServerReleaseInPlace(item);
                AssemblyToolAudio.ServerPlayScrewdriver(transform.position);
                Tell(ActionMessageKeys.DeviceCellRemoved, hand, item);
                return true;
            }

            DeviceSlotSwap.GiveTo(item, hand);
            DeviceAudio.ServerPlay(this, kind, inserting: false);
            Tell(ActionMessageKeys.DeviceTakenOut, hand, item);
            return true;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            Item card = ItemIn(DeviceSlotKind.Card);
            sections.Add(new ExamineSection(card != null
                ? ExamineText.Get(ExamineDeviceKeys.CardIn, ExamineDeviceKeys.CardInFallback, card.Name)
                : ExamineText.Get(ExamineDeviceKeys.CardNone, ExamineDeviceKeys.CardNoneFallback)));

            Item pen = ItemIn(DeviceSlotKind.Pen);
            if (pen != null)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineDeviceKeys.PenIn, ExamineDeviceKeys.PenInFallback, pen.Name)));
            }

            if (_cellSlot != null && Cell == null)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineDeviceKeys.CellNone, ExamineDeviceKeys.CellNoneFallback)));
            }
        }

        public void Present(Item item, AttachedContainer from)
        {
            item.ApplyRestScale();
            ItemPlacementApplier.PlaceAtOffset(_cardSlot, item);
            if (_cardPoint != null)
            {
                item.transform.SetLocalPositionAndRotation(_cardPoint.localPosition, _cardPoint.localRotation);
                item.transform.localScale = Vector3.Scale(item.transform.localScale, _cardPoint.localScale);
            }
        }

        public void Release(Item item, AttachedContainer to) => item.ApplyRestScale();

        public bool Shows(Item item) => false;

        protected override void OnAwake()
        {
            base.OnAwake();
            if (_cardSlot != null)
            {
                _cardSlot.SetPresenter(this);
            }
        }

        /// <summary>The slot's own rule, full or empty: what its filter takes, of its size.</summary>
        private static bool FitsSlot(AttachedContainer slot, Item item) =>
            slot.StartFilter != null && slot.StartFilter.CanStore(item) && item.SizeClass <= slot.MaxSizeClass;

        /// <summary>Why the power cell <paramref name="item"/> won't go in, as a message key; null when it will.</summary>
        private string CellRefusal(Item item)
        {
            if (!item.TryGetComponent(out PowerCellItem cell) || cell.IsMegacell)
            {
                return ActionMessageKeys.DeviceCellTooBig;
            }

            return Cell != null ? ActionMessageKeys.DeviceCellFull : null;
        }

        [AuthorityCheck(AuthorityKind.Revalidated, "the sender's own usable hand; it may take the item from where it is, and carries the device or has it open")]
        [ServerRpc(RequireOwnership = false)]
        private void CmdInsert(Item item, NetworkConnection sender = null)
        {
            if (item == null || item.Container == null || sender == null
                || !SubSystems.TryGet(out EntitySubSystem entities)
                || !entities.TryGetOwnedEntity(sender, out Entity actor)
                || !actor.TryGetComponent(out HumanInventory inventory)
                || inventory.containerViewer == null
                || !inventory.containerViewer.CanModifyContainer(item.Container)
                || !item.Container.CanRemoveItem(item))
            {
                return;
            }

            Hand hand = inventory.Hands != null ? inventory.Hands.SelectedHand : null;
            if (hand != null && hand.CanActNow() && Item != null && HeldBy.CarriedOrOpenTo(hand, Item))
            {
                ServerInsert(item, hand);
            }
        }

        private static void Pack(GameObject prefab, AttachedContainer slot)
        {
            if (prefab != null && slot != null && slot.Empty && SubSystems.TryGet(out ItemSubSystem items))
            {
                items.SpawnItemInContainer(prefab, slot, false);
            }
        }

        private static void Tell(string key, Hand hand, Item item)
        {
            NetworkObject actor = ActorOf(hand);
            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.TellActor(key, actor, item: item.NetworkObject);
            }
        }

        private static void Warn(string key, Hand hand, Item item)
        {
            NetworkObject actor = ActorOf(hand);
            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Warn(key, actor, null, item.NetworkObject);
            }
        }

        private static NetworkObject ActorOf(Hand hand)
        {
            Entity body = hand != null ? hand.GetComponentInParent<Entity>() : null;
            return body != null && body.IsServerInitialized ? body.NetworkObject : null;
        }
    }
}
