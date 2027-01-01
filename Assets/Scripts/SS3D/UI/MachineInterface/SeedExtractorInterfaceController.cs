using System.Linq;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Systems.Botany;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>The seed extractor's panel (botany.md §7): its piles of seeds; a press takes a packet into a free hand, or to the floor.</summary>
    [RequireComponent(typeof(SeedExtractor))]
    public sealed class SeedExtractorInterfaceController : HandWorkedInterfaceBehaviour
    {
        private const string DeviceKind = "Seed extractor";

        private SeedExtractor _extractor;

        public override string InterfaceId => MachineInterfaceIds.SeedExtractor;

        private SeedExtractor Extractor => _extractor != null ? _extractor : _extractor = GetComponent<SeedExtractor>();

        protected override bool ServerPress(byte controlId, int value, HumanInventory presser)
        {
            if (controlId != MachineInterfaceControlIds.SeedExtractor.Take)
            {
                return false;
            }

            Item packet = Extractor.ServerTake(value, presser.transform.position + (Vector3.up * 0.2f));
            if (packet == null)
            {
                return false;
            }

            SingleSlotOps.TakeInto(packet, FreeHand(presser));
            return true;
        }

        protected override void SendOpenToViewer(NetworkConnection conn) => TargetOpenInterface(conn, BuildSnapshot());

        protected override void SendRefreshToViewer(NetworkConnection conn) => TargetRefreshInterface(conn, BuildSnapshot());

        private SeedExtractorInterfaceSnapshot BuildSnapshot() => new()
        {
            MachineObjectId = NetworkObject != null ? NetworkObject.ObjectId : 0,
            InterfaceId = InterfaceId,
            Subtitle = MachineAreaLabel.ComposeForDevice(this, DeviceKind),
            Piles = Extractor.Store.Piles.ToArray(),
            Stored = Extractor.Store.Count,
        };

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, SeedExtractorInterfaceSnapshot snapshot) => DispatchClientOpen(conn, snapshot);

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, SeedExtractorInterfaceSnapshot snapshot) => DispatchClientRefresh(conn, snapshot);
    }
}
