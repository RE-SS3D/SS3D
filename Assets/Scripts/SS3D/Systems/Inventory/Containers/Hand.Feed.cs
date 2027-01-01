using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>Holding food or a drink to someone's mouth for as long as they are given it (hunger.md §3).</summary>
    public partial class Hand : IFeedingSource
    {
        private readonly SyncVar<NetworkObject> _feedingTo = new();

        /// <summary>Whose mouth this hand holds something to, on every peer; null for nobody's.</summary>
        public NetworkObject FeedingTo => _feedingTo.Value;

        /// <inheritdoc/>
        public void ServerFeed(NetworkObject body)
        {
            if (this.RefuseOnClient()) return;
            Container.OnContentsChanged -= HandleFoodChanged;
            if (body != null)
            {
                Container.OnContentsChanged += HandleFoodChanged;
            }

            _feedingTo.Value = body;
        }

        /// <summary>
        /// What was held to them left the hand. The interaction is the food's own, so food that is deleted (eaten meanwhile) can't end
        /// it, and the body would stay bent over them.
        /// </summary>
        private void HandleFoodChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type) => ServerFeed(null);
    }
}
