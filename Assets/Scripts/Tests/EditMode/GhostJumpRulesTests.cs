using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Entities.Observing;
using SS3D.Systems.IdAccess;
using UnityEngine;

namespace EditorTests
{
    public sealed class GhostJumpRulesTests
    {
        private const int Caller = 100;

        private static GhostJumpCandidate Living(int id, string name, string job = "Assistant",
            Department department = Department.Civilian, bool antagonist = false, bool exists = true) =>
            new(id, GhostJumpCandidateKind.Living, name, "ck" + id, job, department, antagonist, false, exists);

        private static GhostJumpCandidate Corpse(int id, string name, bool exists = true) =>
            new(id, GhostJumpCandidateKind.Corpse, name, "ck" + id, "Doctor", Department.Medical, false, false, exists);

        private static GhostJumpCandidate Ghost(int id, string name, bool observer = false) =>
            new(id, GhostJumpCandidateKind.Ghost, name, "acct" + id, observer ? string.Empty : "Cargo Technician",
                Department.Cargo, false, observer, true);

        private static List<GhostRosterEntry> Build(bool respawnEnabled, params GhostJumpCandidate[] candidates) =>
            GhostJumpRules.BuildRoster(candidates, Caller, respawnEnabled);

        [Test]
        public void CanUse_OnlyAGhostWhileAStationIsLoaded()
        {
            Assert.IsTrue(GhostJumpRules.CanUse(callerIsGhost: true, stationLoaded: true), "a ghost, in the round or in warmup");
            Assert.IsFalse(GhostJumpRules.CanUse(callerIsGhost: false, stationLoaded: true), "a living caller");
            Assert.IsFalse(GhostJumpRules.CanUse(callerIsGhost: true, stationLoaded: false), "no station yet");
            StringAssert.Contains("Only ghosts", GhostJumpRules.Refusal(false, true));
        }

        [Test]
        public void BuildRoster_ADeadPlayerIsOneRow_TheirBody()
        {
            GhostJumpCandidate body = Corpse(4, "Bob Dead");
            GhostJumpCandidate bobsGhost = new(9, GhostJumpCandidateKind.Ghost, "Bob Dead", body.Account, "Doctor",
                Department.Medical, false, false, true);

            GhostRosterEntry entry = Build(true, bobsGhost, body).Single();
            Assert.AreEqual(4, entry.ObjectId, "the body, not the ghost");
            Assert.AreEqual(GhostRosterGroup.Dead, entry.Group);

            GhostJumpCandidate gone = Corpse(4, "Bob Dead", exists: false);
            Assert.AreEqual(9, Build(true, bobsGhost, gone).Single().ObjectId, "with the body gone, the ghost shows");
        }

        [Test]
        public void BuildRoster_GroupsAliveDeadGhosts_AlphabeticalWithin()
        {
            List<GhostRosterEntry> roster = Build(true,
                Ghost(5, "Zed Ghost"), Corpse(4, "Bob Dead"), Living(3, "carla Alive"), Living(2, "Adam Alive"), Corpse(6, "Amy Dead"));

            Assert.AreEqual(new[] { "Adam Alive", "carla Alive", "Amy Dead", "Bob Dead", "Zed Ghost" }, roster.Select(e => e.Name).ToArray());
            Assert.AreEqual(new[]
            {
                GhostRosterGroup.Alive, GhostRosterGroup.Alive, GhostRosterGroup.Dead, GhostRosterGroup.Dead, GhostRosterGroup.Ghosts,
            }, roster.Select(e => e.Group).ToArray());
        }

        [Test]
        public void BuildRoster_AntagonistsMarkedOnlyWhileRespawnIsOff()
        {
            GhostJumpCandidate op = Living(7, "Op Erator", "Nuclear Operative", Department.None, antagonist: true);

            GhostRosterEntry off = Build(false, op, Living(8, "Crew Member")).First(e => e.ObjectId == 7);
            Assert.AreEqual(GhostRosterGroup.Antagonists, off.Group);
            Assert.IsTrue(off.Antagonist);
            Assert.AreEqual("Nuclear Operative", off.Job);

            GhostRosterEntry on = Build(true, op, Living(8, "Crew Member")).First(e => e.ObjectId == 7);
            Assert.AreEqual(GhostRosterGroup.Alive, on.Group, "reads as ordinary crew while ghosts can respawn");
            Assert.IsFalse(on.Antagonist);
            Assert.AreEqual(GhostJumpRules.CoverJob, on.Job, "the role would give them away");
        }

