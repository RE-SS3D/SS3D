using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Keeps a creature off the others and off people (npcs.md §4): it stops at them and slides round, so a swarm rings its
    /// victim or queues in a corridor instead of piling onto one spot. The bodies are kinematic, so physics won't do it.
    /// </summary>
    public static class NpcCrowd
    {
        /// <summary>The share of a blocked move that goes sideways, so one straight behind another finds its way round.</summary>
        private const float Sidestep = 0.6f;

        /// <summary>A move this nearly head-on (share of it going sideways) always steps to the same hand.</summary>
        private const float HeadOn = 0.2f;

        /// <summary>Something to stay clear of.</summary>
        public readonly struct Body
        {
            public readonly Vector3 Position;

            /// <summary>How close the two middles may get (m).</summary>
            public readonly float Distance;

            /// <summary>How far an overlapping creature may ease away now (m).</summary>
            public readonly float Ease;

            /// <summary>Which of two on one spot goes right.</summary>
            public readonly bool First;

            public Body(Vector3 position, float distance, float ease, bool first)
            {
                Position = position;
                Distance = distance;
                Ease = ease;
                First = first;
            }
        }

        /// <summary>Where a move from <paramref name="from"/> to <paramref name="to"/> ends; heights are left alone.</summary>
        public static Vector3 Keep(Vector3 from, Vector3 to, IReadOnlyList<Body> bodies, out bool blocked)
        {
            blocked = false;
            Vector3 move = Flat(to - from);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < bodies.Count; i++)
                {
                    Body body = bodies[i];
                    Vector3 before = Flat(from - body.Position);
                    float allowed = Mathf.Min(body.Distance, before.magnitude + body.Ease);
                    if (Flat(to - body.Position).magnitude >= allowed)
                    {
                        continue;
                    }

                    blocked = true;
                    Vector3 away = before.magnitude > 0.001f ? before.normalized : body.First ? Vector3.right : Vector3.left;
                    float inward = -Vector3.Dot(move, away);
                    if (pass == 0 && inward > 0f)
                    {
                        Vector3 side = Vector3.Cross(Vector3.up, away);
                        float sideways = Vector3.Dot(move, side);
                        bool otherHand = sideways < -HeadOn * move.magnitude;
                        to += side * (inward * Sidestep * (otherHand ? -1f : 1f));
                    }

                    Vector3 after = Flat(to - body.Position);
                    if (after.magnitude < allowed)
                    {
                        // Never out the far side: a step that crossed the middle goes back where it came from.
                        Vector3 outward = after.magnitude > 0.001f && Vector3.Dot(after, away) > 0f ? after.normalized : away;
                        Vector3 edge = body.Position + (outward * allowed);
                        to = new Vector3(edge.x, to.y, edge.z);
                    }
                }
            }

            return to;
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
