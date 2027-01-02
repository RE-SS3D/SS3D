using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Rounds;
using SS3D.UI.Lobby;
using SS3D.UI.Shell;
using UnityEngine.UIElements;

namespace SS3D.Tests.EditMode
{
    /// <summary>Round-end loop P1 (<c>2026-11_round-end-loop</c>): outcome per trigger, the beat and hold, the viewer's summary, auto-start.</summary>
    public sealed class RoundEndLoopTests
    {
        private static RoundOutcomePlayer Player(string ckey, string name, string job, bool alive, bool antagonist = false) =>
            new() { Ckey = ckey, Name = name, Job = job, Alive = alive, Antagonist = antagonist };

        private static RoundOutcome Outcome(RoundEndRequest request, params RoundOutcomePlayer[] players) =>
            RoundOutcomeBuilder.Build(request, 12, "Secret", "Nuclear Emergency", "ministation", 1721, players, "Operatives");

        [Test]
        public void Timer_HasNoWinner_AndSaysTimeRanOut()
        {
            RoundOutcome outcome = Outcome(RoundEndRequest.Timer);

            Assert.AreEqual(RoundEndTrigger.Timer, outcome.Trigger);
            Assert.AreEqual(RoundWinner.None, outcome.Winner);
            Assert.AreEqual("Time ran out.", outcome.Reason);
            Assert.IsFalse(outcome.StationDestroyed);
        }

        [Test]
        public void Admin_HasNoWinner_AndSaysEndedByAnAdmin()
        {
            RoundOutcome outcome = Outcome(RoundEndRequest.Admin);

            Assert.AreEqual(RoundEndTrigger.Admin, outcome.Trigger);
            Assert.AreEqual(RoundWinner.None, outcome.Winner);
            Assert.AreEqual("Ended by an admin.", outcome.Reason);
        }

        [Test]
        public void Detonation_IsAnOperativeWin_WithTheStationDestroyed()
        {
            RoundOutcome outcome = Outcome(RoundEndRequest.Detonation);

            Assert.AreEqual(RoundEndTrigger.GamemodeCondition, outcome.Trigger);
            Assert.AreEqual(RoundWinner.Operatives, outcome.Winner);
            Assert.IsTrue(outcome.StationDestroyed);
            Assert.AreEqual("The nuclear device detonated.", outcome.Reason);
            Assert.AreEqual("Operatives win", RoundOutcomeText.Title(outcome.Winner));
        }

        [Test]
        public void Build_RecordsRoundFacts()
        {
            RoundOutcome outcome = Outcome(RoundEndRequest.Timer);

            Assert.AreEqual(12, outcome.RoundId);
            Assert.AreEqual("Secret", outcome.ConfiguredMode);
            Assert.AreEqual("Nuclear Emergency", outcome.Mode);
            Assert.AreEqual("ministation", outcome.Map);
            Assert.AreEqual(1721, outcome.DurationSeconds);
            Assert.AreEqual("28:41", RoundOutcomeText.Duration(outcome.DurationSeconds));
        }

        [Test]
        public void Build_KeepsARespawnedPlayerOnce_AsTheirLatestBody()
        {
            RoundOutcome outcome = Outcome(RoundEndRequest.Timer,
                Player("ada", "Ada Vance", "Chief Engineer", alive: false),
                Player("bo", "Bo Sterling", "Cargo Technician", alive: true),
                Player("ada", "Ada Vance", "Chief Engineer", alive: true));

            Assert.AreEqual(2, outcome.Players.Length);
            Assert.IsTrue(outcome.Players.Single(p => p.Ckey == "ada").Alive);
        }

        [Test]
        public void Build_FillsMissingNameAndJob_AndDropsRowsWithoutCkey()
        {
            RoundOutcome outcome = Outcome(RoundEndRequest.Timer, Player("ada", "", "", true), Player("", "Nobody", "Clown", true));

            Assert.AreEqual(1, outcome.Players.Length);
            Assert.AreEqual("ada", outcome.Players[0].Name);
            Assert.AreEqual("Crew", outcome.Players[0].Job);
        }

