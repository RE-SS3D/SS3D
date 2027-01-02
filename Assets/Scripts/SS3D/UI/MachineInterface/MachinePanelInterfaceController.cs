using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The window of a console that only lists things and has buttons for them: the stacking console and the mass driver's
    /// launch controller. What it lists is the machine's (<see cref="IMachinePanel"/>, a sibling component), so another such
    /// console needs no window of its own. It is kept up to date while someone looks, and shuts for whoever walks off.
    /// </summary>
    public sealed class MachinePanelInterfaceController : MachineInterfaceBehaviour, IToolPanel
    {
        private readonly List<PanelRow> _rows = new();
        private readonly List<NetworkConnection> _viewerScratch = new();
        private IMachinePanel _panel;

        public override string InterfaceId => MachineInterfaceIds.MachinePanel;

        protected override bool IsConsole => !NeedsTool;

        public override bool GhostsMayView => !NeedsTool;

        private IMachinePanel Panel => _panel ??= GetComponent<IMachinePanel>();

        private bool NeedsTool => Panel.PanelTool != null;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            NeedsTool ? Array.Empty<IInteraction>() : base.CreateTargetInteractions(interactionEvent);

        void IToolPanel.ServerOpen(InteractionEvent use) => ServerHandleOpenRequest(use);

        protected override void OnInterfaceTick()
        {
            _viewerScratch.Clear();
            _viewerScratch.AddRange(Viewers);
            foreach (NetworkConnection conn in _viewerScratch)
            {
                if (!IsGhostViewer(conn) && !CanOperate(conn))
                {
                    ServerCloseForViewer(conn);
                }
            }

            // Shows it again too: a countdown runs and sheets come in without anyone pressing anything.
            base.OnInterfaceTick();
        }

        protected override bool ApplyControl(byte controlId, bool value) => false;

        protected override bool ApplyActionControl(byte controlId, int value)
        {
            if (controlId != MachineInterfaceControlIds.Panel.Press
                || (!ViewerBypassesLocks(LastControlConnection) && !CanOperate(LastControlConnection)))
            {
                return false;
            }

            Panel.ServerPanelAction(value);
            RefreshAllViewers();
            return true;
        }

        protected override void SendOpenToViewer(NetworkConnection conn) => TargetOpenInterface(conn, BuildSnapshot());

        protected override void SendRefreshToViewer(NetworkConnection conn) => TargetRefreshInterface(conn, BuildSnapshot());

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, MachinePanelInterfaceSnapshot snapshot) =>
            DispatchClientOpen(conn, snapshot);

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, MachinePanelInterfaceSnapshot snapshot) =>
            DispatchClientRefresh(conn, snapshot);

        /// <summary>In reach still, and with the tool in hand where it takes one.</summary>
        private bool CanOperate(NetworkConnection conn) =>
            MachineInterfaceOperatorResolver.TryResolveOperator(conn, gameObject, out HumanInventory inventory)
            && (!NeedsTool || (inventory.Hands.SelectedHand.ItemInHand is { Asset: not null } held && held.Asset.Id == Panel.PanelTool));

        private MachinePanelInterfaceSnapshot BuildSnapshot()
        {
            _rows.Clear();
            string status = Panel.DescribePanel(_rows);
            return new MachinePanelInterfaceSnapshot
            {
                MachineObjectId = NetworkObject != null ? NetworkObject.ObjectId : 0,
                InterfaceId = InterfaceId,
                Title = Panel.PanelTitle,
                Model = Panel.PanelModel,
                Purpose = Panel.PanelPurpose,
                Status = status,
                Rows = _rows.ToArray(),
            };
        }
    }
}
