using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Vision;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Server: who a creature can see and go for (npcs.md §3). People come from
    /// <see cref="HumanHealthController.ServerInstances"/>; sight is the players' own line of sight, so windows let it see
    /// and walls and closed doors don't.
    /// </summary>
    public static class NpcPerception
    {
        /// <summary>Height of a person's chest above their root, where a creature looks.</summary>
        private const float ChestHeight = 1.2f;

        /// <summary>
        /// Alive and conscious: Downed counts (it's conscious, health.md), Critical and dead don't, so a carp that crits you
        /// moves on (owner, 2026-12-11).
        /// </summary>
        public static bool IsValidTarget(HealthState state, bool conscious) =>
            conscious && (state == HealthState.Healthy || state == HealthState.Downed);

        /// <summary>Nor does anyone hidden in a locker or a disposal unit, even one it was after.</summary>
        public static bool IsValidTarget(HumanHealthController health) =>
            health != null && health.IsSpawned && !StowRegistry.IsHidden(health.gameObject)
            && IsValidTarget(health.Snapshot.State, health.Snapshot.IsConscious);

        /// <summary>Fills <paramref name="seen"/> with every valid person within <paramref name="range"/> metres in sight of <paramref name="eye"/>.</summary>
        public static void GatherSeen(Vector3 eye, float range, List<NpcSeenTarget> seen)
        {
            seen.Clear();
            float rangeSquared = range * range;
            foreach (HumanHealthController health in HumanHealthController.ServerInstances)
            {
                if (!IsValidTarget(health))
                {
                    continue;
                }

                Vector3 position = health.transform.position;
                float dx = position.x - eye.x;
                float dz = position.z - eye.z;
                if ((dx * dx) + (dz * dz) > rangeSquared || !VisionLineOfSight.HasSight(eye, position + (Vector3.up * ChestHeight)))
                {
                    continue;
                }

                seen.Add(new NpcSeenTarget(health.NetworkObject.ObjectId, position));
            }
        }

        /// <summary>The person with this id if they still count as a target, seen or not.</summary>
        public static bool TryFindValid(int id, out HumanHealthController target)
        {
            foreach (HumanHealthController health in HumanHealthController.ServerInstances)
            {
                if (health != null && health.IsSpawned && health.NetworkObject.ObjectId == id)
                {
                    target = health;
                    return IsValidTarget(health);
                }
            }

            target = null;
            return false;
        }

        /// <summary>
        /// Whether any living person, or a player in a creature, is within <paramref name="range"/> metres: a creature with
        /// nobody near sleeps.
        /// </summary>
        public static bool AnyoneNear(Vector3 position, float range)
        {
            float rangeSquared = range * range;
            foreach (HumanHealthController health in HumanHealthController.ServerInstances)
            {
                if (health == null || !health.IsSpawned || health.Snapshot.State == HealthState.Dead)
                {
                    continue;
                }

                if (IsWithin(health.transform.position, position, rangeSquared))
                {
                    return true;
                }
            }

            if (!SubSystems.TryGet(out EntitySubSystem entities))
            {
                return false;
            }

            IReadOnlyList<Entity> players = entities.SpawnedPlayers;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i] is CreatureBody creature && creature != null && IsWithin(creature.transform.position, position, rangeSquared))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsWithin(Vector3 other, Vector3 position, float rangeSquared)
        {
            float dx = other.x - position.x;
            float dz = other.z - position.z;
            return (dx * dx) + (dz * dz) <= rangeSquared;
        }
    }
}
