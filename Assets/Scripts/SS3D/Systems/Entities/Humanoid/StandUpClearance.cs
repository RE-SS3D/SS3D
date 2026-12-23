#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using SS3D.Attributes;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Where a body that gets up from the floor can stand (the owner's report, 2026-11-29: "when getting up the player clips
    /// through walls"). The get-up's bone blend puts the root where the clip's first frame lands the hips on the body's (up to
    /// 0.7 m from them), and a body lying against a wall then stands inside it. The standing capsule sweeps from where the body
    /// lies to that root and stops at a wall, then is pushed out of whatever it still overlaps. The capsule starts a step above
    /// the floor, so the floor itself never counts.
    /// </summary>
    public static class StandUpClearance
    {
        /// <summary>Gap left between the capsule and a wall.</summary>
        private const float Skin = 0.02f;
        private const int PushPasses = 4;

        [RoundScoped]
        private static readonly Collider[] Overlaps = new Collider[16];

        private static int ResolvedMask = -1;

        /// <summary>What a standing body cannot stand inside: walls and props, not bodies, items or the ceiling's bounds.</summary>
        public static int Mask => ResolvedMask != -1 ? ResolvedMask
            : ResolvedMask = ~LayerMask.GetMask("Characters", "BodyParts", "Items", "UI", "TransparentFX", "Ignore Raycast", "StationCeiling", "VisionOccluder");

        /// <summary>
        /// Moves a body whose get-up blend has begun to where it stands up (<see cref="Procedural.GetUpPlan.StandingSpot"/>), or as near
        /// it as its standing <paramref name="capsule"/> fits, keeping the bones where they lie (<see cref="RagdollPoseBlend.ShiftRoot"/>), so the blend starts from the same pose.
        /// </summary>
        internal static void ClearRoot(RagdollPoseBlend blend, CharacterController capsule, Transform root, Transform hips)
        {
            Vector3 spot = Procedural.GetUpPlan.StandingSpot(hips.position, root.forward, root.position.y, hips.forward.y < 0f);
            if (capsule == null)
            {
                blend.ShiftRoot(root, hips, spot - root.position);
                return;
            }

            Vector3 standAt = Resolve(hips.position, spot, capsule.radius, capsule.height, capsule.stepOffset);
            blend.ShiftRoot(root, hips, standAt - root.position);
        }

        /// <summary>
        /// The root nearest <paramref name="root"/> where a standing capsule fits, coming from <paramref name="lyingAt"/> (the
        /// hips over the floor). <paramref name="radius"/>, <paramref name="height"/> and <paramref name="stepOffset"/> are the
        /// body's CharacterController's.
        /// </summary>
        public static Vector3 Resolve(Vector3 lyingAt, Vector3 root, float radius, float height, float stepOffset)
        {
            Vector3 bottom = Vector3.up * (stepOffset + radius);
            Vector3 top = Vector3.up * Mathf.Max(stepOffset + radius, height - radius);
            Vector3 start = new(lyingAt.x, root.y, lyingAt.z);
            Vector3 way = root - start;
            way.y = 0f;
            Vector3 standAt = root;
            if (way.sqrMagnitude > 1e-6f && Physics.CapsuleCast(start + bottom, start + top, radius, way.normalized, out RaycastHit hit,
                    way.magnitude, Mask, QueryTriggerInteraction.Ignore))
            {
                standAt = start + (way.normalized * Mathf.Max(0f, hit.distance - Skin));
            }

            for (int pass = 0; pass < PushPasses; pass++)
            {
                int count = Physics.OverlapCapsuleNonAlloc(standAt + bottom, standAt + top, radius, Overlaps, Mask, QueryTriggerInteraction.Ignore);
                if (count == 0)
                {
                    break;
                }

                Vector3 push = Vector3.zero;
                Vector3 middle = standAt + ((bottom + top) * 0.5f);
                for (int i = 0; i < count; i++)
                {
                    Vector3 closest = Overlaps[i].NearestPoint(middle);
                    Vector3 away = middle - closest;
                    away.y = 0f;
                    float distance = away.magnitude;
                    if (distance < 1e-4f || distance >= radius)
                    {
                        // Inside a collider, or only its top or bottom touches: no sideways way out from here.
                        continue;
                    }

                    push += away / distance * (radius - distance + Skin);
                }

                if (push.sqrMagnitude < 1e-8f)
                {
                    break;
                }

                standAt += push;
            }

            return standAt;
        }

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Array.Clear(Overlaps, 0, Overlaps.Length);
            return 0;
        }
    }
}