        [Test]
        public void BuildRoster_WhileRespawnIsOn_AHiddenAntagonistLooksLikeAnAssistant()
        {
            GhostJumpCandidate op = Living(7, "Op Erator", "Nuclear Operative", Department.None, antagonist: true);
            GhostJumpCandidate assistant = Living(8, "Ann Assistant", "Assistant", Department.Civilian);
            List<GhostRosterEntry> roster = Build(true, op, assistant);

            GhostRosterEntry hidden = roster.Single(e => e.ObjectId == 7);
            GhostRosterEntry crew = roster.Single(e => e.ObjectId == 8);
            Assert.AreEqual(crew.Job, hidden.Job, "the same job as a real assistant");
            Assert.AreEqual(crew.Department, hidden.Department, "and the same department edge");
            Assert.AreEqual(crew.Group, hidden.Group);
            Assert.AreEqual(crew.Antagonist, hidden.Antagonist);
            Assert.AreEqual(crew.Observer, hidden.Observer);

            GhostRosterEntry corpse = Build(true, new GhostJumpCandidate(9, GhostJumpCandidateKind.Corpse, "Dead Op", "ck9",
                "Nuclear Operative", Department.None, true, false, true)).Single();
            Assert.AreEqual("Assistant", corpse.Job, "a dead operative is covered too");
        }

        [Test]
        public void ServerAllows_OnlyTheOwningGhost_WithinTheRateLimit()
        {
            int spent = 0;
            bool Budget() { spent++; return spent <= 4; }

            Assert.IsFalse(GhostJumpRules.ServerAllows(false, Budget, true, true, out string refusal), "not the owner");
            Assert.IsNull(refusal, "a stranger hears nothing");
            Assert.AreEqual(0, spent, "and doesn't spend the owner's budget");

            Assert.IsFalse(GhostJumpRules.ServerAllows(true, Budget, false, true, out refusal), "a living caller");
            Assert.IsNotNull(refusal, "the owner hears why");
            Assert.IsFalse(GhostJumpRules.ServerAllows(true, Budget, true, false, out refusal), "no station");
            Assert.IsNotNull(refusal);

            Assert.IsTrue(GhostJumpRules.ServerAllows(true, Budget, true, true, out refusal), "third request");
            Assert.IsTrue(GhostJumpRules.ServerAllows(true, Budget, true, true, out _), "fourth");
            Assert.IsFalse(GhostJumpRules.ServerAllows(true, Budget, true, true, out refusal), "fifth in the window");
            Assert.IsNull(refusal, "dropped silently");
        }

        [Test]
        public void BuildRoster_AntagonistGroupComesFirst()
        {
            List<GhostRosterEntry> roster = Build(false,
                Living(1, "Aaron Crew"), Living(2, "Zoe Op", "Nuclear Operative", Department.None, antagonist: true));
            Assert.AreEqual(2, roster[0].ObjectId);
        }

        [Test]
        public void BuildRoster_DestroyedCorpseIsSkipped()
        {
            List<GhostRosterEntry> roster = Build(true, Corpse(4, "Gone Body", exists: false), Living(2, "Still Here"));
            Assert.AreEqual(new[] { 2 }, roster.Select(e => e.ObjectId).ToArray());
        }

        [Test]
        public void BuildRoster_LeavesOutTheCaller()
        {
            List<GhostRosterEntry> roster = Build(true, Ghost(Caller, "Me Myself"), Living(2, "Someone Else"));
            Assert.AreEqual(new[] { 2 }, roster.Select(e => e.ObjectId).ToArray());
        }

        [Test]
        public void BuildRoster_EmptyWhenOnlyTheCallerIsThere()
        {
            Assert.IsEmpty(Build(true, Ghost(Caller, "Warmup Observer", observer: true)));
        }

        [Test]
        public void BuildRoster_DedupesByObject_LiveStateWins()
        {
            List<GhostRosterEntry> roster = Build(true, Corpse(9, "Revived Person"), Living(9, "Revived Person"));
            Assert.AreEqual(1, roster.Count);
            Assert.AreEqual(GhostRosterGroup.Alive, roster[0].Group);
        }

