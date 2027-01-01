using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Electricity
{
    /// <summary>An APC's wire panel, as its cover sees it: the two are never open together (electricity.md §4).</summary>
    public interface IApcWirePanel
    {
        bool WirePanelOpen { get; }
    }

    /// <summary>
    /// The cover over an APC's power cell (/tg/ <c>opened</c>). A crowbar pries it open, a hand or a crowbar shuts it, and while
    /// it is open the cell can be taken out and a new one put in. A broken APC's cover is knocked off for good (/tg/ <c>atom_break</c>)
    /// and offers its cell to anyone. Nothing locks it: "physical possession is the gate" (electricity.md §4).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ApcCover : NetworkActor, IInteractionTarget, IGameObjectProvider, IExamineContentProvider, IPowerCellSocket, IStorageAccessGate
    {
        private readonly SyncVar<bool> _open = new();

        [SerializeField]
        private AttachedContainer _cellSlot;

        private PowerCellItem _cell;
        private BreakableDevice _breakable;
        private IInteraction[] _interactions;

        /// <summary>Open, or broken: a smashed APC's cover is off.</summary>
        public bool IsOpen => _open.Value || IsBroken;

        public bool IsBroken => Breakable != null && Breakable.IsBroken;

        // The cell moves only through this machine's own interactions. The inventory's container commands would
        // skip the cover and the pry.
        public bool AllowsStorageAccess => false;

        /// <summary>The wire panel is open, so the cover stays shut (/tg/ <c>crowbar_act</c>).</summary>
        public bool WirePanelOpen => TryGetComponent(out IApcWirePanel wires) && wires.WirePanelOpen;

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

        public bool AcceptsCell => IsOpen && !IsBroken && CellSlot != null && Cell == null;

        public bool ReleasesCell => IsOpen && Cell != null;

        // Either size, as /tg/'s APC does; a small cell just runs the room for seconds.
        public bool Fits(PowerCellItem cell) => cell != null;

        // Offline (EditMode) the object owns itself; spawned, only the server writes.
        private bool CanWriteState => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;

        private BreakableDevice Breakable => _breakable != null ? _breakable : _breakable = GetComponent<BreakableDevice>();

        protected override void OnAwake()
        {
            base.OnAwake();
            if (Breakable != null)
            {
                Breakable.OnBrokenChanged += HandleBrokenChanged;
            }

            if (_cellSlot != null)
            {
                _cellSlot.OnContentsChanged += HandleCellSlotChanged;
            }
        }

        protected override void OnDestroyed()
        {
            if (_breakable != null)
            {
                _breakable.OnBrokenChanged -= HandleBrokenChanged;
            }

            if (_cellSlot != null)
            {
                _cellSlot.OnContentsChanged -= HandleCellSlotChanged;
            }

            base.OnDestroyed();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (IsBroken)
            {
                _open.Value = true;
            }
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            return _interactions ??= new IInteraction[]
            {
                new PryApcCoverInteraction(this),
                new CloseApcCoverInteraction(this, withCrowbar: true),
                new CloseApcCoverInteraction(this, withCrowbar: false),
                new TakePowerCellInteraction(),
            };
        }

        /// <summary>Server / EditMode: open or shut the cover.</summary>
        public void ServerSetOpen(bool open)
        {
            if (!CanWriteState || _open.Value == open)
            {
                return;
            }

            _open.Value = open;
            if (NetworkObject != null && NetworkObject.IsSpawned && SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, AudioTrackIds.Panel, transform.position, NetworkObject, false, 0.7f, 1f, 1f, 6f);
            }
        }

        public bool ServerInsertCell(Item cell)
        {
            if (!CanWriteState || !AcceptsCell || cell == null || !cell.TryGetComponent(out PowerCellItem _))
            {
                return false;
            }

            return SingleSlotOps.Insert(CellSlot, cell);
        }

        public bool ServerTakeCellInto(Hand hand)
        {
            return CanWriteState && ReleasesCell && SingleSlotOps.TakeInto(Cell, hand);
        }

        /// <summary>/tg/ <c>examine</c>: "The cover is open and the power cell is installed."</summary>
        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            sections.Add(new ExamineSection(ExamineText.Get(
                ExamineDeviceKeys.ApcCoverState,
                ExamineDeviceKeys.ApcCoverStateFallback,
                IsOpen ? "open" : "closed",
                Cell != null ? "installed" : "missing")));
        }

        // A smashed APC's cover is knocked open for good; only the server writes it, clients read IsBroken.
        private void HandleBrokenChanged(bool broken)
        {
            if (broken && IsServerInitialized)
            {
                _open.Value = true;
            }
        }

        private void HandleCellSlotChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type)
        {
            _cell = SingleSlotOps.ItemIn<PowerCellItem>(_cellSlot, type == ContainerChangeType.Remove ? oldItem : null);
        }
    }
}
