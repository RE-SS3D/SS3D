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

            /// <summary>A copy that can be edited without changing this one.</summary>
            public Pose Clone() => new()
            {
                Bones = (string[])Bones.Clone(),
                Rotations = (Quaternion[])Rotations.Clone(),
                GripPosition = GripPosition,
                TurnsGrip = TurnsGrip,
                GripRotation = GripRotation,
            };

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

            /// <summary>Whether two poses turn the same bones to within a hundredth of a degree and grip at the same place.</summary>
            public bool Same(Pose other)
            {
                if (other == null || Bones.Length != other.Bones.Length || TurnsGrip != other.TurnsGrip
                    || (GripPosition - other.GripPosition).sqrMagnitude > 1e-10f
                    || (TurnsGrip && Quaternion.Angle(GripRotation, other.GripRotation) > 0.01f))
                {
                    return false;
                }

                for (int i = 0; i < Bones.Length; i++)
                {
                    int match = other.IndexOf(Bones[i]);
                    if (match < 0 || Quaternion.Angle(Rotations[i], other.Rotations[match]) > 0.01f)
                    {
                        return false;
                    }
                }

                return true;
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
        /// The guide's file with <paramref name="poses"/> written over the entries of <paramref name="sourceJson"/> that share
        /// their hold's name (a hold the file lacks is added): the viewer's Item holds mode saves an edited hand pose back this
        /// way. It patches the text and nothing else: the bone list and the grip numbers of each written pose change, and
        /// every other character of the file stays (the guide's <c>holdL</c> and <c>parent</c> fields, which the game does
        /// not read but Eiko's tools may, and the digits of every number nobody edited), so a save shows in git as the
        /// edit and nothing more. The hold bone's turn the file keeps for a pose that does not use it
        /// (<see cref="Pose.TurnsGrip"/>) stays.
        /// </summary>
        public static string ToJson(string sourceJson, IReadOnlyDictionary<HoldStyle, Pose> poses)
        {
            string text = string.IsNullOrEmpty(sourceJson) ? "{\"poses\":[]}" : sourceJson;
            foreach (KeyValuePair<HoldStyle, Pose> pair in poses)
            {
                text = WritePose(text, PoseName(pair.Key), pair.Value);
            }

            return text;
        }

        private static string WritePose(string text, string name, Pose pose)
        {
            string nameToken = "\"name\":\"" + name + "\"";
            int at = text.IndexOf(nameToken, System.StringComparison.Ordinal);
            if (at < 0)
            {
                return AddPose(text, name, pose);
            }

            int open = text.LastIndexOf('{', at);
            int close = open < 0 ? -1 : MatchEnd(text, open);
            if (close < 0)
            {
                return text;
            }

            string entry = text.Substring(open, close - open + 1);
            string oldBones = ValueText(entry, "bones", '[');
            entry = ReplaceValue(entry, "bones", BonesText(pose, oldBones), '[');
            int holdOpen = entry.IndexOf("\"holdR\":{", System.StringComparison.Ordinal);
            if (holdOpen < 0)
            {
                entry = entry.Substring(0, entry.Length - 1) + ",\"holdR\":" + GripText(pose) + "}";
            }
            else
            {
                int braceAt = holdOpen + "\"holdR\":".Length;
                int braceEnd = MatchEnd(entry, braceAt);
                string grip = entry.Substring(braceAt, braceEnd - braceAt + 1);
                grip = SetNumber(grip, "px", pose.GripPosition.x);
                grip = SetNumber(grip, "py", pose.GripPosition.y);
                grip = SetNumber(grip, "pz", pose.GripPosition.z);
                if (pose.TurnsGrip)
                {
                    grip = SetNumber(grip, "x", pose.GripRotation.x);
                    grip = SetNumber(grip, "y", pose.GripRotation.y);
                    grip = SetNumber(grip, "z", pose.GripRotation.z);
                    grip = SetNumber(grip, "w", pose.GripRotation.w);
                }

                grip = SetLiteral(grip, "turn", pose.TurnsGrip ? "true" : "false", pose.TurnsGrip);
                entry = entry.Substring(0, braceAt) + grip + entry.Substring(braceEnd + 1);
            }

            return text.Substring(0, open) + entry + text.Substring(close + 1);
        }

        private static string AddPose(string text, string name, Pose pose)
        {
            int poses = text.IndexOf("\"poses\":[", System.StringComparison.Ordinal);
            if (poses < 0)
            {
                return text;
            }

            int open = poses + "\"poses\":".Length;
            int close = MatchEnd(text, open);
            if (close < 0)
            {
                return text;
            }

            bool empty = text.Substring(open + 1, close - open - 1).Trim().Length == 0;
            string entry = "{\"name\":\"" + name + "\",\"bones\":" + BonesText(pose, null) + ",\"holdR\":" + GripText(pose) + "}";
            return text.Substring(0, close) + (empty ? string.Empty : ",") + entry + text.Substring(close);
        }

        /// <summary>
        /// The pose's bone list as JSON. A bone whose rotation is the one <paramref name="oldBones"/> (the file's list) already
        /// has keeps the file's own text, digits and all; only a bone that changed, or is new, is written out.
        /// </summary>
        private static string BonesText(Pose pose, string oldBones)
        {
            Dictionary<string, string> old = new();
            if (!string.IsNullOrEmpty(oldBones))
            {
                for (int i = oldBones.IndexOf('{'); i >= 0 && i < oldBones.Length; i = oldBones.IndexOf('{', i + 1))
                {
                    int end = MatchEnd(oldBones, i);
                    if (end < 0)
                    {
                        break;
                    }

                    string bone = oldBones.Substring(i, end - i + 1);
                    BoneRotation parsed = JsonUtility.FromJson<BoneRotation>(bone);
                    if (parsed != null && !string.IsNullOrEmpty(parsed.n))
                    {
                        old[parsed.n] = bone;
                    }

                    i = end;
                }
            }

            System.Text.StringBuilder bones = new("[");
            for (int i = 0; i < pose.Bones.Length; i++)
            {
                Quaternion q = pose.Rotations[i];
                string text;
                if (old.TryGetValue(pose.Bones[i], out string kept)
                    && JsonUtility.FromJson<BoneRotation>(kept) is BoneRotation was
                    && Quaternion.Angle(new Quaternion(was.x, was.y, was.z, was.w).normalized, q) < 0.0005f)
                {
                    text = kept;
                }
                else
                {
                    text = "{\"n\":\"" + pose.Bones[i] + "\",\"x\":" + Number(q.x) + ",\"y\":" + Number(q.y) + ",\"z\":" + Number(q.z) + ",\"w\":" + Number(q.w) + "}";
                }

                bones.Append(i == 0 ? string.Empty : ",").Append(text);
            }

            return bones.Append(']').ToString();
        }

        private static string GripText(Pose pose)
        {
            Quaternion q = pose.TurnsGrip ? pose.GripRotation : Quaternion.identity;
            return "{\"px\":" + Number(pose.GripPosition.x) + ",\"py\":" + Number(pose.GripPosition.y) + ",\"pz\":" + Number(pose.GripPosition.z)
                + ",\"x\":" + Number(q.x) + ",\"y\":" + Number(q.y) + ",\"z\":" + Number(q.z) + ",\"w\":" + Number(q.w)
                + (pose.TurnsGrip ? ",\"turn\":true}" : "}");
        }

        private static string Number(float value) => value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>The index of the bracket or brace that closes the one at <paramref name="open"/> (strings skipped), or -1.</summary>
        private static int MatchEnd(string text, int open)
        {
            int depth = 0;
            bool inString = false;
            for (int i = open; i < text.Length; i++)
            {
                char c = text[i];
                if (inString)
                {
                    if (c == '\\')
                    {
                        i++;
                    }
                    else if (c == '"')
                    {
                        inString = false;
                    }

                    continue;
                }

                if (c == '"')
                {
                    inString = true;
                }
                else if (c == '{' || c == '[')
                {
                    depth++;
                }
                else if ((c == '}' || c == ']') && --depth == 0)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>The text of <paramref name="key"/>'s array or object value (starting with <paramref name="opener"/>) in a JSON object's text, or null.</summary>
        private static string ValueText(string entry, string key, char opener)
        {
            string token = "\"" + key + "\":" + opener;
            int at = entry.IndexOf(token, System.StringComparison.Ordinal);
            if (at < 0)
            {
                return null;
            }

            int open = at + token.Length - 1;
            int close = MatchEnd(entry, open);
            return close < 0 ? null : entry.Substring(open, close - open + 1);
        }

        /// <summary>Replaces the value of <paramref name="key"/> (an array or object starting with <paramref name="opener"/>) with <paramref name="value"/>; adds the key when the object lacks it.</summary>
        private static string ReplaceValue(string entry, string key, string value, char opener)
        {
            string token = "\"" + key + "\":" + opener;
            int at = entry.IndexOf(token, System.StringComparison.Ordinal);
            if (at < 0)
            {
                return entry.Substring(0, entry.Length - 1) + ",\"" + key + "\":" + value + "}";
            }

            int open = at + token.Length - 1;
            int close = MatchEnd(entry, open);
            return close < 0 ? entry : entry.Substring(0, open) + value + entry.Substring(close + 1);
        }

        /// <summary>Sets a number member of a flat JSON object's text; the member is added when the object lacks it. A value already equal to the number there keeps its digits.</summary>
        private static string SetNumber(string objectText, string key, float value)
        {
            string token = "\"" + key + "\":";
            int at = objectText.IndexOf(token, System.StringComparison.Ordinal);
            if (at < 0)
            {
                return objectText.Substring(0, objectText.Length - 1) + "," + token + Number(value) + "}";
            }

            int from = at + token.Length;
            int to = from;
            while (to < objectText.Length && objectText[to] != ',' && objectText[to] != '}')
            {
                to++;
            }

            string old = objectText.Substring(from, to - from);
            if (float.TryParse(old, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float parsed) && parsed == value)
            {
                return objectText;
            }

            return objectText.Substring(0, from) + Number(value) + objectText.Substring(to);
        }

        /// <summary>Sets a literal (true, false) member of a flat JSON object's text, adding it only when <paramref name="addIfMissing"/>.</summary>
        private static string SetLiteral(string objectText, string key, string literal, bool addIfMissing)
        {
            string token = "\"" + key + "\":";
            int at = objectText.IndexOf(token, System.StringComparison.Ordinal);
            if (at < 0)
            {
                return addIfMissing ? objectText.Substring(0, objectText.Length - 1) + "," + token + literal + "}" : objectText;
            }

            int from = at + token.Length;
            int to = from;
            while (to < objectText.Length && objectText[to] != ',' && objectText[to] != '}')
            {
                to++;
            }

            return objectText.Substring(0, from) + literal + objectText.Substring(to);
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
