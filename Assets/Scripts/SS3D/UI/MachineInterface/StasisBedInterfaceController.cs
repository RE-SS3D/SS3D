using FishNet.Connection;
using FishNet.Object;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture.Medical;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The stasis bed's readout (design health.md §6): the health scanner's vitals screen for whoever lies on the bed, live
    /// while they do. It only reads, and closes once the bed is empty. The screen faces out from the hood, over and behind
    /// whoever lies there, so the patient is never offered it.
    /// </summary>
    [RequireComponent(typeof(StasisBed))]
    public sealed class StasisBedInterfaceController : MachineInterfaceBehaviour
    {
        private const string DeviceTitle = "Stasis Bed";

        /// <summary>Above the cover's click (20), so clicking an occupied bed reads it.</summary>
        private const int OpenPriority = 30;

        /// <summary>Seconds between live updates: health ticks at 1 Hz, and hits land between ticks.</summary>
        private const float LiveInterval = 0.5f;

        private StasisBed _bed;
        private IInteraction[] _interactions;
        private HealthScanSnapshot _reading;
        private float _nextLiveUpdate;
        private readonly List<NetworkConnection> _closing = new();

        public override string InterfaceId => MachineInterfaceIds.StasisBed;

        private StasisBed Bed => _bed != null ? _bed : _bed = GetComponent<StasisBed>();

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            Bed.Occupant != null && InteractionActor.Of(interactionEvent) != Bed.Occupant
                ? _interactions ??= new IInteraction[] { new OpenMachineInterfaceInteraction(OpenPriority) }
                : System.Array.Empty<IInteraction>();

        protected override bool ApplyControl(byte controlId, bool value) => false;

        /// <summary>
        /// Re-reads the patient and pushes it, every <see cref="LiveInterval"/>; the screen closes for whoever walked away, and
        /// for everyone once the bed is empty.
        /// </summary>
        protected override void OnInterfaceTick()
        {
            if (Time.time < _nextLiveUpdate || Viewers.Count == 0)
            {
                return;
            }

            _nextLiveUpdate = Time.time + LiveInterval;
            bool occupied = Read();
            _closing.Clear();
            foreach (NetworkConnection viewer in Viewers)
            {
                if (!occupied || (!IsGhostViewer(viewer) && !InReach(viewer)))
                {
                    _closing.Add(viewer);
                }
            }

            foreach (NetworkConnection viewer in _closing)
            {
                ServerCloseForViewer(viewer);
            }

            base.OnInterfaceTick();
        }

        private bool InReach(NetworkConnection viewer) =>
            MachineInterfaceOperatorResolver.TryResolveInventory(viewer, out HumanInventory inventory)
            && inventory.Hands != null && inventory.Hands.SelectedHand != null
            && inventory.Hands.SelectedHand.CanInteract(gameObject);

        protected override void SendOpenToViewer(NetworkConnection conn)
        {
            if (Read())
            {
                TargetOpenInterface(conn, _reading);
            }
        }

        protected override void SendRefreshToViewer(NetworkConnection conn) => TargetRefreshInterface(conn, _reading);

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, HealthScanSnapshot snapshot) => DispatchClientOpen(conn, snapshot);

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, HealthScanSnapshot snapshot) =>
            DispatchClientRefresh(conn, snapshot);

        /// <summary>Server: reads the patient; false with nobody to read.</summary>
        private bool Read()
        {
            if (Bed.Occupant == null || !Bed.Occupant.TryGetComponent(out HumanHealthController patient))
            {
                return false;
            }

            _reading = HealthScanSnapshotBuilder.Read(patient);
            _reading.MachineObjectId = NetworkObject != null ? NetworkObject.ObjectId : 0;
            _reading.InterfaceId = InterfaceId;
            _reading.DeviceTitle = DeviceTitle;
            _reading.Live = true;
            return true;
        }
    }
}
