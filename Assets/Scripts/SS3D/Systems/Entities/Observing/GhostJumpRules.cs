using System;
using System.Collections.Generic;
using SS3D.Systems.IdAccess;
using UnityEngine;

namespace SS3D.Systems.Entities.Observing
{
    /// <summary>The picker's groups, in the order they are listed (<c>observer.md</c> §3).</summary>
    public enum GhostRosterGroup : byte
    {
        /// <summary>Living antagonists; only while respawn is off.</summary>
        Antagonists = 0,
        /// <summary>The living, the Downed and critical among them.</summary>
        Alive = 1,
        /// <summary>Player corpses.</summary>
        Dead = 2,
        Ghosts = 3,
    }

    /// <summary>Where the server found a candidate.</summary>
    public enum GhostJumpCandidateKind : byte
    {
        Living = 0,
        Ghost = 1,
        Corpse = 2,
    }

    /// <summary>What happened to a ghost's jump, sent back to the ghost for its one-line result.</summary>
    public enum GhostJumpOutcome : byte
    {
        Jumped = 0,
        /// <summary>The target despawned since the list was sent.</summary>
        NoLongerThere = 1,
        Self = 2,
        NotAllowed = 3,
        RateLimited = 4,
    }

    /// <summary>One player the server could list, before the rules decide how (server-side; plain data for tests).</summary>
    public readonly struct GhostJumpCandidate
    {
        public readonly int ObjectId;
        public readonly GhostJumpCandidateKind Kind;
        /// <summary>The character name; empty when there is none.</summary>
        public readonly string Name;
        /// <summary>The player's account (ckey).</summary>
        public readonly string Account;
        public readonly string Job;
        public readonly Department Department;
        public readonly bool Antagonist;
        /// <summary>Entered the round through Observe: listed by account.</summary>
        public readonly bool Observer;
        /// <summary>False once the object is destroyed or despawned.</summary>
        public readonly bool Exists;

        public GhostJumpCandidate(int objectId, GhostJumpCandidateKind kind, string name, string account, string job,
            Department department, bool antagonist, bool observer, bool exists)
        {
            ObjectId = objectId;
            Kind = kind;
            Name = name ?? string.Empty;
            Account = account ?? string.Empty;
            Job = job ?? string.Empty;
            Department = department;
            Antagonist = antagonist;
            Observer = observer;
            Exists = exists;
        }
    }

    /// <summary>One row of the picker, sent by TargetRpc to the ghost that asked, and only to it.</summary>
    public struct GhostRosterEntry
    {
        public int ObjectId;
        public string Name;
        public string Job;
        public GhostRosterGroup Group;
        public Department Department;
        /// <summary>Marked as an antagonist; never true while respawn is on.</summary>
        public bool Antagonist;
        /// <summary>Entered through Observe: <see cref="Name"/> is the account and there is no job.</summary>
        public bool Observer;
    }

    /// <summary>
    /// Server rules for a ghost's jump to a player (<c>observer.md</c> §3; /tg/ <c>jumptomob</c> and the orbit menu's
    /// groups). Shared by the ability and the <c>ghostjump</c> console command.
    /// </summary>
    public static class GhostJumpRules
    {
        /// <summary>Ghosts hover about this far above the deck (bug reports show y ≈ 1.06 on a floor at 0).</summary>
        public const float GhostHoverHeight = 1.05f;

        /// <summary>The picker's line when the list is empty.</summary>
        public const string EmptyRosterLine = "Nobody to jump to yet";

        /// <summary>
        /// Why the caller may not jump, or null when they may: only a ghost's owner, only while a station is loaded
        /// (warmup included, <see cref="ObserveRules.StationLoaded"/>).
        /// </summary>
        public static string Refusal(bool callerIsGhost, bool stationLoaded)
        {
            if (!callerIsGhost) return "Only ghosts can jump.";
            return stationLoaded ? null : "There is no station to jump around yet.";
        }

        public static bool CanUse(bool callerIsGhost, bool stationLoaded) => Refusal(callerIsGhost, stationLoaded) == null;

        /// <summary>
        /// The job a hidden antagonist shows while respawn is on. Every crew player has a job (roles fall back to
        /// Assistant), so a blank one would single the antagonists out (independent review of PR #1670).
        /// </summary>
        public const string CoverJob = "Assistant";

        /// <summary>
        /// Server: whether a roster or jump request is served. Only the ghost's owner, within the rate limit
        /// (<paramref name="withinRateLimit"/> is evaluated only for the owner, so a stranger can't spend its budget),
        /// and only for a ghost while a station is loaded. <paramref name="refusal"/> is set only when the caller should
        /// hear why; a stranger or a rate-limited request is dropped silently.
        /// </summary>
        public static bool ServerAllows(bool fromOwner, Func<bool> withinRateLimit, bool callerIsGhost, bool stationLoaded,
            out string refusal)
        {
            refusal = null;
            if (!fromOwner || !withinRateLimit())
                return false;

            refusal = Refusal(callerIsGhost, stationLoaded);
            return refusal == null;
        }

