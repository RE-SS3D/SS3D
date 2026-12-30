using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The spine, neck and head: the moving posture, the counter-turn to the hips, the lead into turns
    /// (<see cref="UpperBodyTurn"/>), the follow-through of a mass above the hips, the breath, and the stabilised head.
    /// </summary>
    internal sealed class TorsoPoser
    {
        private SecondOrderVector _torsoFollow;
        private Vector3 _torsoLag;
        private readonly UpperBodyTurn _upperTurn = new();
        private TurnSide _leadSide;

        /// <summary>Settles the springs where the body is now (first frame, teleports).</summary>
        public void Reset(float rootYaw, Vector3 hips)
        {
            _upperTurn.Reset(rootYaw);
            _leadSide.Reset();
            _torsoFollow.Reset(hips);
            _torsoLag = Vector3.zero;
        }

        /// <summary>The moving grid under the body took it along.</summary>
        public void Carry(in GridShift shift)
        {
            _torsoFollow.Carry(shift);
            _upperTurn.Carry(shift.Degrees);
        }

        /// <summary>
        /// The upper body as a mass on a spring above the hips: it trails their bob, sway and changes of speed, and
        /// the spine bends by how far it trails.
        /// </summary>
        public void Track(ProceduralFrame frame, float dt)
        {
            Vector3 hips = frame.Rig.Hips.position;
            Vector3 follow = _torsoFollow.Update(hips, dt, frame.Body.TorsoSpring);
            _torsoLag = Quaternion.Inverse(frame.Root.rotation) * (follow - hips);
        }

        /// <summary>
        /// Where the upper body looks into a turn: toward where the input means to go (replicated to the other peers), or,
        /// for a body no one drives, where it will face <see cref="ProceduralBodySettings.TurnLeadSeconds"/> ahead; none in
        /// a combat stance.
        /// </summary>
        public void UpdateTurnLead(ProceduralFrame frame, float combatBlend, float dt)
        {
            float rootYaw = frame.Root.eulerAngles.y;
            Vector3 intended = new(frame.State.IntendedVelocity.x, 0f, frame.State.IntendedVelocity.z);
            float lead = frame.State.HasIntent && intended.sqrMagnitude > 0.04f
                ? _leadSide.Keep(Mathf.DeltaAngle(rootYaw, Quaternion.LookRotation(intended).eulerAngles.y), frame.Motion.YawRate)
                : frame.Motion.YawRate * frame.Body.TurnLeadSeconds;
            _upperTurn.Step(rootYaw, lead * (1f - combatBlend), frame.Body, dt);
        }

        public void BendSpine(ProceduralFrame frame, LimpModel limp, float pelvisYaw)
        {
            ProceduralBodySettings body = frame.Body;
            ProceduralRig rig = frame.Rig;
            SpinePosture posture = frame.Blends.Posture;
            Vector3 forward = frame.Root.forward;
            Vector3 right = frame.Root.right;
            // Counters the hips' stride turn, and takes back the share of the stance's twist the hips no longer hold.
            float counterYaw = (-pelvisYaw * body.ChestCounterYaw)
                + ((frame.Measure.PelvisYaw - frame.Measure.ShoulderYaw) * frame.Blends.SquareUp);
            float roll = body.PelvisRoll * (frame.Gait.Left.StrideArc - frame.Gait.Right.StrideArc);

            float max = body.MaxTorsoFollow;
            float followPitch = Mathf.Clamp((_torsoLag.y * body.TorsoFlexPerMetre) + (_torsoLag.z * body.TorsoTiltPerMetre), -max, max);
            float followRoll = Mathf.Clamp(-_torsoLag.x * body.TorsoSideBendPerMetre, -max, max);
            float breath = frame.Blends.Breath(body);
            float bend = (followRoll * 0.5f) + limp.Lean(frame);

            // Each bone turns on top of the one below it.
            rig.Spine.rotation = Quaternion.AngleAxis((counterYaw * 0.4f) + _upperTurn.Spine, Vector3.up)
                * Quaternion.AngleAxis((-roll * 0.6f) + bend, forward)
                * Quaternion.AngleAxis(posture.Spine + (followPitch * 0.4f), right)
                * rig.Spine.rotation;
            rig.Chest.rotation = Quaternion.AngleAxis((counterYaw * 0.6f) + (_upperTurn.Chest - _upperTurn.Spine), Vector3.up)
                * Quaternion.AngleAxis((-roll * 0.4f) + bend, forward)
                * Quaternion.AngleAxis(posture.Chest + (followPitch * 0.6f) - (breath * body.BreathChestPitch), right)
                * rig.Chest.rotation;
            rig.Neck.rotation = Quaternion.AngleAxis(_upperTurn.Neck - _upperTurn.Chest, Vector3.up)
                * Quaternion.AngleAxis(posture.Neck, right)
                * rig.Neck.rotation;
            LimitChestTwist(frame);
        }

        /// <summary>
        /// Levels the head over the posed spine, nods it with the torso, and faces it into the turn; a whole-body action or
        /// loop holding <paramref name="wholeBodyWeight"/> of the body keeps its own head (a floor bend looks down at the floor).
        /// Seated, the seat's pose says how the head sits.
        /// </summary>
        public void StabilizeHead(ProceduralFrame frame, float wholeBodyWeight, float combatBlend)
        {
            if (frame.State.Seated)
            {
                return;
            }

            ProceduralBodySettings body = frame.Body;
            Transform head = frame.Rig.Head;
            Transform root = frame.Root;
            float free = 1f - wholeBodyWeight;
            Quaternion level = root.rotation * frame.Measure.HeadRootRotation;
            head.rotation = Quaternion.Slerp(head.rotation, level, body.HeadStabilization * free);
            float nod = Mathf.Clamp(_torsoLag.y * body.HeadNodPerMetre, -4f, 4f) * free;
            head.rotation = Quaternion.AngleAxis(nod, root.right) * head.rotation;
            // Walking and turning, the head faces the way its share of the turn lead says, whatever the chain below it does.
            float steer = free * (1f - combatBlend) * Mathf.Max(frame.Blends.MoveBlend, Mathf.InverseLerp(0f, 15f, Mathf.Abs(_upperTurn.Head)));
            if (steer > 0.001f)
            {
                Vector3 facing = head.rotation * Quaternion.Inverse(frame.Measure.HeadRootRotation) * Vector3.forward;
                float yaw = Mathf.DeltaAngle(root.eulerAngles.y, Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg);
                head.rotation = Quaternion.AngleAxis((_upperTurn.Head - yaw) * steer, Vector3.up) * head.rotation;
            }
        }

        /// <summary>Turns the spine and chest back when the shoulders would twist further from the hips than the waist allows.</summary>
        private static void LimitChestTwist(ProceduralFrame frame)
        {
            ProceduralRig rig = frame.Rig;
            float maxTwist = frame.Body.MaxChestTwist;
            float twist = Mathf.DeltaAngle(rig.AcrossYaw(rig.LegLeft.Upper, rig.LegRight.Upper), rig.AcrossYaw(rig.ArmLeft.Upper, rig.ArmRight.Upper));
            float over = twist - Mathf.Clamp(twist, -maxTwist, maxTwist);
            if (Mathf.Abs(over) < 0.01f)
            {
                return;
            }

            rig.Spine.rotation = Quaternion.AngleAxis(-over * 0.4f, Vector3.up) * rig.Spine.rotation;
            rig.Chest.rotation = Quaternion.AngleAxis(-over * 0.6f, Vector3.up) * rig.Chest.rotation;
        }
    }
}
