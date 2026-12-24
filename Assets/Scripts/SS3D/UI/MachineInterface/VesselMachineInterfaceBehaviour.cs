using System.Collections.Generic;
using FishNet.Connection;
using SS3D.Systems.Chemistry;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The panel of a machine a vessel sits in (chemistry §10): open to anyone, as /tg/'s, but worked only by a hand in reach, and
    /// closed when its viewer can no longer reach or use one. Take out hands the vessel over.
    /// </summary>
    [RequireComponent(typeof(VesselMachine))]
    public abstract class VesselMachineInterfaceBehaviour : MachineInterfaceBehaviour
    {
        private readonly List<NetworkConnection> _viewerScratch = new();
        private VesselMachine _machine;

        protected VesselMachine Machine => _machine != null ? _machine : _machine = GetComponent<VesselMachine>();

        protected override void OnInterfaceTick()
        {
            _viewerScratch.Clear();
            _viewerScratch.AddRange(Viewers);
            foreach (NetworkConnection conn in _viewerScratch)
            {
                // A ghost watching from up to 15 m has no hands to operate it with; its range is GhostMachineViewer's.
                // An admin ghost's presses fail the same check, so Admin Interact can't work it: that needs a hand.
                if (!IsGhostViewer(conn) && !TryGetOperator(conn, out _))
                {
                    ServerCloseForViewer(conn);
                }
            }

            base.OnInterfaceTick();
        }

        protected override bool ApplyControl(byte controlId, bool value) => false;

        protected override bool ApplyActionControl(byte controlId, int value)
        {
            if (!TryGetOperator(LastControlConnection, out HumanInventory inventory) || !ServerPress(controlId, value, inventory))
            {
                return false;
            }

            RefreshAllViewers();
            return true;
        }

        /// <summary>Server: a control pressed by someone who can work it. Returns whether it did anything.</summary>
        protected abstract bool ServerPress(byte controlId, int value, HumanInventory presser);

        /// <summary>Server: the vessel out into a free hand of <paramref name="presser"/>.</summary>
        protected bool ServerTakeOut(HumanInventory presser) => Machine.ServerTakeOut(FreeHand(presser));

        /// <summary>The viewer's selected hand when it is empty, else another empty hand they can use.</summary>
        private static Hand FreeHand(HumanInventory inventory)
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

        /// <summary>The viewer, if they can still work the machine: hand in reach and usable, and not inside anything.</summary>
        private bool TryGetOperator(NetworkConnection conn, out HumanInventory inventory)
        {
            if (conn == null || !MachineInterfaceOperatorResolver.TryResolveInventory(conn, out inventory)
                || inventory.Hands == null || inventory.Hands.SelectedHand == null)
            {
                inventory = null;
                return false;
            }

            Hand hand = inventory.Hands.SelectedHand;
            return hand.CanUseHand && hand.CanInteract(gameObject) && !StowRegistry.IsStowed(inventory.gameObject);
        }
    }
}
