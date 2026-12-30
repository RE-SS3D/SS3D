using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The stowed part of a body's movement step (<see cref="HumanoidLivingController"/>): what holds the body is a reason the
    /// step reads, so the step alone writes the root, at rest where the holder has it.
    /// </summary>
    internal static class StowedStep
    {
        /// <summary>
        /// Puts a stowed body's root where its holder is and stills the walk. False, writing nothing, for a body that isn't
        /// stowed or lies knocked down, whose bones are the ragdoll's (<see cref="StowRegistry.Carry"/>).
        /// </summary>
        public static bool Take(Transform root, Ragdoll ragdoll, ref BodyMoveState move)
        {
            if (!StowRegistry.TryGet(root.gameObject, out IBodyStow stow) || (ragdoll != null && ragdoll.IsKnockedDown))
            {
                return false;
            }

            BodyMoveStep.Stop(ref move);
            (move.Position, move.Rotation) = (stow.Position, stow.Turned(root.rotation));
            BodyMover.Place(root, move.Position, move.Rotation);
            return true;
        }
    }
}
