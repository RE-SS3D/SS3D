using FishNet.Object;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Catching a thrown item (combat.md §3; /tg/ <c>carbon_defense.dm</c> <c>try_catch_item</c>): throw mode on and the active
    /// hand empty, an item about to hit you goes into that hand instead, from anywhere but behind. It lands on nobody, so it
    /// jolts nobody and glass stays whole. Catching ends throw mode (<see cref="Hand.ServerCatch"/>).
    /// </summary>
    public static class ThrownCatch
    {
        /// <summary>An item from further round than this is behind your back, degrees off the way the body faces.</summary>
        public const float WidestAngle = 110f;

        /// <summary>
        /// Server: <paramref name="item"/>, flying along <paramref name="way"/>, is about to hit <paramref name="person"/>. True
        /// when they caught it.
        /// </summary>
        internal static bool ServerTry(Item item, HumanHealthController person, Vector3 way)
        {
            if (!person.TryGetComponent(out CombatInteractionNetwork combat) || !person.TryGetComponent(out Hands hands))
            {
                return false;
            }

            combat.TryGetThrowReady(out ThrowReadyState ready, out _, out _);
            Hand hand = hands.SelectedHand;
            if (!ready.Catching || !CanCatchWith(hand) || !ComesFromAhead(person.transform.forward, way))
            {
                return false;
            }

            NetworkObject caught = item.NetworkObject;
            if (!hand.ServerCatch(item))
            {
                return false;
            }

            InteractionNarration.Raise(new InteractionNarration(ActionMessageKeys.CaughtItem, (byte)ActionVisibility.Public, person.NetworkObject, null, caught));
            return true;
        }

        /// <summary>Whether an item flying along <paramref name="way"/> comes at a body facing <paramref name="forward"/> from where it can see it.</summary>
        public static bool ComesFromAhead(Vector3 forward, Vector3 way)
        {
            Vector3 from = -way;
            from.y = 0f;
            forward.y = 0f;
            // Straight down on them: no side to miss it from.
            return from.sqrMagnitude < 1e-4f || Vector3.Angle(forward, from) <= WidestAngle;
        }

        private static bool CanCatchWith(Hand hand) => hand != null && hand.IsEmpty() && hand.CanActNow() && !CarryHands.IsTaken(hand);
    }
}
