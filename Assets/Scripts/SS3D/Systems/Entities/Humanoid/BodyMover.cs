using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The one way the server moves a standing body (body network state Phase 4, P4.6): a placement, a station-bounds rescue, a
    /// seat and getting up from it. The server writes its own step's state, so its next step starts from there, and the owner
    /// takes it from the next reconcile and snaps to it without easing (<see cref="HumanoidLivingController.ServerTeleport"/>).
    /// A body nobody owns takes its pushes and pulls in a step of its own (<see cref="UnownedStep"/>, K2).
    /// No RPC tells the owner: one sent beside the reconcile arrived before or after it and the owner popped between the
    /// two places. Watchers see the jump in the body's timeline. A ragdoll's bones are the owner's until Phase 5, so a body
    /// lying knocked down is moved with <see cref="Ragdoll"/>'s rescue instead; ghosts keep their own teleport.
    /// </summary>
    public static class BodyMover
    {
        /// <summary>
        /// Server: puts <paramref name="body"/> at <paramref name="position"/>, turned to <paramref name="rotation"/>, where it
        /// stands for <paramref name="hold"/> seconds whatever keys arrive (<see cref="BodyMoveState.Hold"/>).
        /// </summary>
        public static void ServerTeleport(GameObject body, Vector3 position, Quaternion rotation, float hold = 0f)
        {
            if (body.TryGetComponent(out HumanoidLivingController living))
            {
                living.ServerTeleport(position, rotation, hold);
                return;
            }

            Place(body.transform, position, rotation);
        }

        /// <summary>Writes the root through a <see cref="CharacterController"/> on it, which would otherwise ignore the write.</summary>
        internal static void Place(Transform root, Vector3 position, Quaternion rotation)
        {
            using (CharacterControllerOwnership.Off(root.GetComponent<CharacterController>()))
            {
                root.SetPositionAndRotation(position, rotation);
            }

            Physics.SyncTransforms();
        }

        /// <summary>
        /// One move on <paramref name="controller"/>, so walls and doors stop it; returns how far it got. A server's controller is
        /// on only for the move, so it never adds a capsule to raycasts or blocks a teleport.
        /// </summary>
        internal static Vector3 Slide(CharacterController controller, Vector3 motion)
        {
            if (controller == null || motion.sqrMagnitude < 1e-10f)
            {
                return Vector3.zero;
            }

            Vector3 from = controller.transform.position;
            using (CharacterControllerOwnership.On(controller))
            {
                ClimbStep.LimitStepUp(controller);
                controller.Move(motion);
            }

            return controller.transform.position - from;
        }

        /// <summary>
        /// Moves the root under a lying body, for the ragdoll that carries it and the get-up: the hips, and the bones with them,
        /// stay where they are.
        /// </summary>
        internal static void SlipUnder(Transform root, Transform hips, Vector3 position, Quaternion rotation)
        {
            hips.GetPositionAndRotation(out Vector3 hipsPosition, out Quaternion hipsRotation);
            root.SetPositionAndRotation(position, rotation);
            hips.SetPositionAndRotation(hipsPosition, hipsRotation);
        }
    }
}
