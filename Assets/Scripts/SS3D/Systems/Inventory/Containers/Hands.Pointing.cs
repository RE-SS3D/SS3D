using System;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Pointing (<see cref="PointAim"/> on the owner, <see cref="HumanoidPointGesture"/> on every client): the owner tells the
    /// server which hand points where, and the server shows the others. A point is a few seconds long and every client ends
    /// it by itself, so nothing is stored for a client that joins late, and nothing needs to be replicated as state.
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
        /// The owner points with that side's hand at <paramref name="point"/>: the others are shown it, and told in a chat
        /// bubble what the owner pointed at, <paramref name="target"/> (null when it was a bare spot). The name is only used
        /// when the target is within <see cref="PointRules.NameSlackMetres"/> of the point.
        /// </summary>
        [AuthorityCheck(AuthorityKind.ServerDerived, "the caller's own selected hand, under the owner's gate (MayPointWith); the point only poses its arm for others, and is rate limited; the named target must stand at the point")]
        [ServerRpc]
        public void CmdPoint(HandSide side, Vector3 point, NetworkObject target)
        {
            if (Time.time < _nextPointAllowed || !RpcInput.IsInStation(point) || SelectedHand == null || SelectedHand.Side != side)
            {
                return;
            }

            // The owner's gate, all but the arm's pose, which only clients draw.
            if (!MayPointWith(SelectedHand, true))
            {
                return;
            }

            _nextPointAllowed = Time.time + PointRules.MinRepeatSeconds;
            _pointRelayed = true;
            RpcPointed(side, point);
            NarratePoint(point, target);
        }

        /// <summary>
        /// Whether this body may point with <paramref name="hand"/> now, by what the owner and the server both know: on its
        /// feet, in Help intent (Harm is combat's), the hand not dragging and holding nothing that takes both hands
        /// (<see cref="PointRules.CanPoint"/>). The owner also needs the arm free of a reach, a drop's aim or a drag's hold,
        /// which only clients pose, and passes that as <paramref name="armFree"/>.
        /// </summary>
        internal bool MayPointWith(Hand hand, bool armFree)
        {
            IIntentProvider intent = GetComponentInParent<IIntentProvider>();
            if (intent == null)
            {
                intent = GetComponent<IIntentProvider>();
            }

            bool help = intent == null || intent.CurrentIntent == IntentType.Help;
            bool down = TryGetComponent(out Ragdoll ragdoll) && (ragdoll.IsKnockedDown || ragdoll.IsDowned);
            bool available = hand != null && armFree && !down && !DragHands.IsDraggingHand(hand);
            Item held = hand != null ? hand.ItemInHand : null;
            bool twoHanded = held != null && TwoHandedWeaponRules.RequiresBothHands(held, out _);
            return PointRules.CanPoint(hand != null, help, available, twoHanded);
        }

        /// <summary>Server: tells everyone who can see this body what it points at ("X is pointing at Y").</summary>
        private void NarratePoint(Vector3 point, NetworkObject target) =>
            ServerPointed?.Invoke(NetworkObject, IsPointedAt(target, point) ? target : null);

        /// <summary>Whether <paramref name="target"/> is another body's object with a collider at <paramref name="point"/>.</summary>
        private bool IsPointedAt(NetworkObject target, Vector3 point)
        {
            if (target == null || target == NetworkObject)
            {
                return false;
            }

            float sqrSlack = PointRules.NameSlackMetres * PointRules.NameSlackMetres;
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
        [AuthorityCheck(AuthorityKind.ServerDerived, "calls off only this body's own relayed point, once per point")]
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
