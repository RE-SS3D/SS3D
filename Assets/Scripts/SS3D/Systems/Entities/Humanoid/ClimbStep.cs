using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// What standing on furniture adds to the movement step (catalog U45, <see cref="ClimbRules"/>), the same on the owner and
    /// the server: how far up a body steps from there, how long it stands where a climb put it, and the drop when what it stood
    /// on goes away while it can't walk.
    /// </summary>
    internal static class ClimbStep
    {
        /// <summary>
        /// Before a move: how far up <paramref name="controller"/> may step from the height it stands at, so nothing higher than
        /// <see cref="ClimbRules.HighestStand"/> can be walked onto from a table.
        /// </summary>
        public static void LimitStepUp(CharacterController controller)
        {
            float step = ClimbRules.StepOffset(controller.transform.position.y);
            if (!Mathf.Approximately(controller.stepOffset, step))
            {
                controller.stepOffset = step;
            }
        }

        /// <summary>Counts <see cref="BodyMoveState.Hold"/> down one step; true while the body still stands where it was put.</summary>
        public static bool Holds(ref BodyMoveState move, float deltaTime)
        {
            if (move.Hold <= 0f)
            {
                return false;
            }

            move.Hold = Mathf.Max(0f, move.Hold - deltaTime);
            return true;
        }

        /// <summary>
        /// Gravity for a standing body that doesn't walk this step (it recovers from a climb, it is stunned): off the floor only,
        /// so what it stood on can go from under it. One on the floor stays as it is, and a seat holds its own sitter.
        /// </summary>
        public static void Fall(Transform root, CharacterController controller, bool floating, float deltaTime)
        {
            if (floating || controller == null || !ClimbRules.IsOffFloor(root.position.y) || SeatRegistry.TryGetSeatOf(root.gameObject, out ISeat _))
            {
                return;
            }

            using CharacterControllerOwnership.Switched on = CharacterControllerOwnership.On(controller);
            BodyGround.Step(controller, root, deltaTime);
        }
    }
}
