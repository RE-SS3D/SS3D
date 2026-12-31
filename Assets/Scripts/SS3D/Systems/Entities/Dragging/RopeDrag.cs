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
    /// so the dragger's arm can reach toward it. Furniture is moved by its transform, and its rope reels in until it follows
    /// close behind the dragger (<see cref="DragRules.FurnitureHoldDistance"/>). A placing (<see cref="Place"/>) takes the target
    /// to a tile's middle instead, round the dragger if it must, and stretches the rope to leave it there until the dragger walks
    /// off; then it reels in again.
    /// </para>
    /// </summary>
    public sealed class RopeDrag
    {
        /// <summary>On a rope slacker than this, m, a long piece turns no further.</summary>
        private const float SwingRoom = 0.2f;

        private readonly bool _onPhysics;

        /// <summary>Rope length, set when the drag starts (<see cref="DragRules.RestDistance"/>) and reeled in from there.</summary>
        private float _restDistance;
        private float _breakOverSeconds;

        /// <summary>The solid colliders' box, captured when the drag starts.</summary>
        private readonly DeckSweep _sweep = new();

        /// <summary>The way the dragger walked, which furniture follows round a corner.</summary>
        private readonly DragTrail _trail = new();

        /// <summary>How a long piece on wheels comes round to the pull.</summary>
        private readonly DragSwing _swing = new();

        /// <summary>For how long something has all but stopped the furniture.</summary>
        private float _heldSeconds;

        /// <summary>Whether the target can go straight to a point, asked by the trail.</summary>
        private System.Func<Vector3, bool> _open;

        /// <summary>How fast the dragger goes: an item is pulled at their speed, and a placed target held until they walk off.</summary>
        private readonly DraggerPace _pace = new();

        /// <summary>A placing under way (<see cref="Place"/>): the target goes to a tile's middle instead of trailing.</summary>
        private readonly DragPlacing _placing = new();

        /// <summary>After a placing the rope keeps its length, so the target stays put, until the dragger walks off.</summary>
        private bool _holdLength;

        /// <summary>
        /// <paramref name="onPhysics"/>: an item, a rigidbody pulled along by force (<see cref="Pull"/>) and reeled in to
        /// a hand's length. Otherwise furniture, which this moves through its transform, on the deck.
        /// </summary>
        public RopeDrag(bool onPhysics = false) => _onPhysics = onPhysics;

        /// <summary>
        /// Starts a drag of <paramref name="target"/> by <paramref name="dragger"/>: takes the rope's length from how far
        /// apart they are and the sweep box from the target's colliders. The target is at rest here, so those colliders'
        /// bounds are in step with its transform. With <paramref name="turns"/> it swings its nearer end toward the pull.
        /// </summary>
        public void Begin(Transform target, Transform dragger, bool turns = false)
        {
            _breakOverSeconds = 0f;
            Vector3 apart = target.position - dragger.position;
            apart.y = 0f;
            // On physics the rope starts as long as the item is far and reels in (Advance); physics keeps it out of walls.
            _restDistance = _onPhysics ? apart.magnitude : DragRules.RestDistance(isBody: false, apart.magnitude);
            _pace.Reset();
            _placing.Stop();
            _holdLength = false;
            if (_onPhysics)
            {
                _sweep.Clear();
            }
            else
            {
                _sweep.Capture(target, turns);
                _heldSeconds = 0f;
                _swing.Begin(target.eulerAngles.y, -apart);
                _trail.Begin(target.position, dragger.position);
                _open = point => _sweep.IsOpen(target, point);
            }
        }

        /// <summary>Forgets the running drag (the target was let go).</summary>
        public void End()
        {
            _breakOverSeconds = 0f;
            _pace.Reset();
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
            _holdLength = true;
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

            _pace.Watch(dragger.position, seconds);
            if (_onPhysics)
            {
                // The rigidbody is pulled in Pull, every physics step; here the rope reels in.
                // Friction leaves a placed item a few centimetres short of the middle, so that counts as there.
                _placing.Tick(target.position, seconds, DragPlaceRules.NothingToDoDistance);
                _holdLength &= _placing.Active || !_pace.WalkingOff;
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

                _trail.Begin(target.position, dragger.position);
                _swing.Begin(target.eulerAngles.y, dragger.position - target.position);
                return DragEndReason.None;
            }

            Trail(target, dragger, seconds);
            return DragEndReason.None;
        }

        /// <summary>
        /// Furniture follows close behind: the rope reels in to where its near side is just behind the dragger's hand, never shorter,
        /// or they would stand inside it. A placed one stays where it was put until they walk off.
        /// </summary>
        private void Trail(Transform target, Transform dragger, float seconds)
        {
            _trail.Watch(dragger.position);
            Vector3 toward = _trail.Next(target.position, dragger.position, _open, out float length) - target.position;
            toward.y = 0f;
            _holdLength &= !_pace.WalkingOff;
            float hold = DragRules.FurnitureHoldDistance(_sweep.Reach(target, toward));
            if (!_holdLength)
            {
                _restDistance = DragRules.ReelIn(_restDistance, hold, seconds);
            }

            _restDistance = Mathf.Max(_restDistance, hold);
            float late = length - _restDistance;
            _sweep.Squeeze(target, late > DragRules.SqueezeLag && _heldSeconds > DragRules.SqueezeSeconds);
            Vector3 delta = Vector3.ClampMagnitude(toward, Mathf.Min(late, DragRules.FurnitureCatchUpSpeed * seconds));
            if (late < 0.001f || delta.sqrMagnitude < 0.000001f)
            {
                // Its end comes no nearer to a dragger who stepped back to it.
                if (late < -SwingRoom)
                {
                    _swing.Settle(target.eulerAngles.y);
                }

                Swing(target, seconds);
                return;
            }

            // Slides along a wall it is pulled into at an angle, so a door frame doesn't catch it and snag the drag.
            Vector3 from = target.position;
            if (SlideStops(target, delta) && !_sweep.Sidestep(target, toward, delta.magnitude) && _sweep.TrySqueeze(target, toward)
                && SlideStops(target, delta))
            {
                _sweep.Sidestep(target, toward, delta.magnitude);
            }

            _sweep.EaseOut(target, toward, delta.magnitude);

            bool held = (target.position - from).sqrMagnitude < delta.sqrMagnitude * 0.25f;
            _heldSeconds = held ? _heldSeconds + seconds : 0f;

            if (_sweep.Turns)
            {
                // Held up in a bend, it lines up with where the dragger is, so its end swings on into the way out.
                _swing.Pull(target.eulerAngles.y, held ? dragger.position - target.position : toward);
                Swing(target, seconds);
            }
        }

        /// <summary>Slides it by <paramref name="delta"/>; true when something all but stopped it dead.</summary>
        private bool SlideStops(Transform target, Vector3 delta)
        {
            Vector3 from = target.position;
            return _sweep.Slide(target, delta) && (target.position - from).sqrMagnitude < delta.sqrMagnitude * 0.1f;
        }

        /// <summary>A long piece turns on, on a slack rope too, so it comes to rest instead of stopping dead.</summary>
        private void Swing(Transform target, float seconds)
        {
            if (_sweep.Turns && !_sweep.Turn(target, Quaternion.Euler(0f, _swing.Step(target.eulerAngles.y, seconds), 0f)))
            {
                _swing.Stop();
            }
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
            body.AddForce(DragRules.ItemPullAcceleration(placing ? Vector3.zero : _pace.Velocity, tether - body.position,
                body.linearVelocity), ForceMode.Acceleration);
        }

        private DragEndReason EvaluateEnd(Transform target, Transform dragger, float seconds)
        {
            bool draggerGone = dragger == null;
            Vector3 apart = draggerGone ? Vector3.zero : dragger.position - target.position;
            apart.y = 0f;
            return DragRules.EvaluateEnd(new DragEndInputs
            {
                DraggerGone = draggerGone,
                DraggerCanAct = draggerGone || DragRules.CanDraggerAct(dragger),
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
