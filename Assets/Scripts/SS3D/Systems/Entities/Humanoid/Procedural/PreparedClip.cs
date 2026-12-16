using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// An <see cref="ActionClip"/> ready to play on one body (mirrored for the other hand): each arm's keys as smooth curves
    /// (<see cref="ActionCurve"/>, its hips channels carrying the wrist as a swing about the shoulder, <see cref="ActionClipArc"/>,
    /// a second curve the elbow) and the arm's bones on the rig.
    /// <see cref="Pose"/> writes the arm: the shoulder's, hand's and fingers' turns, then the upper arm and forearm solved onto
    /// the wrist, bending toward the elbow point. Made again when the clip is edited (<see cref="ActionClip.Version"/>).
    /// </summary>
    internal sealed class PreparedClip
    {
        private static readonly Quaternion[] NoRotations = Array.Empty<Quaternion>();

        internal sealed class Arm
        {
            public TwoBoneChain Chain;
            /// <summary>The bone the arm hangs from: the frame the wrist and elbow are kept in.</summary>
            public Transform Anchor;
            /// <summary>The bones the keys turn (null where the rig has none), in the clip arm's order.</summary>
            public Transform[] Bones;
            public ActionCurve Curve;
            public ActionCurve Elbow;
            /// <summary>The keys' times and how each moves on to the next (<see cref="ActionClipEasing"/>).</summary>
            public float[] Times;
            public ActionClipEase[] Eases;
            public Quaternion[] Scratch;
            public Vector3 Pivot;
            public Vector3 Reach;
            /// <summary>Every bone the clip moves (its own, the upper arm and the forearm), for blending against the stance.</summary>
            public Transform[] Moved;
            public Quaternion[] Stance;
            /// <summary>Per <see cref="Moved"/> bone, its index in <see cref="BodyBones.Upper"/>, or -1.</summary>
            public int[] UpperIndex;
        }

        public ActionClip Source;
        public int Version;
        public bool Mirrored;
        public Arm[] Arms;

        /// <summary><paramref name="clip"/> on <paramref name="rig"/>, mirrored when <paramref name="mirrored"/>; null when an arm has fewer than two keys.</summary>
        public static PreparedClip Prepare(ProceduralRig rig, Transform[] upper, ActionClip clip, bool mirrored)
        {
            List<Arm> arms = new();
            foreach (ActionClipArm source in clip.Arms)
            {
                if (source.Keys.Count < 2)
                {
                    return null;
                }

                bool left = source.Left ^ mirrored;
                TwoBoneChain chain = left ? rig.ArmLeft : rig.ArmRight;
                Transform shoulder = left ? rig.ShoulderLeft : rig.ShoulderRight;
                Transform anchor = (shoulder != null ? shoulder : chain.Upper).parent;
                int count = source.BoneNames.Count;
                string[] names = new string[count];
                Transform[] bones = new Transform[count];
                for (int b = 0; b < count; b++)
                {
                    names[b] = mirrored ? ProceduralRig.MirrorName(source.BoneNames[b]) : source.BoneNames[b];
                    bones[b] = rig.FindBone(names[b]);
                }

                Vector3 pivot = source.Pivot;
                Vector3 reach = source.Reach;
                if (mirrored)
                {
                    Quaternion unused = Quaternion.identity;
                    rig.MirrorInBone(anchor, ref pivot, ref unused);
                    rig.MirrorInBone(anchor, ref reach, ref unused);
                }

                int keys = source.Keys.Count;
                float[] times = new float[keys];
                ActionClipEase[] eases = new ActionClipEase[keys];
                HumanoidKeyPose[] poses = new HumanoidKeyPose[keys];
                HumanoidKeyPose[] elbows = new HumanoidKeyPose[keys];
                for (int k = 0; k < keys; k++)
                {
                    ActionClipKey key = source.Keys[k];
                    times[k] = key.Time;
                    eases[k] = key.Ease;
                    Quaternion[] rotations = new Quaternion[count];
                    Vector3 hand = key.Hand;
                    Vector3 elbow = key.Elbow;
                    for (int b = 0; b < count; b++)
                    {
                        Quaternion rotation = b < key.Rotations.Length ? key.Rotations[b] : Quaternion.identity;
                        rotations[b] = mirrored && bones[b] != null ? rig.MirrorLocalRotation(bones[b], rotation) : rotation;
                    }

                    if (mirrored)
                    {
                        Quaternion unused = Quaternion.identity;
                        rig.MirrorInBone(anchor, ref hand, ref unused);
                        rig.MirrorInBone(anchor, ref elbow, ref unused);
                    }

                    ActionClipArc.Encode(hand, pivot, reach, out Quaternion handTurn, out float handDistance);
                    ActionClipArc.Encode(elbow, pivot, reach, out Quaternion elbowTurn, out float elbowDistance);
                    poses[k] = new HumanoidKeyPose(clip.Name, new Vector3(handDistance, 0f, 0f), handTurn, names, rotations);
                    elbows[k] = new HumanoidKeyPose(clip.Name, new Vector3(elbowDistance, 0f, 0f), elbowTurn, Array.Empty<string>(), NoRotations);
                }

                List<Transform> moved = new(bones);
                moved.Add(chain.Upper);
                moved.Add(chain.Lower);
                moved.RemoveAll(bone => bone == null);
                int[] upperIndex = new int[moved.Count];
                for (int i = 0; i < upperIndex.Length; i++)
                {
                    upperIndex[i] = Array.IndexOf(upper, moved[i]);
                }

                arms.Add(new Arm
                {
                    Chain = chain,
                    Anchor = anchor,
                    Bones = bones,
                    Curve = new ActionCurve(times, poses),
                    Elbow = new ActionCurve(times, elbows),
                    Times = times,
                    Eases = eases,
                    Scratch = new Quaternion[count],
                    Pivot = pivot,
                    Reach = reach,
                    Moved = moved.ToArray(),
                    Stance = new Quaternion[moved.Count],
                    UpperIndex = upperIndex,
                });
            }

            return new PreparedClip { Source = clip, Version = clip.Version, Mirrored = mirrored, Arms = arms.ToArray() };
        }

        /// <summary>Keeps the moved bones' turns as they are now (the stance), for blending against.</summary>
        public void KeepStance()
        {
            foreach (Arm arm in Arms)
            {
                for (int i = 0; i < arm.Moved.Length; i++)
                {
                    arm.Stance[i] = arm.Moved[i].localRotation;
                }
            }
        }

        /// <summary>Writes the arms at <paramref name="time"/> over whatever pose the body has (its chest where it is now).</summary>
        public void Pose(ProceduralRig rig, float time)
        {
            float scale = rig.BodyScale;
            foreach (Arm arm in Arms)
            {
                Sample(arm, time, out Vector3 hand, out Vector3 elbow);
                for (int b = 0; b < arm.Bones.Length; b++)
                {
                    if (arm.Bones[b] != null)
                    {
                        arm.Bones[b].localRotation = arm.Scratch[b];
                    }
                }

                Transform anchor = arm.Anchor;
                Vector3 wrist = anchor.position + (anchor.rotation * (hand * scale));
                Vector3 elbowPoint = anchor.position + (anchor.rotation * (elbow * scale));
                arm.Chain.Solve(wrist, elbowPoint - arm.Chain.Upper.position);
            }
        }

        /// <summary>Where an arm's wrist and elbow point are at <paramref name="time"/>, in its anchor's frame at rest size.</summary>
        public void Sample(int armIndex, float time, out Vector3 hand, out Vector3 elbow)
        {
            Sample(Arms[armIndex], time, out hand, out elbow);
        }

        private static void Sample(Arm arm, float time, out Vector3 hand, out Vector3 elbow)
        {
            time = Eased(arm, time);
            arm.Curve.Evaluate(time, arm.Scratch, out Vector3 handDistance, out Quaternion handTurn);
            arm.Elbow.Evaluate(time, NoRotations, out Vector3 elbowDistance, out Quaternion elbowTurn);
            hand = ActionClipArc.Decode(handTurn, handDistance.x, arm.Pivot, arm.Reach);
            elbow = ActionClipArc.Decode(elbowTurn, elbowDistance.x, arm.Pivot, arm.Reach);
        }

        /// <summary>The time on the smooth curve shown at <paramref name="time"/>: each stretch between keys run by its first key's ease.</summary>
        private static float Eased(Arm arm, float time)
        {
            float[] times = arm.Times;
            int last = times.Length - 1;
            if (last < 1 || time <= times[0] || time >= times[last])
            {
                return time;
            }

            int i = 0;
            while (i < last - 1 && time >= times[i + 1])
            {
                i++;
            }

            float span = times[i + 1] - times[i];
            return span > 1e-6f ? times[i] + (ActionClipEasing.Apply(arm.Eases[i], (time - times[i]) / span) * span) : time;
        }
    }
}
