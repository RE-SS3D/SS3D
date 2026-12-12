using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// Eiko's hold guide (HoldGuidePoses.json, from Modeler's Kit 1.4's "Hold Positions" blend): per hold, the
    /// right arm's and fingers' local rotations on SS3D's rig and the grip (the <c>hold.r</c> socket's place under
    /// <c>hand_r</c>). The rig is mirrored exactly across X, so the left arm takes each rotation mirrored, as Space
    /// Station 3D Deluxe's <c>HumanPoser</c> does. Poses are set on the bones directly, not through humanoid clips:
    /// muscle-space retargeting moved the guide's upper-arm rotations by up to 45°. In a hold the hand's grip socket
    /// moves to the hold bone's place (<see cref="Pose.GripPosition"/>), and the item's grip point, snapped onto the
    /// socket, follows it. The socket keeps its turn in the hand: the guide turns its hold bone a different way in
    /// most holds (about 95° in Soda and Briefcase), which would have the hold gizmo, drawn as the hand, show the
    /// item turned from where the hand really takes it. The Pinch is the exception (SS3D's own, not the blend's: the
    /// Soda arm with the thumb and index brought together, its hold bone between their tips, X from index tip to thumb tip),
    /// so its socket turns too. Briefcase is changed from the blend: the hand is turned 30° about
    /// the forearm so the thumb points straight ahead (things carried at the side point forward), and the grip is in
    /// the fingers' hook, up the arm and toward the body from the blend's hold bone (which sat under the fist).
    /// </summary>
    public static class HoldGuide
    {
        public sealed class Pose
        {
            /// <summary>Right-side bone names (<c>upper_arm_r</c>, <c>c_index1_r</c>…).</summary>
            public string[] Bones;

            /// <summary>Each bone's local rotation in the hold, right side.</summary>
            public Quaternion[] Rotations;

            /// <summary>The right hold bone's place in the hold (where the grip socket goes), local to <c>hand_r</c>.</summary>
            public Vector3 GripPosition;

            /// <summary>Whether the socket takes the hold bone's turn (<see cref="GripRotation"/>); only the Pinch does.</summary>
            public bool TurnsGrip;

            /// <summary>The right hold bone's turn, local to <c>hand_r</c>; used only when <see cref="TurnsGrip"/>.</summary>
            public Quaternion GripRotation = Quaternion.identity;

            /// <summary>Where <paramref name="bone"/> (a right-side name) sits in <see cref="Bones"/>, or -1 when the pose leaves it alone.</summary>
            public int IndexOf(string bone) => System.Array.IndexOf(Bones, bone);

            /// <summary>
            /// Sets a bone's local rotation (right side), adding the bone to the pose when it had none: a bone the pose leaves
            /// to the animation starts being posed by it.
            /// </summary>
            public void SetRotation(string bone, Quaternion rotation)
            {
                int index = IndexOf(bone);
                if (index < 0)
                {
                    index = Bones.Length;
                    System.Array.Resize(ref Bones, index + 1);
                    System.Array.Resize(ref Rotations, index + 1);
                    Bones[index] = bone;
                }

                Rotations[index] = rotation.normalized;
            }
        }

        [System.Serializable]
        private class BoneRotation
        {
            public string n;
            public float x, y, z, w;
        }

        [System.Serializable]
        private class Grip
        {
            // The guide also has the hold bone's turn (x, y, z, w). The socket keeps its own (see the class summary)
            // unless the pose sets turn, as the Pinch does: its bone sits between the thumb and index tips, squared to them.
            public float px, py, pz;
            public float x, y, z, w;
            public bool turn;
        }

        [System.Serializable]
        private class GuidePose
        {
            public string name;
            public BoneRotation[] bones;
            public Grip holdR;
        }

        [System.Serializable]
        private class GuideFile
        {
            public GuidePose[] poses;
        }

        /// <summary>The pose's name in the guide data.</summary>
        public static string PoseName(HoldStyle style) => HoldAnimation.StateName(style)?.ToLowerInvariant();

        /// <summary>The guide's poses by hold; holds it has no pose (or no grip) for are left out.</summary>
        public static Dictionary<HoldStyle, Pose> Parse(string json)
        {
            Dictionary<HoldStyle, Pose> poses = new();
            GuideFile file = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<GuideFile>(json);
            if (file?.poses == null)
            {
                return poses;
            }

            foreach (HoldStyle style in HoldAnimation.Posed)
            {
                foreach (GuidePose entry in file.poses)
                {
                    if (entry.name != PoseName(style) || entry.holdR == null || entry.bones == null)
                    {
                        continue;
                    }

                    Pose pose = new()
                    {
                        Bones = new string[entry.bones.Length],
                        Rotations = new Quaternion[entry.bones.Length],
                        GripPosition = new Vector3(entry.holdR.px, entry.holdR.py, entry.holdR.pz),
                        TurnsGrip = entry.holdR.turn,
                        GripRotation = entry.holdR.turn
                            ? new Quaternion(entry.holdR.x, entry.holdR.y, entry.holdR.z, entry.holdR.w).normalized
                            : Quaternion.identity,
                    };
                    for (int i = 0; i < entry.bones.Length; i++)
                    {
                        BoneRotation bone = entry.bones[i];
                        pose.Bones[i] = bone.n;
                        pose.Rotations[i] = new Quaternion(bone.x, bone.y, bone.z, bone.w).normalized;
                    }

                    poses[style] = pose;
                }
            }

            return poses;
        }

        /// <summary>
        /// The arm's bones by right-side name: <paramref name="upperArm"/>'s parent (the shoulder) and everything under
        /// it that ends in the arm's side suffix.
        /// </summary>
        public static Dictionary<string, Transform> ArmBones(Transform upperArm, bool left)
        {
            Dictionary<string, Transform> bones = new();
            if (upperArm == null)
            {
                return bones;
            }

            string suffix = left ? "_l" : "_r";
            Transform top = upperArm.parent != null ? upperArm.parent : upperArm;
            foreach (Transform bone in top.GetComponentsInChildren<Transform>(true))
            {
                if (bone.name.EndsWith(suffix, System.StringComparison.Ordinal))
                {
                    string rightName = bone.name.Substring(0, bone.name.Length - 2) + "_r";
                    bones.TryAdd(rightName, bone);
                }
            }

            return bones;
        }

        /// <summary>
        /// The bones <paramref name="pose"/> turns, in its order, null where the arm has none. Look them up once: matching
        /// names every frame is slow.
        /// </summary>
        public static Transform[] Resolve(Pose pose, IReadOnlyDictionary<string, Transform> bones)
        {
            Transform[] resolved = new Transform[pose.Bones.Length];
            for (int i = 0; i < resolved.Length; i++)
            {
                bones.TryGetValue(pose.Bones[i], out resolved[i]);
            }

            return resolved;
        }

        /// <summary>Turns the arm's bones toward <paramref name="pose"/> by <paramref name="weight"/>, mirrored for the left.</summary>
        public static void Apply(Pose pose, IReadOnlyDictionary<string, Transform> bones, bool left, float weight) =>
            Apply(pose, Resolve(pose, bones), left, weight);

        /// <summary>As the above, with the pose's bones already looked up (<see cref="Resolve"/>).</summary>
        public static void Apply(Pose pose, Transform[] bones, bool left, float weight)
        {
            for (int i = 0; i < bones.Length; i++)
            {
                Transform bone = bones[i];
                if (bone == null)
                {
                    continue;
                }

                Quaternion rotation = left ? MirrorRotation(pose.Rotations[i]) : pose.Rotations[i];
                bone.localRotation = weight >= 1f ? rotation : Quaternion.Slerp(bone.localRotation, rotation, weight);
            }
        }

        /// <summary>The right arm's hand bone: the wrist.</summary>
        public const string WristBone = "hand_r";

        /// <summary>The right arm's bones a situation turns on top of what the body does (the stance's reach, the throw's keys, the gesture's line): the upper arm, the forearm and the wrist.</summary>
        public static readonly string[] ArmTurnBones = { "upper_arm_r", "forearm_r", WristBone };

        /// <summary>The bone is one of the arm's (<see cref="ArmTurnBones"/>), which a situation turns rather than sets.</summary>
        public static bool IsArmTurnBone(string bone) => System.Array.IndexOf(ArmTurnBones, bone) >= 0;

        /// <summary>Which of a situation's pose bones <see cref="ApplySituation"/> turns.</summary>
        public enum SituationBones
        {
            All,
            /// <summary>The fingers: the arm's bones are left, for a gesture that must pose the arm first.</summary>
            Fingers,
            /// <summary>The arm's bones (upper arm, forearm, wrist) as turns: the fingers are left.</summary>
            Arm,
        }

        /// <summary>
        /// A bone's pose before a turn on top of it, so the same turn written again over a bone nothing posed again does not
        /// build up (a body that poses less often than its holds are applied, a paused viewer). Several turns in one frame
        /// stack on that pose.
        /// </summary>
        public struct TurnMemory
        {
            private Quaternion _basis;
            private Quaternion _written;
            private int _frame;
            private bool _has;

            /// <summary>The bone as it is now, as it was before the turns written last (when nothing has posed it since).</summary>
            public Quaternion Basis(Transform bone)
            {
                Quaternion current = bone.localRotation;
                return _has && current == _written ? _basis : current;
            }

            /// <summary>Turns the bone by <paramref name="turn"/> (a local rotation, composed after its own).</summary>
            public void Turn(Transform bone, Quaternion turn) => Turn(bone, turn, Time.frameCount);

            /// <summary>As <see cref="Turn(Transform, Quaternion)"/>, at a given frame (a turn at the same frame stacks on the last).</summary>
            public void Turn(Transform bone, Quaternion turn, int frame)
            {
                Quaternion current = bone.localRotation;
                if (frame != _frame)
                {
                    if (_has && current == _written)
                    {
                        current = _basis;
                    }

                    _basis = current;
                    _frame = frame;
                    _has = true;
                }

                bone.localRotation = current * turn;
                _written = bone.localRotation;
            }
        }

        /// <summary>
        /// What turned a hand's arm bones last (<see cref="TurnMemory"/> for each of <see cref="ArmTurnBones"/>), kept with the
        /// hand the situations pose.
        /// </summary>
        public sealed class ArmTurns
        {
            private readonly TurnMemory[] _memory = new TurnMemory[3];

            /// <summary>Turns <paramref name="bone"/> (the arm bone at <paramref name="index"/> of <see cref="ArmTurnBones"/>) by <paramref name="turn"/>.</summary>
            public void Turn(int index, Transform bone, Quaternion turn) => _memory[index].Turn(bone, turn);

            /// <summary>As the above, at a given frame (a turn at the same frame stacks on the last).</summary>
            public void Turn(int index, Transform bone, Quaternion turn, int frame) => _memory[index].Turn(bone, turn, frame);

            /// <summary>The arm bone at <paramref name="index"/> as it is now, as it was before the turns written last.</summary>
            public Quaternion Basis(int index, Transform bone) => _memory[index].Basis(bone);
        }

        /// <summary>
        /// Turns the arm's bones toward a hold's pose by <paramref name="weight"/> as <see cref="Apply(Pose, Transform[], bool, float)"/>
        /// does, except the arm's own (upper arm, forearm, wrist, <see cref="ArmTurnBones"/>): an item's pose in an aimed
        /// stance, a throw or a point gives those as turns on top of what the body does (the stance's reach, the throw's keys,
        /// the gesture's line), because those aim the hand and an absolute rotation would fight them. Its fingers are
        /// rotations as in a hold. <paramref name="which"/> splits the arm from the fingers, for a gesture that must pose the
        /// arm first.
        /// </summary>
        public static void ApplySituation(Pose pose, Transform[] bones, bool left, float weight, ArmTurns turns,
            SituationBones which = SituationBones.All)
        {
            weight = Mathf.Clamp01(weight);
            for (int i = 0; i < bones.Length; i++)
            {
                Transform bone = bones[i];
                if (bone == null)
                {
                    continue;
                }

                int arm = System.Array.IndexOf(ArmTurnBones, pose.Bones[i]);
                if ((arm >= 0 && which == SituationBones.Fingers) || (arm < 0 && which == SituationBones.Arm))
                {
                    continue;
                }

                Quaternion rotation = left ? MirrorRotation(pose.Rotations[i]) : pose.Rotations[i];
                if (arm >= 0)
                {
                    turns.Turn(arm, bone, Quaternion.Slerp(Quaternion.identity, rotation, weight));
                }
                else
                {
                    bone.localRotation = weight >= 1f ? rotation : Quaternion.Slerp(bone.localRotation, rotation, weight);
                }
            }
        }

        /// <summary>
        /// Where a hand's grip socket goes in <paramref name="pose"/>, <paramref name="weight"/> of the way from its rest
        /// place: the hold's grip point (mirrored for the left hand), and its turn only for a hold that turns its bone
        /// (<see cref="Pose.TurnsGrip"/>). Rest when <paramref name="pose"/> is null. Shared by the game's hold poses and
        /// the viewer's Item holds mode, so both put the socket, and so the item, in the same place.
        /// </summary>
        public static void SocketPose(Pose pose, bool left, float weight, Vector3 restPosition, Quaternion restRotation,
            out Vector3 position, out Quaternion rotation)
        {
            position = restPosition;
            rotation = restRotation;
            if (pose == null)
            {
                return;
            }

            position = Vector3.Lerp(position, left ? MirrorPosition(pose.GripPosition) : pose.GripPosition, weight);
            if (pose.TurnsGrip)
            {
                rotation = Quaternion.Slerp(rotation, left ? MirrorRotation(pose.GripRotation) : pose.GripRotation, weight);
            }
        }

        /// <summary>The right side's local position on the left (the rig mirrors across X).</summary>
        public static Vector3 MirrorPosition(Vector3 p) => new(-p.x, p.y, p.z);

        /// <summary>The right side's local rotation on the left.</summary>
        public static Quaternion MirrorRotation(Quaternion q) => new(q.x, -q.y, -q.z, q.w);
    }
}
