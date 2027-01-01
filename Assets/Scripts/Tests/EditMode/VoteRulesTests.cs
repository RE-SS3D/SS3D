using NUnit.Framework;
using SS3D.Permissions;
using SS3D.Systems.Votes;

namespace SS3D.Tests.EditMode
{
    /// <summary>When a player vote may start, whose votes count, and what wins (round-config.md §7a).</summary>
    public sealed class VoteRulesTests
    {
        private static readonly string[] Stations = { "Classic MiniStation", "Firststation", "Third" };

        private static VoteRequest Allowed(VoteKind kind) =>
            new() { Kind = kind, Role = ServerRoleTypes.None, IsRoundOngoing = true, Maps = 2 };

        private static Ballot NewBallot() => new(VoteKind.Map, Stations, 1, 60);

        [Test]
        public void AnyoneButTheRestricted_MayStartOne([Values] VoteKind kind, [Values] ServerRoleTypes role)
        {
            VoteRequest request = Allowed(kind);
            request.Role = role;
            Assert.AreEqual(role != ServerRoleTypes.Restricted, VoteRules.Refusal(request) == null);
        }

        [Test]
        public void OneAtATime_AndNotWhileOff([Values] VoteKind kind)
        {
            VoteRequest running = Allowed(kind);
            running.IsRunning = true;
            running.Role = ServerRoleTypes.ServerOwner;
            Assert.IsNotNull(VoteRules.Refusal(running));
            VoteRequest off = Allowed(kind);
            off.IsOff = true;
            Assert.IsNotNull(VoteRules.Refusal(off));
        }

        [Test]
        public void PlayersWait_AdminsDoNot()
        {
            VoteRequest soon = Allowed(VoteKind.Restart);
            soon.SecondsToWait = 61;
            StringAssert.Contains("2 minutes", VoteRules.Refusal(soon));
            soon.Role = ServerRoleTypes.Administrator;
            Assert.IsNull(VoteRules.Refusal(soon));
        }

        [Test]
        public void TheLastRoundBeforeTheServerRestarts_HasNoNextMap()
        {
            VoteRequest last = Allowed(VoteKind.Map);
            last.IsLastRound = true;
            last.Role = ServerRoleTypes.ServerOwner;
            StringAssert.Contains("restarts", VoteRules.Refusal(last));
            last.Kind = VoteKind.Restart;
            Assert.IsNull(VoteRules.Refusal(last));
        }

        [Test]
        public void RestartNeedsARound_MapNeedsAChoiceNotMadeYet()
        {
            VoteRequest lobby = Allowed(VoteKind.Restart);
            lobby.IsRoundOngoing = false;
            Assert.IsNotNull(VoteRules.Refusal(lobby));
            lobby.Kind = VoteKind.Map;
            Assert.IsNull(VoteRules.Refusal(lobby), "the lobby may pick the map");
            lobby.Maps = 1;
            Assert.IsNotNull(VoteRules.Refusal(lobby));
            lobby.Maps = 2;
            lobby.IsMapDecided = true;
            Assert.IsNotNull(VoteRules.Refusal(lobby));
        }

        [TestCase(1, 1, true)]
        [TestCase(2, 3, true)]
        [TestCase(2, 4, false)]
        [TestCase(3, 4, true)]
        [TestCase(0, 0, false)]
        public void RestartTakesMoreThanHalfOfEveryone(int yes, int connected, bool passes) =>
            Assert.AreEqual(passes, VoteRules.RestartPasses(yes, connected));

        [Test]
        public void MostVotesWin_ATieKeepsTheCurrentMapOrIsChance()
        {
            Assert.AreEqual(1, VoteRules.MapWinner(new[] { 1, 3, 0 }, 0, _ => 0));
            Assert.AreEqual(0, VoteRules.MapWinner(new[] { 2, 2, 1 }, 0, _ => 1));
            Assert.AreEqual(1, VoteRules.MapWinner(new[] { 0, 2, 2 }, 0, _ => 0));
            Assert.AreEqual(2, VoteRules.MapWinner(new[] { 0, 2, 2 }, 0, _ => 1));
            Assert.AreEqual(-1, VoteRules.MapWinner(new[] { 0, 0 }, 0, _ => 0), "nobody voted");
        }

        [Test]
        public void ALaterVoteReplacesTheFirst_AndLeaversDoNotCount()
        {
            Ballot ballot = NewBallot();
            ballot.Cast("Bob", 0);
            ballot.Cast("Bob", 1);
            ballot.Cast("Cid", 1);
            ballot.Cast("Gone", 2);
            CollectionAssert.AreEqual(new[] { 0, 2, 0 }, ballot.Count(new[] { "Bob", "Cid", "Dan", "Bob" }));
        }

        [TestCase("2", 1)]
        [TestCase("firststation", 1)]
        [TestCase("classic ministation", 0)]
        [TestCase("0", -1)]
        [TestCase("4", -1)]
        [TestCase("-1", -1)]
        [TestCase("99999999999", -1)]
        [TestCase("", -1)]
        [TestCase("yes", -1)]
        public void AnOptionIsItsNumberOrItsName(string text, int option) => Assert.AreEqual(option, NewBallot().OptionOf(text));
    }
}
