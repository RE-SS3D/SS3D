using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The hips: the stance pose's, with the gait's crouch, bob and sway, the turn toward where the feet face, the standing
    /// weight shift, sunk far enough for a leading leg to reach, on a spring.
    /// </summary>
    internal sealed class PelvisPoser
    {
        /// <summary>Seconds the bob and sway take to join the stride clock again after it was moved.</summary>
        private const float ClockJumpSeconds = 0.2f;

        /// <summary>A stride clock this far (a share of the stride) from where its rate takes it was moved.</summary>
        private const float ClockJump = 0.01f;

        private JumpFade _stepWave;
        private JumpFade _strideWave;
        private float _phase;
        private float _reachDrop;
        private float _reachDropSmoothing;
        private SecondOrderFloat _hipsWeight;
        /// <summary>The way the feet face on average, in the world, as the hips follow it.</summary>
        private float _feetYaw;
        private float _feetYawSpeed;

        /// <summary>Settles the springs where the body is now (first frame, teleports).</summary>
        public void Reset(float rootYaw, float hipsHeight)
        {
            _feetYaw = rootYaw;
            _feetYawSpeed = 0f;
            _hipsWeight.Reset(hipsHeight);
            _stepWave.Reset();
            _strideWave.Reset();
        }

        /// <summary>The moving grid under the body turned it, or a drop took it down (<see cref="ClimbLayer.TakesDrop"/>).</summary>
        public void Carry(in GridShift shift)
        {
            _feetYaw += shift.Degrees;
            _hipsWeight.Carry(shift.Point(Vector3.zero).y);
        }

        /// <summary>Places and turns the hips; returns the pelvis yaw so the spine can counter it.</summary>
        public float Place(ProceduralFrame frame, StanceMixer stances, LimpModel limp, LegPoser legs, float dt)
        {
            ProceduralBodySettings body = frame.Body;
            ProceduralRig rig = frame.Rig;
            Transform root = frame.Root;
            GaitGenerator gait = frame.Gait;
            float moveBlend = frame.Blends.MoveBlend;
            float idleTime = frame.Blends.IdleTime;
            float runBlend = gait.RunBlend;
            float midStance = 1f - (gait.DutyFactor * 0.5f);
            // A catch-up or first step moves the stride clock at once; the hips cross over to where it went.
            bool clockMoved = ClockMoved(gait, dt);
            float stepWave = _stepWave.Step(Mathf.Cos(2f * Mathf.PI * 2f * (gait.Phase - midStance)), clockMoved, ClockJumpSeconds, dt);
            float strideWave = _strideWave.Step(Mathf.Cos(2f * Mathf.PI * (gait.Phase - midStance)), clockMoved, ClockJumpSeconds, dt);

            // A baked cycle's share of the pose bobs, sways, rolls and turns its hips by itself.
            float giveWay = 1f - (stances.CycleShare * body.CycleTakesOver);
            float crouch = moveBlend * Mathf.Lerp(body.WalkCrouch, body.RunCrouch, runBlend);
            float bob = moveBlend * giveWay * Mathf.Lerp(body.WalkBob, -body.RunBob, runBlend) * stepWave;
            float sway = -moveBlend * giveWay * Mathf.Lerp(body.WalkSway, body.RunSway, runBlend) * strideWave;

            Vector3 forward = root.forward;
            Vector3 right = root.right;
            float leftAhead = Vector3.Dot(gait.Left.Point - root.position, forward);
            float rightAhead = Vector3.Dot(gait.Right.Point - root.position, forward);
            // A staggered stance (a fighting stance's lead foot) already turns its hips: only stagger beyond the
            // stance's own turns the pelvis.
            float stanceStagger = (frame.Measure.Left.AnkleRoot.z - frame.Measure.Right.AnkleRoot.z) * (1f - moveBlend);
            float yaw = giveWay * Mathf.Clamp((leftAhead - rightAhead - stanceStagger) * body.PelvisYawPerMetre, -body.MaxPelvisYaw, body.MaxPelvisYaw);
            float roll = giveWay * body.PelvisRoll * (gait.Left.StrideArc - gait.Right.StrideArc);
            // The hips turn partway toward where the feet face, so in a turn they trail behind the planted feet. Not
            // behind a snap: the feet were taken round at once, and hips left behind would cross the legs.
            _feetYaw += gait.SnapTurned;
            _feetYaw = Mathf.SmoothDampAngle(_feetYaw, Mathf.LerpAngle(gait.Left.Yaw, gait.Right.Yaw, 0.5f), ref _feetYawSpeed,
                Mathf.Max(0.01f, body.PelvisFollowSeconds), Mathf.Infinity, dt);
            float feetYaw = Mathf.DeltaAngle(root.eulerAngles.y, _feetYaw);
            yaw += Mathf.Clamp(feetYaw * body.PelvisFollowFeet, -body.MaxPelvisFollowFeet, body.MaxPelvisFollowFeet);

            // Standing: a slow shift of weight from foot to foot; the unweighted side's hip drops.
            float idle = 1f - moveBlend;
            float idleWave = Mathf.Sin(2f * Mathf.PI * body.IdleSwayRate * idleTime);
            sway += idle * body.IdleSway * idleWave;
            roll += idle * body.IdleSwayRoll * idleWave;

            // The stance pose's hips (with its walking poses mixed in as the body moves).
            Vector3 hipsRoot = stances.PoseHipsPosition + new Vector3(sway, bob - crouch + limp.HipsLift(frame), stances.InjuredHipsShift);
            Vector3 hips = root.TransformPoint(hipsRoot);
            hips.y += frame.Blends.FloorY - root.position.y;

            // Sink the hips when a leading foot would be out of reach (a trailing one lifts its heel instead).
            float drop = Mathf.Max(
                RequiredDrop(frame, hips, rig.LegLeft, legs.LeftAnkle, forward),
                RequiredDrop(frame, hips, rig.LegRight, legs.RightAnkle, forward));
            _reachDrop = Mathf.SmoothDamp(_reachDrop, Mathf.Min(drop, 0.25f), ref _reachDropSmoothing, 0.04f, Mathf.Infinity, dt);
            hips.y -= _reachDrop;
            // Weight: the spring may dip below what the legs need (the knees give), never rise above it.
            hips.y = Mathf.Min(_hipsWeight.Update(hips.y, dt, body.HipsWeightSpring), hips.y);

            Quaternion rotation = Quaternion.AngleAxis(yaw - (frame.Measure.PelvisYaw * frame.Blends.SquareUp), Vector3.up)
                * Quaternion.AngleAxis(roll, forward)
                * Quaternion.AngleAxis(frame.Blends.Posture.Hips, right)
                * root.rotation * stances.PoseHipsRotation;
            rig.Hips.SetPositionAndRotation(hips, rotation);
            return yaw;
        }

        /// <summary>The gait set its stride clock this frame, rather than running it on from the last.</summary>
        private bool ClockMoved(GaitGenerator gait, float dt)
        {
            float expected = gait.IsMoving ? _phase + (gait.StrideFrequency * dt) : _phase;
            _phase = gait.Phase;
            return Mathf.Abs(Mathf.DeltaAngle(expected * 360f, gait.Phase * 360f)) > ClockJump * 360f;
        }

        /// <summary>How far the hips must sink for a leg to reach <paramref name="ankle"/> (0 when it already can).</summary>
        private static float RequiredDrop(ProceduralFrame frame, Vector3 hips, TwoBoneChain leg, Vector3 ankle, Vector3 forward)
        {
            // Thigh joint as it will sit once the hips move (the pose keeps it fixed relative to the hips).
            Vector3 thigh = hips + (leg.Upper.position - frame.Rig.Hips.position);
            Vector3 offset = ankle - thigh;
            if (Vector3.Dot(offset, forward) < 0f)
            {
                return 0f;
            }

            float reach = leg.Length * frame.Body.MaxLegExtension;
            Vector3 planar = new(offset.x, 0f, offset.z);
            float planarSq = planar.sqrMagnitude;
            if (planarSq >= reach * reach)
            {
                return 0.25f;
            }

            float allowedHeight = Mathf.Sqrt((reach * reach) - planarSq);
            return Mathf.Max(0f, -offset.y - allowedHeight);
        }
    }
}
