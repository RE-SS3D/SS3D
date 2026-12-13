using System.Collections.Generic;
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
    /// A placing (<see cref="Place"/>) takes the target to a tile's middle instead, round the dragger if it must, and stretches
    /// the rope to leave it there.
    /// </para>
    /// </summary>
    public sealed class RopeDrag
    {
        /// <summary>How long the dragger's own speed is eased over, seconds: it arrives in network steps.</summary>
        private const float SpeedSmoothSeconds = 0.1f;

        private readonly bool _onPhysics;

        /// <summary>Rope length, set when the drag starts (<see cref="DragRules.RestDistance"/>).</summary>
        private float _restDistance;
        private float _breakOverSeconds;

        /// <summary>The solid colliders' box, captured when the drag starts.</summary>
        private readonly DeckSweep _sweep = new();

        /// <summary>On physics: how fast the dragger goes, planar, smoothed (<see cref="Watch"/>).</summary>
        private Vector3 _draggerVelocity;
        private Vector3 _watchedAt;
        private bool _watching;

        /// <summary>A placing under way (<see cref="Place"/>): the target goes to a tile's middle instead of trailing.</summary>
        private readonly DragPlacing _placing = new();

        /// <summary>On physics: after a placing the rope keeps its length, so the item stays put, until the dragger walks off.</summary>
        private bool _holdLength;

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
            _placing.Stop();
            _holdLength = false;
            if (_onPhysics)
            {
                _sweep.Clear();
            }
            else
            {
                _sweep.Capture(target);
            }
        }

        /// <summary>Forgets the running drag (the target was let go).</summary>
        public void End()
        {
            _breakOverSeconds = 0f;
            _watching = false;
            _draggerVelocity = Vector3.zero;
            _placing.Stop();
            _holdLength = false;
        }

        /// <summary>
        /// Places the target (<see cref="DragPlaceInteraction"/>): it goes along <paramref name="route"/> on the deck to the
        /// route's last point, at its own height, furniture swept there in <see cref="Advance"/> and an item pulled there on
        /// physics in <see cref="Pull"/>, and the rope stretches to leave it there (<see cref="DragPlaceRules.RopeAfter"/>).
        /// </summary>
        public void Place(Transform target, Transform dragger, IReadOnlyList<Vector3> route)
        {
            if (route.Count == 0)
            {
                return;
            }

            _restDistance = DragPlaceRules.RopeAfter(_restDistance, dragger.position, route[route.Count - 1]);
            _placing.Begin(target.position, route, target.position.y);
            _holdLength = _onPhysics;
            _breakOverSeconds = 0f;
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
                // Friction leaves a placed item a few centimetres short of the middle, so that counts as there.
                Watch(dragger, seconds);
                _placing.Tick(target.position, seconds, DragPlaceRules.NothingToDoDistance);
                _holdLength &= _placing.Active
                    || _draggerVelocity.sqrMagnitude < DragPlaceRules.WalkOffSpeed * DragPlaceRules.WalkOffSpeed;
                if (!_holdLength)
                {
                    _restDistance = DragRules.ItemRestDistance(_restDistance, seconds);
                }

                return DragEndReason.None;
            }

            if (_placing.Active)
            {
                // Placed: it slides to the tile's middle instead of trailing, and a wall in the way stops it there.
                if (_sweep.Move(target, _placing.Step(target.position, seconds)))
                {
                    _placing.Stop();
                }
                else
                {
                    _placing.Tick(target.position, seconds);
                }

                return DragEndReason.None;
            }

            Vector3 tether = DragRules.TetherPoint(dragger.position, target.position, _restDistance);
            Vector3 delta = tether - target.position;
            delta.y = 0f;
            if (delta.sqrMagnitude >= 0.000001f)
            {
                _sweep.Move(target, delta);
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

            // A placing pulls it round its corners to the tile's middle and brings it to rest there; otherwise the rope trails it
            // after the dragger.
            bool placing = _placing.Active;
            Vector3 tether = placing ? _placing.Waypoint : DragRules.TetherPoint(dragger.position, body.position, _restDistance);
            body.AddForce(DragRules.ItemPullAcceleration(placing ? Vector3.zero : _draggerVelocity, tether - body.position,
                body.linearVelocity), ForceMode.Acceleration);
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
    }
}
