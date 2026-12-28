using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// An <see cref="ActionClip"/> ready to play on one body (mirrored for the other hand): each arm's tracks as smooth curves
    /// (<see cref="ActionCurve"/>; PATH's and ELBOW's hips channels carry their point as a swing about the shoulder,
    /// <see cref="ActionClipArc"/>), each eased by its own keys, and the arm's bones on the rig.
    /// <see cref="Pose"/> writes the arm: the shoulder's, hand's and fingers' turns, then the upper arm and forearm solved onto
    /// the wrist, bending toward the elbow point. Made again when the clip is edited (<see cref="ActionClip.Version"/>).
    /// </summary>
    internal sealed class PreparedClip
    {
        private static readonly Quaternion[] NoRotations = Array.Empty<Quaternion>();

        /// <summary>One track's curve: its keys' times, how each eases on to the next (and a custom ease's handles), and its bones (indices into the arm's).</summary>
        internal sealed class Track
        {
            public ActionCurve Curve;
            public float[] Times;
            public ActionClipEase[] Eases;
            public Vector4[] Handles;
            public int[] Bones;
            public Quaternion[] Rotations;
        }

        internal sealed class Arm
        {
            public TwoBoneChain Chain;
            /// <summary>The bone the arm hangs from: the frame the wrist and elbow are kept in.</summary>
            public Transform Anchor;
            /// <summary>The bones the turn tracks turn (null where the rig has none), in the clip arm's order.</summary>
            public Transform[] Bones;
            public Track Path;
            public Track Elbow;
            public Track[] Turns;
            /// <summary>Every bone's turn at the last sample, in <see cref="Bones"/> order.</summary>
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

        /// <summary><paramref name="clip"/> on <paramref name="rig"/>, mirrored when <paramref name="mirrored"/>; null when an arm cannot play (a track without keys).</summary>
        public static PreparedClip Prepare(ProceduralRig rig, Transform[] upper, ActionClip clip, bool mirrored)
        {
            List<Arm> arms = new();
            foreach (ActionClipArm source in clip.Arms)
            {
                if (!source.Playable)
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

                Track path = null;
                Track elbow = null;
                List<Track> turns = new();
                foreach (ActionClipTrack track in source.Tracks)
                {
                    switch (track.Channel)
                    {
                        case ActionClipChannel.Path:
                            path = PointTrack(track, KeyPoints(rig, anchor, track, mirrored), pivot, reach, clip.Name);
                            break;
                        case ActionClipChannel.Elbow:
                            elbow = SideTrack(track, KeyPoints(rig, anchor, track, mirrored), reach, clip.Name);
                            break;
                        default:
                            turns.Add(TurnTrack(rig, bones, names, track, mirrored, clip.Name));
                            break;
                    }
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

                Quaternion[] scratch = new Quaternion[count];
                for (int b = 0; b < count; b++)
                {
                    scratch[b] = bones[b] != null ? bones[b].localRotation : Quaternion.identity;
                }

                arms.Add(new Arm
                {
                    Chain = chain,
                    Anchor = anchor,
                    Bones = bones,
                    Path = path,
                    Elbow = elbow,
                    Turns = turns.ToArray(),
                    Scratch = scratch,
                    Pivot = pivot,
                    Reach = reach,
                    Moved = moved.ToArray(),
                    Stance = new Quaternion[moved.Count],
                    UpperIndex = upperIndex,
                });
            }

            return new PreparedClip { Source = clip, Version = clip.Version, Mirrored = mirrored, Arms = arms.ToArray() };
        }

        /// <summary>Where <paramref name="path"/>'s keys put the wrist at <paramref name="time"/>, unmirrored.</summary>
        internal static Vector3 PointAt(ActionClipTrack path, Vector3 pivot, Vector3 reach, float time)
        {
            Vector3[] points = new Vector3[path.Keys.Count];
            for (int k = 0; k < points.Length; k++)
            {
                points[k] = path.Keys[k].Point;
            }

            return SamplePoint(PointTrack(path, points, pivot, reach, "Path"), time, pivot, reach);
        }

        /// <summary>A point track's keys' values, mirrored onto the other side when <paramref name="mirrored"/>.</summary>
        private static Vector3[] KeyPoints(ProceduralRig rig, Transform anchor, ActionClipTrack track, bool mirrored)
        {
            Vector3[] points = new Vector3[track.Keys.Count];
            for (int k = 0; k < points.Length; k++)
            {
                points[k] = track.Keys[k].Point;
                if (mirrored)
                {
                    Quaternion unused = Quaternion.identity;
                    rig.MirrorInBone(anchor, ref points[k], ref unused);
                }
            }

            return points;
        }

        /// <summary>PATH: each key's point as a swing about the shoulder, in the hips channels.</summary>
        private static Track PointTrack(ActionClipTrack track, Vector3[] points, Vector3 pivot, Vector3 reach, string name)
        {
            Track prepared = NewTrack(track, Array.Empty<int>());
            HumanoidKeyPose[] poses = new HumanoidKeyPose[points.Length];
            for (int k = 0; k < points.Length; k++)
            {
                ActionClipArc.Encode(points[k], pivot, reach, out Quaternion turn, out float distance);
                poses[k] = new HumanoidKeyPose(name, new Vector3(distance, 0f, 0f), turn, Array.Empty<string>(), NoRotations);
            }

            prepared.Curve = new ActionCurve(prepared.Times, poses, clamped: true);
            return prepared;
        }

        /// <summary>ELBOW: each key's side as degrees about the reach, in the hips channels, each the short way round from the last.</summary>
        private static Track SideTrack(ActionClipTrack track, Vector3[] sides, Vector3 reach, string name)
        {
            Track prepared = NewTrack(track, Array.Empty<int>());
            HumanoidKeyPose[] poses = new HumanoidKeyPose[sides.Length];
            float angle = 0f;
            for (int k = 0; k < sides.Length; k++)
            {
                angle = ActionClipElbow.Angle(angle, sides[k], reach);
                poses[k] = new HumanoidKeyPose(name, new Vector3(angle, 0f, 0f), Quaternion.identity, Array.Empty<string>(), NoRotations);
            }

            prepared.Curve = new ActionCurve(prepared.Times, poses, clamped: true);
            return prepared;
        }

        /// <summary>A turn track: each key's bones' turns (mirrored onto the other side's bones when <paramref name="mirrored"/>).</summary>
        private static Track TurnTrack(ProceduralRig rig, Transform[] bones, string[] names, ActionClipTrack track, bool mirrored, string name)
        {
            int count = track.Bones.Count;
            int[] armBones = new int[count];
            string[] trackNames = new string[count];
            for (int i = 0; i < count; i++)
            {
                armBones[i] = track.Bones[i];
                trackNames[i] = names[armBones[i]];
            }

            int keys = track.Keys.Count;
            Track prepared = NewTrack(track, armBones);
            HumanoidKeyPose[] poses = new HumanoidKeyPose[keys];
            for (int k = 0; k < keys; k++)
            {
                ActionClipKey key = track.Keys[k];
                Quaternion[] rotations = new Quaternion[count];
                for (int i = 0; i < count; i++)
                {
                    Quaternion rotation = i < key.Rotations.Length ? key.Rotations[i] : Quaternion.identity;
                    Transform bone = bones[armBones[i]];
                    rotations[i] = mirrored && bone != null ? rig.MirrorLocalRotation(bone, rotation) : rotation;
                }

                poses[k] = new HumanoidKeyPose(name, Vector3.zero, Quaternion.identity, trackNames, rotations);
            }

            prepared.Curve = new ActionCurve(prepared.Times, poses, clamped: true);
            return prepared;
        }

        private static Track NewTrack(ActionClipTrack track, int[] bones)
        {
            int keys = track.Keys.Count;
            Track prepared = new()
            {
                Times = new float[keys],
                Eases = new ActionClipEase[keys],
                Handles = new Vector4[keys],
                Bones = bones,
                Rotations = new Quaternion[bones.Length],
            };

            for (int k = 0; k < keys; k++)
            {
                prepared.Times[k] = track.Keys[k].Time;
                prepared.Eases[k] = track.Keys[k].Ease;
                prepared.Handles[k] = track.Keys[k].Handles;
            }

            return prepared;
        }

        /// <summary>
        /// Puts the arms' forearms as <paramref name="standing"/> has them, mirrored with the clip. A clip keys the hand's turn on
        /// the forearm but not the forearm's roll, which <see cref="Pose"/> keeps from the body under it: over a take that moves
        /// nothing, this holds the hand as it was keyed, walking or standing, in either hand.
        /// </summary>
        public void SetForearms(ProceduralRig rig, HumanoidKeyPose standing)
        {
            foreach (Arm arm in Arms)
            {
                Transform forearm = arm.Chain.Lower;
                string name = Mirrored ? ProceduralRig.MirrorName(forearm.name) : forearm.name;
                for (int i = 0; standing != null && i < standing.BoneCount; i++)
                {
                    if (standing.GetBoneName(i) == name)
                    {
                        Quaternion local = standing.GetLocalRotation(i);
                        forearm.localRotation = Mirrored ? rig.MirrorLocalRotation(forearm, local) : local;
                        break;
                    }
                }
            }
        }

        /// <summary>The clip keys <paramref name="bone"/>'s turn, so a mirrored clip has turned it over already.</summary>
        public bool Turns(Transform bone)
        {
            foreach (Arm arm in Arms)
            {
                if (Array.IndexOf(arm.Bones, bone) >= 0)
                {
                    return true;
                }
            }

            return false;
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
                Sample(arm, time, out Vector3 hand, out Vector3 side);
                for (int b = 0; b < arm.Bones.Length; b++)
                {
                    if (arm.Bones[b] != null)
                    {
                        arm.Bones[b].localRotation = arm.Scratch[b];
                    }
                }

                Transform anchor = arm.Anchor;
                Vector3 wrist = anchor.position + (anchor.rotation * (hand * scale));
                // The elbow to its side of the line from where the shoulder is now.
                Vector3 line = Quaternion.Inverse(anchor.rotation) * (wrist - arm.Chain.Upper.position);
                arm.Chain.Solve(wrist, anchor.rotation * ActionClipElbow.Bend(side, line, arm.Reach));
            }
        }

        /// <summary>
        /// Writes the neck and head the last <see cref="Pose"/> sampled over the pose the body has now, by <paramref name="weight"/>.
        /// </summary>
        public void PoseHead(ProceduralRig rig, float weight)
        {
            foreach (Arm arm in Arms)
            {
                for (int b = 0; b < arm.Bones.Length; b++)
                {
                    Transform bone = arm.Bones[b];
                    if (bone != null && (bone == rig.Neck || bone == rig.Head))
                    {
                        bone.localRotation = Quaternion.Slerp(bone.localRotation, arm.Scratch[b], weight);
                    }
                }
            }
        }

        /// <summary>Where an arm's wrist and elbow point are at <paramref name="time"/>, in its anchor's frame at rest size.</summary>
        public void Sample(int armIndex, float time, out Vector3 hand, out Vector3 elbow)
        {
            Arm arm = Arms[armIndex];
            Sample(arm, time, out hand, out Vector3 side);
            elbow = ActionClipElbow.Aim(side, hand, arm.Pivot, arm.Reach);
        }

        private static void Sample(Arm arm, float time, out Vector3 hand, out Vector3 side)
        {
            hand = SamplePoint(arm.Path, time, arm.Pivot, arm.Reach);
            arm.Elbow.Curve.Evaluate(Eased(arm.Elbow, time), NoRotations, out Vector3 angle, out _);
            side = ActionClipElbow.SideAt(angle.x, arm.Reach);
            foreach (Track turn in arm.Turns)
            {
                turn.Curve.Evaluate(Eased(turn, time), turn.Rotations, out _, out _);
                for (int i = 0; i < turn.Bones.Length; i++)
                {
                    arm.Scratch[turn.Bones[i]] = turn.Rotations[i];
                }
            }
        }

        private static Vector3 SamplePoint(Track track, float time, Vector3 pivot, Vector3 reach)
        {
            track.Curve.Evaluate(Eased(track, time), NoRotations, out Vector3 distance, out Quaternion turn);
            return ActionClipArc.Decode(turn, distance.x, pivot, reach);
        }

        /// <summary>The time on the track's smooth curve shown at <paramref name="time"/>: each stretch between keys run by its first key's ease.</summary>
        private static float Eased(Track track, float time)
        {
            float[] times = track.Times;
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
            return span > 1e-6f ? times[i] + (ActionClipEasing.Apply(track.Eases[i], track.Handles[i], (time - times[i]) / span) * span) : time;
        }
    }
}
