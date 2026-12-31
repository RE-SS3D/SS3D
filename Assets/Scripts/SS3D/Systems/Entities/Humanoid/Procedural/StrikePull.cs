using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// A swing's pull: the arm carries the striking end from the take's path toward the target, from where the take puts it at
    /// contact. A weapon's end is pulled at most <see cref="ProceduralBodySettings.MaxStrikePull"/>. A punch's fist is put on the
    /// target, the take as its path, the torso leaning and the legs bending for what the arm cannot reach and the fist turned onto
    /// the punch's line (the owner, 2026-12-08: "make it so the hand extend to where you are punching correctly with IK").
    /// </summary>
    internal sealed class StrikePull
    {
        /// <summary>The most the punch's aim turns the fist from the wrist the swing gives it, degrees.</summary>
        private const float MaxFistWristTurn = 30f;

        /// <summary>How fast the bow a punch needs may change, degrees per second.</summary>
        private const float MaxBowRate = 480f;

        // At contact, in the frame of the bone the swinging arm hangs from: the striking end and the shoulder. A swing moves only
        // its arm, so that bone is where the body's own pose puts it, and the contact holds however the torso turns.
        private Vector3 _strikeTipInAnchor;
        private Vector3 _shoulderInAnchor;
        private Vector3 _tipInHand;
        private bool _hasStrikeTip;
        private Vector3 _lunge;
        // The bow the punch leans with, degrees; NaN before its first frame.
        private float _bow = float.NaN;
        private int _lungeFrame = -1;

        /// <summary>How far this frame's punch carried the hips toward its target, world; the camera does not follow it.</summary>
        public Vector3 Lunge => _lungeFrame == Time.frameCount ? _lunge : Vector3.zero;

        /// <summary>The playing action strikes at nothing.</summary>
        public void Forget() => _hasStrikeTip = false;

        /// <summary>
        /// Where the striking end will be at contact: the action's strike pose on the arm it plays on, kept in the frame of the
        /// bone that arm hangs from (the bones still hold the last frame's pose; this frame's is written afterwards).
        /// </summary>
        public void Predict(ProceduralFrame frame, ActionPlayer actions)
        {
            PreparedAction action = actions.Current;
            _hasStrikeTip = false;
            if (!action.HasMark)
            {
                return;
            }

            ProceduralRig rig = frame.Rig;
            TwoBoneChain arm = action.Mirrored ? rig.ArmLeft : rig.ArmRight;
            _tipInHand = StrikeTipInHand(frame, arm.End, action.Mirrored);
            Quaternion[] pose = action.Scratch;
            action.Curve.Evaluate(action.Mark, pose, out _, out _);
            frame.Bones.RestoreHips(frame.Root, rig);
            Transform[] upper = frame.Bones.Upper;
            int[] channels = actions.ArmOnly ? action.ArmChannels : action.Channels;
            for (int b = 0; b < upper.Length; b++)
            {
                int channel = channels[b];
                if (channel >= 0)
                {
                    upper[b].localRotation = pose[channel];
                }
            }

            actions.CurrentClip(frame)?.Pose(rig, action.Mark);
            Transform anchor = Anchor(frame, arm, action.Mirrored);
            Quaternion toAnchor = Quaternion.Inverse(anchor.rotation);
            _strikeTipInAnchor = toAnchor * (arm.End.TransformPoint(_tipInHand) - anchor.position);
            _shoulderInAnchor = toAnchor * (arm.Upper.position - anchor.position);
            _hasStrikeTip = true;
            _bow = float.NaN;
        }

        /// <summary>
        /// From the windup's start to contact the arm carries the striking end toward the target, then lets it go over the
        /// follow-through (a punch's by the time its take is back at rest). A weapon's hand keeps its turn, so the held weapon
        /// moves with it; a punch is put on the target (<see cref="Punch"/>).
        /// </summary>
        public void Apply(ProceduralFrame frame, ActionPlayer actions, float dt)
        {
            PreparedAction action = actions.Current;
            ProceduralBodySettings body = frame.Body;
            // A held frame is being edited (the viewer): it shows its keys.
            if (action == null || !_hasStrikeTip || !frame.Combat.HasActionTarget || !float.IsNaN(actions.HeldTime))
            {
                return;
            }

            float time = actions.Clock;
            float strike = action.Mark;
            float recovery = actions.IsPunch
                ? Mathf.Clamp(action.Source.BlendOutStart - strike, 0.05f, body.StrikePullRecoverySeconds)
                : body.StrikePullRecoverySeconds;
            // A punch draws its fist back before it goes in.
            float drawn = actions.IsPunch ? strike * body.PunchDrawShare : 0f;
            float weight = time < strike
                ? ProceduralMath.SmoothStep(drawn, strike, time)
                : 1f - ProceduralMath.SmoothStep(strike, strike + recovery, time);
            weight *= actions.Ownership;
            float draw = drawn > 0f && time < strike
                ? ProceduralMath.SmoothStep(0f, drawn, time) * (1f - ProceduralMath.SmoothStep(drawn, strike, time)) * body.PunchDrawBack
                : 0f;
            if (weight <= 0.001f && (drawn <= 0f || time >= strike))
            {
                return;
            }

            ProceduralRig rig = frame.Rig;
            TwoBoneChain arm = action.Mirrored ? rig.ArmLeft : rig.ArmRight;
            Transform anchor = Anchor(frame, arm, action.Mirrored);
            Vector3 offset = frame.Combat.ActionTarget - (anchor.position + (anchor.rotation * _strikeTipInAnchor));
            if (actions.IsPunch)
            {
                // The bow and the crouch have further to go than the fist's part of the windup leaves time for.
                float lunge = time < strike ? ProceduralMath.SmoothStep(0f, strike, time) * actions.Ownership : weight;
                Punch(frame, actions, arm, anchor, offset, weight, lunge, draw, dt);
                return;
            }

            if (body.MaxStrikePull <= 0f)
            {
                return;
            }

            Quaternion hand = arm.End.rotation;
            arm.Shift(arm.End.position + (Vector3.ClampMagnitude(offset, body.MaxStrikePull) * weight));
            arm.End.rotation = hand;
        }

        public void DrawDebug(ProceduralFrame frame, ActionPlayer actions)
        {
            PreparedAction action = actions.Current;
            if (action == null || !_hasStrikeTip || !frame.Combat.HasActionTarget)
            {
                return;
            }

            Transform anchor = Anchor(frame, action.Mirrored ? frame.Rig.ArmLeft : frame.Rig.ArmRight, action.Mirrored);
            Vector3 target = frame.Combat.ActionTarget;
            Vector3 tip = anchor.position + (anchor.rotation * _strikeTipInAnchor);
            ProceduralDebugLines.Cross(target, 0.05f, Color.red);
            ProceduralDebugLines.Cross(tip, 0.04f, new Color(1f, 0.6f, 0.2f));
            ProceduralDebugLines.Add(tip, target, new Color(1f, 0.6f, 0.2f));
        }

        /// <summary>
        /// Puts the fist on the target: the take's path carried by <paramref name="weight"/> of <paramref name="offset"/> (from
        /// where the take strikes to the target), stopping on the target where the take reaches on past it. The torso bows forward
        /// from the spine as far as the arm still cannot reach (<see cref="ProceduralBodySettings.MaxPunchLean"/>), and the hips
        /// sink toward what is left (<see cref="ProceduralBodySettings.MaxPunchCrouch"/>, the feet staying put). Both are worked out
        /// for the target itself and come in with <paramref name="weight"/> over the whole windup: worked out for the fist's place
        /// each frame, they were nothing until it outran the arm and then came all at once, a frame before the strike. The fist turns
        /// from the take's line onto the punch's, and the punch's variation turns the elbow about that line and rolls the fist.
        /// </summary>
        private void Punch(ProceduralFrame frame, ActionPlayer actions, TwoBoneChain arm, Transform anchor, Vector3 offset, float weight,
            float lunge, float draw, float dt)
        {
            ProceduralBodySettings body = frame.Body;
            PunchVariation variation = actions.Punch;
            Transform hand = arm.End;
            Quaternion handRotation = hand.rotation;
            Vector3 target = frame.Combat.ActionTarget;
            Vector3 tipOffWrist = hand.TransformPoint(_tipInHand) - hand.position;
            Vector3 takeLine = anchor.rotation * (_strikeTipInAnchor - _shoulderInAnchor);
            Vector3 punchLine = target - arm.Upper.position;
            Vector3 along = punchLine.sqrMagnitude > 1e-6f ? punchLine.normalized : frame.Root.forward;
            Vector3 goalTip = hand.position + tipOffWrist + (offset * weight);
            goalTip -= along * (Mathf.Max(0f, Vector3.Dot(goalTip - target, along)) + (draw * frame.Rig.BodyScale));

            Quaternion ontoLine = Quaternion.FromToRotation(takeLine, punchLine);
            Quaternion turn = Quaternion.AngleAxis(variation.FistRoll * weight, along) * Quaternion.Slerp(Quaternion.identity, ontoLine, weight);
            Vector3 goal = goalTip - (turn * tipOffWrist);
            float armReach = arm.Length * ReachSolver.ReachArmExtension;
            Vector3 strikeGoal = target - (Quaternion.AngleAxis(variation.FistRoll, along) * ontoLine * tipOffWrist);
            LungeToward(frame, arm, strikeGoal, armReach, lunge, dt);

            Quaternion wrist = hand.localRotation;
            // Shifted from the pose the swing left: solving it afresh lays the upper arm on a pole and rolls it over.
            arm.Shift(goal);
            float side = actions.Current.Mirrored ? -1f : 1f;
            Vector3 elbowAxis = arm.End.position - arm.Upper.position;
            arm.Upper.rotation = Quaternion.AngleAxis(variation.ElbowFlare * weight * side, elbowAxis) * arm.Upper.rotation;
            hand.rotation = turn * handRotation;
            // A fist pulled short folds the elbow, not the wrist.
            hand.localRotation = Quaternion.RotateTowards(wrist, hand.localRotation, MaxFistWristTurn);
        }

        /// <summary>
        /// <paramref name="weight"/> of the bow and the crouch that bring <paramref name="goal"/> within reach. The crouch is what
        /// the whole bow leaves, so the two add up to the reach at full weight.
        /// </summary>
        private void LungeToward(ProceduralFrame frame, TwoBoneChain arm, Vector3 goal, float armReach, float weight, float dt)
        {
            Transform spine = frame.Rig.Spine;
            Quaternion upright = spine.rotation;
            Vector3 heading = goal - spine.position;
            heading.y = 0f;
            Vector3 axis = Vector3.Cross(Vector3.up, heading.sqrMagnitude > 1e-4f ? heading.normalized : frame.Root.forward);
            float needed = BowToward(spine.position, arm.Upper.position, axis, goal, armReach, frame.Body.MaxPunchLean);
            // At arm's length the bow needed goes from all of it to none as the take brings the shoulder forward, within a frame.
            _bow = float.IsNaN(_bow) ? needed : Mathf.MoveTowards(_bow, needed, MaxBowRate * dt);
            Quaternion bowed = spine.rotation = Quaternion.AngleAxis(_bow, axis) * upright;
            // Seated, the hips are the seat's.
            Vector3 sink = frame.State.Seated ? Vector3.zero : ReachSolver.MissingReach(arm, goal, armReach, frame.Body.MaxPunchCrouch);
            spine.rotation = Quaternion.Slerp(upright, bowed, weight);
            _lunge = sink * weight;
            _lungeFrame = Time.frameCount;
            ReachSolver.MoveHipsKeepingFeet(frame, _lunge);
        }

        /// <summary>
        /// The degrees the torso bows forward at <paramref name="pivot"/>, the spine, about <paramref name="axis"/>, the level line
        /// across the way to <paramref name="goal"/>: the least that bring the shoulder within <paramref name="armReach"/> of it, up
        /// to <paramref name="maxDegrees"/>; when no bow in that range reaches, those that bring the shoulder nearest. None for a
        /// goal that bowing brings no nearer (above the shoulder).
        /// </summary>
        private static float BowToward(Vector3 pivot, Vector3 upper, Vector3 axis, Vector3 goal, float armReach, float maxDegrees)
        {
            Vector3 shoulder = upper - pivot;
            if (maxDegrees <= 0.01f || Vector3.Distance(upper, goal) <= armReach)
            {
                return 0f;
            }

            float DistanceAt(float degrees) => Vector3.Distance(pivot + (Quaternion.AngleAxis(degrees, axis) * shoulder), goal);

            // The shoulder sweeps an arc, so its distance falls to one nearest bow and rises after it.
            float low = 0f;
            float high = maxDegrees;
            for (int i = 0; i < 24; i++)
            {
                float a = Mathf.Lerp(low, high, 1f / 3f);
                float b = Mathf.Lerp(low, high, 2f / 3f);
                if (DistanceAt(a) <= DistanceAt(b))
                {
                    high = b;
                }
                else
                {
                    low = a;
                }
            }

            float nearest = (low + high) * 0.5f;
            float bow = nearest;
            if (DistanceAt(nearest) <= armReach)
            {
                // The least bow that reaches lies before the nearest one, where the distance only falls.
                low = 0f;
                high = nearest;
                for (int i = 0; i < 16; i++)
                {
                    float mid = (low + high) * 0.5f;
                    if (DistanceAt(mid) > armReach)
                    {
                        low = mid;
                    }
                    else
                    {
                        high = mid;
                    }
                }

                bow = high;
            }

            return bow > 0.01f ? bow : 0f;
        }

        /// <summary>The bone the swinging arm hangs from (above its shoulder), or the root.</summary>
        private static Transform Anchor(ProceduralFrame frame, TwoBoneChain arm, bool left)
        {
            Transform shoulder = left ? frame.Rig.ShoulderLeft : frame.Rig.ShoulderRight;
            Transform anchor = (shoulder != null ? shoulder : arm.Upper).parent;
            return anchor != null ? anchor : frame.Root;
        }

        /// <summary>The striking end in the hand's space: the held weapon's far end, or the middle knuckle for a fist.</summary>
        private static Vector3 StrikeTipInHand(ProceduralFrame frame, Transform hand, bool left)
        {
            if (frame.Combat.StrikePoint != null)
            {
                return hand.InverseTransformPoint(frame.Combat.StrikePoint.position);
            }

            IReadOnlyList<Transform[]> fingers = left ? frame.Rig.FingersLeft : frame.Rig.FingersRight;
            return fingers.Count > 1 ? hand.InverseTransformPoint(fingers[1][0].position) : Vector3.zero;
        }
    }
}
