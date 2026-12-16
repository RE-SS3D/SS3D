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
            List<ActionClipPose> samples = Sample(rig, take, left, withBody, SampleTimes(take), out string[] boneNames, out Vector3 pivot);
            Vector3 reach = Vector3.zero;
            foreach (ActionClipPose sample in samples)
            {
                reach += sample.Hand - pivot;
            }

            reach = reach.sqrMagnitude > 1e-8f ? reach.normalized : Vector3.forward;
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
        /// put back to the take. Null when the arm holds a bone the take does not.
        /// </summary>
        public static ActionClipPose PoseFromTake(ProceduralRig rig, HumanoidAction take, ActionClipArm arm, float takeTime, float clipTime)
        {
            bool withBody = arm.IndexOf(rig.Spine != null ? rig.Spine.name : string.Empty) >= 0;
            List<ActionClipPose> one = Sample(rig, take, arm.Left, withBody, new List<float> { takeTime }, out string[] names, out _);
            if (one.Count == 0 || names.Length != arm.BoneNames.Count)
            {
                return null;
            }

            ActionClipPose pose = one[0];
            pose.Time = clipTime;
            return pose;
        }

        /// <summary>
        /// The take at each of <paramref name="times"/> as a whole-arm pose; <paramref name="pivot"/> the shoulder joint's mean place. The bones are
        /// the arm's but its upper arm and forearm, then the spine and chest when <paramref name="withBody"/>.
        /// </summary>
        internal static List<ActionClipPose> Sample(ProceduralRig rig, HumanoidAction take, bool left, bool withBody, List<float> times,
            out string[] boneNames, out Vector3 pivot)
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
            List<ActionClipPose> samples = new();
            pivot = Vector3.zero;
            foreach (float time in times)
            {
                rig.ApplyPose(curve.PoseAt(time));
                Vector3 wrist = hand.position;
                Vector3 elbow = chain.Lower.position;
                Quaternion handWorld = hand.rotation;
                Quaternion[] rotations = new Quaternion[bones.Count];
                for (int b = 0; b < rotations.Length; b++)
                {
                    rotations[b] = bones[b].localRotation;
                }

                // The solve rolls the arm its own way: the hand's turn is what holds it as the take does on that arm.
                chain.Solve(wrist, elbow - chain.Upper.position);
                if (handIndex >= 0)
                {
                    rotations[handIndex] = Quaternion.Inverse(hand.parent.rotation) * handWorld;
                }

                Quaternion toAnchor = Quaternion.Inverse(anchor.rotation);
                pivot += toAnchor * (chain.Upper.position - anchor.position) / scale;
                samples.Add(new ActionClipPose
                {
                    Time = time,
                    Hand = toAnchor * (wrist - anchor.position) / scale,
                    Elbow = toAnchor * (elbow - anchor.position) / scale,
                    Rotations = rotations,
                });
            }

            pivot /= Mathf.Max(1, samples.Count);
            return samples;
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
            ActionCurve curve = CurveOf(samples, keys, boneNames, pivot, reach, out ActionCurve elbows);
            Quaternion[] rotations = new Quaternion[boneNames.Length];
            int worst = 0;
            float worstError = 0f;
            for (int i = 0; i < samples.Count; i++)
            {
                ActionClipPose sample = samples[i];
                curve.Evaluate(sample.Time, rotations, out Vector3 handDistance, out Quaternion handTurn);
                elbows.Evaluate(sample.Time, Array.Empty<Quaternion>(), out Vector3 elbowDistance, out Quaternion elbowTurn);
                Vector3 hand = ActionClipArc.Decode(handTurn, handDistance.x, pivot, reach);
                Vector3 elbow = ActionClipArc.Decode(elbowTurn, elbowDistance.x, pivot, reach);
                float error = Mathf.Max(Vector3.Distance(hand, sample.Hand) / PositionTolerance,
                    Vector3.Distance(elbow, sample.Elbow) / (PositionTolerance * 2f));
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
            out ActionCurve elbows)
        {
            float[] times = new float[keys.Count];
            HumanoidKeyPose[] poses = new HumanoidKeyPose[keys.Count];
            HumanoidKeyPose[] elbowPoses = new HumanoidKeyPose[keys.Count];
            for (int k = 0; k < keys.Count; k++)
            {
                ActionClipPose key = samples[keys[k]];
                times[k] = key.Time;
                ActionClipArc.Encode(key.Hand, pivot, reach, out Quaternion handTurn, out float handDistance);
                ActionClipArc.Encode(key.Elbow, pivot, reach, out Quaternion elbowTurn, out float elbowDistance);
                poses[k] = new HumanoidKeyPose("Conversion", new Vector3(handDistance, 0f, 0f), handTurn, boneNames, key.Rotations);
                elbowPoses[k] = new HumanoidKeyPose("Conversion", new Vector3(elbowDistance, 0f, 0f), elbowTurn, Array.Empty<string>(),
                    Array.Empty<Quaternion>());
            }

            elbows = new ActionCurve(times, elbowPoses);
            return new ActionCurve(times, poses);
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
