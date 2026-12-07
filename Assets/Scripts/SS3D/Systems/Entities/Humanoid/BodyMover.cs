using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The one way the server moves a standing body (body network state Phase 4, P4.6): a placement, a station-bounds rescue, a
    /// seat and getting up from it. The server writes its own step's state, so its next step starts from there, and the owner
    /// takes it from the next reconcile and snaps to it without easing (<see cref="HumanoidLivingController.ServerTeleport"/>).
    /// No RPC tells the owner: one sent beside the reconcile arrived before or after it and the owner popped between the
    /// two places. Watchers see the jump in the body's timeline. A ragdoll's bones are the owner's until Phase 5, so a body
    /// lying knocked down is moved with <see cref="Ragdoll"/>'s rescue instead; ghosts keep their own teleport.
    /// </summary>
    public static class BodyMover
    {
        /// <summary>Server: puts <paramref name="body"/> at <paramref name="position"/>, turned to <paramref name="rotation"/>.</summary>
        public static void ServerTeleport(GameObject body, Vector3 position, Quaternion rotation)
        {
            if (body.TryGetComponent(out HumanoidLivingController living))
            {
                living.ServerTeleport(position, rotation);
                return;
            }

            Place(body.transform, position, rotation);
        }

        /// <summary>Writes the root through a <see cref="CharacterController"/> on it, which would otherwise ignore the write.</summary>
        internal static void Place(Transform root, Vector3 position, Quaternion rotation)
        {
            CharacterController controller = root.GetComponent<CharacterController>();
            bool wasEnabled = controller != null && controller.enabled;
            if (wasEnabled)
            {
                controller.enabled = false;
            }

            root.SetPositionAndRotation(position, rotation);
            if (wasEnabled)
            {
                controller.enabled = true;
            }

            Physics.SyncTransforms();
        }
    }
}
