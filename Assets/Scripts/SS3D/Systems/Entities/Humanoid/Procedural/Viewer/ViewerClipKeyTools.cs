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
    /// The clip editor's tools for the selected key: a hand preset or how open the hand is, the hand's shape copied onto another
    /// key, how it eases on to the next key, copy and paste (a pasted key keeps its time), back to the take's pose there, and the
    /// wrist put so the hand lands on the target. Each is one undo step.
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
        private ActionClipKey _copied;
        private int _copiedBones = -1;

        internal ViewerClipKeyTools(ViewerClipEditor editor)
        {
            _editor = editor;
        }

        /// <summary>A key is on the clipboard.</summary>
        internal bool HasCopy => _copied != null;

        /// <summary>A hand's shape is on the clipboard.</summary>
        internal bool HasHandCopy => _hand.Count > 0;

        /// <summary>
        /// How open the selected key's hand is, 0 a fist to 1 open (as the presets curl), read off its index, middle and ring
        /// fingers; -1 without a key.
        /// </summary>
        internal float Openness
        {
            get
            {
                ActionClipKey key = _editor.SelectedKeyData;
                Transform[][] fingers = Fingers(out _, out _, out _);
                ProceduralRig rig = _editor.Body != null ? _editor.Body.Rig : null;
                if (key == null || fingers == null || rig == null)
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
                        int b = _editor.EditArm.IndexOf(fingers[f][j].name);
                        if (b < 0 || b >= key.Rotations.Length)
                        {
                            continue;
                        }

                        curl += Quaternion.Angle(rig.RestLocalRotation(fingers[f][j]), key.Rotations[b]);
                        fist += FistCurl[f][j];
                        open += OpenCurl[f][j];
                    }
                }

                return fist > open ? Mathf.Clamp01((fist - curl) / (fist - open)) : 1f;
            }
        }

        /// <summary>The selected key's ease, or Smooth without one.</summary>
        internal ActionClipEase Ease => _editor.SelectedKeyData?.Ease ?? ActionClipEase.Smooth;

        internal void SetEase(ActionClipEase ease)
        {
            ActionClipKey key = _editor.SelectedKeyData;
            if (key == null || key.Ease == ease)
            {
                return;
            }

            _editor.PushUndo();
            key.Ease = ease;
            Changed();
        }

        internal void Copy()
        {
            ActionClipKey key = _editor.SelectedKeyData;
            if (key == null)
            {
                _editor.Setup.Say("Hold on a key to copy it.", ViewerStatusKind.Info);
                return;
            }

            _copied = key.Clone();
            _copiedBones = _editor.EditArm.BoneNames.Count;
            _editor.Setup.Say($"Copied the key at {key.Time:0.000} s.", ViewerStatusKind.Ok);
        }

        /// <summary>The copied pose onto the selected key, or a new key at the playhead.</summary>
        internal void Paste()
        {
            ActionClip clip = _editor.Clip;
            ActionClipArm arm = _editor.EditArm;
            if (_copied == null || clip == null || _editor.Stage.Playing)
            {
                return;
            }

            if (_copiedBones != arm.BoneNames.Count)
            {
                _editor.Setup.Say("That key is from an arm with other bones.", ViewerStatusKind.Error);
                return;
            }

            _editor.PushUndo();
            ActionClipKey key = _editor.SelectedKeyData;
            if (key != null)
            {
                key.PoseFrom(_copied);
            }
            else
            {
                ActionClipKey pasted = _copied.Clone();
                pasted.Time = _editor.Stage.Time;
                clip.InsertKey(arm, pasted);
            }

            Changed();
        }

        /// <summary>The selected key back to the take's pose at its moment (through the clip's time map), its ease kept.</summary>
        internal void ResetToTake()
        {
            ActionClip clip = _editor.Clip;
            ActionClipKey key = _editor.SelectedKeyData;
            HumanoidAction take = _editor.Stage.Take;
            ProceduralRig rig = _editor.Body != null ? _editor.Body.Rig : null;
            if (clip == null || key == null || take == null || rig == null)
            {
                return;
            }

            float takeTime = clip.HasTiming ? clip.TakeTime(key.Time) : key.Time;
            ActionClipKey fresh = ActionClipConversion.KeyFromTake(rig, take, _editor.EditArm, takeTime, key.Time);
            if (fresh == null)
            {
                _editor.Setup.Say("The take does not hold this arm's bones.", ViewerStatusKind.Error);
                return;
            }

            _editor.PushUndo();
            ActionClipEase ease = key.Ease;
            key.PoseFrom(fresh);
            key.Ease = ease;
            Changed();
        }

        /// <summary>Moves the selected key's wrist so the hand's hold point lands on the target's point (as shown now).</summary>
        internal void SnapToTarget()
        {
            ActionClipKey key = _editor.SelectedKeyData;
            ProceduralRig rig = _editor.Body != null ? _editor.Body.Rig : null;
            if (key == null || rig == null || !_editor.Stage.TryGetAimPoint(out Vector3 target)
                || !_editor.TryGetSide(out TwoBoneChain chain, out _, out Transform anchor))
            {
                _editor.Setup.Say("Hold on a key with a target in front.", ViewerStatusKind.Info);
                return;
            }

            if (_editor.Stage.Selected.Kind == ViewerBasicActionKind.Shove)
            {
                // As the game's reach: a shove's palm stops short of the point, on the surface.
                Vector3 back = chain.Upper.position - target;
                float standoff = Coimbra.ScriptableSettings.GetOrFind<ProceduralAnimationSettings>().Body.ShoveStandoff;
                target += back.sqrMagnitude > 1e-6f ? back.normalized * standoff : Vector3.zero;
            }

            Transform hold = _editor.EditArm.Left ? rig.HoldLeft : rig.HoldRight;
            Vector3 offset = hold != null ? hold.position - chain.End.position : Vector3.zero;
            Vector3 wrist = target - offset;
            _editor.PushUndo();
            key.Hand = Quaternion.Inverse(anchor.rotation) * (wrist - anchor.position) / Mathf.Max(0.01f, rig.BodyScale);
            Changed();
        }

        /// <summary>Sets the selected key's fingers to <paramref name="preset"/>: from rest, each curled toward the palm.</summary>
        internal void ApplyPreset(ViewerHandPreset preset)
        {
            if (_editor.SelectedKeyData == null)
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

            _editor.PushUndo();
            Shape(curl, preset == ViewerHandPreset.Open ? OpenSpread : 0f);
        }

        /// <summary>The open-ness slider was taken: the whole slide is one undo step.</summary>
        internal void BeginOpen()
        {
            if (_editor.SelectedKeyData != null)
            {
                _editor.PushUndo();
            }
        }

        /// <summary>The selected key's hand from a fist (0) to open (1), every finger between the two presets' curls.</summary>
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

        /// <summary>Copies the selected key's fingers (their shape, not the wrist's turn).</summary>
        internal void CopyHand()
        {
            ActionClipKey key = _editor.SelectedKeyData;
            Transform[][] fingers = Fingers(out bool left, out _, out _);
            if (key == null || fingers == null)
            {
                _editor.Setup.Say("Hold on a key to copy its hand.", ViewerStatusKind.Info);
                return;
            }

            _hand.Clear();
            foreach (Transform[] finger in fingers)
            {
                foreach (Transform joint in finger)
                {
                    int b = _editor.EditArm.IndexOf(joint.name);
                    if (b >= 0 && b < key.Rotations.Length)
                    {
                        _hand[joint.name] = key.Rotations[b];
                    }
                }
            }

            _handLeft = left;
            _editor.Setup.Say($"Copied the hand at {key.Time:0.000} s.", ViewerStatusKind.Ok);
        }

        /// <summary>The copied hand's fingers onto the selected key, mirrored when it came off the other arm.</summary>
        internal void PasteHand()
        {
            ActionClipKey key = _editor.SelectedKeyData;
            Transform[][] fingers = Fingers(out bool left, out _, out _);
            ProceduralRig rig = _editor.Body != null ? _editor.Body.Rig : null;
            if (key == null || fingers == null || rig == null || _hand.Count == 0)
            {
                return;
            }

            _editor.PushUndo();
            foreach (Transform[] finger in fingers)
            {
                foreach (Transform joint in finger)
                {
                    int b = _editor.EditArm.IndexOf(joint.name);
                    if (b < 0 || b >= key.Rotations.Length)
                    {
                        continue;
                    }

                    if (left == _handLeft && _hand.TryGetValue(joint.name, out Quaternion same))
                    {
                        key.Rotations[b] = same;
                    }
                    else if (left != _handLeft && _hand.TryGetValue(ProceduralRig.MirrorName(joint.name), out Quaternion partner))
                    {
                        key.Rotations[b] = rig.MirrorLocalRotation(joint, partner);
                    }
                }
            }

            Changed();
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

        /// <summary>The selected key's fingers from rest, each joint curled <paramref name="curl"/> degrees toward the palm and the knuckles spread.</summary>
        private void Shape(float[][] curl, float spread)
        {
            ActionClipKey key = _editor.SelectedKeyData;
            ActionClipArm arm = _editor.EditArm;
            ProceduralRig rig = _editor.Body != null ? _editor.Body.Rig : null;
            Transform[][] fingers = Fingers(out bool left, out HandAxes axes, out Transform hand);
            if (key == null || rig == null || fingers == null)
            {
                return;
            }

            Vector3 palm = hand.rotation * axes.Palm;
            for (int f = 0; f < fingers.Length && f < curl.Length; f++)
            {
                Transform[] joints = fingers[f];
                foreach (Transform joint in joints)
                {
                    joint.localRotation = rig.RestLocalRotation(joint);
                }

                Vector3 along = (joints[joints.Length - 1].position - joints[0].position).normalized;
                if (spread > 0f && f > 0)
                {
                    float side = f == 1 ? 1f : f == 3 ? -1f : 0f;
                    joints[0].rotation = Quaternion.AngleAxis(spread * side * (left ? -1f : 1f), palm) * joints[0].rotation;
                    along = (joints[joints.Length - 1].position - joints[0].position).normalized;
                }

                Vector3 axis = Vector3.Cross(along, palm);
                if (axis.sqrMagnitude < 1e-6f)
                {
                    continue;
                }

                for (int j = 0; j < joints.Length && j < curl[f].Length; j++)
                {
                    joints[j].rotation = Quaternion.AngleAxis(curl[f][j], axis) * joints[j].rotation;
                }

                foreach (Transform joint in joints)
                {
                    int b = arm.IndexOf(joint.name);
                    if (b >= 0 && b < key.Rotations.Length)
                    {
                        key.Rotations[b] = joint.localRotation;
                    }
                }
            }

            Changed();
        }

        /// <summary>A finger's bend spring was grabbed: the whole bend is one undo step.</summary>
        internal void BeginCurl()
        {
            if (_editor.SelectedKeyData != null)
            {
                _editor.PushUndo();
            }
        }

        /// <summary>Bends finger <paramref name="finger"/> (thumb 0 to pinky 4) on the selected key, each joint by <paramref name="degrees"/>, toward the palm.</summary>
        internal void CurlFinger(int finger, float degrees)
        {
            ActionClipKey key = _editor.SelectedKeyData;
            ActionClipArm arm = _editor.EditArm;
            ProceduralRig rig = _editor.Body != null ? _editor.Body.Rig : null;
            if (key == null || rig == null || Mathf.Abs(degrees) < 1e-4f)
            {
                return;
            }

            bool left = arm.Left;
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

            // The joints as the key has them, then each bent about the line across the finger.
            foreach (Transform joint in joints)
            {
                int b = arm.IndexOf(joint.name);
                if (b >= 0 && b < key.Rotations.Length)
                {
                    joint.localRotation = key.Rotations[b];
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
                int b = arm.IndexOf(joint.name);
                if (b >= 0 && b < key.Rotations.Length)
                {
                    key.Rotations[b] = joint.localRotation;
                }
            }

            Changed();
        }

        private void Changed()
        {
            _editor.Clip?.Touch();
            _editor.Edited();
        }
    }
}
