using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The handheld plant analyzer (botany.md §7, /tg/ <c>/obj/item/plant_analyzer</c>): used on a tray, seeds, produce or a graft,
    /// it reads that one thing on the server and shows it to the holder alone. The reading follows the tray live, as the gas
    /// analyzer's does, until it is more than <see cref="LiveRange"/> away; then the last reading stays until the next scan.
    /// </summary>
    public sealed class PlantAnalyzerInterfaceController : MachineInterfaceBehaviour, IInteractionSourceExtension
    {
        /// <summary>How far what it reads may be from the analyzer and still update the screen (metres).</summary>
        public const float LiveRange = 3f;

        /// <summary>Seconds between live updates.</summary>
        private const float LiveInterval = 0.5f;

        private readonly Dictionary<NetworkConnection, PlantAnalyzerSubject> _subjects = new();
        private readonly Dictionary<NetworkConnection, PlantAnalyzerInterfaceSnapshot> _readings = new();
        private readonly List<NetworkConnection> _scratch = new();
        private float _nextLiveUpdate;

        public override string InterfaceId => MachineInterfaceIds.PlantAnalyzer;

        /// <summary>A handheld's readout, not a machine's screen.</summary>
        public override bool GhostsMayView => false;

        /// <summary>It opens by being used on something, never by clicking the analyzer itself.</summary>
        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => Array.Empty<IInteraction>();

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            foreach (IInteractionTarget target in targets)
            {
                if (PlantAnalyzerSubject.Of(target) != null)
                {
                    interactions.Add(new InteractionEntry(target, new PlantScanInteraction(this)));
                    return;
                }
            }
        }

        /// <summary>Server: reads <paramref name="subject"/> and shows it to whoever used the analyzer.</summary>
        public void ServerScan(InteractionEvent interactionEvent, PlantAnalyzerSubject subject)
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

        /// <summary>Reads each viewer's plant again and pushes it, every <see cref="LiveInterval"/>.</summary>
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
                PlantAnalyzerSubject subject = _subjects[conn];
                if (subject.Exists && Vector3.Distance(subject.Position, transform.position) <= LiveRange)
                {
                    _readings[conn] = BuildSnapshot(subject);
                }
                else if (_readings.TryGetValue(conn, out PlantAnalyzerInterfaceSnapshot last) && last.Live)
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
            if (_readings.TryGetValue(conn, out PlantAnalyzerInterfaceSnapshot snapshot))
            {
                TargetOpenInterface(conn, snapshot);
            }
        }

        protected override void SendRefreshToViewer(NetworkConnection conn)
        {
            if (_readings.TryGetValue(conn, out PlantAnalyzerInterfaceSnapshot snapshot))
            {
                TargetRefreshInterface(conn, snapshot);
            }
        }

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, PlantAnalyzerInterfaceSnapshot snapshot) =>
            DispatchClientOpen(conn, snapshot);

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, PlantAnalyzerInterfaceSnapshot snapshot) =>
            DispatchClientRefresh(conn, snapshot);

        private PlantAnalyzerInterfaceSnapshot BuildSnapshot(PlantAnalyzerSubject subject)
        {
            var snapshot = new PlantAnalyzerInterfaceSnapshot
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
