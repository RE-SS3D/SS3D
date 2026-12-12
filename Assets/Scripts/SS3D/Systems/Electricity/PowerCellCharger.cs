using System.Collections.Generic;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// A cell charger (/tg/ <c>/obj/machinery/cell_charger</c>): a machine on the Equipment channel with a slot for one small
    /// power cell, which it refills from grid power only, never from the room's own APC cell (electricity.md §4). A megacell
    /// doesn't fit: an APC refills its own. A cell goes in and comes out powered or not; it only gains charge while the grid
    /// funds the charger.
    /// </summary>
    public sealed class PowerCellCharger : MachinePowerConsumer, IGridOnlyConsumer, IPowerCellSocket, IInteractionTarget, IGameObjectProvider, IStorageAccessGate
    {
        public const string ChargeExamineKey = "examine.cellcharger.charge";
        public const string ChargeExamineFallback = "Current charge: {0}%.";

        [SerializeField]
        [Tooltip("The 1x1 slot that holds the cell being charged.")]
        private AttachedContainer _cellSlot;

        [SerializeField]
        [Tooltip("The charger's leads, drawn only while a cell is clipped to them.")]
        private GameObject _leads;

        private PowerCellItem _cell;
        private BreakableDevice _breakable;
        private IInteraction[] _interactions;

        // The cell moves only through this machine's own interactions. The inventory's container commands would
        // skip the size rule and the refusals.
        public bool AllowsStorageAccess => false;

        public AttachedContainer CellSlot => _cellSlot;

        /// <summary>The cell in the slot. Kept in step by the container's change event; clients rescan until it fires.</summary>
        public PowerCellItem Cell
        {
            get
            {
                if (_cell == null && _cellSlot != null && _cellSlot.ItemCount > 0)
                {
                    _cell = ResolveCell(null);
                }

                return _cell;
            }
        }

        public bool IsBroken => (_breakable != null ? _breakable : _breakable = GetComponent<BreakableDevice>()) is { IsBroken: true };

        public bool AcceptsCell => _cellSlot != null && PowerCellRules.ChargerAcceptsCell(Cell == null, IsBroken);

        public bool ReleasesCell => Cell != null;

        public bool Fits(PowerCellItem cell) => cell != null && !cell.IsMegacell;

        // Offline (EditMode) the object owns itself; spawned, only the server writes.
        private bool CanWriteState => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;

        protected override void OnAwake()
        {
            base.OnAwake();
            if (_cellSlot != null)
            {
                _cellSlot.OnContentsChanged += HandleSlotChanged;
                _cellSlot.OnItemAttached += HandleCellAttached;
            }
        }

        protected override void OnDestroyed()
        {
            if (_cellSlot != null)
            {
                _cellSlot.OnContentsChanged -= HandleSlotChanged;
                _cellSlot.OnItemAttached -= HandleCellAttached;
            }

            base.OnDestroyed();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            isIdle = Cell == null || Cell.IsFull;
        }

        public override void OnStopServer()
        {
            // A charger that leaves its floor takes the cell in it (/tg/ Destroy: QDEL_NULL(charging)).
            ContainerContentsSetup.DeleteAllContents(gameObject);
            base.OnStopServer();
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            return _interactions ??= new IInteraction[] { new TakePowerCellInteraction() };
        }

        /// <summary>Server: this tick's grid power reached the charger. It goes into the cell; a full cell sends it idle.</summary>
        public void ServerOnFunded(float kw, float tickSeconds)
        {
            PowerCellItem cell = Cell;
            if (cell == null)
            {
                isIdle = true;
                return;
            }

            cell.AddPowerKw(kw, tickSeconds);
            if (cell.IsFull)
            {
                isIdle = true;
            }
        }

        public bool ServerInsertCell(Item cell)
        {
            if (!CanWriteState || !AcceptsCell || cell == null || !cell.TryGetComponent(out PowerCellItem powerCell) || !Fits(powerCell))
            {
                return false;
            }

            return PowerCellSlotOps.Insert(_cellSlot, cell);
        }

        public bool ServerTakeCellInto(Hand hand)
        {
            return CanWriteState && ReleasesCell && PowerCellSlotOps.TakeInto(Cell, hand);
        }

        public override void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            base.AppendSections(examinable, sections);
            PowerCellItem cell = Cell;
            if (cell != null)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ChargeExamineKey, ChargeExamineFallback, cell.Percent)));
            }
        }

        // The slot shows its cell. Attaching sets only the position, so a cell from a hand would keep the hand's tilt.
        private static void HandleCellAttached(object sender, Item item)
        {
            item.transform.localRotation = Quaternion.identity;
        }

        private PowerCellItem ResolveCell(Item leaving)
        {
            if (_cellSlot == null)
            {
                return null;
            }

            foreach (Item item in _cellSlot.Items)
            {
                if (item != null && item != leaving && item.TryGetComponent(out PowerCellItem cell))
                {
                    return cell;
                }
            }

            return null;
        }

        // The three edges of the idle flag: a cell goes in (idle only if it is already full), a cell comes out (idle), and
        // a full cell (ServerOnFunded). Never written elsewhere, so a funded charger doesn't flip every tick.
        private void HandleSlotChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type)
        {
            _cell = ResolveCell(type == ContainerChangeType.Remove ? oldItem : null);
            // Every peer: the slot's change reaches clients too, a late joiner's included.
            if (_leads != null)
            {
                _leads.SetActive(_cell != null);
            }

            if (IsServerInitialized)
            {
                isIdle = _cell == null || _cell.IsFull;
            }
        }
    }
}