        [Test]
        public void BuildRoster_ObserverShowsByAccountWithNoJob()
        {
            GhostRosterEntry entry = Build(true, Ghost(5, "Lobby Character", observer: true)).Single();
            Assert.AreEqual("acct5", entry.Name);
            Assert.AreEqual(string.Empty, entry.Job);
            Assert.AreEqual(Department.None, entry.Department);
            Assert.IsTrue(entry.Observer);
        }

        [Test]
        public void BuildRoster_NoCharacterNameFallsBackToAccount()
        {
            Assert.AreEqual("ck2", Build(true, Living(2, string.Empty)).Single().Name);
        }

        [Test]
        public void CheckTarget_RefusesDespawnedMissingAndSelf()
        {
            Assert.AreEqual(GhostJumpOutcome.Jumped, GhostJumpRules.CheckTarget(true, Living(2, "Alive"), Caller));
            Assert.AreEqual(GhostJumpOutcome.NoLongerThere, GhostJumpRules.CheckTarget(true, Corpse(4, "Gone", exists: false), Caller));
            Assert.AreEqual(GhostJumpOutcome.NoLongerThere, GhostJumpRules.CheckTarget(false, default, Caller));
            Assert.AreEqual(GhostJumpOutcome.Self, GhostJumpRules.CheckTarget(true, Ghost(Caller, "Me"), Caller));
        }

        [Test]
        public void Landing_HoversOverABody_LevelWithAGhost()
        {
            Vector3 root = new(3f, 0f, 4f);
            Assert.AreEqual(root + Vector3.up * GhostJumpRules.GhostHoverHeight, GhostJumpRules.Landing(root, false));
            Assert.AreEqual(root, GhostJumpRules.Landing(root, true));
        }

        [Test]
        public void Matches_NameOrJob_AnyCase()
        {
            GhostRosterEntry ada = new() { Name = "Ada Price", Job = "Medical Doctor" };
            Assert.IsTrue(GhostJumpRules.Matches(ada, "ada"));
            Assert.IsTrue(GhostJumpRules.Matches(ada, " DOC "));
            Assert.IsTrue(GhostJumpRules.Matches(ada, ""));
            Assert.IsFalse(GhostJumpRules.Matches(ada, "engineer"));
        }

        [Test]
        public void ResultLine_NamesTheTarget()
        {
            Assert.AreEqual("Jumped to Ada Price", GhostJumpRules.ResultLine(GhostJumpOutcome.Jumped, "Ada Price"));
            Assert.AreEqual("Ada Price is no longer there", GhostJumpRules.ResultLine(GhostJumpOutcome.NoLongerThere, "Ada Price"));
        }
    }

    public sealed class GhostJumpRequestLimitTests
    {
        [Test]
        public void FifthRequestInASecond_IsDropped()
        {
            RequestLimiter limiter = new(GhostJumpAbility.MaxRequestsPerSecond);
            for (int i = 0; i < GhostJumpAbility.MaxRequestsPerSecond; i++)
                Assert.IsTrue(limiter.TryTake(1, 10.0 + i * 0.1), $"request {i + 1}");

            Assert.IsFalse(limiter.TryTake(1, 10.5), "the fifth inside one second");
            Assert.IsTrue(limiter.TryTake(2, 10.5), "another client has its own budget");
        }

        [Test]
        public void AllowedAgainAfterOneSecond()
        {
            RequestLimiter limiter = new(GhostJumpAbility.MaxRequestsPerSecond);
            for (int i = 0; i < GhostJumpAbility.MaxRequestsPerSecond; i++)
                limiter.TryTake(1, 10.0);

            Assert.IsFalse(limiter.TryTake(1, 10.99));
            Assert.IsTrue(limiter.TryTake(1, 11.0));
        }

        [Test]
        public void Disconnect_ClearsTheClient()
        {
            RequestLimiter limiter = new(GhostJumpAbility.MaxRequestsPerSecond);
            for (int i = 0; i < GhostJumpAbility.MaxRequestsPerSecond; i++)
                limiter.TryTake(1, 10.0);

            limiter.Forget(1);
            Assert.AreEqual(0, limiter.TrackedClients);
            Assert.IsTrue(limiter.TryTake(1, 10.1), "a reconnecting client starts fresh");
        }
    }
}
