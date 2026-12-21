#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using FishNet.Object;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>
    /// Who carries which tabletop machine, on every peer (<c>CarriedMachine</c> feeds it from its synced state), and
    /// what that does to the hands: both refuse items and show the reserved badge, and all they can do is put it down.
    /// </summary>
    public static class CarryHands
    {
        private static readonly Dictionary<NetworkObject, ICarriedLoad> MachineByCarrier = new();

        /// <summary>Whether <paramref name="hand"/> holds a drag's rope or a carried machine, so nothing else goes in it.</summary>
        public static bool IsTaken(Hand hand) => DragHands.IsDraggingHand(hand) || TryGet(hand, out _);

        public static bool IsCarrying(NetworkObject body) => TryGet(body, out _);

        public static bool TryGet(NetworkObject body, out ICarriedLoad machine)
        {
            machine = null;
            return body != null && MachineByCarrier.TryGetValue(body, out machine)
                && machine is Object alive && alive != null;
        }

        public static bool TryGet(Hand hand, out ICarriedLoad machine)
        {
            machine = null;
            if (hand == null || MachineByCarrier.Count == 0)
            {
                return false;
            }

            Entity body = hand.GetComponentInParent<Entity>();
            return body != null && TryGet(body.NetworkObject, out machine);
        }

        /// <summary>Server: the body's hands give way, and the machine in them falls (<see cref="ICarriedLoad.ServerLetGo"/>).</summary>
        public static void ServerLetFall(NetworkObject body)
        {
            if (TryGet(body, out ICarriedLoad machine))
            {
                machine.ServerLetGo();
            }
        }

        /// <summary>Hands full of a machine can only put it down.</summary>
        public static bool Allows(Hand hand, IInteraction interaction) => interaction is IPutDownLoadInteraction || !TryGet(hand, out _);

        /// <summary>Owner: the drop key or a click on the hand's badge. Lets go of the drag, or puts the machine down; false when the hand holds neither.</summary>
        public static bool TryLetGo(Hand hand)
        {
            if (TryGet(hand, out ICarriedLoad machine))
            {
                machine.RequestPutDown();
                return true;
            }

            if (!DragHands.IsDraggingHand(hand))
            {
                return false;
            }

            HumanoidLivingController body = hand.GetComponentInParent<HumanoidLivingController>();
            if (body != null)
            {
                body.CmdReleaseDrag();
            }

            return true;
        }

        /// <summary>Whether the body <paramref name="hand"/> belongs to can take hold of a machine: both hands empty, free and working.</summary>
        public static bool CanTakeHold(Hand hand)
        {
            Hands hands = hand != null ? hand.GetComponentInParent<Hands>() : null;
            if (hands == null || hands.PlayerHands.Count < 2)
            {
                return false;
            }

            foreach (Hand each in hands.PlayerHands)
            {
                if (each == null || !each.IsEmpty() || !each.CanActNow() || IsTaken(each))
                {
                    return false;
                }
            }

            return true;
        }

        internal static void Set(NetworkObject carrier, ICarriedLoad machine)
        {
            MachineByCarrier[carrier] = machine;
            TwoHandedWeaponRules.NotifyReservationChanged();
        }

        internal static void Forget(ICarriedLoad machine)
        {
            NetworkObject found = null;
            foreach (KeyValuePair<NetworkObject, ICarriedLoad> pair in MachineByCarrier)
            {
                if (ReferenceEquals(pair.Value, machine))
                {
                    found = pair.Key;
                    break;
                }
            }

            // A despawned carrier is still the key, though Unity calls it null.
            if (found is not null)
            {
                MachineByCarrier.Remove(found);
                TwoHandedWeaponRules.NotifyReservationChanged();
            }
        }
    }
}
