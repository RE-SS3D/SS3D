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
    /// hand holds (/tg/: a target lying down is disarmed). The push is <see cref="Ragdoll.ServerApplyBlast"/>'s one
    /// velocity change, which moves a body in every state the right way (its step, its controller or its bones).
    /// </summary>
    public sealed class BodyShove : IShoveTarget
    {
        /// <summary>The bottom of the cast is lifted this far, so floor seams and door sills don't block the shove.</summary>
        private const float FloorClearance = 0.3f;

        /// <summary>The cast's radius against the body's: a wall it already brushes at its side doesn't block a push along it.</summary>
        private const float RadiusShare = 0.9f;

        /// <summary>A body is pushed with a light jolt (<see cref="HumanoidBodyStateMachine.ApplyFlinch"/>, 0–3); 3 would stagger it.</summary>
        private const byte PushFlinch = 1;

        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static int BlockMask = -1;

        private readonly BodyDraggable _body;

        public BodyShove(BodyDraggable body)
        {
            _body = body;
        }

        public Transform Root => _body != null ? _body.transform : null;

        /// <summary>
        /// A body set up and on no one's rope, and not sitting down (a seated body is moved by its seat), unless it sits in
        /// a rolling seat: then the seat rolls off with it (<see cref="ServerShoveSeated"/>).
        /// </summary>
        public bool CanBeShovedBy(Transform shover) =>
            _body != null && shover != null && _body.IsDraggableNow && !_body.Dragged
            && (!IsSeated() || SeatRegistry.IsRolling(_body.gameObject));

        public void ServerShove(Transform shover, Vector3 direction)
        {
            if (_body == null)
            {
                return;
            }

            if (IsSeated())
            {
                ServerShoveSeated(_body.gameObject, shover, direction);
                return;
            }

            if (!_body.TryGetComponent(out Ragdoll ragdoll))
            {
                return;
            }

            bool lying = ragdoll.Presentation != BodyPresentationState.Locomotion;
            switch (ShoveRules.BodyOutcome(lying, !lying && IsBlocked(direction)))
            {
                case ShoveOutcome.KnockDown:
                    // Toppling away from the shover, into what blocked it (KnockdownPush).
                    ragdoll.ServerKnockdownAtLeast(ShoveRules.KnockdownSeconds, shover.position);
                    break;
                case ShoveOutcome.PushAndDisarm:
                    DropSelectedHandItem();
                    ragdoll.ServerApplyBlast(direction * (ragdoll.IsKnockedDown ? ShoveRules.RagdollSpeed : ShoveRules.Speed), false);
                    break;
                default:
                    ragdoll.ServerApplyBlast(direction * ShoveRules.Speed, false);
                    if (_body.TryGetComponent(out HumanoidBodyStateMachine state))
                    {
                        state.ApplyFlinch(PushFlinch, shover.position);
                    }

                    break;
            }
        }

        /// <summary>
        /// Server: F on someone in a rolling seat, or on the seat (owner, 2026-12-15): the seat rolls off with them in it,
        /// away from the shover, gliding and spinning, with a light jolt; the sitter flops with it. False when they aren't
        /// sitting in a rolling seat (a fixed one, a booth, or still sitting down), which holds.
        /// </summary>
        public static bool ServerShoveSeated(GameObject sitter, Transform shover, Vector3 direction)
        {
            if (sitter == null || !SeatRegistry.IsRolling(sitter) || !SeatRegistry.TryGetSeatOf(sitter, out ISeat seat)
                || !sitter.TryGetComponent(out HumanoidLivingController controller))
            {
                return false;
            }

            direction.y = 0f;
            controller.ServerAddShove(direction * SeatRules.SitterShoveSpeed, SeatRules.MaxGlide);
            controller.ServerAddSeatSpin(SeatRules.ShoveSwivelSpin * SeatRules.SpinFromPush(seat.SitTransform.forward, direction));
            if (shover != null && sitter.TryGetComponent(out HumanoidBodyStateMachine state))
            {
                state.ApplyFlinch(PushFlinch, shover.position);
            }

            return true;
        }

        private bool IsSeated() =>
            _body.TryGetComponent(out HumanoidBodyStateMachine state) && state.Snapshot.State == BodyState.Seated;

        /// <summary>
        /// Whether a wall, a closed door, furniture or another body stands within <see cref="ShoveRules.Distance"/> along
        /// <paramref name="direction"/>: the body's capsule, lifted off the floor, cast that far. Items don't count.
        /// </summary>
        private bool IsBlocked(Vector3 direction)
        {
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
                if (candidate.collider == null || candidate.distance <= 0f || candidate.collider.transform.IsChildOf(root))
                {
                    continue;
                }

                if (candidate.distance < nearest)
                {
                    nearest = candidate.distance;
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
