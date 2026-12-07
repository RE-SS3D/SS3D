using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Roles;
using SS3D.Systems.Rounds;
using UnityEngine;

namespace SS3D.Systems.Entities.Observing
{
    /// <summary>
    /// Server: turns the round's players into <see cref="GhostJumpCandidate"/>s for <see cref="GhostJumpRules"/>: every
    /// spawned player (living bodies and ghosts, observers among them) and every player corpse still in the world.
    /// Mindless bodies (combat dummies) are never listed.
    /// </summary>
    public static class GhostJumpRoster
    {
        /// <summary>A candidate and where it is in the world.</summary>
        public readonly struct Target
        {
            public readonly GhostJumpCandidate Candidate;
            public readonly Transform Root;

            public Target(GhostJumpCandidate candidate, Transform root)
            {
                Candidate = candidate;
                Root = root;
            }
        }

        /// <summary>True while a station is loaded (warmup included).</summary>
        public static bool StationLoaded()
        {
            RoundSubSystem rounds = SubSystems.GetOrNull<RoundSubSystem>();
            return rounds != null && ObserveRules.StationLoaded(rounds.CurrentRoundState, rounds.CurrentStationLoadState);
        }

        /// <summary>Whether ghosts can respawn on this server; antagonists are marked only while they can't.</summary>
        public static bool RespawnEnabled()
        {
            ServerSettingsService settings = SubSystems.GetOrNull<ServerSettingsService>();
            return settings != null && settings.Current.RespawnEnabled;
        }

        /// <summary>Replaces <paramref name="targets"/> with everyone the server could list right now.</summary>
        public static void Gather(List<Target> targets)
        {
            targets.Clear();
            EntitySubSystem entities = SubSystems.GetOrNull<EntitySubSystem>();
            RoleSubSystem roles = SubSystems.GetOrNull<RoleSubSystem>();
            if (entities == null)
                return;

            foreach (Entity entity in entities.SpawnedPlayers)
            {
                if (entity == null)
                    continue;

                Player player = entity.Mind != null ? entity.Mind.player.Value : null;
                if (player == null)
                    continue;

                GhostJumpCandidateKind kind = entity.TryGetComponent(out HumanoidGhostController _)
                    ? GhostJumpCandidateKind.Ghost
                    : GhostJumpCandidateKind.Living;
                targets.Add(new Target(Describe(entity.ObjectId, kind, player, entity.Mind.CharacterName.Value,
                    entities.IsObserver(player), entity.IsSpawned, roles), entity.transform));
            }

            foreach (CorpseOwner corpse in SceneRegistry<CorpseOwner>.All)
            {
                if (corpse == null || !corpse.TryGetComponent(out Entity body))
                    continue;

                targets.Add(new Target(Describe(body.ObjectId, GhostJumpCandidateKind.Corpse, corpse.Player,
                    corpse.CharacterName, false, body.IsSpawned, roles), body.transform));
            }
        }

        /// <summary>
        /// Finds <paramref name="objectId"/> among <paramref name="targets"/>. A living or ghost entry beats a corpse entry
        /// for the same object, as in the list.
        /// </summary>
        public static bool TryFind(List<Target> targets, int objectId, out Target target)
        {
            bool found = false;
            target = default;
            foreach (Target candidate in targets)
            {
                if (candidate.Candidate.ObjectId == objectId && (!found || candidate.Candidate.Kind < target.Candidate.Kind))
                {
                    target = candidate;
                    found = true;
                }
            }

            return found;
        }

        private static GhostJumpCandidate Describe(int objectId, GhostJumpCandidateKind kind, Player player,
            string characterName, bool observer, bool exists, RoleSubSystem roles)
        {
            string job = string.Empty;
            Department department = Department.None;
            bool antagonist = false;
            if (roles != null && player != null)
            {
                if (roles.TryGetRole(player, out RoleData role) && role != null)
                {
                    job = role.Name;
                    department = IdAccessSubSystem.DepartmentForRole(role.Name);
                    antagonist = role.IsAntagonist;
                }

                antagonist |= roles.IsOperative(player);
            }

            return new GhostJumpCandidate(objectId, kind, characterName, player != null ? player.Ckey : string.Empty,
                job, department, antagonist, observer, exists);
        }
    }
}
