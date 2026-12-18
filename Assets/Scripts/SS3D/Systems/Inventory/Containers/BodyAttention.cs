using FishNet.Object;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Whether a body may look or point now, and what it points at. The owner's buttons ask before they send
    /// (<see cref="HeadLookAim"/>, <see cref="PointAim"/>) and the server asks the same before it relays (<see cref="Hands"/>), so
    /// the two agree.
    /// </summary>
    internal static class BodyAttention
    {
        /// <summary>
        /// Help intent, on its feet and the right button not the gun's aim hold: the owner's button asks before it looks and the
        /// server before it takes a look. Only the owner's own body knows of an aim hold (a host's too); a remote owner sends
        /// no look during one.
        /// </summary>
        internal static bool MayLook(Hands hands)
        {
            bool aimHold = hands.AimHoldsRightButton != null && hands.AimHoldsRightButton();
            return HeadLookRules.CanLook(IsInHelp(hands), IsOnFeet(hands), aimHold);
        }

        /// <summary>
        /// Whether this body may point with <paramref name="hand"/> now, so the others are told at what: a hand selected, and
        /// on its feet, in Help and Harm alike. Whether the arm also rises is <see cref="MayRaiseArm"/>.
        /// </summary>
        internal static bool MayPointWith(Hands hands, Hand hand) => PointRules.CanPoint(hand != null, IsOnFeet(hands));

        /// <summary>
        /// Whether <paramref name="hand"/>'s arm rises for a point, by what the owner and the server both know: the hand can
        /// act (<see cref="Hand.CanActNow"/>: a working arm, not getting up or staggered), it is not dragging or carrying a machine, and no gun has
        /// it: one aimed in Harm, which already points where the cursor is, or one held with both hands. The owner also needs
        /// the arm free of a reach, a swing, a throw, a drop's aim or a drag's hold, which only clients pose, and passes that
        /// as <paramref name="armFree"/>.
        /// </summary>
        internal static bool MayRaiseArm(Hands hands, Hand hand, bool armFree)
        {
            if (hand == null)
            {
                return false;
            }

            Item held = hand.ItemInHand;
            bool gunHasArm = (held != null && TwoHandedWeaponRules.TryGetGrippedWeapon(hands, out _, out _))
                || (hands.TryGetComponent(out HumanoidBodyStateMachine body) && body.CombatMode == HumanoidCombatMode.Ranged);
            return PointRules.CanRaiseArm(hand.CanActNow(), armFree && !CarryHands.IsTaken(hand), gunHasArm);
        }

        /// <summary>The body's eye on this peer: <see cref="Entity.ViewPoint"/>, else a fixed height above the root.</summary>
        internal static Vector3 PointEye(Hands hands)
        {
            Entity entity = hands.GetComponentInParent<Entity>();
            if (entity != null && entity.ViewPoint != null)
            {
                return entity.ViewPoint.transform.position;
            }

            Transform root = entity != null ? entity.transform : hands.transform;
            return root.position + (Vector3.up * CombatAimRay.FallbackEyeHeight);
        }

        /// <summary>
        /// Whether <paramref name="target"/> is at <paramref name="point"/>, and the point is within naming range of the eye
        /// (with the same slack, for a body that moved on since the owner clicked). A collider of it must be there; an item
        /// something holds has its colliders off, so its place stands for them, and only one in plain view counts (in a hand,
        /// not in a bag). The pointing body itself always is: the click lands on it and the point on what lies behind, and
        /// naming it tells nobody anything they don't see.
        /// </summary>
        internal static bool IsPointedAt(Hands hands, NetworkObject target, Vector3 point)
        {
            if (target == hands.NetworkObject)
            {
                return true;
            }

            if (target == null || !PointRules.IsInNameRange(PointEye(hands), point, PointRules.NameSlackMetres))
            {
                return false;
            }

            float sqrSlack = PointRules.NameSlackMetres * PointRules.NameSlackMetres;
            if (target.TryGetComponent(out Item item) && OpenStorage.IsStored(item))
            {
                return OpenStorage.IsStoredInPlainView(item) && (item.transform.position - point).sqrMagnitude <= sqrSlack;
            }

            foreach (Collider collider in target.GetComponentsInChildren<Collider>())
            {
                if (collider.enabled && !collider.isTrigger && collider.bounds.SqrDistance(point) <= sqrSlack)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsInHelp(Hands hands)
        {
            IIntentProvider intent = hands.GetComponentInParent<IIntentProvider>();
            if (intent == null)
            {
                intent = hands.GetComponent<IIntentProvider>();
            }

            return intent == null || intent.CurrentIntent == IntentType.Help;
        }

        private static bool IsOnFeet(Hands hands) => !hands.TryGetComponent(out Ragdoll ragdoll) || (!ragdoll.IsKnockedDown && !ragdoll.IsDowned);
    }
}
