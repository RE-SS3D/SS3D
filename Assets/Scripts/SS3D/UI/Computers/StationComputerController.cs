using FishNet.Connection;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.UI.MachineInterface;

namespace SS3D.UI.Computers
{
    /// <summary>
    /// A computer that is part of the station (pda.md §2; /tg/ <c>/obj/machinery/modular_computer</c>): opened by whoever is
    /// next to it, on the room's power, with a console's sounds. The first one there works it and the rest watch, until it is
    /// the next one's turn; in /tg/ all of them would work the one screen.
    /// </summary>
    public sealed class StationComputerController : ComputerInterfaceBehaviour
    {
        /// <summary>Server: who has it open.</summary>
        private readonly TurnQueue<NetworkConnection> _turns = new();

        protected override bool IsConsole => Device.IsOn;

        public override void OnStopServer()
        {
            _turns.Clear();
            base.OnStopServer();
        }

        protected override bool ServerAllowOpen(InteractionEvent interactionEvent)
        {
            if (this.RefuseOnClient()) return false;
            ServerWake();
            return true;
        }

        protected override bool MayUse(HumanInventory inventory, Hand hand) =>
            MachineInterfaceOperatorResolver.CanReach(inventory, hand, gameObject);

        protected override void SendOpenToViewer(NetworkConnection conn)
        {
            base.SendOpenToViewer(conn);
            ServerSetViewOnly(conn, !_turns.Join(conn));
        }

        protected override void OnViewerRemoved(NetworkConnection conn)
        {
            base.OnViewerRemoved(conn);
            if (_turns.Leave(conn, out NetworkConnection next))
            {
                ServerSetViewOnly(next, false);
            }
        }

        protected override void OnRequest()
        {
            if (Device.IsOn)
            {
                ConsoleAudio.ServerPlayKeyPress(transform.position);
            }
        }

        /// <summary>The room's power is back while someone is still looking at it.</summary>
        protected override void OnInterfaceTick()
        {
            if (this.RefuseOnClient()) return;
            if (!Device.IsOn)
            {
                Device.ServerTurnOn();
            }

            base.OnInterfaceTick();
        }
    }
}