        [Test]
        public void Build_NoAntagonists_HasNoAntagonistRoster()
        {
            RoundOutcome outcome = Outcome(RoundEndRequest.Timer, Player("ada", "Ada", "Captain", true));

            Assert.AreEqual("", outcome.AntagonistLabel);
            Assert.IsFalse(new RoundSummaryModel(outcome, "ada").HasAntagonists);
            Assert.AreEqual("EVERYONE", new RoundSummaryModel(outcome, "ada").CrewLabel);
        }

        [Test]
        public void Summary_HighlightsTheViewer_AndSpellsOutTheirFate()
        {
            RoundOutcome outcome = Outcome(RoundEndRequest.Detonation,
                Player("ada", "Ada Vance", "Chief Engineer", alive: false),
                Player("bo", "Bo Sterling", "Cargo Technician", alive: true),
                Player("vik", "Viktor Kessler", "Nuclear Operative", alive: true, antagonist: true));

            RoundSummaryModel model = new(outcome, "ada");

            Assert.AreEqual(RoundSummaryModel.FateKind.Dead, model.Fate);
            Assert.AreEqual("Dead", model.FateText);
            Assert.AreEqual("Ada Vance, Chief Engineer", model.FateWho);
            Assert.AreEqual("Ghost", model.FateNote);
            Assert.AreEqual("Cargo Technician", new RoundSummaryModel(outcome, "bo").FateNote, "The living read their job");
            Assert.AreEqual(1, model.Crew.Count(r => r.IsViewer));
            Assert.AreEqual(2, model.Crew.Count);
            Assert.AreEqual(1, model.Antagonists.Count);
            Assert.AreEqual("CREW", model.CrewLabel);
            Assert.AreEqual("1 / 2", model.CrewCount);
            Assert.IsTrue(model.ShowConfiguredMode);
        }

        [Test]
        public void Summary_ViewerWhoNeverTookABody_IsNotPlayed()
        {
            RoundSummaryModel model = new(Outcome(RoundEndRequest.Admin, Player("bo", "Bo", "Chef", true)), "lobbyist");

            Assert.AreEqual(RoundSummaryModel.FateKind.NotPlayed, model.Fate);
            Assert.AreEqual("In the lobby this round", model.FateWho);
            Assert.AreEqual("In the lobby this round", model.FateNote);
            Assert.IsFalse(model.Crew.Any(r => r.IsViewer));
        }

        [Test]
        public void Overlay_RestartNotice_FollowsAnAdminWhileTheSummaryIsUp()
        {
            RoundSummaryModel model = new(Outcome(RoundEndRequest.Timer, Player("ada", "Ada", "Engineer", alive: true)), "ada");
            RoundEndOverlay overlay = new(null);
            VisualElement layer = new();
            overlay.Attach(layer);
            int Notices() => layer.Query<Label>("round-end-restart").ToList().Count(l => l.style.display != DisplayStyle.None);

            overlay.Show(model, 30, held: false);
            Assert.AreEqual(0, Notices());

            overlay.ShowRestart(true);
            overlay.Show(model, 29, held: false);
            Assert.AreEqual(2, Notices(), "Once on the panel's footer, once on the collapsed banner");

            overlay.ShowRestart(false);
            Assert.AreEqual(0, Notices(), "An admin called it off");
        }

        [TestCase(false, ServerRestart.None, false)]
        [TestCase(false, ServerRestart.AfterRound, true)]
        [TestCase(false, ServerRestart.Now, true)]
        [TestCase(true, ServerRestart.None, true, Description = "the round limit, which no admin can call off")]
        public void TheSummary_SaysTheServerRestarts(bool byLimit, ServerRestart planned, bool says) =>
            Assert.AreEqual(says, ServerRestartRules.ShowsOnSummary(new RoundOutcome { ServerRestarts = byLimit }, planned));

