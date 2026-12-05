using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    public partial class Ragdoll
    {
        /// <summary>Collapsed hips are put this far above the deck so the bones settle onto it.</summary>
        private const float RescuedHipsHeight = 0.3f;

        /// <summary>Every networked body. <see cref="EntitySubSystem"/> keeps them inside the station.</summary>
        internal static IReadOnlyCollection<Ragdoll> All => WindBodies;

        /// <summary>
        /// Server: a body whose hips (collapsed) or root (standing) are above the ceiling or below the deck goes back onto the
        /// nearest floor. A standing body goes through <see cref="BodyMover"/>; a collapsed one's owner simulates its bones
        /// until Phase 5, so the owner moves them too.
        /// </summary>
        [Server]
        internal void ServerKeepInStation()
        {
            bool collapsed = IsKnockedDown && _hips != null;
            Vector3 position = collapsed ? _hips.position : transform.position;
            if (!StationBoundsRescue.IsOutOfBounds(position)
                || !StationBoundsRescue.TryGetRescuePosition(position, out Vector3 rescue))
            {
                return;
            }

            Vector3 velocity = collapsed && _hips.TryGetComponent(out Rigidbody hips) ? hips.linearVelocity
                : _characterController != null ? _characterController.velocity : Vector3.zero;
            StationBoundsRescue.LogRescue(this, position, velocity, rescue);
            if (!collapsed)
            {
                BodyMover.ServerTeleport(gameObject, rescue, transform.rotation);
                return;
            }

            MoveBonesTo(rescue);
            if (Owner.IsValid && !Owner.IsLocalClient)
            {
                TargetMoveBonesTo(Owner, rescue);
            }
        }

        [TargetRpc]
        private void TargetMoveBonesTo(NetworkConnection conn, Vector3 deck) => MoveBonesTo(deck);

        /// <summary>A collapsed body's hips go just above <paramref name="deck"/>, and its bones settle onto it.</summary>
        private void MoveBonesTo(Vector3 deck)
        {
            if (_hips == null)
            {
                return;
            }

            // The other bones hang off the hips. Write the bodies too: an interpolated body moved only through its
            // Transform can snap back.
            _hips.position = deck + (Vector3.up * RescuedHipsHeight);
            if (_ragdollParts == null)
            {
                return;
            }

            foreach (Transform part in _ragdollParts)
            {
                if (!part.TryGetComponent(out Rigidbody body))
                {
                    continue;
                }

                body.position = part.position;
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
            }
        }
    }
}
