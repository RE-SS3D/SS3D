using System.Collections.Generic;
using FishNet.Connection;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The panel of a machine that is open to anyone, as /tg/'s, but worked only by a hand in reach, and closed when its viewer
    /// can no longer reach or use one.
    /// </summary>
    public abstract class HandWorkedInterfaceBehaviour : MachineInterfaceBehaviour
    {
        private readonly List<NetworkConnection> _viewerScratch = new();

        protected override void OnInterfaceTick()
        {
            _viewerScratch.Clear();
            _viewerScratch.AddRange(Viewers);
            foreach (NetworkConnection conn in _viewerScratch)
            {
                // A ghost watching from up to 15 m has no hands to operate it with; its range is GhostMachineViewer's.
                // An admin ghost's presses fail the same check, so Admin Interact can't work it: that needs a hand.
                if (!IsGhostViewer(conn) && !MachineInterfaceOperatorResolver.TryResolveOperator(conn, gameObject, out _))
                {
                    ServerCloseForViewer(conn);
                }
            }

            base.OnInterfaceTick();
        }

        protected override bool ApplyControl(byte controlId, bool value) => false;

        protected override bool ApplyActionControl(byte controlId, int value)
        {
            if (!MachineInterfaceOperatorResolver.TryResolveOperator(LastControlConnection, gameObject, out HumanInventory inventory)
                || !ServerPress(controlId, value, inventory))
            {
                return false;
            }

            RefreshAllViewers();
            return true;
        }

        /// <summary>Server: a control pressed by someone who can work it. Returns whether it did anything.</summary>
        protected abstract bool ServerPress(byte controlId, int value, HumanInventory presser);

        /// <summary>The viewer's selected hand when it is empty, else another empty hand they can use.</summary>
        protected static Hand FreeHand(HumanInventory inventory)
        {
            Hand selected = inventory.Hands.SelectedHand;
            if (selected != null && selected.IsEmpty() && selected.CanUseHand)
            {
                return selected;
            }

            foreach (Hand hand in inventory.Hands.PlayerHands)
            {
                if (hand != null && hand.IsEmpty() && hand.CanUseHand)
                {
                    return hand;
                }
            }

            return null;
        }
    }
}
