#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using FishNet.Object;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Moving an item between a hand and storage with a reach (2026-11-30): the owner plays the reach at the click, the server
    /// moves the item when the hand gets there (<see cref="InteractionController.ServerRunReplaceableAction"/>) and the other
    /// peers see the same reach (<see cref="StorageMovePlanner"/> says which transfers do). A second move asked for while one
    /// is reaching finishes the first at once, so shuffling items stays quick.
    /// </summary>
    public sealed partial class HumanInventory
    {
        /// <summary>Owner: moves asked for and not yet landed.</summary>
        public PendingTransfers Pending { get; } = new();

        /// <summary>The item the hand will hold once waiting moves land.</summary>
        public Item HeldAfterPending(Hand hand) => hand == null ? null : Pending.After(hand.Container, hand.ItemInHand);

        private bool TryPlanStorageMove(AttachedContainer from, AttachedContainer to, out StorageMove move) =>
            StorageMovePlanner.TryPlan(Hands, _containersOnPlayer, IsServerInitialized, from, to, out move);

        /// <summary>Owner: starts the reach for a move; false when the body is busy with another reach that cannot be hurried.</summary>
        private bool BeginOwnerStorageMove(Item item, AttachedContainer from, AttachedContainer to, StorageMove move)
        {
            if (TryGetComponent(out InteractionController interactions)
                && !interactions.BeginOwnerReplaceableAction(move.ContactSeconds, move.Spot == StorageSpot.World ? move.Point : null))
            {
                return false;
            }

            Pending.Add(item, from, to, move.ContactSeconds);
            StorageMoveView.Show(this, item, move.Spot, move.Hand.Side == HandSide.Right, move.Storing, move.Point,
                presents: !move.InPlainView);
            return true;
        }

        /// <summary>
        /// Server: runs <paramref name="run"/> when the hand gets there, if <paramref name="stillValid"/> then holds, and shows
        /// the reach on the other peers.
        /// </summary>
        [Server]
        private void ServerRunStorageMove(Item item, StorageMove move, System.Func<bool> stillValid, System.Action run)
        {
            if (!TryGetComponent(out InteractionController interactions))
            {
                run();
                return;
            }

            if (!interactions.ServerRunReplaceableAction(move.ContactSeconds, stillValid, run, () => RpcCancelStorageMove(item)))
            {
                RpcCancelStorageMove(item);
                return;
            }

            bool right = move.Hand.Side == HandSide.Right;
            if (!IsClientInitialized)
            {
                StorageMoveView.Show(this, item, move.Spot, right, move.Storing, move.Point, presents: false);
            }

            RpcShowStorageMove(item, move.Spot, right, move.Storing, move.Point, !move.InPlainView);
        }

        /// <summary>A move was refused or cancelled: every peer drops what it was showing of it.</summary>
        [ObserversRpc]
        private void RpcCancelStorageMove(Item item)
        {
            if (item == null)
            {
                return;
            }

            Pending.Cancel(item);
            StorageMoveView.Cancel(this, item);
        }

        [ObserversRpc(ExcludeOwner = true)]
        private void RpcShowStorageMove(Item item, StorageSpot spot, bool rightHand, bool storing, Vector3 point, bool shrinks) =>
            StorageMoveView.Show(this, item, spot, rightHand, storing, point, shrinks);
    }
}
