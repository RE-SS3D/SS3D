using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using SS3D.Systems.Engineering;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Electricity;
using SS3D.Systems.StructuralDamage;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The cover over an APC's power cell (/tg/ <c>opened</c>). A crowbar pries it open, a hand or a crowbar shuts it, and while
    /// it is open the cell can be taken out and a new one put in. A broken APC's cover is knocked off for good (/tg/ <c>atom_break</c>)
    /// and offers its cell to anyone. Nothing locks it: "physical possession is the gate" (electricity.md §4).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ApcCover : NetworkActor, IInteractionTarget, IGameObjectProvider, IExamineContentProvider, IPowerCellSocket, IStorageAccessGate
    {
        private readonly SyncVar<bool> _open = new();

        private ApcController _apc;
        private BreakableDevice _breakable;
        private IInteraction[] _interactions;

        /// <summary>Open, or broken: a smashed APC's cover is off.</summary>
        public bool IsOpen => _open.Value || IsBroken;

        public bool IsBroken => Apc != null && Apc.IsBroken;

        // The cell moves only through this machine's own interactions. The inventory's container commands would
        // skip the cover and the pry.
        public bool AllowsStorageAccess => false;

        public AttachedContainer CellSlot => Apc != null ? Apc.CellSlot : null;

        public PowerCellItem Cell => Apc != null ? Apc.Cell : null;

        public bool AcceptsCell => IsOpen && !IsBroken && CellSlot != null && Cell == null;

        public bool ReleasesCell => IsOpen && Cell != null;

        // Either size, as /tg/'s APC does; a small cell just runs the room for seconds.
        public bool Fits(PowerCellItem cell) => cell != null;

        // Offline (EditMode) the object owns itself; spawned, only the server writes.
        private bool CanWriteState => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;

        private ApcController Apc => _apc != null ? _apc : _apc = GetComponent<ApcController>();

        protected override void OnAwake()
        {
            base.OnAwake();
            if (TryGetComponent(out _breakable))
            {
                _breakable.OnBrokenChanged += HandleBrokenChanged;
            }
        }

        protected override void OnDestroyed()
        {
            if (_breakable != null)
            {
                _breakable.OnBrokenChanged -= HandleBrokenChanged;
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
                audio.PlayAudioSource(AudioType.Sfx, MaintenancePanel.PanelSoundId, transform.position, NetworkObject, false, 0.7f, 1f, 1f, 6f);
            }
        }

        public bool ServerInsertCell(Item cell)
        {
            if (!CanWriteState || !AcceptsCell || cell == null || !cell.TryGetComponent(out PowerCellItem _))
            {
                return false;
            }

            return PowerCellSlotOps.Insert(CellSlot, cell);
        }

        public bool ServerTakeCellInto(Hand hand)
        {
            return CanWriteState && ReleasesCell && PowerCellSlotOps.TakeInto(Cell, hand);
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
    }
}
