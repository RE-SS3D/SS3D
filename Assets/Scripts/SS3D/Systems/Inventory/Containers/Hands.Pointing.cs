#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Pointing (<see cref="PointAim"/> on the owner, <see cref="HumanoidPointGesture"/> on every client): the owner tells the
    /// server which hand points where, and the server tells the others in a line and shows them the arm. A point is a few
    /// seconds long and every client ends it by itself, so nothing is stored for a client that joins late, and nothing
    /// needs to be replicated as state. A body that may point but whose arm can't (hurt, busy, aiming a gun, or holding
    /// something with both hands) still gets its line, with the arm left down (<see cref="PointRules.CanRaiseArm"/>). What the
    /// body may do now is <see cref="BodyAttention"/>'s.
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
                    sideMatches && BodyAttention.MayPointWith(this, SelectedHand)))
            {
                return;
            }

            _nextPointAllowed = Time.time + PointRules.MinRepeatSeconds;
            // The owner's word can only keep the arm down: it alone knows a reach, a drop's aim or a drag's hold has it.
            if (raiseArm && BodyAttention.MayRaiseArm(this, SelectedHand, true))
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

        /// <summary>Server: tells everyone who can see this body what it points at ("X is pointing at Y").</summary>
        private void NarratePoint(Vector3 point, NetworkObject target) =>
            ServerPointed?.Invoke(NetworkObject, BodyAttention.IsPointedAt(this, target, point) ? target : null);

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
