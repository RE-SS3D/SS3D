using FishNet.Connection;
using FishNet.Object;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Assembly;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The destination tagger's window (/tg/ <c>dest_tagger/ui_interact</c>): the list of destinations, the one it is set
    /// to marked. Opened by using the tagger in hand, and only that hand's owner can work it.
    /// </summary>
    [RequireComponent(typeof(DestinationTagger))]
    public sealed class DestinationTaggerInterfaceController : MachineInterfaceBehaviour
    {
        private readonly List<NetworkConnection> _viewerScratch = new();
        private DestinationTagger _tagger;

        private DestinationTagger Tagger => _tagger != null ? _tagger : _tagger = GetComponent<DestinationTagger>();

        public override string InterfaceId => MachineInterfaceIds.DestinationTagger;

        /// <summary>A handheld's screen, not a machine's.</summary>
        public override bool GhostsMayView => false;

        public override bool ScreenPowered => true;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            // Only in the hand: on the floor the click picks it up.
            return TryGetComponent(out Item item)
                && AssemblyToolCheck.IsItemInActorHands(interactionEvent.Source, item)
                    ? new IInteraction[] { new OpenMachineInterfaceInteraction() }
                    : System.Array.Empty<IInteraction>();
        }

        protected override void OnInterfaceTick()
        {
            _viewerScratch.Clear();
            _viewerScratch.AddRange(Viewers);
            foreach (NetworkConnection conn in _viewerScratch)
            {
                if (!Holds(conn))
                {
                    ServerCloseForViewer(conn);
                }
            }

            base.OnInterfaceTick();
        }

        protected override bool ApplyControl(byte controlId, bool value) => false;

        protected override bool ApplyActionControl(byte controlId, int value)
        {
            if (controlId != MachineInterfaceControlIds.Tagger.Destination || !Holds(LastControlConnection))
            {
                return false;
            }

            Tagger.ServerSetDestination((DisposalDestination)value);
            RefreshAllViewers();
            return true;
        }

        protected override void SendOpenToViewer(NetworkConnection conn)
        {
            TargetOpenInterface(conn, BuildSnapshot());
        }

        protected override void SendRefreshToViewer(NetworkConnection conn)
        {
            TargetRefreshInterface(conn, BuildSnapshot());
        }

        private bool Holds(NetworkConnection conn)
        {
            if (conn == null || !TryGetComponent(out Item item)
                || !MachineInterfaceOperatorResolver.TryResolveInventory(conn, out HumanInventory inventory)
                || inventory.Hands == null)
            {
                return false;
            }

            foreach (Hand hand in inventory.Hands.PlayerHands)
            {
                if (hand != null && hand.ItemInHand == item)
                {
                    return true;
                }
            }

            return false;
        }

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, DestinationTaggerInterfaceSnapshot snapshot)
        {
            DispatchClientOpen(conn, snapshot);
        }

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, DestinationTaggerInterfaceSnapshot snapshot)
        {
            DispatchClientRefresh(conn, snapshot);
        }

        private DestinationTaggerInterfaceSnapshot BuildSnapshot() => new()
        {
            MachineObjectId = NetworkObject != null ? NetworkObject.ObjectId : 0,
            InterfaceId = InterfaceId,
            Destination = (byte)Tagger.Destination,
        };
    }
}
