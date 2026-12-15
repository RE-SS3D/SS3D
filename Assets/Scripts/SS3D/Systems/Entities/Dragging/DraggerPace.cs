using UnityEngine;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>
    /// How fast a dragger goes, planar, eased over a tenth of a second: their position arrives in network steps, and physics
    /// steps fall unevenly between frames, so measured raw it jumps, and what is dragged with it. Watched every frame by the
    /// peer that moves the target (<see cref="RopeDrag"/>, <c>BodyDraggable</c> and its <c>DragLimbLift</c>).
    /// </summary>
    public sealed class DraggerPace
    {
        private const float SmoothSeconds = 0.1f;

        private Vector3 _at;
        private bool _watching;

        /// <summary>The dragger's eased planar velocity, no faster than <see cref="DragRules.CatchUpSpeed"/>.</summary>
        public Vector3 Velocity { get; private set; }

        /// <summary>
        /// The dragger walks off, going at least <see cref="DragPlaceRules.WalkOffSpeed"/>: a rope that held what they placed
        /// reels in again.
        /// </summary>
        public bool WalkingOff => Velocity.sqrMagnitude >= DragPlaceRules.WalkOffSpeed * DragPlaceRules.WalkOffSpeed;

        /// <summary>Takes the dragger's place this frame, <paramref name="seconds"/> after the last one.</summary>
        public void Watch(Vector3 at, float seconds)
        {
            if (_watching && seconds > 0f)
            {
                Vector3 step = at - _at;
                Vector3 speed = Vector3.ClampMagnitude(new Vector3(step.x, 0f, step.z) / seconds, DragRules.CatchUpSpeed);
                Velocity = Vector3.Lerp(Velocity, speed, 1f - Mathf.Exp(-seconds / SmoothSeconds));
            }

            _at = at;
            _watching = true;
        }

        /// <summary>A new drag, or none: the next <see cref="Watch"/> starts from rest.</summary>
        public void Reset()
        {
            _watching = false;
            Velocity = Vector3.zero;
        }
    }
}
