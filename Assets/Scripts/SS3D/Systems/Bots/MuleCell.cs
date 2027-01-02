using System.Collections.Generic;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Electricity;
using SS3D.Systems.Engineering;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>
    /// The power cell a MULEbot runs on, behind its maintenance hatch: a crowbar takes it out, a cell in hand goes in (/tg/
    /// <c>mulebot_tool_interactions.dm</c>).
    /// </summary>
    [RequireComponent(typeof(MaintenancePanel))]
    public sealed class MuleCell : NetworkActor, IInteractionTarget, IGameObjectProvider, IExamineContentProvider, IPowerCellSocket, IStorageAccessGate
    {
        /// <summary>A tile's drive: /tg/'s 0.0005 of a standard cell.</summary>
        public const float KwhPerTile = 0.0005f * StandardCellKwh;

        private const float StandardCellKwh = 0.0027777778f;

        [SerializeField]
        private AttachedContainer _cellSlot;

        [SerializeField]
        [Tooltip("The cell it comes with.")]
        private GameObject _startingCell;

        private PowerCellItem _cell;
        private MaintenancePanel _hatch;
        private IInteraction[] _interactions;

        // The cell moves only through this machine's own interactions, which look at the hatch.
        public bool AllowsStorageAccess => false;

        public AttachedContainer CellSlot => _cellSlot;

        public PowerCellItem Cell
        {
            get
            {
                if (_cell == null && _cellSlot != null && _cellSlot.ItemCount > 0)
                {
                    _cell = SingleSlotOps.ItemIn<PowerCellItem>(_cellSlot);
                }

                return _cell;
            }
        }

        /// <summary>Enough charge for another tile.</summary>
        public bool HasCharge => Cell != null && Cell.StoredEnergyKwh >= KwhPerTile;

        public bool AcceptsCell => Hatch.IsOpen && Cell == null;

        public bool ReleasesCell => Hatch.IsOpen && Cell != null;

        public bool Fits(PowerCellItem cell) => cell != null;

        private MaintenancePanel Hatch => _hatch != null ? _hatch : _hatch = GetComponent<MaintenancePanel>();

        protected override void OnAwake()
        {
            base.OnAwake();
            _cellSlot.OnContentsChanged += HandleSlotChanged;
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
            if (_cellSlot.Empty && _startingCell != null && SubSystems.TryGet(out ItemSubSystem items))
            {
                items.SpawnItemInContainer(_startingCell, _cellSlot, false);
            }
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[] { new PryMuleCellInteraction(this) };

        /// <summary>Server: pays for <paramref name="tiles"/> driven. False when the cell can't.</summary>
        public bool ServerDrive(float tiles) => tiles <= 0f || (Cell != null && Cell.ServerTryUse(tiles * KwhPerTile));

        public bool ServerInsertCell(Item cell) =>
            IsServerInitialized && AcceptsCell && cell != null && cell.TryGetComponent(out PowerCellItem _) && SingleSlotOps.Insert(_cellSlot, cell);

        public bool ServerTakeCellInto(Hand hand) => IsServerInitialized && ReleasesCell && SingleSlotOps.TakeInto(Cell, hand);

        /// <summary>Server: the cell comes out, into the hand beside the one with the crowbar or onto the floor.</summary>
        public void ServerPryOut(Hand crowbarHand)
        {
            if (!IsServerInitialized || !ReleasesCell)
            {
                return;
            }

            Hand free = SingleSlotOps.FreeHandBeside(crowbarHand);
            if (free == null || !SingleSlotOps.TakeInto(Cell, free))
            {
                ServerLetCellFall();
            }
        }

        /// <summary>Server: the cell falls out where the bot is.</summary>
        private void ServerLetCellFall()
        {
            if (Cell != null && Cell.TryGetComponent(out Item item))
            {
                ItemLifecycle.ServerReleaseInPlace(item, true);
            }
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (!Hatch.IsOpen)
            {
                return;
            }

            if (Cell == null)
            {
                sections.Add(new ExamineSection("It has an empty compartment where a power cell can be installed."));
                return;
            }

            sections.Add(new ExamineSection("It has a power cell installed."));
            sections.Add(new ExamineSection("You can use a crowbar to remove it."));
        }

        private void HandleSlotChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type) =>
            _cell = SingleSlotOps.ItemIn<PowerCellItem>(_cellSlot, type == ContainerChangeType.Remove ? oldItem : null);
    }
}
