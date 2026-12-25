using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Cleaning;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The handheld gas analyzer (atmospherics.md §4, /tg/ <c>/obj/item/analyzer</c>): used on a canister, a tank, a pipe or
    /// the floor, it reads that one gas on the server and shows it to the holder alone. While the screen is open the reading
    /// follows the gas live, as the health scanner's does, until it is more than <see cref="LiveRange"/> away; then the last
    /// reading stays until the next scan.
    /// </summary>
    public sealed class GasAnalyzerInterfaceController : MachineInterfaceBehaviour, IInteractionSourceExtension
    {
        /// <summary>How far what it reads may be from the analyzer and still update the screen (metres).</summary>
        public const float LiveRange = 3f;

        /// <summary>Seconds between live updates.</summary>
        private const float LiveInterval = 0.5f;

        private readonly Dictionary<NetworkConnection, GasAnalyzerSubject> _subjects = new();
        private readonly Dictionary<NetworkConnection, GasAnalyzerInterfaceSnapshot> _readings = new();
        private readonly List<NetworkConnection> _scratch = new();
        private float _nextLiveUpdate;

        public override string InterfaceId => MachineInterfaceIds.GasAnalyzer;

        /// <summary>A handheld's readout, not a machine's screen.</summary>
        public override bool GhostsMayView => false;

        /// <summary>It opens by being used on something, never by clicking the analyzer itself.</summary>
        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => Array.Empty<IInteraction>();

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            foreach (IInteractionTarget target in targets)
            {
                if (GasAnalyzerSubject.Of(target) != null)
                {
                    interactions.Add(new InteractionEntry(target, new GasScanInteraction(this, false)));
                    return;
                }
            }

            FloorClick.Add(new GasScanInteraction(this, true), targets, interactions, context);
        }

        /// <summary>Server: reads <paramref name="subject"/> and shows it to whoever used the analyzer.</summary>
        public void ServerScan(InteractionEvent interactionEvent, GasAnalyzerSubject subject)
        {
            if (this.RefuseOnClient()) return;
            if (subject == null || !TryResolveViewerConnection(interactionEvent.Source, out NetworkConnection conn))
            {
                return;
            }

            _subjects[conn] = subject;
            _readings[conn] = BuildSnapshot(subject);
            ServerHandleOpenRequest(interactionEvent);
        }

        public override void OnStopServer()
        {
            _subjects.Clear();
            _readings.Clear();
            base.OnStopServer();
        }

        protected override bool ApplyControl(byte controlId, bool value) => false;

        /// <summary>Reads each viewer's gas again and pushes it, every <see cref="LiveInterval"/>.</summary>
        protected override void OnInterfaceTick()
        {
            if (Time.time < _nextLiveUpdate)
            {
                return;
            }

            _nextLiveUpdate = Time.time + LiveInterval;
            _scratch.Clear();
            _scratch.AddRange(_subjects.Keys);
            foreach (NetworkConnection conn in _scratch)
            {
                GasAnalyzerSubject subject = _subjects[conn];
                if (subject.Exists && Vector3.Distance(subject.Position, transform.position) <= LiveRange)
                {
                    _readings[conn] = BuildSnapshot(subject);
                }
                else if (_readings.TryGetValue(conn, out GasAnalyzerInterfaceSnapshot last) && last.Live)
                {
                    last.Live = false;
                    _readings[conn] = last;
                }
            }

            base.OnInterfaceTick();
        }

        protected override void OnViewerRemoved(NetworkConnection conn)
        {
            _subjects.Remove(conn);
            _readings.Remove(conn);
        }

        protected override void SendOpenToViewer(NetworkConnection conn)
        {
            if (_readings.TryGetValue(conn, out GasAnalyzerInterfaceSnapshot snapshot))
            {
                TargetOpenInterface(conn, snapshot);
            }
        }

        protected override void SendRefreshToViewer(NetworkConnection conn)
        {
            if (_readings.TryGetValue(conn, out GasAnalyzerInterfaceSnapshot snapshot))
            {
                TargetRefreshInterface(conn, snapshot);
            }
        }

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, GasAnalyzerInterfaceSnapshot snapshot) =>
            DispatchClientOpen(conn, snapshot);

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, GasAnalyzerInterfaceSnapshot snapshot) =>
            DispatchClientRefresh(conn, snapshot);

        private GasAnalyzerInterfaceSnapshot BuildSnapshot(GasAnalyzerSubject subject)
        {
            var snapshot = new GasAnalyzerInterfaceSnapshot
            {
                MachineObjectId = NetworkObject != null ? NetworkObject.ObjectId : 0,
                InterfaceId = InterfaceId,
                Live = true,
            };
            subject.Read(ref snapshot);
            return snapshot;
        }
    }
}
