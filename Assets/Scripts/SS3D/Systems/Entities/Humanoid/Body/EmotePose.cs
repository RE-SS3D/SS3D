using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>Which arms an emote's gesture takes.</summary>
    public enum EmoteArmUse : byte
    {
        None,
        One,
        Both,
    }

    /// <summary>What an arm's place is measured from.</summary>
    public enum EmoteAnchor : byte
    {
        /// <summary>The wrist, from its own shoulder joint, in arm lengths.</summary>
        Shoulder,

        /// <summary>The wrist, from halfway between the shoulders, in arm lengths.</summary>
        Chest,

        /// <summary>The fingertips, on the brow, turning with the head. The wrist follows from them.</summary>
        Brow,
    }

    /// <summary>
    /// Where an emote has one arm. Every vector is (out to the arm's own side, up, forward), so one pose does for both arms.
    /// </summary>
    public readonly struct EmoteArmPose
    {
        public readonly EmoteAnchor Anchor;
        public readonly Vector3 Wrist;

        /// <summary>The way the elbow points off the line from shoulder to wrist.</summary>
        public readonly Vector3 Elbow;
        public readonly Vector3 Fingers;
        public readonly Vector3 Palm;

        public EmoteArmPose(EmoteAnchor anchor, Vector3 wrist, Vector3 elbow, Vector3 fingers, Vector3 palm)
        {
            Anchor = anchor;
            Wrist = wrist;
            Elbow = elbow;
            Fingers = fingers;
            Palm = palm;
        }
    }

    /// <summary>One moment of an emote's gesture (<see cref="EmoteGestureCurves"/>). Angles are in degrees, at full weight.</summary>
    public struct EmotePose
    {
        /// <summary>How far the body is into it, 0 to 1.</summary>
        public float Weight;

        /// <summary>The back forward from the hips.</summary>
        public float Bow;

        /// <summary>The head down, to its own right, and its right ear to the shoulder.</summary>
        public float HeadPitch;
        public float HeadYaw;
        public float HeadRoll;

        /// <summary>Both shoulders up.</summary>
        public float ShoulderLift;

        public EmoteArmUse Arms;
        public EmoteArmPose Arm;
    }
}
