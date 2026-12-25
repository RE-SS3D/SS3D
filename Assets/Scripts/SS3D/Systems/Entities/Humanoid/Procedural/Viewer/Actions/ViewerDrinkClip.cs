using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The clip the drink starts as: the item's carry hold, up to the mouth, tipped back for a sip and down again, its keys worked
    /// out from the hold and the head. No take was captured for it; it is there to be edited and saved.
    /// </summary>
    internal static class ViewerDrinkClip
    {
        /// <summary>A key with the item as it is carried.</summary>
        private const float Carried = -1f;

        // The mouth from the head bone, metres at rest size.
        private const float MouthUp = 0.05f;
        private const float MouthAhead = 0.11f;

        // Seconds (on frames), and the degrees the item's top is tipped toward the face.
        private static readonly (float Time, float Tilt)[] Keys =
        {
            (0f, Carried), (0.6f, 65f), (1f, 100f), (1.7f, 108f), (2.1f, 65f), (InteractionAnimation.DrinkSeconds, Carried),
        };

        /// <summary>
        /// The right arm's clip <paramref name="name"/> for drinking the held item, on <paramref name="take"/>'s timing; null without an
        /// item or a hand.
        /// </summary>
        internal static ActionClip Build(ProceduralRig rig, HumanoidAction take, ViewerActionItem item, string name)
        {
            if (!item.TryLayCarry(out ViewerCarriedItem carried))
            {
                return null;
            }

            ViewerArmRecorder arm = new(rig, false, carried.Bones);
            TwoBoneChain chain = arm.Chain;
            Transform hand = chain.End;

            // Where the item sits in the hand, the same all through.
            Quaternion toHand = Quaternion.Inverse(hand.rotation);
            Quaternion inHandRotation = toHand * carried.Rotation;
            Vector3 inHand = toHand * (carried.Position - hand.position);

            Transform root = rig.Root;
            float scale = rig.BodyScale;
            Vector3 mouth = rig.Head.position + (root.up * (MouthUp * scale)) + (root.forward * (MouthAhead * scale));
            Vector3 elbowDown = (root.right * 0.5f) + (root.forward * 0.15f) - root.up;
            foreach ((float time, float tilt) in Keys)
            {
                arm.Reset();
                if (tilt >= 0f)
                {
                    // Turned from how it is carried until its top points where the tilt says, then put with its top at the mouth.
                    Vector3 top = Quaternion.AngleAxis(-tilt, root.right) * root.up;
                    Quaternion rotation = Quaternion.FromToRotation(carried.Rotation * carried.Up, top) * carried.Rotation;
                    Vector3 position = mouth - (rotation * carried.Top);
                    Quaternion handWorld = rotation * Quaternion.Inverse(inHandRotation);
                    chain.Solve(position - (handWorld * inHand), elbowDown);
                    hand.rotation = handWorld;
                }

                arm.Key(time);
            }

            ActionClip clip = new(name, new[] { arm.ToArm() });
            clip.TakeTiming(take);
            return clip;
        }
    }
}
