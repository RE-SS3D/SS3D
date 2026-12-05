using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>
    /// The server's half of a drag on a rope, for anything that slides along the deck: furniture
    /// (<c>Draggable</c>) and loose items (<c>Item</c>). It holds the rope's length, the snag timer and the swept box of
    /// the target's solid colliders, and each step runs the end rules (<see cref="DragRules.EvaluateEnd"/>), then moves the
    /// target toward the tether, never into a wall, window or closed door leaf (Documents/architecture/systems/dragging.md).
    /// Bodies don't use it: they move on their own controller or bones (<c>BodyDraggable</c>).
    /// <para>
    /// An item is dragged <b>on physics</b> (<see cref="RopeDrag(bool)"/>): it stays a rigidbody under gravity, and
    /// <see cref="Pull"/> (every physics step) accelerates it along the floor toward the rope's tether, so it slides,
    /// bumps into what is in its way and falls off an edge. The rope reels in to <see cref="DragRules.ItemHoldDistance"/>
    /// so the dragger's arm can reach toward it. Furniture is moved by its transform, at the length it was picked up at.
    /// </para>
    /// </summary>
    public sealed class RopeDrag
    {
        private const float FloorClearance = 0.06f;

        private static readonly RaycastHit[] SweepHits = new RaycastHit[16];
        private static int SweepMask = -1;

        /// <summary>How long the dragger's own speed is eased over, seconds: it arrives in network steps.</summary>
        private const float SpeedSmoothSeconds = 0.1f;

        private readonly bool _onPhysics;

        /// <summary>Rope length, set when the drag starts (<see cref="DragRules.RestDistance"/>).</summary>
        private float _restDistance;
        private float _breakOverSeconds;

        /// <summary>The solid colliders' box relative to the transform, captured when the drag starts.</summary>
        private Vector3 _sweepCentreOffset;
        private Vector3 _sweepExtents;
        private bool _hasSweepBox;

        /// <summary>On physics: how fast the dragger goes, planar, smoothed (<see cref="Watch"/>).</summary>
        private Vector3 _draggerVelocity;
        private Vector3 _watchedAt;
        private bool _watching;

        /// <summary>
        /// <paramref name="onPhysics"/>: an item, a rigidbody pulled along by force (<see cref="Pull"/>) and reeled in to
        /// a hand's length. Otherwise furniture, which this moves through its transform, on the deck.
        /// </summary>
        public RopeDrag(bool onPhysics = false) => _onPhysics = onPhysics;

        /// <summary>
        /// Starts a drag of <paramref name="target"/> by <paramref name="dragger"/>: takes the rope's length from how far
        /// apart they are and the sweep box from the target's colliders. The target is at rest here, so those colliders'
        /// bounds are in step with its transform.
        /// </summary>
        public void Begin(Transform target, Transform dragger)
        {
            _breakOverSeconds = 0f;
            Vector3 apart = target.position - dragger.position;
            apart.y = 0f;
            // On physics the rope starts as long as the item is far and reels in (Advance); physics keeps it out of walls.
            _restDistance = _onPhysics ? apart.magnitude : DragRules.RestDistance(isBody: false, apart.magnitude);
            _watching = false;
            _draggerVelocity = Vector3.zero;
            _hasSweepBox = false;
            if (!_onPhysics && TryGetSolidBounds(target, out Bounds solid))
            {
                _hasSweepBox = true;
                _sweepCentreOffset = solid.center - target.position;
                _sweepExtents = solid.extents;
            }
        }

        /// <summary>Forgets the running drag (the target was let go).</summary>
        public void End()
        {
            _breakOverSeconds = 0f;
            _watching = false;
            _draggerVelocity = Vector3.zero;
        }

        /// <summary>
        /// One server step: the first end rule that applies, or <see cref="DragEndReason.None"/> after the target has
        /// trailed the dragger on the rope. The target isn't moved on a step that ends the drag.
        /// </summary>
        public DragEndReason Advance(Transform target, Transform dragger, float seconds)
        {
            DragEndReason reason = EvaluateEnd(target, dragger, seconds);
            if (reason != DragEndReason.None)
            {
                return reason;
            }

            if (_onPhysics)
            {
                // The rigidbody is pulled in Pull, every physics step; here the rope reels in and the dragger's speed is read.
                _restDistance = DragRules.ItemRestDistance(_restDistance, seconds);
                Watch(dragger, seconds);
                return DragEndReason.None;
            }

            Vector3 tether = DragRules.TetherPoint(dragger.position, target.position, _restDistance);
            Vector3 delta = tether - target.position;
            delta.y = 0f;
            if (delta.sqrMagnitude >= 0.000001f)
            {
                target.position += DragRules.SweptStep(delta, TrySweep(target, delta, out float hitDistance), hitDistance);
            }

            return DragEndReason.None;
        }

        /// <summary>
        /// One physics step of a rope on physics: pulls <paramref name="body"/> along the floor toward the tether, only
        /// while the rope is taut (<see cref="DragRules.ItemPullAcceleration"/>). Gravity, friction and contacts do the rest.
        /// </summary>
        public void Pull(Rigidbody body, Transform dragger)
        {
            if (!_onPhysics || body == null || body.isKinematic || dragger == null)
            {
                return;
            }

            Vector3 tether = DragRules.TetherPoint(dragger.position, body.position, _restDistance);
            body.AddForce(DragRules.ItemPullAcceleration(_draggerVelocity, tether - body.position, body.linearVelocity),
                ForceMode.Acceleration);
        }

        /// <summary>
        /// Every frame: follows how fast the dragger goes. Physics steps fall unevenly between frames, so measured per
        /// step the speed would jump, and the item with it.
        /// </summary>
        private void Watch(Transform dragger, float seconds)
        {
            Vector3 at = dragger.position;
            if (_watching && seconds > 0f)
            {
                Vector3 step = at - _watchedAt;
                Vector3 speed = Vector3.ClampMagnitude(new Vector3(step.x, 0f, step.z) / seconds, DragRules.CatchUpSpeed);
                _draggerVelocity = Vector3.Lerp(_draggerVelocity, speed, 1f - Mathf.Exp(-seconds / SpeedSmoothSeconds));
            }

            _watchedAt = at;
            _watching = true;
        }

        private DragEndReason EvaluateEnd(Transform target, Transform dragger, float seconds)
        {
            bool draggerGone = dragger == null;
            Vector3 apart = draggerGone ? Vector3.zero : dragger.position - target.position;
            apart.y = 0f;
            return DragRules.EvaluateEnd(new DragEndInputs
            {
                DraggerGone = draggerGone,
                DraggerCanAct = draggerGone || !dragger.TryGetComponent(out Ragdoll body)
                    || body.Presentation == BodyPresentationState.Locomotion,
                // An item on its short rope lets go once it lags the tether; furniture, once it is far from the dragger.
                Snagged = _onPhysics
                    ? DragRules.TickBreak(ref _breakOverSeconds, apart.magnitude, seconds,
                        _restDistance + DragRules.ItemBreakLag, DragRules.ItemBreakSeconds)
                    : DragRules.TickBreak(ref _breakOverSeconds, apart.magnitude, seconds),
                DraggerFloating = !draggerGone && HumanoidSpaceSupport.IsUnsupportedAt(dragger.position),
                TargetFloating = HumanoidSpaceSupport.IsUnsupportedAt(target.position),
            });
        }

        /// <summary>
        /// Casts the box around the target's solid colliders along <paramref name="delta"/>, lifted and trimmed off the
        /// floor it stands on. Bodies and items (other layers) and the target's own colliders don't stop it.
        /// </summary>
        private bool TrySweep(Transform target, Vector3 delta, out float hitDistance)
        {
            hitDistance = 0f;
            if (!_hasSweepBox)
            {
                return false;
            }

            // From the transform, not the colliders' bounds: with auto sync transforms off, a collider only catches up
            // with this Update-rate move at the next physics step, so its bounds can already sit inside the wall, and a
            // cast ignores what it starts inside (owner hand test 2026-11-20: a locker walked through a wall).
            Bounds bounds = new(target.position + _sweepCentreOffset, _sweepExtents * 2f);

            if (SweepMask == -1)
            {
                SweepMask = LayerMask.GetMask("Default", "Walls");
            }

            Vector3 extents = bounds.extents;
            extents.y = Mathf.Max(0.01f, extents.y - FloorClearance);
            Vector3 centre = bounds.center + Vector3.up * FloorClearance;
            float distance = delta.magnitude;
            int count = Physics.BoxCastNonAlloc(centre, extents, delta / distance, SweepHits, Quaternion.identity, distance,
                SweepMask, QueryTriggerInteraction.Ignore);

            bool hit = false;
            hitDistance = distance;
            for (int i = 0; i < count; i++)
            {
                RaycastHit candidate = SweepHits[i];
                if (candidate.collider == null || candidate.collider.transform.IsChildOf(target) || candidate.distance <= 0f)
                {
                    continue;
                }

                if (candidate.distance < hitDistance)
                {
                    hitDistance = candidate.distance;
                    hit = true;
                }
            }

            return hit;
        }

        private static bool TryGetSolidBounds(Transform target, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (Collider solid in target.GetComponentsInChildren<Collider>())
            {
                if (!solid.enabled || solid.isTrigger)
                {
                    continue;
                }

                if (any)
                {
                    bounds.Encapsulate(solid.bounds);
                }
                else
                {
                    bounds = solid.bounds;
                }

                any = true;
            }

            return any;
        }
    }
}
