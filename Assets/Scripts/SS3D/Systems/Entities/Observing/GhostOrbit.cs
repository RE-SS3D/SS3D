using System;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Screens;
using UnityEngine;

namespace SS3D.Systems.Entities.Observing
{
    /// <summary>
    /// A ghost circling the one it follows (<see cref="GhostOrbitRules"/>). The server approves the pick
    /// (<see cref="GhostJumpAbility"/>) and tells the owner; the owner already drives the ghost's movement, so it moves
    /// the ghost around the target each frame, and the other ghosts see it circle. The owner's camera watches the target
    /// (<see cref="PlayerCameraSubSystem.SetSpectateTarget"/>). Movement input, or the target going, ends it.
    /// </summary>
    public sealed class GhostOrbit : NetworkBehaviour
    {
        private NetworkObject _target;
        private bool _targetIsGhost;
        private bool _orbiting;
        private float _radians;

        /// <summary>Owner: following someone now.</summary>
        public bool IsOrbiting => _orbiting;

        /// <summary>Owner: the follow began or ended.</summary>
        public event Action Changed;

        /// <summary>Server: the owner may follow <paramref name="objectId"/>, which the server just checked.</summary>
        [TargetRpc]
        public void TargetBegin(NetworkConnection conn, int objectId) => Begin(objectId);

        /// <summary>Owner: starts circling <paramref name="objectId"/> if this client sees it.</summary>
        public void Begin(int objectId)
        {
            if (!IsOwner || ClientManager == null || !ClientManager.Objects.Spawned.TryGetValue(objectId, out NetworkObject target)
                || target == null || target == NetworkObject)
            {
                return;
            }

            _target = target;
            _targetIsGhost = target.TryGetComponent(out HumanoidGhostController _);
            _radians = GhostOrbitRules.AngleOf(Centre(), transform.position);
            _orbiting = true;
            if (SubSystems.TryGet(out PlayerCameraSubSystem camera))
                camera.SetSpectateTarget(target.gameObject);

            Changed?.Invoke();
        }

        /// <summary>Owner: stops following; the camera comes back to the ghost.</summary>
        public void Stop()
        {
            if (!_orbiting)
                return;

            _orbiting = false;
            _target = null;
            if (SubSystems.TryGet(out PlayerCameraSubSystem camera))
                camera.ClearSpectateTarget();

            Changed?.Invoke();
        }

        /// <summary>
        /// Owner: moves the ghost one frame along its circle, or ends the follow. Called by the ghost's controller in place of
        /// its own movement while following.
        /// </summary>
        public void Tick(bool hasMovementInput, float deltaSeconds)
        {
            if (!_orbiting)
                return;

            if (GhostOrbitRules.ShouldStop(hasMovementInput, _target != null && _target.IsSpawned))
            {
                Stop();
                return;
            }

            Vector3 centre = Centre();
            _radians = GhostOrbitRules.Advance(_radians, deltaSeconds);
            Vector3 next = GhostOrbitRules.Position(centre, _radians);
            Vector3 travel = next - transform.position;
            transform.position = next;
            travel.y = 0f;
            if (travel.sqrMagnitude > 0.000001f)
                transform.rotation = Quaternion.LookRotation(travel.normalized, Vector3.up);
        }

        public override void OnStopClient()
        {
            Stop();
            base.OnStopClient();
        }

        private Vector3 Centre() =>
            _target != null ? GhostJumpRules.Landing(_target.transform.position, _targetIsGhost) : transform.position;
    }
}
