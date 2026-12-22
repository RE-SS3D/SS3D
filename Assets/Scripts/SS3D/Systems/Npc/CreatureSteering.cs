using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>The rules for a creature a player drives (<see cref="CreatureBody"/>): plain numbers, so tests can check them.</summary>
    public static class CreatureSteering
    {
        /// <summary>A bite takes whoever is nearest the way clicked, within this many degrees of it.</summary>
        public const float BiteConeDegrees = 60f;

        /// <summary>A change of way smaller than this isn't worth a message.</summary>
        private const float SendStep = 0.02f;

        /// <summary>A way from a client: at most 1 long, and none for one that isn't a finite number.</summary>
        public static Vector2 Bound(Vector2 way) =>
            float.IsNaN(way.x) || float.IsInfinity(way.x) || float.IsNaN(way.y) || float.IsInfinity(way.y)
                ? Vector2.zero
                : Vector2.ClampMagnitude(way, 1f);

        /// <summary>Whether <paramref name="way"/> is worth sending after <paramref name="sent"/>; a stop always is.</summary>
        public static bool Differs(Vector2 way, Vector2 sent) =>
            (way - sent).sqrMagnitude > SendStep * SendStep || (way == Vector2.zero && sent != Vector2.zero);

        /// <summary>The id of who a bite <paramref name="toward"/> that way from <paramref name="from"/> takes, or -1 for nobody.</summary>
        public static int PickBitten(Vector3 from, Vector2 toward, IReadOnlyList<NpcSeenTarget> inReach)
        {
            int picked = -1;
            float smallest = BiteConeDegrees;
            for (int i = 0; i < inReach.Count; i++)
            {
                Vector3 at = inReach[i].Position - from;
                Vector2 flat = new(at.x, at.z);

                // Standing right in it, there is no way to be off by.
                float angle = flat.sqrMagnitude < 0.01f ? 0f : Vector2.Angle(toward, flat);
                if (angle <= smallest)
                {
                    smallest = angle;
                    picked = inReach[i].Id;
                }
            }

            return picked;
        }
    }
}
