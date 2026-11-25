using System;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>Forward pitch added to each bone of the spine, degrees; a negative value tips that bone back.</summary>
    [Serializable]
    public struct SpinePosture
    {
        public float Hips;
        public float Spine;
        public float Chest;
        public float Neck;

        public SpinePosture(float hips, float spine, float chest, float neck)
        {
            Hips = hips;
            Spine = spine;
            Chest = chest;
            Neck = neck;
        }

        /// <summary>How far the chest, and the shoulders and arms it carries, pitch forward in all.</summary>
        public readonly float ChestPitch => Hips + Spine + Chest;

        public static SpinePosture Lerp(SpinePosture from, SpinePosture to, float t)
        {
            return new SpinePosture(
                Mathf.Lerp(from.Hips, to.Hips, t),
                Mathf.Lerp(from.Spine, to.Spine, t),
                Mathf.Lerp(from.Chest, to.Chest, t),
                Mathf.Lerp(from.Neck, to.Neck, t));
        }

        public readonly SpinePosture Scaled(float weight)
        {
            return new SpinePosture(Hips * weight, Spine * weight, Chest * weight, Neck * weight);
        }
    }
}
