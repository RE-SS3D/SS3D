using System.Collections.Generic;
using System.Runtime.CompilerServices;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>One hand of the Item holds mode: its hold socket, the arm's bones the hold guide turns, and the item copy hung from the socket.</summary>
    internal sealed class ViewerHoldHand
    {
        /// <summary>
        /// The bones each pose turns, looked up once (matching names every frame is slow). Held weakly: an edit, an undo or a redo
        /// makes new pose objects, and a dictionary kept every one of them for as long as the mode ran.
        /// </summary>
        private readonly ConditionalWeakTable<HoldGuide.Pose, Transform[]> _resolved = new();

        internal ViewerHoldHand(bool left)
        {
            Left = left;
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

        /// <summary>The bone a part of the hand pose turns, or null (the grip point has none, and the rig may lack it).</summary>
        internal Transform BoneOf(HandPart part)
        {
            return part.IsGrip || Bones == null ? null : Bones.TryGetValue(part.Bone, out Transform bone) ? bone : null;
        }
    }
}
