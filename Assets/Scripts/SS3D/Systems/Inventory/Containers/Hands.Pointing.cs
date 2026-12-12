using System;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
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
    /// Pointing (<see cref="PointAim"/> on the owner, <see cref="HumanoidPointGesture"/> on every client): the owner tells the
    /// server which hand points where, and the server tells the others in a line and shows them the arm. A point is a few
    /// seconds long and every client ends it by itself, so nothing is stored for a client that joins late, and nothing
    /// needs to be replicated as state. A body that may point but whose arm can't (hurt, busy, aiming a gun, or holding
    /// something that takes both hands) still gets its line, with the arm left down (<see cref="PointRules.CanRaiseArm"/>).
    /// </summary>
    public partial class Hands
    {
        /// <summary>
        /// Server: a body pointed, at the target when the point landed on it, else at a bare spot (null). The action message
        /// system tells the others what it was ("X is pointing at Y"); an event, so Inventory doesn't depend on it.
        /// </summary>
        public static event Action<NetworkObject, NetworkObject> ServerPointed;

        /// <summary>The owner's middle click.</summary>
        private PointAim _pointAim;

        /// <summary>Server: the earliest time this body's next point is relayed.</summary>
        private float _nextPointAllowed;

        /// <summary>Server: a point was relayed and not yet called off, so the owner's next stop is relayed (one per point).</summary>
        private bool _pointRelayed;

        /// <summary>
        /// Owner: seconds since the last point click, infinity when there has been none. The game cursor shows the pointing
        /// hand for <see cref="PointRules.ConfirmSeconds"/> of it, as a confirmation.
        /// </summary>
        public float SecondsSincePointClick => _pointAim != null ? _pointAim.SecondsSinceClick : float.PositiveInfinity;

        /// <summary>
        /// The owner points with that side's hand at <paramref name="point"/>: the others are told in a chat bubble what the
        /// owner pointed at, <paramref name="target"/> (null when it was a bare spot), and shown the arm when
        /// <paramref name="raiseArm"/> and the server agree it can rise. The name is only used when the target is within
        /// <see cref="PointRules.NameSlackMetres"/> of the point and the point within <see cref="PointRules.MaxNameMetres"/> of
        /// the eye, or is the owner's own body.
        /// </summary>
        [AuthorityCheck(AuthorityKind.ServerDerived, "the caller's own selected hand, under the owner's gate (MayPointWith) and rate limited; the arm rises only if the server's MayRaiseArm agrees; the named target must be in plain view at the point, within range of the eye, or the caller's own body")]
        [ServerRpc]
        public void CmdPoint(HandSide side, Vector3 point, NetworkObject target, bool raiseArm)
        {
            bool sideMatches = SelectedHand != null && SelectedHand.Side == side;
            if (!PointRules.ServerAccepts(Time.time, _nextPointAllowed, RpcInput.IsInStation(point), sideMatches,
                    sideMatches && MayPointWith(SelectedHand)))
            {
                return;
            }

            _nextPointAllowed = Time.time + PointRules.MinRepeatSeconds;
            // The owner's word can only keep the arm down: it alone knows a reach, a drop's aim or a drag's hold has it.
            if (raiseArm && MayRaiseArm(SelectedHand, true))
            {
                _pointRelayed = true;
                RpcPointed(side, point);
            }
            else if (_pointRelayed)
            {
                // An arm still up from the last point comes down: this one is told, not shown.
                _pointRelayed = false;
                RpcPointStopped();
            }

            NarratePoint(point, target);
        }

        /// <summary>
        /// Whether this body may point with <paramref name="hand"/> now, so the others are told at what: a hand selected, and
        /// on its feet, in Help and Harm alike. Whether the arm also rises is <see cref="MayRaiseArm"/>.
        /// </summary>
        internal bool MayPointWith(Hand hand)
        {
            bool down = TryGetComponent(out Ragdoll ragdoll) && (ragdoll.IsKnockedDown || ragdoll.IsDowned);
            return PointRules.CanPoint(hand != null, !down);
        }

        /// <summary>
        /// Whether <paramref name="hand"/>'s arm rises for a point, by what the owner and the server both know: the hand can
        /// act (<see cref="Hand.CanActNow"/>: a working arm, not getting up or staggered), it is not dragging, and no gun has
        /// it: one aimed in Harm, which already points where the cursor is, or one held with both hands. The owner also needs
        /// the arm free of a reach, a swing, a throw, a drop's aim or a drag's hold, which only clients pose, and passes that
        /// as <paramref name="armFree"/>.
        /// </summary>
        internal bool MayRaiseArm(Hand hand, bool armFree)
        {
            if (hand == null)
            {
                return false;
            }

            Item held = hand.ItemInHand;
            bool gunHasArm = (held != null && TwoHandedWeaponRules.TryGetGrippedWeapon(this, out _, out _))
                || (TryGetComponent(out HumanoidBodyStateMachine body) && body.CombatMode == HumanoidCombatMode.Ranged);
            return PointRules.CanRaiseArm(hand.CanActNow(), armFree && !DragHands.IsDraggingHand(hand), gunHasArm);
        }

        /// <summary>The body's eye on this peer: <see cref="Entity.ViewPoint"/>, else a fixed height above the root.</summary>
        internal Vector3 PointEye()
        {
            Entity entity = GetComponentInParent<Entity>();
            if (entity != null && entity.ViewPoint != null)
            {
                return entity.ViewPoint.transform.position;
            }

            Transform root = entity != null ? entity.transform : transform;
            return root.position + (Vector3.up * CombatAimRay.FallbackEyeHeight);
        }

        /// <summary>Server: tells everyone who can see this body what it points at ("X is pointing at Y").</summary>
        private void NarratePoint(Vector3 point, NetworkObject target) =>
            ServerPointed?.Invoke(NetworkObject, IsPointedAt(target, point) ? target : null);

        /// <summary>
        /// Whether <paramref name="target"/> is at <paramref name="point"/>, and the point is within naming range of the eye
        /// (with the same slack, for a body that moved on since the owner clicked). A collider of it must be there; an item
        /// something holds has its colliders off, so its place stands for them, and only one in plain view counts (in a hand,
        /// not in a bag). This body itself always is: the click lands on it and the point on what lies behind, and naming it
        /// tells nobody anything they don't see.
        /// </summary>
        private bool IsPointedAt(NetworkObject target, Vector3 point)
        {
            if (target == NetworkObject)
            {
                return true;
            }

            if (target == null || !PointRules.IsInNameRange(PointEye(), point, PointRules.NameSlackMetres))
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

        /// <summary>
        /// The owner called the point off. Relayed once per relayed point, so stops reach the others no faster than points
        /// (<see cref="PointRules.MinRepeatSeconds"/>).
        /// </summary>
        [ServerRpc]
        public void CmdStopPointing()
        {
            if (!_pointRelayed)
            {
                return;
            }

            _pointRelayed = false;
            RpcPointStopped();
        }

        [ObserversRpc(ExcludeOwner = true)]
        private void RpcPointed(HandSide side, Vector3 point)
        {
            if (TryGetComponent(out HumanoidPointGesture gesture))
            {
                gesture.Aim(side, point);
            }
        }

        [ObserversRpc(ExcludeOwner = true)]
        private void RpcPointStopped()
        {
            if (TryGetComponent(out HumanoidPointGesture gesture))
            {
                gesture.Stop();
            }
        }
    }
}
