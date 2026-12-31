#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Shoving
{
    /// <summary>
    /// A body's side of the shove (<see cref="ShoveRules.BodyOutcome"/>), offered by <see cref="BodyDraggable"/>. Standing,
    /// it is pushed about a tile through the server's movement step, or knocked down when something solid stands within
    /// that tile behind it (/tg/'s <c>SHOVE_BLOCKED</c>); on the floor it is pushed along and drops what its selected
    /// hand holds (/tg/: a target lying down is disarmed). Whoever it holds slips back to a plain drag. The push is <see cref="Ragdoll.ServerApplyBlast"/>'s one
    /// velocity change, which moves a body in every state the right way (its step, its controller or its bones).
    /// </summary>
    public sealed class BodyShove : IShoveTarget
    {
        /// <summary>The bottom of the cast is lifted this far, so floor seams and door sills don't block the shove.</summary>
        private const float FloorClearance = 0.3f;

        /// <summary>The cast's radius against the body's: a wall it already brushes at its side doesn't block a push along it.</summary>
        private const float RadiusShare = 0.9f;

        /// <summary>A body is pushed with a light jolt (<see cref="HumanoidBodyStateMachine.ApplyFlinch"/>, 0–3); 3 would stagger it.</summary>
        public const byte PushFlinch = 1;

        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static int BlockMask = -1;

        private readonly BodyDraggable _body;

        public BodyShove(BodyDraggable body)
        {
            _body = body;
        }

        public Transform Root => _body != null ? _body.transform : null;

        /// <summary>A body set up and on no one's rope; one in a seat falls out of it (<see cref="ServerKnockOutOfSeat"/>).</summary>
        public bool CanBeShovedBy(Transform shover) =>
            _body != null && shover != null && _body.IsDraggableNow && !_body.Dragged;

        public void ServerShove(Transform shover, Vector3 direction)
        {
            if (_body == null)
            {
                return;
            }

            // Read before the grip slips: whoever they held stands right in front of them, and is no wall to be knocked down against.
            GameObject held = BodyGrab.PartnerOf(_body);
            BodyGrab.ServerLoosenGripOf(_body);
            if (ServerKnockOutOfSeat(_body.gameObject, shover) || ServerKnockOffClimb(_body.gameObject, shover))
            {
                return;
            }

            if (!_body.TryGetComponent(out Ragdoll ragdoll))
            {
                return;
            }

            bool lying = ragdoll.Presentation != BodyPresentationState.Locomotion;
            Collider blocker = null;
            switch (ShoveRules.BodyOutcome(lying, !lying && IsBlocked(direction, held, out blocker)))
            {
                case ShoveOutcome.KnockDown:
                    // Shoved against a disposal unit, the body goes in it rather than down beside it.
                    if (blocker != null && blocker.GetComponentInParent<IShoveReceiver>() is { } receiver
                        && receiver.ServerTryReceive(_body.gameObject, shover.gameObject))
                    {
                        break;
                    }

                    // Toppling away from the shover, into what blocked it, the arms bracing the fall (RagdollPush).
                    ragdoll.ServerKnockdownAtLeast(ShoveRules.KnockdownSeconds, shover.position, brace: true);
                    break;
                case ShoveOutcome.PushAndDisarm:
                    DropSelectedHandItem();
                    ragdoll.ServerApplyBlast(direction * (ragdoll.IsKnockedDown ? ShoveRules.RagdollSpeed : ShoveRules.Speed), false);
                    break;
                default:
                    ragdoll.ServerApplyBlast(direction * (ShoveRules.Speed * ShoveRules.BodyPushShare), false);
                    if (_body.TryGetComponent(out HumanoidBodyStateMachine state))
                    {
                        state.ApplyFlinch(PushFlinch, shover.position);
                    }

                    break;
            }
        }

        /// <summary>
        /// Server: F on someone in a seat, or on the seat from under them (owner, 2026-12-15): they always fall out of it,
        /// knocked down away from the shover (the knockdown leaves the seat, <c>HumanoidBodyStateMachine</c>). False when
        /// <paramref name="sitter"/> sits nowhere.
        /// </summary>
        public static bool ServerKnockOutOfSeat(GameObject sitter, Transform shover)
        {
            if (sitter == null || shover == null || !SeatRegistry.TryGetSeatOf(sitter, out ISeat _)
                || !sitter.TryGetComponent(out Ragdoll ragdoll))
            {
                return false;
            }

            ragdoll.ServerKnockdownAtLeast(ShoveRules.KnockdownSeconds, shover.position);
            return true;
        }

        /// <summary>
        /// Server: a shove on someone halfway up furniture always floors them (/tg/ <c>climbable.dm</c> <c>attack_hand</c>). False
        /// when <paramref name="climber"/> isn't climbing; one already standing on top is shoved like anyone.
        /// </summary>
        private static bool ServerKnockOffClimb(GameObject climber, Transform shover)
        {
            if (!ClimbRegistry.TryGetTopOf(climber, out IClimbTop top) || top.Phase != ClimbPhase.Climbing
                || !climber.TryGetComponent(out Ragdoll ragdoll))
            {
                return false;
            }

            top.ServerKnockedOff(shover);
            ragdoll.ServerKnockdownAtLeast(ShoveRules.KnockdownSeconds, shover.position);
            return true;
        }

        /// <summary>
        /// Whether a wall, a closed door, furniture or another body stands within <see cref="ShoveRules.Distance"/> along
        /// <paramref name="direction"/>: the body's capsule, lifted off the floor, cast that far. Items don't count, nor does
        /// <paramref name="held"/>, the person it was holding.
        /// </summary>
        private bool IsBlocked(Vector3 direction, GameObject held, out Collider blocker)
        {
            blocker = null;
            if (!_body.TryGetComponent(out CharacterController controller))
            {
                return false;
            }

            if (BlockMask == -1)
            {
                BlockMask = LayerMask.GetMask("Default", "Walls", "Characters");
            }

            Transform root = _body.transform;
            Vector3 centre = root.TransformPoint(controller.center);
            float radius = controller.radius * RadiusShare;
            float half = Mathf.Max(0f, (controller.height * 0.5f) - controller.radius);
            Vector3 top = centre + (Vector3.up * half);
            Vector3 bottom = centre - (Vector3.up * half) + (Vector3.up * FloorClearance);
            if (bottom.y > top.y)
            {
                bottom = top;
            }

            int count = Physics.CapsuleCastNonAlloc(bottom, top, radius, direction, Hits, ShoveRules.Distance, BlockMask,
                QueryTriggerInteraction.Ignore);
            bool hit = false;
            float nearest = ShoveRules.Distance;
            for (int i = 0; i < count; i++)
            {
                RaycastHit candidate = Hits[i];
                // A cast reports what it starts inside at distance 0: the body's own colliders, or a wall it leans on.
                if (candidate.collider == null || candidate.distance <= 0f || candidate.collider.transform.IsChildOf(root)
                    || (held != null && candidate.collider.transform.IsChildOf(held.transform)))
                {
                    continue;
                }

                if (candidate.distance < nearest)
                {
                    nearest = candidate.distance;
                    blocker = candidate.collider;
                    hit = true;
                }
            }

            return ShoveRules.IsBlocked(hit, nearest);
        }

        /// <summary>/tg/: a target lying down drops what its active hand holds. Here, the selected hand.</summary>
        private void DropSelectedHandItem()
        {
            if (!_body.TryGetComponent(out Hands hands))
            {
                return;
            }

            Hand hand = hands.SelectedHand;
            if (hand == null || hand.Container == null || hand.IsEmpty())
            {
                return;
            }

            hand.ItemInHand.GiveOwnership(null);
            hand.Container.Dump();
        }
    }
}
