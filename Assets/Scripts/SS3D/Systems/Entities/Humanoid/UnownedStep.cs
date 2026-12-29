using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Driving;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The server's movement step for a body nobody owns (<see cref="HumanoidLivingController"/>, contributor-scale debt K2):
    /// a disconnected player's, a dummy's. Nobody walks it, so it only takes what moves an owned body from outside: a stow,
    /// the wind, a shove, a running belt, a drag's pull and gravity, when what it stands on is gone. It asks the <see cref="Ragdoll"/> whether the body stands, not whether the living
    /// controller is on: a combat dummy keeps its controller off. On a vehicle only a pull and a belt move it (cleaning.md §4a).
    /// </summary>
    internal static class UnownedStep
    {
        /// <summary>One tick. True when it moved or turned <paramref name="root"/>, so frames ease it there.</summary>
        public static bool Take(Transform root, CharacterController controller, Ragdoll ragdoll, ServerBodyPushes pushes, ref BodyMoveState move, float seconds)
        {
            root.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
            if (StowedStep.Take(root, ragdoll, ref move))
            {
                pushes.Reset();
            }
            else
            {
                Vector3 carried = CarryOf(ragdoll, root, seconds);
                if (VehicleStep.TryCarry(root, controller, carried, !IsAfloat(root), ref move, seconds))
                {
                    DropPush(pushes, ref move);
                }
                else
                {
                    Vector3 push = TakePush(ragdoll, pushes, ref move, SeatedStep.ShoveDecayRate(root.gameObject), seconds);
                    Fall(root, controller, ragdoll, seconds);
                    BodyMover.Slide(controller, push + carried);
                }

                if (root.TryGetComponent(out BodyDraggable draggable) && draggable.TryServerPull(seconds, out Vector3 pull))
                {
                    BodyMover.Slide(controller, pull);
                }

                PaneStep.Hold(root, position, ref move);
            }

            (move.Position, move.Rotation) = (root.position, root.rotation);
            return move.Position != position || move.Rotation != rotation;
        }

        /// <summary>One that got up on a crate comes down once that has gone. Not in a fixed seat, whose sitter hangs on it, and not afloat.</summary>
        private static void Fall(Transform root, CharacterController controller, Ragdoll ragdoll, float seconds)
        {
            if (controller == null || ragdoll == null || !ragdoll.TakesUprightPushes || IsAfloat(root)
                || (SeatRegistry.TryGetSeatOf(root.gameObject, out ISeat _) && !SeatRegistry.IsRolling(root.gameObject)))
            {
                return;
            }

            using CharacterControllerOwnership.Switched on = CharacterControllerOwnership.On(controller);
            BodyGround.Step(controller, root, seconds);
        }

        private static bool IsAfloat(Transform root) =>
            root.TryGetComponent(out HumanoidBodyStateMachine body) && body.Snapshot.IsFloating;

        /// <summary>
        /// A running belt takes it along while it stands or gets up, and to the belt's middle, for it can't step round what stands at the
        /// edge; one that lies is carried by its bones.
        /// </summary>
        private static Vector3 CarryOf(Ragdoll ragdoll, Transform root, float seconds) =>
            ragdoll != null && (ragdoll.TakesUprightPushes || ragdoll.IsGettingUp) ? BodyCarriers.MoveOf(root, uint.MaxValue, seconds, centred: true) : Vector3.zero;

        /// <summary>What it rides stands on its wheels: neither the wind nor a push moves it, now or once the body is off.</summary>
        private static void DropPush(ServerBodyPushes pushes, ref BodyMoveState move)
        {
            BodyMoveStep.Stop(ref move);
            BodyPushStep.SetFloating(ref move, false, Vector3.zero);
            pushes.Reset();
            move.Wind = Vector3.zero;
            move.Shove = Vector3.zero;
            move.SeatSpin = 0f;
        }

        /// <summary>
        /// The wind's and the shove's move this tick. The wind eases on whatever the body does, as it does in its bones; a shove
        /// lands on a standing body only, and is lost on one that lies or gets up. What the last owner's walk, brace, float and
        /// spin left is dropped, so none of it resumes with the next owner.
        /// </summary>
        private static Vector3 TakePush(Ragdoll ragdoll, ServerBodyPushes pushes, ref BodyMoveState move, float shoveDecay, float seconds)
        {
            BodyMoveStep.Stop(ref move);
            BodyPushStep.SetFloating(ref move, false, Vector3.zero);
            BodyPushStep.FollowWind(ref move, ragdoll != null ? ragdoll.ServerWindTarget : Vector3.zero, seconds);
            pushes.ApplyTo(ref move, 0f);
            move.SeatSpin = 0f;
            if (ragdoll == null || !ragdoll.TakesUprightPushes)
            {
                move.Shove = Vector3.zero;
                return Vector3.zero;
            }

            return BodyPushStep.TakePush(ref move, true, seconds, shoveDecay);
        }
    }
}
