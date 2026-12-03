using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>A swing's pull: the arm carries the striking end toward the target, where the capture would put it at contact.</summary>
    internal sealed class StrikePull
    {
        private Vector3 _strikeTipRoot;
        private bool _hasStrikeTip;

        /// <summary>The playing action strikes at nothing.</summary>
        public void Forget() => _hasStrikeTip = false;

        /// <summary>
        /// Where the striking end will be at contact, in root space: the action's strike pose on the upper body, on the
        /// hips the body has now (the bones still hold the last frame's pose; this frame's is written afterwards).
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
            Vector3 tipInHand = StrikeTipInHand(frame, arm.End, action.Mirrored);
            Quaternion[] pose = action.Scratch;
            action.Curve.Evaluate(action.Mark, pose, out _, out _);
            frame.Bones.RestoreHips(frame.Root, rig);
            Transform[] upper = frame.Bones.Upper;
            for (int b = 0; b < upper.Length; b++)
            {
                int channel = action.Channels[b];
                if (channel >= 0)
                {
                    upper[b].localRotation = pose[channel];
                }
            }

            _strikeTipRoot = rig.ToRootSpace(arm.End.TransformPoint(tipInHand));
            _hasStrikeTip = true;
        }

        /// <summary>
        /// From the windup's start to contact the arm carries the striking end toward the target, by at most
        /// <see cref="ProceduralBodySettings.MaxStrikePull"/>, then lets it go over the follow-through. The hand keeps its
        /// turn, so the held weapon moves with it.
        /// </summary>
        public void Apply(ProceduralFrame frame, ActionPlayer actions)
        {
            PreparedAction action = actions.Current;
            ProceduralBodySettings body = frame.Body;
            if (action == null || !_hasStrikeTip || !frame.Combat.HasActionTarget || body.MaxStrikePull <= 0f)
            {
                return;
            }

            float time = actions.Clock;
            float strike = action.Mark;
            float weight = time < strike
                ? ProceduralMath.SmoothStep(0f, strike, time)
                : 1f - ProceduralMath.SmoothStep(strike, strike + body.StrikePullRecoverySeconds, time);
            weight *= actions.Ownership;
            if (weight <= 0.001f)
            {
                return;
            }

            ProceduralRig rig = frame.Rig;
            Vector3 offset = Vector3.ClampMagnitude(rig.ToRootSpace(frame.Combat.ActionTarget) - _strikeTipRoot, body.MaxStrikePull);
            TwoBoneChain arm = action.Mirrored ? rig.ArmLeft : rig.ArmRight;
            Quaternion hand = arm.End.rotation;
            arm.Solve(arm.End.position + (frame.Root.rotation * (offset * weight)), arm.Lower.position - arm.Upper.position);
            arm.End.rotation = hand;
        }

        public void DrawDebug(ProceduralFrame frame, ActionPlayer actions)
        {
            if (actions.Current == null || !_hasStrikeTip || !frame.Combat.HasActionTarget)
            {
                return;
            }

            Vector3 target = frame.Combat.ActionTarget;
            Vector3 tip = frame.Root.TransformPoint(_strikeTipRoot);
            ProceduralDebugLines.Cross(target, 0.05f, Color.red);
            ProceduralDebugLines.Cross(tip, 0.04f, new Color(1f, 0.6f, 0.2f));
            ProceduralDebugLines.Add(tip, target, new Color(1f, 0.6f, 0.2f));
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
