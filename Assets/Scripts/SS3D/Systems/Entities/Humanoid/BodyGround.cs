using SS3D.Core;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>The body's gravity in a step: a snap onto the floor collider under it, or a drop back to the deck.</summary>
    public static class BodyGround
    {
        /// <summary>
        /// True when a non-trigger collider sits under the capsule (tile meshes mirrored even if
        /// <see cref="HumanoidSpaceSupport"/> is still Unknown).
        /// </summary>
        public static bool HasFloorUnder(CharacterController controller, Vector3 root)
        {
            if (controller == null)
            {
                return false;
            }

            float probe = (controller.height * 0.5f) + controller.skinWidth + 0.2f;
            Vector3 origin = root + Vector3.up * 0.05f;
            return Physics.Raycast(origin, Vector3.down, probe, StationBounds.WithoutCeiling(Physics.DefaultRaycastLayers),
                QueryTriggerInteraction.Ignore);
        }

        /// <summary>One controller move, and how far it got; a server's controller is on only for it, so it never blocks a raycast or a teleport.</summary>
        public static Vector3 Move(CharacterController controller, Vector3 motion)
        {
            if (motion.sqrMagnitude < 1e-10f)
            {
                return Vector3.zero;
            }

            Vector3 from = controller.transform.position;
            bool wasEnabled = controller.enabled;
            controller.enabled = true;
            controller.Move(motion);
            controller.enabled = wasEnabled;
            return controller.transform.position - from;
        }

        /// <summary>
        /// Gravity only snaps onto a floor collider. Tile support ignores height, so a body that fell below the deck (plenum
        /// known, floor collider not mirrored yet) would otherwise read as Supported and fall forever. Invincible walkers also
        /// cross open space this way.
        /// </summary>
        public static void Step(CharacterController controller, Transform root, float deltaTime)
        {
            if (HasFloorUnder(controller, root.position))
            {
                // A snap, not a fall: the controller stops on the floor, so the distance needs no scaling by the tick.
                controller.Move(Physics.gravity);
                return;
            }

            // Stranded above the deck (e.g. recovered from a ragdoll over the station): fall back down.
            float drop = HumanoidSpaceSupport.GetDropToDeck(root.position, -Physics.gravity.y * deltaTime);
            if (drop > 0f)
            {
                controller.Move(Vector3.down * drop);
            }
        }
    }
}
