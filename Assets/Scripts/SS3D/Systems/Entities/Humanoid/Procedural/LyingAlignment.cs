using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Lines the still lying pose up with the crawl (the owner, 2026-12-08: "the camera is still snapping on the crawling movement
    /// start and end"). The captured still pose (the end of Dying) lies 24.5 degrees off the root's forward with its hips 27 cm to
    /// the side of the root; the crawl loop lies along the root with its hips on it. Mixing one into the other over the crawl's
    /// 0.1 s blend swung and slid the whole body under a camera that follows the root. <see cref="FloorPoser"/> turns the still
    /// pose about the root's up onto the crawl's line and moves it so its hips sit where the crawl's do on average.
    /// </summary>
    internal static class LyingAlignment
    {
        /// <summary>The way a body lying on its belly points, as a yaw about up, degrees: its hips' up (toward the head) over the floor.</summary>
        public static float LyingYaw(Quaternion hipsRotation)
        {
            Vector3 head = hipsRotation * Vector3.up;
            return Mathf.Atan2(head.x, head.z) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// An action's hips over its length, in root space: where they sit and the way the body lies, each key weighted by the time
        /// it holds until the next (the last until <paramref name="length"/>). Nothing captured gives the root's origin and forward.
        /// </summary>
        public static void Mean(IReadOnlyList<ActionKey> keys, float length, out Vector3 hips, out float yaw)
        {
            hips = Vector3.zero;
            yaw = 0f;
            if (keys == null || keys.Count == 0)
            {
                return;
            }

            Vector3 position = Vector3.zero;
            Vector3 head = Vector3.zero;
            float total = 0f;
            for (int k = 0; k < keys.Count; k++)
            {
                float end = k + 1 < keys.Count ? keys[k + 1].Time : length;
                float weight = Mathf.Max(end - keys[k].Time, 1e-4f);
                Vector3 up = keys[k].HipsRotation * Vector3.up;
                position += keys[k].HipsPosition * weight;
                head += new Vector3(up.x, 0f, up.z) * weight;
                total += weight;
            }

            hips = position / total;
            yaw = head.sqrMagnitude > 1e-8f ? Mathf.Atan2(head.x, head.z) * Mathf.Rad2Deg : 0f;
        }

        /// <summary>
        /// The turn about up and the shift (root space, as captured) that put hips at <paramref name="hips"/>, lying along
        /// <paramref name="yaw"/>, over <paramref name="target"/> along <paramref name="targetYaw"/>; the height stays the pose's.
        /// </summary>
        public static void Onto(Vector3 hips, float yaw, Vector3 target, float targetYaw, out Quaternion turn, out Vector3 shift)
        {
            turn = Quaternion.AngleAxis(Mathf.DeltaAngle(yaw, targetYaw), Vector3.up);
            Vector3 turned = turn * hips;
            shift = new Vector3(target.x - turned.x, 0f, target.z - turned.z);
        }
    }
}