        [Test]
        public void Overlay_HeldThenResumed_DropsThePauseIconsAndThePulse()
        {
            RoundSummaryModel model = new(Outcome(RoundEndRequest.Timer, Player("ada", "Ada", "Engineer", alive: true)), "ada");
            RoundEndOverlay overlay = new(null);
            VisualElement layer = new();
            overlay.Attach(layer);

            overlay.Show(model, 30, held: true);

            Label paused = layer.Q<Label>("round-end-paused");
            List<VisualElement> icons = layer.Query(className: "round-end__icon--pause").ToList();
            Assert.AreEqual(2, icons.Count, "One on the panel, one on the banner");
            Assert.AreEqual(DisplayStyle.Flex, paused.style.display.value);

            // Without a panel no timer runs, so put the pulse in its far look by hand.
            foreach (VisualElement pulsing in icons.Append(paused))
                pulsing.AddToClassList(UiMotion.PulseClass);

            overlay.Show(model, 30, held: false);

            Assert.IsEmpty(layer.Query(className: "round-end__icon--pause").ToList());
            Assert.IsEmpty(layer.Query(className: UiMotion.PulseClass).ToList());
            Assert.IsTrue(icons.All(icon => icon.ClassListContains("round-end__icon--clock")));
            Assert.AreEqual(DisplayStyle.None, paused.style.display.value);
        }

        [TestCase(RoundWinner.Operatives, "skull")]
        [TestCase(RoundWinner.OperativesMinor, "skull")]
        [TestCase(RoundWinner.Crew, "trophy")]
        [TestCase(RoundWinner.None, null)]
        public void WinnerGlyph_IsOnlyForAWinner(RoundWinner winner, string expected) =>
            Assert.AreEqual(expected, RoundSummaryView.WinnerGlyph(winner));

        [Test]
        public void LastRoundTab_CrewRowsTakeTheirDepartment_OnceTheJobsArrive()
        {
            RoundOutcome outcome = Outcome(RoundEndRequest.Timer, Player("ada", "Ada Vance", "Chief Engineer", alive: true));
            string engineering = LobbyView.DepartmentClass(Department.Engineering);
            LobbyLastRoundView tab = new();

            tab.Set(new RoundSummaryModel(outcome, "ada"), null, _ => Department.None);
            Assert.IsFalse(tab.Root.Q("round-end-row-you").ClassListContains(engineering));

            // The lobby passes a new model of the same round once it has the job list.
            tab.Set(new RoundSummaryModel(outcome, "ada"), null, _ => Department.Engineering);
            Assert.IsTrue(tab.Root.Q("round-end-row-you").ClassListContains(engineering));
        }

        [Test]
        public void Beat_RunsThirtySeconds_ThenEnds()
        {
            RoundEndBeat beat = new();
            beat.Begin();
            Assert.AreEqual(RoundEndBeat.Seconds, beat.SecondsLeft);

            int ticks = 0;
            while (!beat.Tick())
                ticks++;

            Assert.AreEqual(RoundEndBeat.Seconds - 1, ticks);
            Assert.IsFalse(beat.Running);
        }

        [Test]
        public void Beat_Held_DoesNotAdvance_UntilResumed()
        {
            RoundEndBeat beat = new();
            beat.Begin();
            beat.Tick();
            Assert.IsTrue(beat.SetHeld(true));

            for (int i = 0; i < 100; i++)
                Assert.IsFalse(beat.Tick());
            Assert.AreEqual(RoundEndBeat.Seconds - 1, beat.SecondsLeft);

            Assert.IsTrue(beat.SetHeld(false));
            beat.Tick();
            Assert.AreEqual(RoundEndBeat.Seconds - 2, beat.SecondsLeft);
        }

        [Test]
        public void Beat_CannotBeHeld_WhenNotRunning_OrTwice()
        {
            RoundEndBeat beat = new();
            Assert.IsFalse(beat.SetHeld(true));

            beat.Begin();
            Assert.IsTrue(beat.SetHeld(true));
            Assert.IsFalse(beat.SetHeld(true));
        }

