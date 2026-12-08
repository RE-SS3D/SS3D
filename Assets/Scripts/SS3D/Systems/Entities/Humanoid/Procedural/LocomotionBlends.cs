using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// How far into the walk or run the body is, and what follows from it: the moving posture, the square-up, the floor the
    /// hips stand on and the breath, on the clock the standing motions run on.
    /// </summary>
    internal sealed class LocomotionBlends
    {
        private float _moveBlend;
        private float _moveBlendSmoothing;
        private SpinePosture _posture;
        private float _squareUp;
        private float _floorY;
        private float _floorYSmoothing;
        private float _idleTime;

        /// <summary>0 standing, 1 walking or running.</summary>
        public float MoveBlend => _moveBlend;

        /// <summary>The moving posture this frame.</summary>
        public SpinePosture Posture => _posture;

        /// <summary>How much of the stance's twist the hips and chest give up to face the way the body moves.</summary>
        public float SquareUp => _squareUp;

        /// <summary>The smoothed floor height the hips stand on, world space.</summary>
        public float FloorY => _floorY;

        /// <summary>Seconds the body has been posed: the clock of the breath and the standing sway.</summary>
        public float IdleTime => _idleTime;

        /// <summary>Puts the floor under the hips at <paramref name="height"/> at once (a teleport, a get-up).</summary>
        public void PlaceFloor(float height) => _floorY = height;

        public void AdvanceIdle(float dt) => _idleTime += dt;

        /// <summary>The chest's breath this frame, -1 to 1, shallower while moving.</summary>
        public float Breath(ProceduralBodySettings body)
        {
            return Mathf.Sin(2f * Mathf.PI * body.BreathRate * _idleTime) * Mathf.Lerp(1f, 0.4f, _moveBlend);
        }

        /// <summary>
        /// Eases into the walk or run by the gait's speed, with the posture and square-up that go with it.
        /// <paramref name="walkCycle"/> is how much of the walking pose is the baked walk cycle (<see cref="StanceMixer.WalkCycleShare"/>),
        /// which leans and squares up by itself.
        /// </summary>
        public void Update(ProceduralFrame frame, GaitSettings gait, float limp, float combatBlend, float injuredBlend, float dt, float walkCycle = 0f)
        {
            ProceduralBodySettings body = frame.Body;
            float speed = frame.Gait.Speed;
            // A limping body walks slower (health's movement multiplier, down to 0.35 at a disabled leg) and is fully walking
            // sooner, as the game's blend tree goes by its gait input, not its speed.
            float fullMove = gait.WalkSpeed * 0.6f * Mathf.Lerp(1f, body.LimpSlowestShare, limp);
            float targetMove = frame.Gait.IsMoving ? Mathf.InverseLerp(gait.MoveThreshold, Mathf.Max(gait.MoveThreshold + 0.05f, fullMove), speed) : 0f;
            _moveBlend = Mathf.SmoothDamp(_moveBlend, targetMove, ref _moveBlendSmoothing, 0.12f, Mathf.Infinity, dt);

            float runBlend = frame.Gait.RunBlend;
            _posture = SpinePosture.Lerp(body.WalkPosture, body.RunPosture, runBlend).Scaled(_moveBlend);
            // Combat stances and the Injured stance keep their own twist and shape (their walking poses are captured); the
            // walking posture is a healthy Peaceful one.
            float peaceful = 1f - Mathf.Max(combatBlend, injuredBlend);
            _posture = _posture.Scaled(peaceful * (1f - (walkCycle * body.WalkCycleTakesOver)));
            // The square-up takes out the stance pose's twist, and the walk cycle's share of the pose has none of it.
            _squareUp = _moveBlend * body.SquareUpWhileMoving * peaceful * (1f - walkCycle);
        }

        /// <summary>
        /// The floor the hips stand on: between the feet's floor heights, so on stairs the hips rise and fall with
        /// the steps rather than with the root, which jumps a whole step at a time.
        /// </summary>
        public void TrackFloor(ProceduralFrame frame, float dt)
        {
            float left = frame.Gait.Left.Point.y;
            float right = frame.Gait.Right.Point.y;
            float floor = Mathf.Lerp((left + right) * 0.5f, Mathf.Max(left, right), frame.Body.FloorHighFootBias);
            _floorY = Mathf.SmoothDamp(_floorY, floor, ref _floorYSmoothing, frame.Body.FloorHeightSmoothing, Mathf.Infinity, dt);
        }
    }
}
