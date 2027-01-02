using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Audio;
using SS3D.Systems.Electricity;
using SS3D.Systems.Evacuation;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The communications console on the bridge (round-end.md §3): anyone reads where the evacuation stands, and a Command
    /// ID calls or recalls the shuttle. <see cref="EvacuationSubSystem"/> owns the rules; this checks who asks. It closes when
    /// its viewer can no longer work it.
    /// </summary>
    public sealed class CommsConsoleController : MachineInterfaceBehaviour, IEvacConsole
    {
        public const string NeedsCommand = "Command access is needed for that";

        public const string OutOfReach = "You can't reach the console";

        private readonly List<NetworkConnection> _viewerScratch = new();

        [SerializeField]
        private string _modelLabel = "NT-COM · communications";

        [SerializeField]
        private string _deviceKind = "Communications Console";

        private BasicPowerConsumer _powerConsumer;
        private int _refusalSequence;
        private string _refusalText = string.Empty;
        private (EvacPhase Phase, int Seconds, EvacRefusal Call, EvacRefusal Recall, bool Powered) _sent;

        public override string InterfaceId => MachineInterfaceIds.CommsConsole;

        public bool IsPowered => PowerGate.IsPowered(_powerConsumer, NullConsumerPolicy.Allow);

        public bool IsOnStation => TryGetComponent(out PlacedTileObject placed) && placed.MapId == TileMapRegistry.StationId;

        /// <summary>A dark screen makes no terminal sounds.</summary>
        protected override bool IsConsole => IsPowered;

        protected override void OnAwake()
        {
            base.OnAwake();
            _powerConsumer = GetComponent<BasicPowerConsumer>();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            SceneRegistry<IEvacConsole>.Register(this);
        }

        public override void OnStopServer()
        {
            SceneRegistry<IEvacConsole>.Unregister(this);
            base.OnStopServer();
        }

        protected override void OnDestroyed()
        {
            SceneRegistry<IEvacConsole>.Unregister(this);
            base.OnDestroyed();
        }

        protected override bool ApplyControl(byte controlId, bool value) => false;

        protected override bool ApplyActionControl(byte controlId, int value)
        {
            switch (controlId)
            {
                case MachineInterfaceControlIds.Comms.Call:
                    ServerAsk(true, LastControlConnection);
                    return true;
                case MachineInterfaceControlIds.Comms.Recall:
                    ServerAsk(false, LastControlConnection);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Server: calls the shuttle, or recalls it, for whoever is at the console; says why not, or nothing when it is done.</summary>
        public string ServerAsk(bool call, NetworkConnection actor)
        {
            if (this.RefuseOnClient()) return null;
            if (!ViewerBypassesLocks(actor) && !CanOperate(actor))
                return OutOfReach;
            if (!IsPowered || !SubSystems.TryGet(out EvacuationSubSystem evacuation))
                return EvacText.Refusal(EvacRefusal.NoRound);

            string refusal = NeedsCommand;
            if (MayCommand(actor))
                refusal = EvacText.Refusal(call ? evacuation.ServerCall() : evacuation.ServerRecall());

            bool taken = refusal.Length == 0;
            _refusalText = refusal;
            if (!taken)
                _refusalSequence++;

            ConsoleAudio.ServerPlay(taken ? ConsoleAudio.SynthYes : ConsoleAudio.BuzzSigh, transform.position);
            RefreshAllViewers();
            return refusal;
        }

        protected override void OnInterfaceTick()
        {
            _viewerScratch.Clear();
            _viewerScratch.AddRange(Viewers);
            foreach (NetworkConnection conn in _viewerScratch)
            {
                if (!IsGhostViewer(conn) && !CanOperate(conn))
                    ServerCloseForViewer(conn);
            }

            // The countdown moves once a second and the panel ticks five times: send only what changed.
            (EvacPhase, int, EvacRefusal, EvacRefusal, bool) now = Read();
            if (now == _sent)
                return;

            _sent = now;
            base.OnInterfaceTick();
        }

        protected override void SendOpenToViewer(NetworkConnection conn) => TargetOpenInterface(conn, BuildSnapshot());

        protected override void SendRefreshToViewer(NetworkConnection conn) => TargetRefreshInterface(conn, BuildSnapshot());

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, CommsConsoleSnapshot snapshot) => DispatchClientOpen(conn, snapshot);

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, CommsConsoleSnapshot snapshot) => DispatchClientRefresh(conn, snapshot);

        private (EvacPhase Phase, int Seconds, EvacRefusal Call, EvacRefusal Recall, bool Powered) Read() =>
            SubSystems.TryGet(out EvacuationSubSystem evacuation)
                ? (evacuation.Phase, evacuation.SecondsLeft, evacuation.ServerCallRefusal(), evacuation.ServerRecallRefusal(), IsPowered)
                : (EvacPhase.Idle, 0, EvacRefusal.NoRound, EvacRefusal.NoRound, IsPowered);

        private CommsConsoleSnapshot BuildSnapshot()
        {
            (EvacPhase phase, int seconds, EvacRefusal call, EvacRefusal recall, bool powered) = Read();
            bool known = SubSystems.TryGet(out EvacuationSubSystem evacuation);
            return new CommsConsoleSnapshot
            {
                MachineObjectId = NetworkObject.ObjectId,
                InterfaceId = InterfaceId,
                ModelLabel = _modelLabel,
                LocationLabel = MachineAreaLabel.ComposeForDevice(this, _deviceKind),
                Powered = powered,
                Phase = (byte)phase,
                SecondsLeft = seconds,
                RecallLocked = known && evacuation.RecallLocked,
                DockName = known ? evacuation.DockName : string.Empty,
                CallRefusal = (byte)call,
                RecallRefusal = (byte)recall,
                RefusalSequence = _refusalSequence,
                RefusalText = _refusalText,
            };
        }

        private bool CanOperate(NetworkConnection conn) => MachineInterfaceOperatorResolver.TryResolveOperator(conn, gameObject, out _);

        private bool MayCommand(NetworkConnection actor)
        {
            if (ViewerBypassesLocks(actor))
                return true;

            return MachineInterfaceOperatorResolver.TryResolveInventory(actor, out HumanInventory inventory)
                && SubSystems.TryGet(out IdAccessSubSystem idAccess)
                && idAccess.CheckAccess(inventory, new AccessMask(AccessLevel.Command), GetComponent<IAuthLogDevice>()).Passed;
        }
    }
}
