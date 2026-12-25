using FishNet.Connection;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;

namespace SS3D.UI.Computers
{
    /// <summary>
    /// A handheld device's screen (pda.md §2): used in the hand, or from the button on the ID slot. It stays open only for
    /// whoever has the device in a hand or the ID slot.
    /// </summary>
    public sealed class PdaInterfaceController : ComputerInterfaceBehaviour, IItemScreen
    {
        private Item _item;

        private Item Item => _item != null ? _item : _item = GetComponent<Item>();

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new UseComputerInteraction(this) };

        /// <summary>Client: opens the screen, or closes it when it is open.</summary>
        public void ClientToggleScreen()
        {
            if (IsScreenOpen)
            {
                RequestClose();
            }
            else
            {
                CmdOpen();
            }
        }

        internal bool IsHeldBy(InteractionEvent interactionEvent) =>
            interactionEvent?.Source?.GetRootSource() is Hand hand && hand.ItemInHand == Item;

        internal void ServerOpenFor(NetworkConnection conn)
        {
            if (this.RefuseOnClient()) return;
            if (conn == null || !IsOn(conn, out _))
            {
                return;
            }

            ServerWake();
            OpenInterfaceForViewer(conn);
        }

        protected override bool MayUse(HumanInventory inventory, Hand hand) =>
            HeldBy.BodyOf(hand, Item)
            || (inventory.TryGetTypeContainer(ContainerType.Identification, 0, out AttachedContainer slot) && Item.Container == slot);

        [AuthorityCheck(AuthorityKind.Revalidated, "the sender's own body has the device in a hand or its ID slot, and can act")]
        [ServerRpc(RequireOwnership = false)]
        private void CmdOpen(NetworkConnection sender = null)
        {
            if (Accepts(sender))
            {
                ServerOpenFor(sender);
            }
        }
    }
}
