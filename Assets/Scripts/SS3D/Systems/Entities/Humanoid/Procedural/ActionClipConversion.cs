using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Makes an <see cref="ActionClip"/> from a captured take: the take is played on the rig at every frame, and each frame's
    /// wrist, elbow and arm turns are read into a pose (the hand's turn worked out after the arm is solved, so the solved arm
    /// holds the hand as the take does). The fewest keys are kept that hold the wrist within <see cref="PositionTolerance"/>, the
    /// elbow within twice that, the shoulder's and hand's turns within <see cref="AngleTolerance"/> and the fingers' within
    /// <see cref="FingerAngleTolerance"/> of the take (a fist closing in a frame needs no key for every joint): its marks and the
    /// start of its blend-out are always keys. Every track is keyed at the poses kept (<see cref="ActionClipArm.FromPoses"/>). Writes the rig; the body poses itself again on its next frame.
    /// </summary>
    internal static class ActionClipConversion
    {
        public const float SampleRate = 30f;
        // An editable clip wants few keys: the take is a 30 fps bake of a fast motion, and holding it within a centimetre keeps
        // nearly every frame. Its marks stay keys, so the strike is exact.
        public const float PositionTolerance = 0.03f;
        public const float AngleTolerance = 10f;
        public const float FingerAngleTolerance = 25f;
        public const int MaxKeys = 24;
        /// <summary>A take's elbow nearer the shoulder to wrist line than this is an arm all but straight, its side only noise (metres).</summary>
        private const float StraightElbow = 0.025f;

        /// <summary>
        /// The take's <paramref name="left"/> or right arm as a clip, with the spine and chest on its keys, on the take's timing.
        /// </summary>
        public static ActionClip Convert(ProceduralRig rig, HumanoidAction take, bool left = false, string name = null)
        {
            ActionClip clip = new(name ?? take.Name, new[] { ConvertArm(rig, take, left, true) });
            clip.TakeTiming(take);
            return clip;
        }

        /// <summary>
        /// The take's <paramref name="left"/> or right arm as a clip's arm (the torso's turns on its keys when <paramref name="withBody"/>),
        /// on the take's timing.
        /// </summary>
        public static ActionClipArm ConvertArm(ProceduralRig rig, HumanoidAction take, bool left, bool withBody)
        {
            List<ActionClipPose> samples = Sample(rig, take, left, withBody, SampleTimes(take), out string[] boneNames, out Vector3 pivot,
                out Vector3 reach);
            List<int> chosen = Reduce(take, samples, boneNames, pivot, reach);
            List<ActionClipPose> poses = new(chosen.Count);
            foreach (int index in chosen)
            {
                poses.Add(samples[index].Clone());
            }

            return ActionClipArm.FromPoses(left, boneNames, poses, pivot, reach);
        }

        /// <summary>
        /// <paramref name="arm"/>'s pose in the take at <paramref name="takeTime"/> (its bones, at <paramref name="clipTime"/>): keys
        /// put back to the take. A bone the take does not turn goes to rest.
        /// </summary>
        public static ActionClipPose PoseFromTake(ProceduralRig rig, HumanoidAction take, ActionClipArm arm, float takeTime, float clipTime)
        {
            bool withBody = arm.IndexOf(rig.Spine != null ? rig.Spine.name : string.Empty) >= 0
                || arm.IndexOf(rig.Chest != null ? rig.Chest.name : string.Empty) >= 0;
            // Among the take's other frames, for the elbow's side where the arm is straight.
            List<float> times = SampleTimes(take);
            int at = times.BinarySearch(takeTime);
            if (at < 0)
            {
                at = ~at;
                times.Insert(at, takeTime);
            }

            List<ActionClipPose> samples = Sample(rig, take, arm.Left, withBody, times, out string[] names, out _, out _);
            ActionClipPose pose = samples[at];
            pose.Time = clipTime;
            Quaternion[] rotations = new Quaternion[arm.BoneNames.Count];
            for (int b = 0; b < rotations.Length; b++)
            {
                int from = Array.IndexOf(names, arm.BoneNames[b]);
                Transform bone = rig.FindBone(arm.BoneNames[b]);
                rotations[b] = from >= 0 ? pose.Rotations[from] : bone != null ? rig.RestLocalRotation(bone) : Quaternion.identity;
            }

            pose.Rotations = rotations;
            return pose;
        }

        /// <summary>
        /// The take at each of <paramref name="times"/> as a whole-arm pose; <paramref name="pivot"/> the shoulder joint's mean place and
        /// <paramref name="reach"/> the wrist's mean way out from it. The bones are the arm's but its upper arm and forearm, then the
        /// spine and chest when <paramref name="withBody"/>.
        /// </summary>
        internal static List<ActionClipPose> Sample(ProceduralRig rig, HumanoidAction take, bool left, bool withBody, List<float> times,
            out string[] boneNames, out Vector3 pivot, out Vector3 reach)
        {
            TwoBoneChain chain = left ? rig.ArmLeft : rig.ArmRight;
            Transform shoulder = left ? rig.ShoulderLeft : rig.ShoulderRight;
            Transform armRoot = shoulder != null ? shoulder : chain.Upper;
            Transform anchor = armRoot.parent;
            Transform hand = chain.End;

            List<string> names = new();
            List<Transform> bones = new();
            foreach (string name in take.BoneNames)
            {
                Transform bone = rig.FindBone(name);
                bool armBone = bone != null && bone.IsChildOf(armRoot) && bone != chain.Upper && bone != chain.Lower;
                bool torso = withBody && bone != null && (bone == rig.Spine || bone == rig.Chest);
                if (armBone || torso)
                {
                    names.Add(name);
                    bones.Add(bone);
                }
            }

            boneNames = names.ToArray();
            int handIndex = bones.IndexOf(hand);
            ActionCurve curve = new(take.KeyTimes(), take.KeyPoses);
            float scale = rig.BodyScale;
            // Where the take has the wrist and the elbow at each time, for the shoulder's mean place, the arm's reach and its sides.
            Vector3[] wrists = new Vector3[times.Count];
            Vector3[] elbows = new Vector3[times.Count];
            pivot = Vector3.zero;
            for (int i = 0; i < times.Count; i++)
            {
                rig.ApplyPose(curve.PoseAt(times[i]));
                Quaternion toAnchor = Quaternion.Inverse(anchor.rotation);
                wrists[i] = toAnchor * (hand.position - anchor.position) / scale;
                elbows[i] = toAnchor * (chain.Lower.position - anchor.position) / scale;
                pivot += toAnchor * (chain.Upper.position - anchor.position) / scale;
            }

            pivot /= Mathf.Max(1, times.Count);
            reach = Vector3.zero;
            foreach (Vector3 wrist in wrists)
            {
                reach += wrist - pivot;
            }

            reach = reach.sqrMagnitude > 1e-8f ? reach.normalized : Vector3.forward;
            Vector3[] sides = Sides(wrists, elbows, pivot, reach);
            List<ActionClipPose> samples = new();
            for (int i = 0; i < times.Count; i++)
            {
                rig.ApplyPose(curve.PoseAt(times[i]));
                Vector3 wrist = hand.position;
                Quaternion handWorld = hand.rotation;
                Quaternion[] rotations = new Quaternion[bones.Count];
                for (int b = 0; b < rotations.Length; b++)
                {
                    rotations[b] = bones[b].localRotation;
                }

                // Solved as the clip plays it: the hand's turn is what holds it as the take does on that arm.
                Vector3 line = Quaternion.Inverse(anchor.rotation) * (wrist - chain.Upper.position);
                chain.Solve(wrist, anchor.rotation * ActionClipElbow.Bend(sides[i], line, reach));
                if (handIndex >= 0)
                {
                    rotations[handIndex] = Quaternion.Inverse(hand.parent.rotation) * handWorld;
                }

                samples.Add(new ActionClipPose
                {
                    Time = times[i],
                    Hand = wrists[i],
                    Elbow = ActionClipElbow.Aim(sides[i], wrists[i], pivot, reach),
                    Rotations = rotations,
                });
            }

            return samples;
        }

        /// <summary>The take's elbow side at each time; where the arm is too straight to show one, the nearest time's that does.</summary>
        private static Vector3[] Sides(Vector3[] wrists, Vector3[] elbows, Vector3 pivot, Vector3 reach)
        {
            int count = wrists.Length;
            Vector3[] sides = new Vector3[count];
            bool[] shown = new bool[count];
            for (int i = 0; i < count; i++)
            {
                shown[i] = ActionClipElbow.TrySide(elbows[i], wrists[i], pivot, reach, out sides[i], StraightElbow);
            }

            for (int i = 0; i < count; i++)
            {
                for (int away = 1; !shown[i] && away < count; away++)
                {
                    int other = i >= away && shown[i - away] ? i - away : i + away < count && shown[i + away] ? i + away : -1;
                    if (other >= 0)
                    {
                        sides[i] = sides[other];
                        break;
                    }
                }
            }

            return sides;
        }

        /// <summary>The take's frames, its marks and the start of its blend-out, in order.</summary>
        internal static List<float> SampleTimes(HumanoidAction take)
        {
            SortedSet<float> times = new();
            int frames = Mathf.Max(1, Mathf.RoundToInt(take.Length * SampleRate));
            for (int f = 0; f <= frames; f++)
            {
                times.Add(Mathf.Min(take.Length, f / SampleRate));
            }

            foreach (ActionMark mark in take.Marks)
            {
                times.Add(Mathf.Clamp(mark.Time, 0f, take.Length));
            }

            times.Add(Mathf.Clamp(take.BlendOutStart, 0f, take.Length));
            List<float> list = new();
            foreach (float time in times)
            {
                if (list.Count == 0 || time - list[list.Count - 1] > 1e-3f)
                {
                    list.Add(time);
                }
            }

            return list;
        }

        /// <summary>The indices of the samples kept: the ends, the marks, the blend-out start, then the worst-held until all are held.</summary>
        internal static List<int> Reduce(HumanoidAction take, List<ActionClipPose> samples, string[] boneNames, Vector3 pivot, Vector3 reach)
        {
            SortedSet<int> chosen = new() { 0, samples.Count - 1 };
            List<float> pinned = new() { take.BlendOutStart };
            foreach (ActionMark mark in take.Marks)
            {
                pinned.Add(mark.Time);
            }

            foreach (float time in pinned)
            {
                chosen.Add(Nearest(samples, time));
            }

            while (chosen.Count < Mathf.Min(MaxKeys, samples.Count))
            {
                List<int> keys = new(chosen);
                (int worst, float error) = WorstHeld(samples, keys, boneNames, pivot, reach);
                if (error <= 1f)
                {
                    break;
                }

                chosen.Add(worst);
            }

            return new List<int>(chosen);
        }

        /// <summary>The sample the chosen keys hold least well, and how badly (1 is at the tolerance).</summary>
        internal static (int Index, float Error) WorstHeld(List<ActionClipPose> samples, List<int> keys, string[] boneNames, Vector3 pivot, Vector3 reach)
        {
            ActionCurve curve = CurveOf(samples, keys, boneNames, pivot, reach, out ActionCurve sides);
            Quaternion[] rotations = new Quaternion[boneNames.Length];
            int worst = 0;
            float worstError = 0f;
            for (int i = 0; i < samples.Count; i++)
            {
                ActionClipPose sample = samples[i];
                curve.Evaluate(sample.Time, rotations, out Vector3 handDistance, out Quaternion handTurn);
                sides.Evaluate(sample.Time, Array.Empty<Quaternion>(), out Vector3 angle, out _);
                Vector3 hand = ActionClipArc.Decode(handTurn, handDistance.x, pivot, reach);
                ActionClipElbow.TrySide(sample.Elbow, sample.Hand, pivot, reach, out Vector3 side);
                float error = Mathf.Max(Vector3.Distance(hand, sample.Hand) / PositionTolerance,
                    Mathf.Abs(Mathf.DeltaAngle(angle.x, ActionClipElbow.Angle(angle.x, side, reach))) / AngleTolerance);
                for (int b = 0; b < rotations.Length; b++)
                {
                    float tolerance = HumanoidBoneNames.IsFingerJoint(boneNames[b]) ? FingerAngleTolerance : AngleTolerance;
                    error = Mathf.Max(error, Quaternion.Angle(rotations[b], sample.Rotations[b]) / tolerance);
                }

                if (error > worstError)
                {
                    worstError = error;
                    worst = i;
                }
            }

            return (worst, worstError);
        }

        private static ActionCurve CurveOf(List<ActionClipPose> samples, List<int> keys, string[] boneNames, Vector3 pivot, Vector3 reach,
            out ActionCurve sides)
        {
            float[] times = new float[keys.Count];
            HumanoidKeyPose[] poses = new HumanoidKeyPose[keys.Count];
            HumanoidKeyPose[] sidePoses = new HumanoidKeyPose[keys.Count];
            float angle = 0f;
            for (int k = 0; k < keys.Count; k++)
            {
                ActionClipPose key = samples[keys[k]];
                times[k] = key.Time;
                ActionClipArc.Encode(key.Hand, pivot, reach, out Quaternion handTurn, out float handDistance);
                ActionClipElbow.TrySide(key.Elbow, key.Hand, pivot, reach, out Vector3 side);
                angle = ActionClipElbow.Angle(angle, side, reach);
                poses[k] = new HumanoidKeyPose("Conversion", new Vector3(handDistance, 0f, 0f), handTurn, boneNames, key.Rotations);
                sidePoses[k] = new HumanoidKeyPose("Conversion", new Vector3(angle, 0f, 0f), Quaternion.identity, Array.Empty<string>(),
                    Array.Empty<Quaternion>());
            }

            // As the clip they become plays them.
            sides = new ActionCurve(times, sidePoses, clamped: true);
            return new ActionCurve(times, poses, clamped: true);
        }

        private static int Nearest(List<ActionClipPose> samples, float time)
        {
            int best = 0;
            for (int i = 1; i < samples.Count; i++)
            {
                if (Mathf.Abs(samples[i].Time - time) < Mathf.Abs(samples[best].Time - time))
                {
                    best = i;
                }
            }

            return best;
        }
    }
}
