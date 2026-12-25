using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Assembly;
using SS3D.Systems.Electricity;
using SS3D.Systems.Engineering;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// A fuel generator's panel (/tg/ <c>PortableGenerator.jsx</c>, electricity.md §2): the switch, the power level, the
    /// fuel with its eject button, and the heat. It has no ID lock, as on /tg/, and needs no power. With the maintenance
    /// hatch open a multitool takes the limiter out, which opens up the level that overheats it: /tg/ does that with an
    /// emag, and SS3D has none yet.
    /// </summary>
    [RequireComponent(typeof(FuelPowerGenerator))]
    public sealed class GeneratorInterfaceController : MachineInterfaceBehaviour
    {
        /// <summary>How far from the generator's middle ejected sheets land, towards whoever pressed the button (metres).</summary>
        private const float EjectDistance = 0.8f;

        private readonly List<NetworkConnection> _viewerScratch = new();
        private FuelPowerGenerator _generator;
        private MaintenancePanel _hatch;

        public override string InterfaceId => MachineInterfaceIds.Generator;

        public override bool ScreenPowered => true;

        private FuelPowerGenerator Generator => _generator != null ? _generator : _generator = GetComponent<FuelPowerGenerator>();

        private bool HatchOpen
        {
            get
            {
                if (_hatch == null)
                    TryGetComponent(out _hatch);
                return _hatch != null && _hatch.IsOpen;
            }
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new OpenMachineInterfaceInteraction(), new GeneratorLimiterInteraction(this) };

        /// <summary>Whoever walked off or was knocked down loses the panel.</summary>
        protected override void OnInterfaceTick()
        {
            _viewerScratch.Clear();
            _viewerScratch.AddRange(Viewers);
            foreach (NetworkConnection conn in _viewerScratch)
            {
                if (!IsGhostViewer(conn) && !MachineInterfaceOperatorResolver.TryResolveOperator(conn, gameObject, out _))
                    ServerCloseForViewer(conn);
            }

            base.OnInterfaceTick();
        }

        protected override bool ApplyControl(byte controlId, bool value)
        {
            // The wanted state, not a toggle: two viewers pressing at once agree.
            if (controlId != MachineInterfaceControlIds.Generator.Power || !MayPress(out _) || !Generator.ServerSetRunning(value))
                return false;

            RefreshAllViewers();
            return true;
        }

        protected override bool ApplyActionControl(byte controlId, int value)
        {
            if (!MayPress(out HumanInventory inventory))
                return false;

            switch (controlId)
            {
                case MachineInterfaceControlIds.Generator.Level:
                    Generator.ServerSetLevel(value);
                    break;
                case MachineInterfaceControlIds.Generator.Eject:
                    if (!Eject(inventory))
                        return false;
                    break;
                default:
                    return false;
            }

            RefreshAllViewers();
            return true;
        }

        protected override void SendOpenToViewer(NetworkConnection conn) => TargetOpenInterface(conn, BuildSnapshot());

        protected override void SendRefreshToViewer(NetworkConnection conn) => TargetRefreshInterface(conn, BuildSnapshot());

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, GeneratorInterfaceSnapshot snapshot) =>
            DispatchClientOpen(conn, snapshot);

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, GeneratorInterfaceSnapshot snapshot) =>
            DispatchClientRefresh(conn, snapshot);

        // An admin ghost has no hand to press with; with Admin Interact on, its screens work anyway (observer.md §3).
        private bool MayPress(out HumanInventory inventory) =>
            MachineInterfaceOperatorResolver.TryResolveOperator(LastControlConnection, gameObject, out inventory)
            || ViewerBypassesLocks(LastControlConnection);

        /// <summary>The sheets land on the floor on the presser's side.</summary>
        private bool Eject(HumanInventory inventory)
        {
            Item fuel = Generator.ServerFuelToEject();
            if (fuel == null)
                return false;

            Vector3 towards = inventory != null ? inventory.transform.position - transform.position : transform.forward;
            towards.y = 0f;
            towards = towards.sqrMagnitude > 0.01f ? towards.normalized : transform.forward;
            AssemblyItemSpawner.PlaceLooseAt(fuel, transform.position + towards * EjectDistance);
            Generator.ServerFuelTaken();
            return true;
        }

        private GeneratorInterfaceSnapshot BuildSnapshot()
        {
            FuelPowerGenerator generator = Generator;
            return new GeneratorInterfaceSnapshot
            {
                MachineObjectId = NetworkObject != null ? NetworkObject.ObjectId : 0,
                InterfaceId = InterfaceId,
                Subtitle = MachineAreaLabel.ComposeForDevice(this, GeneratorInterfaceViewModel.DefaultDeviceKind),
                Running = generator.IsRunning,
                Bolted = !FloorAnchor.IsLoose(this),
                Sheets = (byte)generator.Sheets,
                HasFuel = generator.FuelState != GeneratorFuelState.Empty,
                SecondsLeft = (ushort)Mathf.Clamp(generator.SecondsLeft, 0f, ushort.MaxValue),
                Level = (byte)generator.PowerLevel,
                LevelKw = generator.LevelPowerKw,
                LimiterOff = generator.LimiterOff,
                Heat = (ushort)Mathf.Max(0, generator.Heat),
            };
        }

        /// <summary>A multitool behind the open hatch takes the limiter out, or puts it back.</summary>
        private sealed class GeneratorLimiterInteraction : DelayedInteraction, IInteraction, IToolInteraction
        {
            /// <summary>Long enough to be caught at.</summary>
            private const float WorkSeconds = 3f;

            private readonly GeneratorInterfaceController _controller;

            public GeneratorLimiterInteraction(GeneratorInterfaceController controller)
            {
                _controller = controller;
                Delay = WorkSeconds;
                CheckInterval = 0.2f;
            }

            /// <summary>Above the panel (60): with the hatch open and a multitool in hand a click means its insides.</summary>
            public int Priority => 65;

            public override string GetName(InteractionEvent interactionEvent) =>
                _controller.Generator.LimiterOff ? "Refit power limiter" : "Bypass power limiter";

            public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Power;

            public override bool CanInteract(InteractionEvent interactionEvent) =>
                _controller != null
                && _controller.HatchOpen
                && MaintenancePanel.IsHolding(interactionEvent, Items.Multitool)
                && PowerCellInteractionContext.ActorCanAct(interactionEvent)
                && InteractionExtensions.RangeCheck(interactionEvent);

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
            {
            }

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
            {
                FuelPowerGenerator generator = _controller.Generator;
                Hand hand = PowerCellInteractionContext.HandOf(interactionEvent);
                Entity actor = hand != null ? hand.GetComponentInParent<Entity>() : null;
                generator.ServerSetLimiterOff(!generator.LimiterOff, actor != null ? actor.Ckey : null);
            }
        }
    }
}
