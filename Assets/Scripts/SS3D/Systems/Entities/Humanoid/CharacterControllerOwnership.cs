using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Only the owning peer simulates a body's CharacterController. Remotes (including on the server) must keep it disabled so
    /// the body's timeline can move the transform (BodyTimeline.Motion); an enabled CC ignores teleports and freezes
    /// server-side proximity (airlocks, etc.). <see cref="HumanoidLivingController.ApplyCharacterControllerOwnership"/> runs it.
    /// </summary>
    internal static class CharacterControllerOwnership
    {
        /// <summary>
        /// Turns <paramref name="controller"/> on or off for <paramref name="body"/>'s object, finding it first if it isn't known
        /// yet. Reads the object only when it must, as an ownership callback can reach a body being destroyed.
        /// </summary>
        public static void Apply(ref CharacterController controller, Component body, bool isOwner)
        {
            if (controller == null)
            {
                controller = body.GetComponent<CharacterController>();
            }

            if (controller == null)
            {
                return;
            }

            if (!isOwner || StowRegistry.IsStowed(body.gameObject)) // a stowed body touches nothing
            {
                controller.enabled = false;
                return;
            }

            if (body.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown)
            {
                controller.enabled = false;
                return;
            }

            // A pure client instantiates the body at the origin and FishNet then writes the spawn
            // position to the transform. With auto sync transforms off, an already-enabled controller
            // keeps the origin, and its first Move puts the owner there (and, client-authoritative,
            // the server too). Re-enabling rebuilds it at the transform.
            controller.enabled = false;
            controller.enabled = true;
        }
    }
}