        [Test]
        public void Beat_Skip_EndsARunningBeat_HeldOrNot()
        {
            RoundEndBeat beat = new();
            beat.Begin();
            beat.Tick();
            Assert.IsTrue(beat.SetHeld(true));

            Assert.IsTrue(beat.Skip());

            Assert.IsFalse(beat.Running);
            Assert.IsFalse(beat.Held);
            Assert.AreEqual(0, beat.SecondsLeft);
            Assert.IsFalse(beat.Tick());
        }

        [Test]
        public void Beat_SkipNext_SkipsTheNextBeatOnce()
        {
            RoundEndBeat beat = new() { SkipNext = true };

            beat.Begin(30);
            Assert.IsFalse(beat.Running, "the skipped beat is over as it begins");
            Assert.IsFalse(beat.SkipNext, "used up");

            beat.Begin(30);
            Assert.IsTrue(beat.Running, "the one after runs in full");
            Assert.AreEqual(30, beat.SecondsLeft);
        }

        [Test]
        public void Beat_Skip_DoesNothing_WhenNotRunning()
        {
            RoundEndBeat beat = new();
            Assert.IsFalse(beat.Skip());

            beat.Begin();
            Assert.IsTrue(beat.Skip());
            Assert.IsFalse(beat.Skip());
        }

        [Test]
        public void Countdown_Text_AndProgress()
        {
            Assert.AreEqual("Lobby in 0:24", RoundSummaryModel.Countdown(24, held: false, shortForm: false));
            Assert.AreEqual("Lobby 0:09", RoundSummaryModel.Countdown(9, held: false, shortForm: true));
            Assert.AreEqual("Held by an admin", RoundSummaryModel.Countdown(9, held: true, shortForm: false));
            Assert.AreEqual("Held", RoundSummaryModel.Countdown(9, held: true, shortForm: true));
            Assert.AreEqual(1f, RoundSummaryModel.Progress(3, held: true));
            Assert.AreEqual(0.5f, RoundSummaryModel.Progress(15, held: false), 0.001f);
        }

        [Test]
        public void AutoStart_WaitsForMinimumConnected()
        {
            AutoStartCountdown countdown = new();
            countdown.Tick(enabled: true, idle: true, connectedCount: 2, minimumConnected: 3);
            Assert.AreEqual(0, countdown.SecondsLeft);

            countdown.Tick(true, true, 3, 3);
            Assert.AreEqual(ServerSettings.DefaultCountdownSeconds, countdown.SecondsLeft);
        }

        [Test]
        public void AutoStart_RunsTheConfiguredLength()
        {
            AutoStartCountdown countdown = new();
            countdown.Tick(true, true, 1, 1, countdownSeconds: 45);
            Assert.AreEqual(45, countdown.SecondsLeft);
            int ticks = 0;
            while (!countdown.Tick(true, true, 1, 1, 45)) ticks++;
            Assert.AreEqual(44, ticks, "Starts on the 45th second");
        }

        [Test]
        public void DedicatedServer_AutoStartsByDefault_ListenHostDoesNot()
        {
            Assert.IsFalse(ServerSettings.Default.AutoStart);
            Assert.AreEqual(1, ServerSettings.Default.MinimumConnected);
            Assert.AreEqual(120, ServerSettings.Default.CountdownSeconds);
            Assert.IsTrue(ServerSettings.ForDedicatedServer(ServerSettings.Default).AutoStart);
        }

        [Test]
        public void Settings_RejectMinimumConnectedBelowOne()
        {
            ServerSettings settings = ServerSettings.Default;
            settings.MinimumConnected = 0;
            Assert.IsFalse(settings.IsValid);
        }

        [TestCase(4, false)]
        [TestCase(5, true)]
        [TestCase(3600, true)]
        [TestCase(3601, false)]
        public void Settings_CountdownBetweenFiveSecondsAndAnHour(int seconds, bool valid)
        {
            ServerSettings settings = ServerSettings.Default;
            settings.CountdownSeconds = seconds;
            Assert.AreEqual(valid, settings.IsValid);
        }
    }
}
