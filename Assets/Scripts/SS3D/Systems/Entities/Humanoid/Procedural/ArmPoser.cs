using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>The walking arms: shoulders, arm swing, elbows, wrists and finger curl over the stance pose, on springs.</summary>
    internal sealed class ArmPoser
    {
        private SecondOrderFloat _armSwing;
        private SecondOrderFloat _elbowLeft;
        private SecondOrderFloat _elbowRight;
        private SecondOrderFloat _wristLeft;
        private SecondOrderFloat _wristRight;
        /// <summary>The arms' own forward speed, which trails the body's.</summary>
        private SecondOrderFloat _armSpeed;

        /// <summary>Settles the springs at rest (first frame, teleports).</summary>
        public void Reset()
        {
            _armSwing.Reset(0f);
            _elbowLeft.Reset(0f);
            _elbowRight.Reset(0f);
            _wristLeft.Reset(0f);
            _wristRight.Reset(0f);
            _armSpeed.Reset(0f);
        }

        /// <summary>
        /// Shoulders, then arms: the swing follows the legs through a spring (a little behind, overshooting at each end),
        /// the forearm trails it, and the arms spread out from the stance pose, clear of the body's sides. An arm the stance
        /// holds, or one an action holds (<paramref name="leftOwnership"/> of the left arm, <paramref name="rightOwnership"/> of the
        /// right: a swing holds only its own), does not swing. <paramref name="openHand"/> takes that share of the stance's grip
        /// curl off both hands (an empty hand reaching for an interaction, which Harm would otherwise close into a fist).
        /// </summary>
        public void Pose(ProceduralFrame frame, StanceMixer stances, float leftOwnership, float rightOwnership, float openHand, float dt)
        {
            ProceduralBodySettings body = frame.Body;
            ProceduralRig rig = frame.Rig;
            Transform root = frame.Root;
            GaitGenerator gait = frame.Gait;
            float moveBlend = frame.Blends.MoveBlend;
            float chestPitch = frame.Blends.Posture.ChestPitch;
            float runBlend = gait.RunBlend;
            Vector3 forward = root.forward;
            float leftAhead = Vector3.Dot(gait.Left.Point - root.position, forward);
            float rightAhead = Vector3.Dot(gait.Right.Point - root.position, forward);
            float perMetre = Mathf.Lerp(body.WalkArmSwingPerMetre, body.RunArmSwingPerMetre, runBlend);
            float max = Mathf.Lerp(body.WalkMaxArmSwing, body.RunMaxArmSwing, runBlend);
            // A baked cycle's share of the pose swings, bends and carries the arms by itself.
            float giveWay = 1f - (stances.CycleShare * body.CycleTakesOver);
            float target = moveBlend * giveWay * Mathf.Clamp((rightAhead - leftAhead) * perMetre, -max, max);
            float swing = _armSwing.Update(target, dt, body.ArmSwingSpring);

            float flex = moveBlend * giveWay * Mathf.Lerp(body.WalkElbowFlex, body.RunElbowFlex, runBlend);
            float leftFlex = _elbowLeft.Update(flex + (Mathf.Max(0f, swing) * body.ForwardSwingElbowFlex), dt, body.ElbowSpring);
            float rightFlex = _elbowRight.Update(flex + (Mathf.Max(0f, -swing) * body.ForwardSwingElbowFlex), dt, body.ElbowSpring);
            float spread = Mathf.Lerp(body.IdleArmSpread, giveWay * Mathf.Lerp(body.WalkArmSpread, body.RunArmSpread, runBlend), moveBlend);
            float flare = moveBlend * giveWay * Mathf.Lerp(body.WalkElbowFlare, body.RunElbowFlare, runBlend);
            // Running, each forearm comes across the body as its arm swings forward.
            float cross = moveBlend * giveWay * runBlend * body.RunCrossBody;
            float leftCross = cross * Mathf.Clamp01(swing / Mathf.Max(1f, max));
            float rightCross = cross * Mathf.Clamp01(-swing / Mathf.Max(1f, max));

            float breath = frame.Blends.Breath(body);
            // Moving, both arms swing about one hang, wherever the stance holds them. A chest pitched forward by the
            // posture carries them back with it, so they take that back too.
            float armHang = Mathf.Lerp(body.WalkArmHang, body.RunArmHang, runBlend);
            float hangLeft = (moveBlend * giveWay * (armHang - frame.Measure.ArmHangLeft)) + chestPitch;
            float hangRight = (moveBlend * giveWay * (armHang - frame.Measure.ArmHangRight)) + chestPitch;
            // The arms keep the speed the body had: they run on forward as it stops and hang back as it sets off.
            float bodySpeed = Vector3.Dot(frame.Motion.Velocity, forward);
            float carried = (_armSpeed.Update(bodySpeed, dt, body.ArmCarrySpring) - bodySpeed) * body.ArmCarryPerSpeed;
            carried *= body.ArmCarryMax / Mathf.Max(0.01f, body.ArmCarryMax + Mathf.Abs(carried));
            hangLeft += carried;
            hangRight += carried;
            // An action holds the arms it plays: no walking swing on them.
            float freeLeft = stances.ArmFreeLeft * (1f - leftOwnership);
            float freeRight = stances.ArmFreeRight * (1f - rightOwnership);
            PoseShoulder(root, rig.ShoulderLeft, swing * body.ShoulderSwingShare * freeLeft, -breath * body.BreathShoulderLift);
            PoseShoulder(root, rig.ShoulderRight, swing * body.ShoulderSwingShare * freeRight, breath * body.BreathShoulderLift);
            PoseArm(root, rig.ArmLeft, (swing + hangLeft) * freeLeft, Mathf.Max(0f, leftFlex) * freeLeft, -spread * freeLeft,
                -(flare + leftCross) * freeLeft);
            PoseArm(root, rig.ArmRight, (-swing + hangRight) * freeRight, Mathf.Max(0f, rightFlex) * freeRight, spread * freeRight,
                (flare + rightCross) * freeRight);

            float droop = Mathf.Lerp(body.IdleWristDroop, Mathf.Lerp(body.WalkWristDroop, body.RunWristDroop, runBlend), moveBlend);
            float curl = Mathf.Lerp(body.IdleFingerCurl, Mathf.Lerp(body.WalkFingerCurl, body.RunFingerCurl, runBlend), moveBlend);
            float keepGrip = 1f - Mathf.Clamp01(openHand);
            PoseHand(frame, rig.ArmLeft.End, rig.FingersLeft, swing + hangLeft, ref _wristLeft, droop * freeLeft, freeLeft,
                Mathf.Lerp(stances.GripCurlLeft * keepGrip, curl, freeLeft), dt);
            PoseHand(frame, rig.ArmRight.End, rig.FingersRight, -swing + hangRight, ref _wristRight, droop * freeRight, freeRight,
                Mathf.Lerp(stances.GripCurlRight * keepGrip, curl, freeRight), dt);
        }

        /// <summary>Turns the shoulder girdle about the vertical (with the arms) and lifts it about the forward axis (breath).</summary>
        private static void PoseShoulder(Transform root, Transform shoulder, float yaw, float lift)
        {
            shoulder.rotation = Quaternion.AngleAxis(yaw, Vector3.up)
                * Quaternion.AngleAxis(lift, root.forward)
                * shoulder.rotation;
        }

        /// <summary>
        /// Positive <paramref name="swing"/> carries the hand forward. Positive <paramref name="towardRight"/> turns the
        /// arm toward the body's right (outward for the right arm, inward for the left). <paramref name="roll"/> turns the
        /// arm about its own length; positive rolls a right arm inward (its bent forearm toward the body's left), so the
        /// left arm passes it negative.
        /// </summary>
        private static void PoseArm(Transform root, TwoBoneChain arm, float swing, float flex, float towardRight, float roll)
        {
            arm.Upper.rotation = Quaternion.AngleAxis(-swing, root.right)
                * Quaternion.AngleAxis(towardRight, root.forward)
                * arm.Upper.rotation;
            arm.Flex(flex);
            Vector3 along = arm.Lower.position - arm.Upper.position;
            arm.Upper.rotation = Quaternion.AngleAxis(roll, along) * arm.Upper.rotation;
        }

        /// <summary>
        /// The hand at the wrist: it hangs <paramref name="droop"/> forward of the pose's and trails the arm's swing
        /// (<paramref name="armSwing"/>, degrees forward) through a spring, by <paramref name="lagShare"/> of the lag (a
        /// gripping hand does not flop). The fingers curl <paramref name="curl"/> more at each joint.
        /// </summary>
        private static void PoseHand(ProceduralFrame frame, Transform hand, IReadOnlyList<Transform[]> fingers, float armSwing,
            ref SecondOrderFloat wrist, float droop, float lagShare, float curl, float dt)
        {
            ProceduralBodySettings body = frame.Body;
            float lag = lagShare * Mathf.Clamp(wrist.Update(armSwing, dt, body.WristSpring) - armSwing, -body.MaxWristLag, body.MaxWristLag);
            hand.rotation = Quaternion.AngleAxis(-(droop + lag), frame.Root.right) * hand.rotation;

            if (!frame.Fingers || Mathf.Abs(curl) < 0.01f)
            {
                return;
            }

            for (int i = 0; i < fingers.Count; i++)
            {
                Transform[] joints = fingers[i];
                // About the finger's own bend plane, so it curls further the way the pose already bends it.
                Vector3 handDirection = joints[0].position - hand.position;
                Vector3 fingerDirection = joints[joints.Length - 1].position - joints[0].position;
                Vector3 axis = Vector3.Cross(handDirection, fingerDirection);
                if (axis.sqrMagnitude < 1e-8f)
                {
                    continue;
                }

                for (int j = 0; j < joints.Length; j++)
                {
                    joints[j].rotation = Quaternion.AngleAxis(curl, axis) * joints[j].rotation;
                }
            }
        }
    }
}
