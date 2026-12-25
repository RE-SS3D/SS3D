using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The clip opening a can starts as, the two hands doing different things: the one holding the can brings it up in front of
    /// the chest, the other comes to its lid (<see cref="ViewerItemClips.LidSocket"/>), pinches the tab, pulls it and leaves. Made
    /// from the hold and the socket; it is there to be edited and saved.
    /// </summary>
    internal static class ViewerOpenClip
    {
        // Seconds (on frames): the can up, the other hand on the tab, the tab pulled, the hand leaving.
        private const float Up = 0.4f;
        private const float OnTab = 0.7f;
        private const float Pulled = 0.9f;
        private const float Leaving = 1.1f;

        // Where the lid comes to from the chest bone, metres at rest size, and the degrees the can's top is tipped back.
        private const float LidUp = 0.08f;
        private const float LidAhead = 0.28f;
        private const float LidAside = 0.02f;
        private const float Tilt = 12f;

        // Degrees each joint curls, thumb to ring: the other hand hanging, and pinching the tab.
        private static readonly float[][] Relaxed =
            { new[] { 0f, 10f, 10f }, new[] { 12f, 18f, 12f }, new[] { 16f, 22f, 14f }, new[] { 20f, 24f, 16f } };
        private static readonly float[][] Pinch =
            { new[] { 10f, 22f, 25f }, new[] { 38f, 45f, 28f }, new[] { 62f, 70f, 45f }, new[] { 70f, 75f, 50f } };

        /// <summary>
        /// The two arms' clip <paramref name="name"/> for opening the held can, on <paramref name="take"/>'s timing: the holding (right)
        /// arm first. Null without a can with a lid socket, or a hand.
        /// </summary>
        internal static ActionClip Build(ProceduralRig rig, HumanoidAction take, ViewerActionItem item, string name)
        {
            HandAxes axes = rig.HandAxesLeft;
            Transform[][] fingers = rig.GripFingersLeft;
            if (!item.TryLayCarry(out ViewerCarriedItem carried) || carried.Lid is not Vector3 lid || fingers == null || !axes.IsValid)
            {
                return null;
            }

            Transform root = rig.Root;
            float scale = rig.BodyScale;

            // The can, upright in front of the chest.
            ViewerArmRecorder holding = new(rig, false, carried.Bones);
            Transform hand = holding.Chain.End;
            Quaternion toHand = Quaternion.Inverse(hand.rotation);
            Quaternion inHandRotation = toHand * carried.Rotation;
            Vector3 inHand = toHand * (carried.Position - hand.position);
            Vector3 top = Quaternion.AngleAxis(-Tilt, root.right) * root.up;
            Quaternion can = Quaternion.FromToRotation(carried.Rotation * carried.Up, top) * carried.Rotation;
            Vector3 lidAt = rig.Chest.position + (((root.up * LidUp) + (root.forward * LidAhead) + (root.right * LidAside)) * scale);
            Quaternion handTurn = can * Quaternion.Inverse(inHandRotation);
            Vector3 handAt = lidAt - (can * lid) - (handTurn * inHand);
            Vector3 elbowDown = (root.right * 0.5f) + (root.forward * 0.15f) - root.up;

            void Holds(float time, Vector3 moved)
            {
                holding.Reset();
                holding.Chain.Solve(handAt + moved, elbowDown);
                hand.rotation = handTurn;
                holding.Key(time);
            }

            holding.Key(0f);
            Holds(Up, Vector3.zero);
            Holds(OnTab, Vector3.zero);
            // It gives a little as the tab is pulled.
            Holds(Pulled, -root.up * (0.012f * scale));
            Holds(Leaving, Vector3.zero);
            holding.Reset();
            holding.Key(take.Length);

            // The other hand.
            List<Transform> joints = new();
            foreach (Transform[] finger in fingers)
            {
                joints.AddRange(finger);
            }

            ViewerArmRecorder opening = new(rig, true, joints);
            TwoBoneChain chain = opening.Chain;
            Transform other = chain.End;
            Vector3 across = (root.right * 0.75f) + (root.forward * 0.3f) - (root.up * 0.55f);
            Vector3 palmDown = -root.up - (root.forward * 0.6f);
            Vector3 elbowOut = (-root.right * 0.8f) - (root.up * 0.6f);

            // At the tab: the thumb and finger either side of the point, the hand tipped back by `lift` degrees.
            void Reaches(float time, Vector3 point, float lift)
            {
                opening.Reset();
                other.rotation = Quaternion.AngleAxis(-lift, root.right) * axes.TurnToward(other, across, palmDown) * other.rotation;
                Curl(rig, other, axes, fingers, Pinch);
                Quaternion turn = other.rotation;
                chain.Solve(point - (PinchPoint(fingers) - other.position), elbowOut);
                other.rotation = turn;
                opening.Key(time);
            }

            // Hanging at the side.
            void Hangs(float time)
            {
                opening.Reset();
                Vector3 down = ((root.forward * 0.06f) - (root.right * 0.16f) - (root.up * 0.96f)).normalized;
                chain.Solve(chain.Upper.position + (down * (chain.Length * 0.97f)), -root.forward - (root.right * 0.3f));
                other.rotation = axes.TurnToward(other, (root.forward * 0.15f) - root.up, root.right) * other.rotation;
                Curl(rig, other, axes, fingers, Relaxed);
                opening.Key(time);
            }

            Vector3 away = (root.up * (0.07f * scale)) - (root.right * (0.03f * scale));
            Hangs(0f);
            Reaches(Up, lidAt + away, 0f);
            Reaches(OnTab, lidAt, 0f);
            Reaches(Pulled, lidAt + (((root.up * 0.03f) - (root.forward * 0.015f)) * scale), 20f);
            Reaches(Leaving, lidAt + away, 8f);
            Hangs(take.Length);

            ActionClip clip = new(name, new[] { holding.ToArm(), opening.ToArm() });
            clip.TakeTiming(take);
            return clip;
        }

        /// <summary>Where the hand's thumb and index meet, world space, as they are now.</summary>
        internal static bool TryGetPinch(ProceduralRig rig, bool left, out Vector3 point)
        {
            Transform[][] fingers = left ? rig.GripFingersLeft : rig.GripFingersRight;
            point = fingers != null ? PinchPoint(fingers) : Vector3.zero;
            return fingers != null;
        }

        private static Vector3 PinchPoint(Transform[][] fingers) => (Tip(fingers[0]) + Tip(fingers[1])) * 0.5f;

        // A little past the last joint, where the finger's tip is.
        private static Vector3 Tip(Transform[] joints) =>
            joints[joints.Length - 1].position + ((joints[joints.Length - 1].position - joints[joints.Length - 2].position) * 0.8f);

        private static void Curl(ProceduralRig rig, Transform hand, HandAxes axes, Transform[][] fingers, float[][] degrees)
        {
            Vector3 palm = hand.rotation * axes.Palm;
            for (int f = 0; f < fingers.Length && f < degrees.Length; f++)
            {
                foreach (Transform joint in fingers[f])
                {
                    joint.localRotation = rig.RestLocalRotation(joint);
                }

                ViewerClipKeyTools.Curl(fingers[f], palm, degrees[f]);
            }
        }
    }
}
