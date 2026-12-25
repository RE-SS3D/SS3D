using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>A whole hand's shape set on a key in one press, its fingers then editable one by one.</summary>
    internal enum ViewerHandPreset
    {
        /// <summary>Relaxed and a little spread: a shove's or a reach's hand.</summary>
        Open,
        /// <summary>Every finger straight and together: a flat palm.</summary>
        Flat,
        /// <summary>Curled tight, the thumb across: a punch.</summary>
        Fist,
        /// <summary>Half curled round a handle.</summary>
        Grip,
    }

    /// <summary>
    /// The clip editor's tools at the held playhead: a hand preset or how open the hand is, the hand's shape copied onto another
    /// moment, the whole pose copied and pasted, back to the take's pose there, and the wrist put so the hand lands on the target
    /// (how keys ease on to their next is the timeline's, <see cref="ViewerKeySelection.SetEase"/>). Each writes through <see cref="ViewerClipEditor.Pose"/>, so it keys only the
    /// tracks it changes where they have no key, and is one undo step.
    /// </summary>
    internal sealed class ViewerClipKeyTools
    {
        // Per finger (thumb, index, middle, ring) and joint, degrees toward the palm; and the knuckles' spread.
        private static readonly float[][] OpenCurl = { new[] { 0f, 6f, 6f }, new[] { 8f, 8f, 6f }, new[] { 10f, 10f, 6f }, new[] { 12f, 12f, 8f } };
        private static readonly float[][] FlatCurl = { new[] { 0f, 0f, 0f }, new[] { 0f, 0f, 0f }, new[] { 0f, 0f, 0f }, new[] { 0f, 0f, 0f } };
        private static readonly float[][] FistCurl = { new[] { 25f, 35f, 40f }, new[] { 85f, 95f, 70f }, new[] { 88f, 95f, 70f }, new[] { 90f, 95f, 70f } };
        private static readonly float[][] GripCurl = { new[] { 15f, 25f, 25f }, new[] { 45f, 50f, 35f }, new[] { 48f, 50f, 35f }, new[] { 50f, 50f, 35f } };

        // The knuckles' spread of an open hand, degrees.
        private const float OpenSpread = 6f;

        private readonly ViewerClipEditor _editor;
        // The fingers' turns copied off a key, by bone name, and the side of the arm they came from.
        private readonly Dictionary<string, Quaternion> _hand = new();
        private bool _handLeft;
        private ActionClipPose _copied;
        private List<string> _copiedNames;
        private bool _copiedLeft;
        // A hold's hand, turned in the frame the arm hangs from: the clip it goes onto has a forearm rolled its own way.
        private Quaternion? _copiedInAnchor;

        internal ViewerClipKeyTools(ViewerClipEditor editor)
        {
            _editor = editor;
        }

        /// <summary>A pose is on the clipboard.</summary>
        internal bool HasCopy => _copied != null;

        /// <summary>A hand's shape is on the clipboard.</summary>
        internal bool HasHandCopy => _hand.Count > 0;

        /// <summary>
        /// How open the hand is at the playhead, 0 a fist to 1 open (as the presets curl), read off its index, middle and ring
        /// fingers; -1 while the action plays or without a clip.
        /// </summary>
        internal float Openness
        {
            get
            {
                ViewerClipPose pose = _editor.Pose;
                Transform[][] fingers = Fingers(out _, out _, out _);
                ProceduralRig rig = _editor.Body != null ? _editor.Body.Rig : null;
                if (pose == null || fingers == null || rig == null)
                {
                    return -1f;
                }

                float curl = 0f;
                float fist = 0f;
                float open = 0f;
                for (int f = 1; f < fingers.Length && f < FistCurl.Length; f++)
                {
                    for (int j = 0; j < fingers[f].Length && j < FistCurl[f].Length; j++)
                    {
                        if (!pose.TryGetRotation(fingers[f][j].name, out Quaternion rotation))
                        {
                            continue;
                        }

                        curl += Quaternion.Angle(rig.RestLocalRotation(fingers[f][j]), rotation);
                        fist += FistCurl[f][j];
                        open += OpenCurl[f][j];
                    }
                }

                return fist > open ? Mathf.Clamp01((fist - curl) / (fist - open)) : 1f;
            }
        }

        /// <summary>Copies the whole pose at the playhead, every track's value.</summary>
        internal void Copy()
        {
            ViewerClipPose pose = _editor.Pose;
            if (pose == null)
            {
                _editor.Bench.Say("Hold the action to copy its pose.", ViewerStatusKind.Info);
                return;
            }

            _copied = pose.ToPose();
            _copiedNames = new List<string>(pose.Arm.BoneNames);
            _copiedLeft = pose.Arm.Left;
            _copiedInAnchor = null;
            _editor.Bench.Say($"Copied the pose at {pose.Time:0.000} s.", ViewerStatusKind.Ok);
        }

        /// <summary>
        /// The <paramref name="left"/> or right arm as the body shows it, onto both clipboards: what the item editor's COPY gives an
        /// action, whose PASTE puts that hold on the clip and PASTE HAND its fingers.
        /// </summary>
        internal void CopyShownArm(bool left)
        {
            ProceduralRig rig = _editor.Body != null ? _editor.Body.Rig : null;
            if (rig == null)
            {
                return;
            }

            TwoBoneChain chain = left ? rig.ArmLeft : rig.ArmRight;
            Transform shoulder = left ? rig.ShoulderLeft : rig.ShoulderRight;
            Transform anchor = (shoulder != null ? shoulder : chain.Upper).parent;
            List<Transform> bones = new() { chain.End };
            if (shoulder != null)
            {
                bones.Add(shoulder);
            }

            _hand.Clear();
            foreach (string finger in ViewerHandPose.Fingers)
            {
                for (int joint = 1; joint <= HumanoidBoneNames.FingerJoints; joint++)
                {
                    Transform bone = rig.FindBone(HumanoidBoneNames.FingerJoint(finger, joint, left));
                    if (bone != null)
                    {
                        bones.Add(bone);
                        _hand[bone.name] = bone.localRotation;
                    }
                }
            }

            _copiedNames = new List<string>(bones.Count);
            Quaternion[] rotations = new Quaternion[bones.Count];
            for (int b = 0; b < rotations.Length; b++)
            {
                _copiedNames.Add(bones[b].name);
                rotations[b] = bones[b].localRotation;
            }

            Quaternion toAnchor = Quaternion.Inverse(anchor.rotation);
            float scale = rig.BodyScale;
            _copied = new ActionClipPose
            {
                Hand = toAnchor * (chain.End.position - anchor.position) / scale,
                Elbow = toAnchor * (chain.Lower.position - anchor.position) / scale,
                Rotations = rotations,
            };
            _copiedInAnchor = toAnchor * chain.End.rotation;
            _copiedLeft = left;
            _handLeft = left;
        }

        /// <summary>
        /// The copied pose onto the tracks keyed at the playhead, or onto every track when none is; a hold copied off an item, onto
        /// every one of the arm's tracks.
        /// </summary>
        internal void Paste()
        {
            ViewerClipPose pose = _editor.Pose;
            ProceduralRig rig = _editor.Body != null ? _editor.Body.Rig : null;
            if (_copied == null || pose == null || rig == null)
            {
                return;
            }

            _editor.Edits.Change("a paste", () =>
            {
                HoldCopied(pose, rig);
                ActionClipPose onto = CopiedFor(pose, rig);
                if (_copiedInAnchor.HasValue && pose.Arm.Left == _copiedLeft)
                {
                    TurnHand(pose, rig, onto, _copiedInAnchor.Value);
                }

                pose.Write(onto, _copiedInAnchor.HasValue);
            });
        }

        // The bones the copy has and the arm does not yet are added to it first.
        private void HoldCopied(ViewerClipPose pose, ProceduralRig rig)
        {
            foreach (string copied in _copiedNames)
            {
                string name = pose.Arm.Left == _copiedLeft ? copied : ProceduralRig.MirrorName(copied);
                Transform bone = rig.FindBone(name);
                bool body = ActionClipTrack.ChannelOf(name) is ActionClipChannel.Torso or ActionClipChannel.Head;
                if (bone != null && (_editor.ArmIndex == 0 || !body))
                {
                    pose.Hold(bone, _editor.Body.KeyedRotation(bone));
                }
            }
        }

        // The hand turned as it was copied: the arm is solved on the body first (which the next frame poses again), so the turn at
        // the wrist is read off the forearm the clip will have.
        private void TurnHand(ViewerClipPose pose, ProceduralRig rig, ActionClipPose onto, Quaternion inAnchor)
        {
            if (!_editor.TryGetSide(out TwoBoneChain chain, out Transform shoulder, out Transform anchor))
            {
                return;
            }

            int hand = pose.Arm.IndexOf(chain.End.name);
            if (hand < 0)
            {
                return;
            }

            int girdle = shoulder != null ? pose.Arm.IndexOf(shoulder.name) : -1;
            if (girdle >= 0)
            {
                shoulder.localRotation = onto.Rotations[girdle];
            }

            float scale = rig.BodyScale;
            Vector3 wrist = anchor.position + (anchor.rotation * (onto.Hand * scale));
            Vector3 elbow = anchor.position + (anchor.rotation * (onto.Elbow * scale));
            chain.Solve(wrist, elbow - chain.Upper.position);
            chain.End.rotation = anchor.rotation * inAnchor;
            onto.Rotations[hand] = chain.End.localRotation;
        }

        /// <summary>The copied pose in this arm's bone order, by name (mirrored off the other arm); a bone it lacks stays as it is.</summary>
        private ActionClipPose CopiedFor(ViewerClipPose pose, ProceduralRig rig)
        {
            ActionClipPose onto = pose.ToPose();
            onto.Hand = _copied.Hand;
            onto.Elbow = _copied.Elbow;
            if (pose.Arm.Left != _copiedLeft && _editor.TryGetSide(out _, out _, out Transform anchor))
            {
                Quaternion unused = Quaternion.identity;
                rig.MirrorInBone(anchor, ref onto.Hand, ref unused);
                rig.MirrorInBone(anchor, ref onto.Elbow, ref unused);
            }

            for (int b = 0; b < onto.Rotations.Length; b++)
            {
                string name = pose.Arm.BoneNames[b];
                int from = _copiedNames.IndexOf(name);
                if (from >= 0)
                {
                    onto.Rotations[b] = _copied.Rotations[from];
                    continue;
                }

                from = _copiedNames.IndexOf(ProceduralRig.MirrorName(name));
                Transform bone = rig.FindBone(name);
                if (from >= 0 && bone != null)
                {
                    onto.Rotations[b] = rig.MirrorLocalRotation(bone, _copied.Rotations[from]);
                }
            }

            return onto;
        }

        /// <summary>The take's pose at the playhead (through the clip's time map) onto the tracks keyed there, or onto every track.</summary>
        internal void ResetToTake()
        {
            ActionClip clip = _editor.Clip;
            ViewerClipPose pose = _editor.Pose;
            HumanoidAction take = _editor.Stage.Take;
            ProceduralRig rig = _editor.Body != null ? _editor.Body.Rig : null;
            if (clip == null || pose == null || take == null || rig == null)
            {
                return;
            }

            float takeTime = clip.HasTiming ? clip.TakeTime(pose.Time) : pose.Time;
            ActionClipPose fresh = ActionClipConversion.PoseFromTake(rig, take, pose.Arm, takeTime, pose.Time);
            _editor.Edits.Change("a reset", () => pose.Write(fresh));
        }

        /// <summary>Moves the wrist at the playhead so the hand's hold point lands on the target's point (as shown now): keys PATH.</summary>
        internal void SnapToTarget()
        {
            ViewerClipPose pose = _editor.Pose;
            ProceduralRig rig = _editor.Body != null ? _editor.Body.Rig : null;
            if (pose == null || rig == null || !_editor.Stage.TryGetAimPoint(out Vector3 target)
                || !_editor.TryGetSide(out TwoBoneChain chain, out _, out Transform anchor))
            {
                _editor.Bench.Say("Hold the action with a target in front.", ViewerStatusKind.Info);
                return;
            }

            if (_editor.Stage.Selected.Kind == ViewerBasicActionKind.Shove)
            {
                // As the game's reach: a shove's palm stops short of the point, on the surface.
                Vector3 back = chain.Upper.position - target;
                float standoff = Coimbra.ScriptableSettings.GetOrFind<ProceduralAnimationSettings>().Body.ShoveStandoff;
                target += back.sqrMagnitude > 1e-6f ? back.normalized * standoff : Vector3.zero;
            }

            Transform hold = pose.Arm.Left ? rig.HoldLeft : rig.HoldRight;
            Vector3 offset = hold != null ? hold.position - chain.End.position : Vector3.zero;
            // Opening a can, the hand that does not hold it goes to its lid, thumb and finger to the point.
            if (_editor.Stage.Selected.Kind == ViewerBasicActionKind.Open && pose.Arm.Left && _editor.Stage.Item.TryGetLid(out Vector3 lid)
                && ViewerOpenClip.TryGetPinch(rig, true, out Vector3 pinch))
            {
                target = lid;
                offset = pinch - chain.End.position;
            }

            Vector3 wrist = target - offset;
            _editor.Edits.Change("a snap", () =>
            {
                pose.Hand = Quaternion.Inverse(anchor.rotation) * (wrist - anchor.position) / Mathf.Max(0.01f, rig.BodyScale);
            });
        }

        /// <summary>Sets the fingers at the playhead to <paramref name="preset"/>: from rest, each curled toward the palm.</summary>
        internal void ApplyPreset(ViewerHandPreset preset)
        {
            if (_editor.Pose == null)
            {
                return;
            }

            float[][] curl = preset switch
            {
                ViewerHandPreset.Flat => FlatCurl,
                ViewerHandPreset.Fist => FistCurl,
                ViewerHandPreset.Grip => GripCurl,
                _ => OpenCurl,
            };

            _editor.Edits.Change("a hand preset", () => Shape(curl, preset == ViewerHandPreset.Open ? OpenSpread : 0f));
        }

        /// <summary>
        /// The hand at the playhead from a fist (0) to open (1), every finger between the two presets' curls. The slider calls it
        /// inside its own edit, so a whole slide is one undo step.
        /// </summary>
        internal void SetOpenness(float openness)
        {
            float t = Mathf.Clamp01(openness);
            float[][] curl = new float[FistCurl.Length][];
            for (int f = 0; f < curl.Length; f++)
            {
                curl[f] = new float[FistCurl[f].Length];
                for (int j = 0; j < curl[f].Length; j++)
                {
                    curl[f][j] = Mathf.Lerp(FistCurl[f][j], OpenCurl[f][j], t);
                }
            }

            Shape(curl, OpenSpread * t);
        }

        /// <summary>Copies the fingers at the playhead (their shape, not the wrist's turn).</summary>
        internal void CopyHand()
        {
            ViewerClipPose pose = _editor.Pose;
            Transform[][] fingers = Fingers(out bool left, out _, out _);
            if (pose == null || fingers == null)
            {
                _editor.Bench.Say("Hold the action to copy its hand.", ViewerStatusKind.Info);
                return;
            }

            _hand.Clear();
            foreach (Transform[] finger in fingers)
            {
                foreach (Transform joint in finger)
                {
                    _hand[joint.name] = pose.TryGetRotation(joint.name, out Quaternion rotation) ? rotation : joint.localRotation;
                }
            }

            _handLeft = left;
            _editor.Bench.Say($"Copied the hand at {pose.Time:0.000} s.", ViewerStatusKind.Ok);
        }

        /// <summary>The copied hand's fingers onto the playhead, mirrored when it came off the other arm: keys FINGERS.</summary>
        internal void PasteHand()
        {
            ViewerClipPose pose = _editor.Pose;
            Transform[][] fingers = Fingers(out bool left, out _, out _);
            ProceduralRig rig = _editor.Body != null ? _editor.Body.Rig : null;
            if (pose == null || fingers == null || rig == null || _hand.Count == 0)
            {
                return;
            }

            _editor.Edits.Change("a hand paste", () => PasteHandOnto(pose, fingers, left, rig));
        }

        private void PasteHandOnto(ViewerClipPose pose, Transform[][] fingers, bool left, ProceduralRig rig)
        {
            foreach (Transform[] finger in fingers)
            {
                foreach (Transform joint in finger)
                {
                    if (left == _handLeft && _hand.TryGetValue(joint.name, out Quaternion same))
                    {
                        pose.Hold(joint);
                        pose.SetRotation(joint.name, same);
                    }
                    else if (left != _handLeft && _hand.TryGetValue(ProceduralRig.MirrorName(joint.name), out Quaternion partner))
                    {
                        pose.Hold(joint);
                        pose.SetRotation(joint.name, rig.MirrorLocalRotation(joint, partner));
                    }
                }
            }
        }

        /// <summary>The edited arm's fingers (thumb to ring, each knuckle out), the side, the hand's axes and its bone; null fingers without.</summary>
        private Transform[][] Fingers(out bool left, out HandAxes axes, out Transform hand)
        {
            ProceduralRig rig = _editor.Body != null ? _editor.Body.Rig : null;
            ActionClipArm arm = _editor.EditArm;
            left = arm != null && arm.Left;
            axes = default;
            hand = null;
            if (rig == null || arm == null)
            {
                return null;
            }

            axes = left ? rig.HandAxesLeft : rig.HandAxesRight;
            hand = left ? rig.ArmLeft.End : rig.ArmRight.End;
            Transform[][] fingers = left ? rig.GripFingersLeft : rig.GripFingersRight;
            return fingers != null && axes.IsValid ? fingers : null;
        }

        /// <summary>The fingers at the playhead from rest, each joint curled <paramref name="curl"/> degrees toward the palm and the knuckles spread.</summary>
        private void Shape(float[][] curl, float spread)
        {
            ViewerClipPose pose = _editor.Pose;
            ProceduralRig rig = _editor.Body != null ? _editor.Body.Rig : null;
            Transform[][] fingers = Fingers(out bool left, out HandAxes axes, out Transform hand);
            if (pose == null || rig == null || fingers == null)
            {
                return;
            }

            Vector3 palm = hand.rotation * axes.Palm;
            for (int f = 0; f < fingers.Length && f < curl.Length; f++)
            {
                Transform[] joints = fingers[f];
                foreach (Transform joint in joints)
                {
                    pose.Hold(joint);
                    joint.localRotation = rig.RestLocalRotation(joint);
                }

                if (spread > 0f && f > 0)
                {
                    float side = f == 1 ? 1f : f == 3 ? -1f : 0f;
                    joints[0].rotation = Quaternion.AngleAxis(spread * side * (left ? -1f : 1f), palm) * joints[0].rotation;
                }

                if (!Curl(joints, palm, curl[f]))
                {
                    continue;
                }

                foreach (Transform joint in joints)
                {
                    pose.SetRotation(joint.name, joint.localRotation);
                }
            }
        }

        /// <summary>
        /// Curls a finger's joints, knuckle first, by <paramref name="degrees"/> each toward <paramref name="palm"/> (world), from
        /// how they are now; false when the finger points along the palm's line.
        /// </summary>
        internal static bool Curl(Transform[] joints, Vector3 palm, float[] degrees)
        {
            Vector3 axis = Vector3.Cross((joints[joints.Length - 1].position - joints[0].position).normalized, palm);
            if (axis.sqrMagnitude < 1e-6f)
            {
                return false;
            }

            for (int j = 0; j < joints.Length && j < degrees.Length; j++)
            {
                joints[j].rotation = Quaternion.AngleAxis(degrees[j], axis) * joints[j].rotation;
            }

            return true;
        }

        /// <summary>Bends finger <paramref name="finger"/> (thumb 0 to pinky 4) at the playhead, each joint by <paramref name="degrees"/>, toward the palm: keys FINGERS.</summary>
        internal void CurlFinger(int finger, float degrees)
        {
            ViewerClipPose pose = _editor.Pose;
            ProceduralRig rig = _editor.Body != null ? _editor.Body.Rig : null;
            if (pose == null || rig == null || Mathf.Abs(degrees) < 1e-4f)
            {
                return;
            }

            bool left = pose.Arm.Left;
            HandAxes axes = left ? rig.HandAxesLeft : rig.HandAxesRight;
            Transform hand = left ? rig.ArmLeft.End : rig.ArmRight.End;
            Transform[] joints = new Transform[3];
            for (int j = 0; j < 3; j++)
            {
                joints[j] = _editor.Parts.BoneOf(ViewerClipPart.Finger, finger, j + 1);
                if (joints[j] == null || !axes.IsValid)
                {
                    return;
                }
            }

            // The joints as the clip has them here, then each bent about the line across the finger.
            foreach (Transform joint in joints)
            {
                pose.Hold(joint);
                if (pose.TryGetRotation(joint.name, out Quaternion rotation))
                {
                    joint.localRotation = rotation;
                }
            }

            Vector3 palm = hand.rotation * axes.Palm;
            Vector3 axis = Vector3.Cross((joints[2].position - joints[0].position).normalized, palm);
            if (axis.sqrMagnitude < 1e-6f)
            {
                return;
            }

            foreach (Transform joint in joints)
            {
                joint.rotation = Quaternion.AngleAxis(degrees, axis) * joint.rotation;
                pose.SetRotation(joint.name, joint.localRotation);
            }
        }
    }
}
