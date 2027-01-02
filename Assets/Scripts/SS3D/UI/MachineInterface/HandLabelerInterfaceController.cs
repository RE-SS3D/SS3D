using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Bureaucracy;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The hand labeler's window (/tg/ <c>tgui_input_text "Label text"</c>): one line to type, asked when the labeler is turned
    /// on. Only whoever holds the labeler can work it.
    /// </summary>
    [RequireComponent(typeof(HandLabeler))]
    public sealed class HandLabelerInterfaceController : MachineInterfaceBehaviour
    {
        private const int MaxTextsPerSecond = 4;

        private readonly List<NetworkConnection> _viewerScratch = new();
        private readonly RequestLimiter _limiter = new(MaxTextsPerSecond);
        private HandLabeler _labeler;

        public override string InterfaceId => MachineInterfaceIds.HandLabeler;

        /// <summary>A handheld's screen, not a machine's.</summary>
        public override bool GhostsMayView => false;

        public override bool ScreenPowered => true;

        private HandLabeler Labeler => _labeler != null ? _labeler : _labeler = GetComponent<HandLabeler>();

        /// <summary>None of its own: the labeler asks for its window (<see cref="HandLabeler.TextAsked"/>).</summary>
        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => Array.Empty<IInteraction>();

        public override void OnStartServer()
        {
            base.OnStartServer();
            Labeler.TextAsked += ServerHandleOpenRequest;
        }

        public override void OnStopServer()
        {
            Labeler.TextAsked -= ServerHandleOpenRequest;
            _limiter.Clear();
            base.OnStopServer();
        }

        protected override void OnInterfaceTick()
        {
            _viewerScratch.Clear();
            _viewerScratch.AddRange(Viewers);
            foreach (NetworkConnection conn in _viewerScratch)
            {
                if (!TryHold(conn, out _))
                {
                    ServerCloseForViewer(conn);
                }
            }

            base.OnInterfaceTick();
        }

        protected override bool ApplyControl(byte controlId, bool value) => false;

        protected override void SendOpenToViewer(NetworkConnection conn) => TargetOpenInterface(conn, BuildSnapshot());

        protected override void SendRefreshToViewer(NetworkConnection conn) => TargetRefreshInterface(conn, BuildSnapshot());

        private bool TryHold(NetworkConnection conn, out HumanInventory inventory)
        {
            if (!MachineInterfaceOperatorResolver.TryResolveInventory(conn, out inventory) || inventory.Hands == null
                || !TryGetComponent(out Item item))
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

        [AuthorityCheck(AuthorityKind.Revalidated, "the sender has the window open and holds the labeler; HandLabeler.TryReadText checks the text")]
        [ServerRpc(RequireOwnership = false)]
        private void CmdSetText(string text, NetworkConnection conn = null)
        {
            if (conn == null || !_limiter.TryTake(conn.ClientId, Time.unscaledTimeAsDouble) || !IsViewer(conn)
                || !TryHold(conn, out HumanInventory inventory))
            {
                return;
            }

            if (Labeler.ServerSetText(text, inventory))
            {
                ServerCloseForViewer(conn);
            }
        }

        private bool IsViewer(NetworkConnection conn)
        {
            foreach (NetworkConnection viewer in Viewers)
            {
                if (viewer == conn)
                {
                    return true;
                }
            }

            return false;
        }

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, HandLabelerInterfaceSnapshot snapshot)
        {
            snapshot.SendText = SendText;
            DispatchClientOpen(conn, snapshot);
        }

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, HandLabelerInterfaceSnapshot snapshot)
        {
            snapshot.SendText = SendText;
            DispatchClientRefresh(conn, snapshot);
        }

        private void SendText(string text) => CmdSetText(text);

        private HandLabelerInterfaceSnapshot BuildSnapshot() => new()
        {
            InterfaceId = InterfaceId,
            Text = Labeler.Text,
            LabelsLeft = (byte)Mathf.Clamp(Labeler.LabelsLeft, 0, byte.MaxValue),
        };
    }
}
