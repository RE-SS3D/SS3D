using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid;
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
        /// <summary>The owner's middle click.</summary>
        private PointAim _pointAim;

        /// <summary>Server: the earliest time this body's next point is relayed.</summary>
        private float _nextPointAllowed;

        /// <summary>The owner points with that side's hand at <paramref name="point"/>: the others are shown it.</summary>
        [AuthorityCheck(AuthorityKind.ServerDerived, "the caller's own selected hand; the point only poses its arm for others, and is rate limited")]
        [ServerRpc]
        public void CmdPoint(HandSide side, Vector3 point)
        {
            if (Time.time < _nextPointAllowed || !RpcInput.IsInStation(point) || SelectedHand == null || SelectedHand.Side != side)
            {
                return;
            }

            if (TryGetComponent(out Ragdoll ragdoll) && (ragdoll.IsKnockedDown || ragdoll.IsDowned))
            {
                return;
            }

            _nextPointAllowed = Time.time + PointRules.MinRepeatSeconds;
            RpcPointed(side, point);
        }

        /// <summary>The owner called the point off.</summary>
        [ServerRpc]
        public void CmdStopPointing() => RpcPointStopped();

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
