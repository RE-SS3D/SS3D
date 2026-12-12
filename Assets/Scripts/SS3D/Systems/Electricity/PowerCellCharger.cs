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
    /// A cell charger (/tg/ <c>/obj/machinery/cell_charger</c>): a machine on the Equipment channel with a slot for one power
    /// cell, which it refills from grid power only, never from the room's own APC cell (electricity.md §4). It takes any power
    /// cell, so a cell pulled from an APC can be charged here and put back. A cell can always be taken out, powered or not.
    /// </summary>
    public sealed class PowerCellCharger : MachinePowerConsumer, IGridOnlyConsumer, IPowerCellSocket, IInteractionTarget, IGameObjectProvider
    {
        public const string ChargeExamineKey = "examine.cellcharger.charge";
        public const string ChargeExamineFallback = "Current charge: {0}%.";

        [SerializeField]
        [Tooltip("The 1x1 slot that holds the cell being charged.")]
        private AttachedContainer _cellSlot;

        private PowerCellItem _cell;
        private BreakableDevice _breakable;
        private IInteraction[] _interactions;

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

        /// <summary>
        /// /tg/ refuses a cell when the charger is broken, occupied, or its equipment power is off ("blinks red"). A funded
        /// charger reads Powered: the channel is on and the grid has something to spare.
        /// </summary>
        public bool AcceptsCell => _cellSlot != null && PowerCellRules.ChargerAcceptsCell(Cell == null, IsBroken, PowerStatus == PowerStatus.Powered);

        public bool ReleasesCell => Cell != null;

        // Offline (EditMode) the object owns itself; spawned, only the server writes.
        private bool CanWriteState => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;

        protected override void OnAwake()
        {
            base.OnAwake();
            if (_cellSlot != null)
            {
                _cellSlot.OnContentsChanged += HandleSlotChanged;
            }
        }

        protected override void OnDestroyed()
        {
            if (_cellSlot != null)
            {
                _cellSlot.OnContentsChanged -= HandleSlotChanged;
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
            if (!CanWriteState || !AcceptsCell || cell == null || !cell.TryGetComponent(out PowerCellItem _))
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
            if (IsServerInitialized)
            {
                isIdle = _cell == null || _cell.IsFull;
            }
        }
    }
}
