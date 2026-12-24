using UnityEngine;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>
    /// The turn of a long piece on wheels on the rope: one of its two ends comes round to the pull, about the upright axis. It
    /// speeds up and slows down as a thing with weight does, so a pull that changes from frame to frame, as the dragger turns or
    /// a wall holds it up, doesn't shake it. <see cref="DeckSweep.Turn"/> keeps the turn out of walls.
    /// </summary>
    public sealed class DragSwing
    {
        /// <summary>The fastest it turns, degrees a second.</summary>
        public const float MaxRate = 260f;

        /// <summary>About how long it takes to come round, s.</summary>
        public const float Seconds = 0.14f;

        /// <summary>The end that leads keeps leading until the pull is this far past square to it, degrees, or it would swing to and fro between the two.</summary>
        public const float SwitchPast = 20f;

        private float _goal;
        private float _rate;
        private bool _tailLeads;

        /// <summary>A new drag of a piece that faces <paramref name="yaw"/>: at rest, pulled toward <paramref name="pull"/>, whose nearer end leads.</summary>
        public void Begin(float yaw, Vector3 pull)
        {
            _goal = yaw;
            _rate = 0f;
            _tailLeads = Mathf.Abs(Mathf.DeltaAngle(yaw, YawOf(pull))) > 90f;
        }

        /// <summary>It is pulled toward <paramref name="pull"/> now.</summary>
        public void Pull(float yaw, Vector3 pull)
        {
            pull.y = 0f;
            if (pull.sqrMagnitude < 1e-4f)
            {
                return;
            }

            float lead = YawOf(pull) + (_tailLeads ? 180f : 0f);
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, lead)) > 90f + SwitchPast)
            {
                _tailLeads = !_tailLeads;
                lead += 180f;
            }

            _goal = lead;
        }

        /// <summary>The way it faces <paramref name="seconds"/> on. It swings on to where it was last pulled when the rope goes slack.</summary>
        public float Step(float yaw, float seconds) =>
            seconds > 0f ? Mathf.SmoothDampAngle(yaw, _goal, ref _rate, Seconds, MaxRate, seconds) : yaw;

        /// <summary>It turns no further than it takes to slow down.</summary>
        public void Settle(float yaw) => _goal = yaw + (_rate * Seconds * 0.5f);

        /// <summary>There was no room for the last <see cref="Step"/>: it stands still.</summary>
        public void Stop() => _rate = 0f;

        private static float YawOf(Vector3 way) => Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
    }
}