        /// <summary>
        /// The picker's rows: everyone who still exists but the caller, one row per object (a living entry beats a
        /// ghost one, a ghost one a corpse one), grouped Antagonists (living, only while respawn is off), Alive, Dead,
        /// Ghosts, alphabetical within each group. While respawn is on, an antagonist reads as ordinary crew with no
        /// job, so a ghost can't carry who they are back into the round (owner, 2026-12-07). A dead player is one row:
        /// their body under Dead, not their ghost as well; a ghost shows only while it has no body on the list (an
        /// observer, or a body that is gone), so many deaths don't double the list (owner, 2026-12-07).
        /// </summary>
        public static List<GhostRosterEntry> BuildRoster(IEnumerable<GhostJumpCandidate> candidates, int callerObjectId,
            bool respawnEnabled)
        {
            Dictionary<int, GhostJumpCandidate> byObject = new();
            foreach (GhostJumpCandidate candidate in candidates)
            {
                if (!candidate.Exists || candidate.ObjectId == callerObjectId)
                    continue;

                if (!byObject.TryGetValue(candidate.ObjectId, out GhostJumpCandidate seen) || candidate.Kind < seen.Kind)
                    byObject[candidate.ObjectId] = candidate;
            }

            HashSet<string> accountsWithABody = new(StringComparer.Ordinal);
            foreach (GhostJumpCandidate candidate in byObject.Values)
            {
                if (candidate.Kind == GhostJumpCandidateKind.Corpse && !string.IsNullOrEmpty(candidate.Account))
                    accountsWithABody.Add(candidate.Account);
            }

            List<GhostRosterEntry> roster = new(byObject.Count);
            foreach (GhostJumpCandidate candidate in byObject.Values)
            {
                if (candidate.Kind == GhostJumpCandidateKind.Ghost && accountsWithABody.Contains(candidate.Account))
                    continue;

                roster.Add(ToEntry(candidate, respawnEnabled));
            }

            roster.Sort((a, b) =>
            {
                int byGroup = a.Group.CompareTo(b.Group);
                if (byGroup != 0) return byGroup;
                int byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                return byName != 0 ? byName : a.ObjectId.CompareTo(b.ObjectId);
            });
            return roster;
        }

        /// <summary>
        /// Checks a picked target again on the server: it still exists and isn't the caller. A target who died since
        /// the list was sent is still a valid pick: their body is the same object (/tg/ <c>is_valid_poi</c>).
        /// </summary>
        public static GhostJumpOutcome CheckTarget(bool found, GhostJumpCandidate target, int callerObjectId)
        {
            if (found && target.ObjectId == callerObjectId) return GhostJumpOutcome.Self;
            return found && target.Exists ? GhostJumpOutcome.Jumped : GhostJumpOutcome.NoLongerThere;
        }

        /// <summary>Where the ghost lands: hovering over a body's root, or level with a ghost target.</summary>
        public static Vector3 Landing(Vector3 targetRoot, bool targetIsGhost) =>
            targetIsGhost ? targetRoot : targetRoot + Vector3.up * GhostHoverHeight;

        /// <summary>The ghost's one-line result for <paramref name="outcome"/>.</summary>
        public static string ResultLine(GhostJumpOutcome outcome, string targetName)
        {
            string name = string.IsNullOrEmpty(targetName) ? "They" : targetName;
            return outcome switch
            {
                GhostJumpOutcome.Jumped => $"Jumped to {name}",
                GhostJumpOutcome.NoLongerThere => $"{name} is no longer there",
                GhostJumpOutcome.Self => "You're already there",
                GhostJumpOutcome.RateLimited => "Too many jumps, wait a moment",
                _ => "You can't jump right now",
            };
        }

        /// <summary>The picker's search: <paramref name="query"/> in the name or the job, any case; an empty query matches all.</summary>
        public static bool Matches(GhostRosterEntry entry, string query)
        {
            if (string.IsNullOrWhiteSpace(query))
                return true;

            string q = query.Trim();
            return (entry.Name ?? string.Empty).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                || (entry.Job ?? string.Empty).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static GhostRosterEntry ToEntry(GhostJumpCandidate candidate, bool respawnEnabled)
        {
            bool marked = candidate.Antagonist && !respawnEnabled;
            bool hideRole = candidate.Antagonist && respawnEnabled;
            string name = candidate.Observer || string.IsNullOrEmpty(candidate.Name) ? candidate.Account : candidate.Name;
            return new GhostRosterEntry
            {
                ObjectId = candidate.ObjectId,
                Name = name,
                Job = candidate.Observer ? string.Empty : hideRole ? CoverJob : candidate.Job,
                Department = candidate.Observer ? Department.None
                    : hideRole ? IdAccessSubSystem.DepartmentForRole(CoverJob) : candidate.Department,
                Antagonist = marked,
                Observer = candidate.Observer,
                Group = candidate.Kind switch
                {
                    GhostJumpCandidateKind.Living => marked ? GhostRosterGroup.Antagonists : GhostRosterGroup.Alive,
                    GhostJumpCandidateKind.Corpse => GhostRosterGroup.Dead,
                    _ => GhostRosterGroup.Ghosts,
                },
            };
        }
    }
}
