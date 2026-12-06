using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Entities;
using SS3D.UI.Lobby;
using UnityEngine.UIElements;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The lobby's Players tab (UI bible, "Players"): the pure status and ping rules, the rows' order and the stats
    /// row, then the view painting a snapshot. No panel: the tree is checked as built.
    /// </summary>
    public sealed class LobbyPlayersTests
    {
        private static LobbyPlayerEntry Entry(string name, int ping = 40) => new() { Name = name, PingMs = ping };

        // ---- Status ----

        [Test]
        public void Lobby_ReadyNotReadyAndObserving()
        {
            LobbyPlayerEntry ready = Entry("a");
            ready.Ready = true;
            Assert.AreEqual(LobbyPlayerStatus.Ready, LobbyPlayersModel.State(ready, false, true).Status);
            Assert.AreEqual("Ready", LobbyPlayersModel.State(ready, false, true).Label);
            Assert.AreEqual(LobbyPlayerStatus.NotReady, LobbyPlayersModel.State(Entry("b"), false, true).Status);
            Assert.AreEqual("Not ready", LobbyPlayersModel.State(Entry("b"), false, true).Label);

            LobbyPlayerEntry ghost = Entry("c");
            ghost.HasEntity = true;
            ghost.IsGhost = true;
            Assert.AreEqual(LobbyPlayerStatus.Observing, LobbyPlayersModel.State(ghost, false, true).Status,
                "A ghost before the round is observing");
        }

        [Test]
        public void InRound_SaysWhoIsPlayingAndNeverTheJob()
        {
            LobbyPlayerEntry body = Entry("a");
            body.HasEntity = true;
            LobbyPlayerState inRound = LobbyPlayersModel.State(body, true, true);
            Assert.AreEqual(LobbyPlayerStatus.InRound, inRound.Status);
            Assert.AreEqual("In round", inRound.Label);

            LobbyPlayerEntry ghost = body;
            ghost.IsGhost = true;
            Assert.AreEqual(LobbyPlayerStatus.Ghost, LobbyPlayersModel.State(ghost, true, true).Status);

            LobbyPlayerState waiting = LobbyPlayersModel.State(Entry("b"), true, true);
            Assert.AreEqual(LobbyPlayerStatus.InLobby, waiting.Status, "Not joined yet, whether ready or not");
            Assert.AreEqual("In lobby", waiting.Label);
        }

        [Test]
        public void ReadyIsIgnoredOnceTheRoundRuns()
        {
            LobbyPlayerEntry ready = Entry("a");
            ready.Ready = true;
            Assert.AreEqual(LobbyPlayerStatus.InLobby, LobbyPlayersModel.State(ready, true, true).Status);
        }

        [Test]
        public void Loading_TakesOverEitherPhase()
        {
            LobbyPlayerEntry loading = Entry("b", -1);
            loading.Ready = true;
            Assert.AreEqual(LobbyPlayerStatus.Loading, LobbyPlayersModel.State(loading, false, true).Status,
                "No ping reported yet: still loading, before anything else");
            loading.HasEntity = true;
            Assert.AreEqual(LobbyPlayerStatus.Loading, LobbyPlayersModel.State(loading, true, false).Status,
                "Loading gives nothing away, so even a living viewer sees it");
        }

        [Test]
        public void InRound_ALivingViewerGetsNoStatus_SoNoDeathIsGivenAway()
        {
            // On a living client a ghost is never spawned, so the dead look like they have no entity at all.
            LobbyPlayerEntry alive = Entry("a");
            alive.HasEntity = true;
            LobbyPlayerEntry deadAsSeenByTheLiving = Entry("b");
            LobbyPlayerEntry inLobby = Entry("c");
            inLobby.Ready = true;
            foreach (LobbyPlayerEntry player in new[] { alive, deadAsSeenByTheLiving, inLobby })
            {
                Assert.AreEqual(LobbyPlayerStatus.Hidden, LobbyPlayersModel.State(player, true, false).Status, player.Name);
            }

            Assert.AreEqual(LobbyPlayerStatus.Ready, LobbyPlayersModel.State(inLobby, false, false).Status,
                "Before the round nobody has died, so everyone gets the lobby statuses");
        }

        [Test]
        public void TheHostIsNeverLoading_ItNeverReportsAPing()
        {
            LobbyPlayerEntry host = Entry("henk", -1);
            host.IsHost = true;
            Assert.AreEqual(LobbyPlayerStatus.NotReady, LobbyPlayersModel.State(host, false, true).Status);
        }

        // ---- Ping ----

        [TestCase(0, LobbyPingTier.Good, 3)]
        [TestCase(69, LobbyPingTier.Good, 3)]
        [TestCase(70, LobbyPingTier.Fair, 2)]
        [TestCase(129, LobbyPingTier.Fair, 2)]
        [TestCase(130, LobbyPingTier.Poor, 1)]
        [TestCase(900, LobbyPingTier.Poor, 1)]
        public void Ping_TiersLightTheBars(int ms, LobbyPingTier tier, int lit)
        {
            LobbyPing ping = LobbyPlayersModel.Ping(ms);
            Assert.AreEqual(tier, ping.Tier);
            Assert.AreEqual(lit, ping.Lit);
            Assert.AreEqual(ms + " ms", ping.Label);
            Assert.IsFalse(ping.Local);
        }

        [Test]
        public void Ping_UnknownLightsNothing_AndTheHostIsLocal()
        {
            LobbyPing unknown = LobbyPlayersModel.Ping(-1);
            Assert.AreEqual(LobbyPingTier.Unknown, unknown.Tier);
            Assert.AreEqual(0, unknown.Lit);

            LobbyPing local = LobbyPlayersModel.Ping(0, true);
            Assert.IsTrue(local.Local);
            Assert.AreEqual("local", local.Label);
            Assert.AreEqual(0, local.Lit, "The host has no bars");
        }

        [Test]
        public void Ping_OnlyAVerySlowConnectionIsWarnedAbout()
        {
            Assert.IsFalse(LobbyPlayersModel.Ping(LobbyPlayersModel.SlowFromMs - 1).Slow);
            Assert.IsTrue(LobbyPlayersModel.Ping(LobbyPlayersModel.SlowFromMs).Slow);
            Assert.IsFalse(LobbyPlayersModel.Ping(100).Slow);
        }

        // ---- The snapshot ----

        [Test]
        public void Build_PutsTheHostFirstThenEveryoneByName_AndCountsAgainstTheCap()
        {
            LobbyPlayerEntry host = Entry("zed", 0);
            host.IsHost = true;
            LobbyPlayerEntry you = Entry("Mira", 38);
            you.IsYou = true;
            LobbyPlayersSnapshot snapshot = LobbyPlayersModel.Build(new[] { Entry("pip"), you, host, Entry("ana") }, false, true, 40);

            CollectionAssert.AreEqual(new[] { "zed", "ana", "Mira", "pip" }, snapshot.Rows.Select(r => r.Name).ToArray());
            Assert.AreEqual("4 / 40", snapshot.CountText);
            Assert.IsTrue(snapshot.HasHost);
            Assert.AreEqual("zed", snapshot.HostName);
            Assert.AreEqual("38 ms", snapshot.YourPing.Label);
            Assert.IsTrue(snapshot.Rows[0].Ping.Local, "The host's ping reads local");
        }

        [Test]
        public void Build_WithNoHostOrCap_ReadsDashesAndABareCount()
        {
            LobbyPlayersSnapshot snapshot = LobbyPlayersModel.Build(new[] { Entry("ana") }, false, true, 0);
            Assert.AreEqual("1", snapshot.CountText);
            Assert.IsFalse(snapshot.HasHost);
            Assert.AreEqual("—", snapshot.HostName);
            Assert.AreEqual(LobbyPingTier.Unknown, snapshot.YourPing.Tier, "Nobody is you here");
        }

        [Test]
        public void Build_KeepsAdminAndYouOnTheRow()
        {
            LobbyPlayerEntry admin = Entry("hal");
            admin.IsAdmin = true;
            admin.IsYou = true;
            LobbyPlayerRow row = LobbyPlayersModel.Build(new[] { admin }, false, true, 40).Rows[0];
            Assert.IsTrue(row.IsAdmin);
            Assert.IsTrue(row.IsYou);
            Assert.IsFalse(row.IsHost);
        }

        // ---- The view ----

        [Test]
        public void View_PaintsOneRowPerAccount_AndReusesThemOnARepaint()
        {
            LobbyPlayerEntry host = Entry("henk", 0);
            host.IsHost = true;
            host.IsAdmin = true;
            LobbyPlayerEntry ready = Entry("ana", 41);
            ready.Ready = true;
            List<LobbyPlayerEntry> entries = new() { host, ready, Entry("nova", 212) };

            LobbyPlayersView view = new();
            view.Set(LobbyPlayersModel.Build(entries, false, true, 40));
            List<VisualElement> rows = view.Root.Query(className: "lobby-players__row").ToList();
            Assert.AreEqual(3, rows.Count);
            Assert.AreEqual("3 / 40", view.Root.Q<Label>("players-count").text);
            Assert.AreEqual("henk", view.Root.Q<Label>("players-host").text);
            Assert.IsTrue(rows[0].ClassListContains("lobby-players__row--host"));
            VisualElement firstRow = rows[0];

            entries.RemoveAt(2);
            view.Set(LobbyPlayersModel.Build(entries, false, true, 40));
            List<VisualElement> after = view.Root.Query(className: "lobby-players__row").ToList();
            Assert.AreEqual(2, after.Count, "A player who left loses their row");
            Assert.AreSame(firstRow, after[0], "Rows are rebound in place, not rebuilt");
            Assert.AreEqual("Ready", after[1].Q<Label>(className: "lobby-players__state-label").text);
        }

        [Test]
        public void View_LeavesTheStatusCellEmpty_WhenTheStatusIsHidden()
        {
            LobbyPlayerEntry body = Entry("ana");
            body.HasEntity = true;
            LobbyPlayersView view = new();
            view.Set(LobbyPlayersModel.Build(new[] { body }, true, true, 40));
            VisualElement state = view.Root.Q(className: "lobby-players__state");
            Assert.AreEqual(DisplayStyle.Flex, state.style.display.value);
            Assert.AreEqual("In round", state.Q<Label>(className: "lobby-players__state-label").text);

            view.Set(LobbyPlayersModel.Build(new[] { body }, true, false, 40));
            Assert.AreEqual(DisplayStyle.None, state.style.display.value, "A living viewer's row shows no status");
            Assert.AreEqual("40 ms", view.Root.Q<Label>(className: "lobby-players__ms").text, "The ping still shows");
        }

        // ---- The ping report (Player, server side) ----

        [Test]
        public void PingReport_IsClamped_AndTakenAtMostOncePerSecond()
        {
            float next = 0f;
            Assert.IsTrue(Player.TryAcceptPingReport(50000, false, 10f, ref next, out int ms));
            Assert.AreEqual(Player.MaxPingMs, ms, "A nonsense figure is clamped for everyone who reads it");
            Assert.AreEqual(10f + Player.PingAcceptSeconds, next);

            Assert.IsFalse(Player.TryAcceptPingReport(40, false, 10.5f, ref next, out _), "Too soon after the last one");
            Assert.AreEqual(10f + Player.PingAcceptSeconds, next, "A dropped report doesn't push the window on");

            Assert.IsTrue(Player.TryAcceptPingReport(-7, false, 11f, ref next, out ms));
            Assert.AreEqual(0, ms);
        }

        [Test]
        public void PingReport_FromTheHostIsDropped()
        {
            float next = 0f;
            Assert.IsFalse(Player.TryAcceptPingReport(40, true, 10f, ref next, out _));
            Assert.AreEqual(0f, next);
        }

        [Test]
        public void View_TagsTheHostAdminAndYou_AndColoursASlowPing()
        {
            LobbyPlayerEntry slow = Entry("ines", 212);
            slow.IsYou = true;
            slow.IsAdmin = true;
            LobbyPlayersView view = new();
            view.Set(LobbyPlayersModel.Build(new[] { slow }, false, true, 40));
            VisualElement row = view.Root.Q(className: "lobby-players__row");
            Assert.AreEqual(DisplayStyle.Flex, row.Q(className: "lobby-players__tag--you").style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, row.Q(className: "lobby-players__tag--admin").style.display.value);
            Assert.AreEqual(DisplayStyle.None, row.Q(className: "lobby-players__tag--host").style.display.value);
            Assert.IsTrue(row.Q(className: "lobby-players__ms").ClassListContains("lobby-players__ms--poor"));
            Assert.IsFalse(string.IsNullOrEmpty(row.Q(className: "lobby-players__ping").tooltip), "A slow connection says so");
        }
    }
}
