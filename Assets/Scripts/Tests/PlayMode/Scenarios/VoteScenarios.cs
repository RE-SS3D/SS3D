using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Comms;
using SS3D.Systems.Rounds;
using SS3D.Systems.Votes;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a plain player's /vote restart ends the round · Not cheaper because: it crosses the say box, chat's broadcast, the vote's clock and the round's end on a live server, and the console would refuse the same player
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Session)]
    public class VoteScenarios : ScenarioFixture
    {
        [UnityTest]
        public IEnumerator PlayersVoteToRestart_AndTheRoundEnds()
        {
            RoundSubSystem rounds = SubSystems.Get<RoundSubSystem>();
            VoteSubSystem votes = SubSystems.Get<VoteSubSystem>();
            CommsSubSystem comms = SubSystems.Get<CommsSubSystem>();
            LocalSpeechBubbleController sayBox = Object.FindAnyObjectByType<LocalSpeechBubbleController>();
            PermissionSubSystem permissions = SubSystems.Get<PermissionSubSystem>();
            Assert.IsTrue(permissions.TryGetUserRole(ServerHelpers.LocalCkey, out ServerRoleTypes original), "The host has a role");
            votes.SetTimesForTesting(2f);
            comms.ServerSetOocMuted(true, announce: false);
            try
            {
                yield return Vote("/vote restart");
                yield return WaitFor(() => votes.Running != null, "the vote starts, with OOC muted");
                yield return Vote("/vote yes");
                yield return WaitFor(() => votes.Running == null, "the vote ends");
                yield return Hold(0.3f);
                Assert.AreEqual(RoundState.Ongoing, rounds.CurrentRoundState, "An admin is online, so nothing restarts");

                permissions.ChangeUserPermission(ServerHelpers.LocalCkey, ServerRoleTypes.User);
                votes.SetTimesForTesting(2f);
                yield return Vote("/vote restart");
                yield return Vote("/vote yes");
                ChangesRoom = true;
                yield return WaitFor(() => rounds.LastOutcome?.Reason == "The players voted to restart.", "the round ends, and says why");
                Assert.AreNotEqual(RoundState.Ongoing, rounds.CurrentRoundState);
            }
            finally
            {
                permissions.ChangeUserPermission(ServerHelpers.LocalCkey, original);
                comms.ServerSetOocMuted(false, announce: false);
            }

            IEnumerator Vote(string typed)
            {
                sayBox.ComposeWith(typed, send: true);
                yield return Hold(0.2f);
            }
        }
    }
}
