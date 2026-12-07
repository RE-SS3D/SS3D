using System.Collections.Generic;
using System.Runtime.CompilerServices;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>One hand of the Item holds mode: its hold socket, the arm's bones the hold guide turns, and the item copy hung from the socket.</summary>
    internal sealed class ViewerHoldHand
    {
        /// <summary>The arm bones a hold turns (<see cref="HoldGuide.ArmTurnBones"/>).</summary>
        internal const int ArmBoneCount = 3;

        /// <summary>
        /// The bones each pose turns, looked up once (matching names every frame is slow). Held weakly: an edit, an undo or a redo
        /// makes new pose objects, and a dictionary kept every one of them for as long as the mode ran.
        /// </summary>
        private readonly ConditionalWeakTable<HoldGuide.Pose, Transform[]> _resolved = new();

        // What the body laid under each hold's arm turns the last time it posed them, by hold and whose pose (the hand's own or
        // the other hand's): each arm bone's local rotation before the turn (the right side's), how far in the hold was, and when.
        private readonly Quaternion[] _laidBefore = new Quaternion[ViewerHoldEdit.HandPoseSlots * ArmBoneCount];
        private readonly float[] _laidWeight = new float[ViewerHoldEdit.HandPoseSlots];
        private readonly int[] _laidFrame = new int[ViewerHoldEdit.HandPoseSlots];

        // The arm's bones as the body posed them, before the hold turns, and the frame it posed them (KeepArm).
        private readonly Quaternion[] _armBase = new Quaternion[ArmBoneCount];
        private int _armBaseFrame = int.MinValue;

        internal ViewerHoldHand(bool left)
        {
            Left = left;
            System.Array.Fill(_laidFrame, int.MinValue);
        }

        internal bool Left { get; }

        /// <summary>The arm's own turns on top of what the body does, kept between frames by the hold guide.</summary>
        internal HoldGuide.ArmTurns Turns { get; } = new();

        internal Transform Socket { get; set; }

        internal Vector3 RestPosition { get; set; }

        internal Quaternion RestRotation { get; set; }

        /// <summary>The arm's bones by name, or null before the body is set up.</summary>
        internal Dictionary<string, Transform> Bones { get; set; }

        /// <summary>The item copy's pivot under the socket, or null.</summary>
        internal GameObject Pivot { get; set; }

        /// <summary>The item copy's root, or null.</summary>
        internal Transform ItemRoot { get; set; }

        /// <summary>Takes the socket and the arm: where the socket rests, and the bones the hold guide turns.</summary>
        internal void Setup(Transform socket, Transform upperArm)
        {
            Socket = socket;
            RestPosition = socket.localPosition;
            RestRotation = socket.localRotation;
            Bones = HoldGuide.ArmBones(upperArm, Left);
        }

        /// <summary>The socket back where it rests.</summary>
        internal void Rest()
        {
            if (Socket != null)
            {
                Socket.SetLocalPositionAndRotation(RestPosition, RestRotation);
            }
        }

        /// <summary>The bones <paramref name="pose"/> turns on this arm, in its order.</summary>
        internal Transform[] BonesOf(HoldGuide.Pose pose)
        {
            if (!_resolved.TryGetValue(pose, out Transform[] bones) || bones.Length != pose.Bones.Length)
            {
                bones = HoldGuide.Resolve(pose, Bones);
                _resolved.Remove(pose);
                _resolved.Add(pose, bones);
            }

            return bones;
        }

        /// <summary>
        /// Right after a hold has turned this arm (<see cref="HoldGuide.ApplySituation"/> with <paramref name="pose"/> at
        /// <paramref name="weight"/>), or found it too far out to: keeps each arm bone as the body had it under the turn, so an edit
        /// works out the turn it needs from that and the stored turn, not from the bones (a frame behind it, or still while paused).
        /// </summary>
        internal void RecordLaid(HeldItemSituation situation, bool other, HoldGuide.Pose pose, float weight)
        {
            int slot = ViewerHoldEdit.HandPoseSlot(situation, other);
            weight = Mathf.Clamp01(weight);
            for (int i = 0; i < ArmBoneCount; i++)
            {
                string name = HoldGuide.ArmTurnBones[i];
                if (Bones == null || !Bones.TryGetValue(name, out Transform bone) || bone == null)
                {
                    _laidFrame[slot] = int.MinValue;
                    return;
                }

                Quaternion laid = Left ? HoldGuide.MirrorRotation(bone.localRotation) : bone.localRotation;
                int index = pose != null && weight > 0f ? pose.IndexOf(name) : -1;
                _laidBefore[(slot * ArmBoneCount) + i] = ViewerHoldMath.BeforeTurn(laid, index >= 0 ? pose.Rotations[index] : Quaternion.identity, weight);
            }

            _laidWeight[slot] = weight;
            _laidFrame[slot] = Time.frameCount;
        }

        /// <summary>
        /// The arm bone at <paramref name="index"/> (of <see cref="HoldGuide.ArmTurnBones"/>) as the body had it under the hold's turn
        /// (the right side's), and how far into the hold it was, when the body laid the hold this frame or the one before; false
        /// when it has not.
        /// </summary>
        internal bool TryGetLaid(HeldItemSituation situation, bool other, int index, out Quaternion before, out float weight)
        {
            int slot = ViewerHoldEdit.HandPoseSlot(situation, other);
            before = _laidBefore[(slot * ArmBoneCount) + index];
            weight = _laidWeight[slot];
            return _laidFrame[slot] >= Time.frameCount - 1;
        }

        /// <summary>The bone a part of the hand pose turns, or null (the grip point has none, and the rig may lack it).</summary>
        /// <summary>
        /// Before the hold turns go on the arm: on a frame the body posed (<paramref name="posedFrame"/>, the last one it posed, is
        /// this one) keeps the arm's bones as they are; on one it did not (paused), puts them back as they were then. Something
        /// that turns the arm after its turns (the two guns' re-aim) leaves a pose the turns would otherwise be laid on again.
        /// </summary>
        internal void KeepArm(int posedFrame)
        {
            bool posed = posedFrame == Time.frameCount;
            if (!posed && _armBaseFrame != posedFrame)
            {
                return;
            }

            for (int i = 0; i < ArmBoneCount; i++)
            {
                if (Bones == null || !Bones.TryGetValue(HoldGuide.ArmTurnBones[i], out Transform bone) || bone == null)
                {
                    _armBaseFrame = int.MinValue;
                    return;
                }

                if (posed)
                {
                    _armBase[i] = bone.localRotation;
                }
                else
                {
                    bone.localRotation = _armBase[i];
                }
            }

            _armBaseFrame = posedFrame;
        }

        internal Transform BoneOf(HandPart part)
        {
            return part.IsGrip || Bones == null ? null : Bones.TryGetValue(part.Bone, out Transform bone) ? bone : null;
        }
    }
}
