using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities;
using SS3D.Systems.Evacuation;
using SS3D.Systems.Gamemodes;
using SS3D.Systems.Rounds;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The evacuation's rules (<c>round-end.md</c> §2, §3, §5; <c>antagonist-content.md</c> §6): its clock, the automatic
    /// call, who escaped and who wins.
    /// </summary>
    public class EvacuationRulesTests
    {
        private const float Late = EvacTimes.EarliestCall;

        private sealed class Result : IEvacuationResult
        {
            public IReadOnlyDictionary<string, EscapeFate> Fates { get; set; }

            public bool IsAboard(Component thing) => false;
        }

        [TestCase(CommsAudioTrackIds.ShuttleCalled)]
        [TestCase(CommsAudioTrackIds.ShuttleDocked)]
        [TestCase(CommsAudioTrackIds.ShuttleRecalled)]
        [TestCase(EvacEngineAudio.HyperspaceBegin)]
        [TestCase(EvacEngineAudio.HyperspaceProgress)]
        [TestCase(EvacEngineAudio.HyperspaceEnd)]
        public void ItsClip_IsRegistered(string id)
        {
            SS3D.Data.AssetDatabases.AssetDatabase sounds =
                UnityEditor.AssetDatabase.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>("Assets/Content/Data/Databases/Sounds.asset");
            Assert.IsTrue(sounds.Assets.ContainsKey(id), UnityEditor.AssetDatabase.GUIDToAssetPath(id));
            Assert.That(sounds.Assets[id], Is.TypeOf<AudioClip>());
        }

        [Test]
        public void ACall_RunsThroughToCentCom()
        {
            EvacStateMachine evac = new();
            Assert.AreEqual(EvacRefusal.None, evac.Call(Late, hasDock: true));
            Assert.AreEqual(EvacPhase.Called, evac.Phase);
            Assert.AreEqual(EvacTimes.Arrival, evac.SecondsLeft);

            Assert.IsFalse(evac.Tick(EvacTimes.Arrival - 1f));
            foreach ((EvacPhase phase, float lasts) in new[] { (EvacPhase.Docked, EvacTimes.Boarding), (EvacPhase.InTransit, EvacTimes.Transit), (EvacPhase.Arrived, 0f) })
            {
                Assert.IsTrue(evac.HoldsRoundTimer, "The time limit waits all the way");
                Assert.IsTrue(evac.Tick(evac.SecondsLeft));
                Assert.AreEqual(phase, evac.Phase);
                Assert.AreEqual(lasts, evac.SecondsLeft);
            }

            Assert.IsTrue(evac.HoldsRoundTimer);
            Assert.IsFalse(evac.Tick(1000f), "Nothing follows CentCom");
        }

        [Test]
        public void ItsEngines_AreHeardChargingJumpingAndComingOut()
        {
            Assert.AreEqual(EvacEngineCue.Arrival, EvacEngineAudio.Due(ShuttleDriveState.Hyperspace, ShuttleDriveState.Thrust), "At the station and at CentCom");
            Assert.AreEqual(EvacEngineCue.None, EvacEngineAudio.Due(ShuttleDriveState.Thrust, ShuttleDriveState.Off), "It docks");
            Assert.AreEqual(EvacEngineCue.None, EvacEngineAudio.Due(ShuttleDriveState.Off, ShuttleDriveState.Thrust), "It backs off");
            Assert.AreEqual(EvacEngineCue.SpoolUp, EvacEngineAudio.Due(ShuttleDriveState.Thrust, ShuttleDriveState.Charging));
            Assert.AreEqual(EvacEngineCue.Launch, EvacEngineAudio.Due(ShuttleDriveState.Charging, ShuttleDriveState.Hyperspace));
            Assert.AreEqual(EvacEngineCue.None, EvacEngineAudio.Due(ShuttleDriveState.Hyperspace, ShuttleDriveState.Hyperspace));
        }

        [Test]
        public void ACall_IsRefused_EarlyWithoutADockOrTwice()
        {
            EvacStateMachine evac = new();
            Assert.AreEqual(EvacRefusal.TooEarly, evac.Call(Late - 1f, true));
            Assert.AreEqual(EvacRefusal.NoDock, evac.Call(Late, false));
            Assert.AreEqual(EvacPhase.Idle, evac.Phase);
            evac.Call(Late, true);
            Assert.AreEqual(EvacRefusal.AlreadyCalled, evac.Call(Late, true));
        }

        [Test]
        public void ARecalledShuttle_FliesBackAsLongAsItFlew()
        {
            EvacStateMachine evac = new();
            Assert.AreEqual(EvacRefusal.NothingToRecall, evac.Recall());
            evac.Call(Late, true);
            evac.Tick(100f);
            Assert.AreEqual(EvacRefusal.None, evac.Recall());

            Assert.AreEqual(EvacPhase.Returning, evac.Phase);
            Assert.AreEqual(100f, evac.SecondsLeft);
            Assert.IsFalse(evac.HoldsRoundTimer, "The round runs on");
            Assert.AreEqual(EvacRefusal.StillReturning, evac.Call(Late, true));
            Assert.IsTrue(evac.Tick(100f));
            Assert.AreEqual(EvacRefusal.None, evac.Call(Late, true));
        }

        [Test]
        public void AShuttleRecalledRightAfterAnAdminsSkip_StillHasTimeToJumpAway()
        {
            EvacStateMachine evac = new();
            evac.Call(Late, true);
            evac.Tick(1f);
            Assert.AreEqual(EvacRefusal.None, evac.Recall());

            const float outOfHyperspace = EvacShuttleRoute.ApproachSeconds;
            float distance = EvacShuttleRoute.DistanceBefore(outOfHyperspace);
            float speed = EvacShuttleRoute.SpeedBefore(outOfHyperspace);
            Assert.AreEqual(ShuttleDriveState.Hyperspace, EvacShuttleRoute.DriveAfter(evac.SecondsLeft - 1f, distance, speed, float.PositiveInfinity),
                "Even from its fastest");
        }

        [Test]
        public void ADockedShuttle_IsNotRecalled()
        {
            EvacStateMachine evac = new();
            evac.Call(Late, true);
            evac.Tick(EvacTimes.Arrival);
            Assert.AreEqual(EvacRefusal.NothingToRecall, evac.Recall());
        }

        [Test]
        public void TheAutomaticCall_IsFaster_AndForGood()
        {
            const float fast = EvacTimes.Arrival * EvacTimes.AutomaticShare;
            EvacStateMachine evac = new();
            Assert.IsFalse(evac.CallAutomatically(hasDock: false));
            Assert.IsTrue(evac.CallAutomatically(hasDock: true));
            Assert.AreEqual(fast, evac.SecondsLeft, 0.01f);
            Assert.AreEqual(EvacRefusal.RecallLocked, evac.Recall());
            Assert.IsFalse(evac.CallAutomatically(true), "Once");
        }

        [TestCase(10f, EvacTimes.Arrival * EvacTimes.AutomaticShare)]
        [TestCase(250f, 50f)]
        public void TheAutomaticCall_HurriesARunningOne_NeverSlowsIt(float flown, float left)
        {
            EvacStateMachine evac = new();
            evac.Call(Late, true);
            evac.Tick(flown);
            Assert.IsTrue(evac.CallAutomatically(true));
            Assert.AreEqual(left, evac.SecondsLeft, 0.01f);
            Assert.AreEqual(EvacRefusal.RecallLocked, evac.Recall());
        }

        [Test]
        public void TheAutomaticCall_WaitsForAShuttleFlyingBack()
        {
            EvacStateMachine evac = new();
            evac.Call(Late, true);
            evac.Tick(30f);
            evac.Recall();
            Assert.IsFalse(evac.CallAutomatically(true));
            evac.Tick(30f);
            Assert.IsTrue(evac.CallAutomatically(true));
        }

        [Test]
        public void TheCallWithoutAConsole_IsSlower_AndCanBeRecalled()
        {
            EvacStateMachine evac = new();
            Assert.IsFalse(evac.CallWithoutConsole(hasDock: false));
            Assert.IsTrue(evac.CallWithoutConsole(hasDock: true));
            Assert.AreEqual(EvacTimes.Arrival * 2.5f, evac.SecondsLeft, 0.01f);
            StringAssert.Contains("12 minutes and 30 seconds", EvacText.CalledWithoutConsole(evac.SecondsLeft));
            Assert.IsFalse(evac.CallWithoutConsole(true), "Once");
            Assert.AreEqual(EvacRefusal.None, evac.Recall(), "From a console built since, or by an admin");
        }

        [Test]
        public void LosingTheLastConsole_IsAnsweredOnce()
        {
            EvacConsoleWatch watch = new();
            Assert.IsFalse(watch.IsDue(0, EvacPhase.Idle), "A station that never had one");
            Assert.IsFalse(watch.IsDue(2, EvacPhase.Idle));
            Assert.IsFalse(watch.IsDue(1, EvacPhase.Idle), "One is left");
            Assert.IsTrue(watch.IsDue(0, EvacPhase.Idle));
            Assert.IsFalse(watch.IsDue(0, EvacPhase.Idle), "An admin's recall isn't overruled");

            watch.IsDue(1, EvacPhase.Idle);
            Assert.IsTrue(watch.IsDue(0, EvacPhase.Idle), "A rebuilt one counts again");
        }

        [Test]
        public void LosingTheLastConsole_WaitsForAShuttleFlyingBack_AndLeavesOneOnItsWay()
        {
            EvacConsoleWatch watch = new();
            watch.IsDue(1, EvacPhase.Returning);
            Assert.IsFalse(watch.IsDue(0, EvacPhase.Returning));
            Assert.IsTrue(watch.IsDue(0, EvacPhase.Idle));

            watch.IsDue(1, EvacPhase.Called);
            Assert.IsFalse(watch.IsDue(0, EvacPhase.Called));
            Assert.IsFalse(watch.IsDue(0, EvacPhase.Idle));

            watch.IsDue(1, EvacPhase.Idle);
            watch.Reset();
            Assert.IsFalse(watch.IsDue(0, EvacPhase.Idle), "Another map");
        }

        [Test]
        public void AResetAfterAnAutomaticCall_LeavesNothing()
        {
            EvacStateMachine evac = new();
            evac.CallAutomatically(true);
            evac.Reset();
            Assert.IsFalse(evac.RecallLocked);
            Assert.AreEqual(EvacPhase.Idle, evac.Phase);
            Assert.IsFalse(evac.HoldsRoundTimer);
        }

        [Test]
        public void AnAdminsSkip_ShortensOnlyThePhaseItNames()
        {
            EvacStateMachine evac = new();
            Assert.IsFalse(evac.Skip(EvacPhase.Called));
            evac.Call(Late, true);
            Assert.IsFalse(evac.Skip(EvacPhase.Docked));
            Assert.IsTrue(evac.Skip(EvacPhase.Called));
            Assert.AreEqual(EvacTimes.Skipped, evac.SecondsLeft);
        }

        [TestCase(5, 1, 20, true)]
        [TestCase(5, 2, 20, false)]
        [TestCase(10, 2, 20, true)]
        [TestCase(10, 3, 20, false)]
        [TestCase(4, 0, 20, false, Description = "Too small a crew")]
        [TestCase(10, 0, 0, false, Description = "Off")]
        public void TheAutomaticCall_ComesAtTheShareOfTheCrewLeft(int spawned, int living, int percent, bool due) =>
            Assert.AreEqual(due, EvacAutoCallRule.IsDue(spawned, living, percent));

        [Test]
        public void Fates_FollowDepartureAndArrival()
        {
            EscapeRoster roster = new();
            roster.Lock(new EvacPassenger[]
            {
                new("made it", true, true), new("shot aboard", true, true), new("fell out", true, true), new("logged out", true, true),
                new("stayed", true, false), new("corpse aboard", false, true),
            });
            Dictionary<string, EscapeFate> fates = roster.Resolve(new EvacPassenger[]
            {
                new("made it", true, true), new("shot aboard", false, true), new("fell out", true, false),
                new("stayed", true, true), new("corpse aboard", true, true),
            });

            Assert.AreEqual(EscapeFate.Escaped, fates["made it"]);
            Assert.AreEqual(EscapeFate.LostAboard, fates["shot aboard"]);
            Assert.AreEqual(EscapeFate.LostAboard, fates["fell out"]);
            Assert.AreEqual(EscapeFate.LostAboard, fates["logged out"]);
            Assert.AreEqual(EscapeFate.LeftBehind, fates["stayed"], "Nobody joins after departure");
            Assert.AreEqual(EscapeFate.Died, fates["corpse aboard"]);
        }

        [Test]
        public void TheSummary_SaysWhoEscaped()
        {
            Result result = new() { Fates = new Dictionary<string, EscapeFate> { ["a"] = EscapeFate.Escaped, ["b"] = EscapeFate.LeftBehind } };
            RoundOutcome outcome = RoundOutcomeBuilder.Build(RoundEndRequest.Evacuated(result), 1, "Extended", "Extended", "Map", 60, new[]
            {
                new RoundOutcomePlayer { Ckey = "a", Name = "Ada", Alive = true }, new RoundOutcomePlayer { Ckey = "b", Name = "Bo", Alive = true },
            });
            RoundSummaryModel model = new(outcome, "b");

            Assert.AreEqual(RoundWinner.None, outcome.Winner);
            Assert.AreEqual("The emergency shuttle reached CentCom.", outcome.Reason);
            Assert.AreEqual("1 / 2 escaped", model.CrewCount);
            Assert.AreEqual("Left behind", model.FateText);
            Assert.AreEqual(RoundSummaryModel.FateKind.LeftBehind, model.Fate);
            Assert.AreEqual("Escaped", model.Crew[0].Status);
        }

        [TestCase(true, RoundWinner.Crew)]
        [TestCase(false, RoundWinner.OperativesMinor)]
        public void NukeOps_IsDecidedByTheDiskAboard(bool aboard, RoundWinner winner)
        {
            OperativeBody[] squad = { new("a", hasBody: true, dead: false) };
            Result result = new() { Fates = new Dictionary<string, EscapeFate>() };

            // An operative carries it: aboard, it is still the crew's.
            RoundEndRequest request = NukeOpsRules.Resolve(RoundEndRequest.Evacuated(result), new NukeOpsSnapshot(squad, "a", diskAboard: aboard));
            Assert.AreEqual(winner, request.Winner);
            Assert.AreSame(result, request.Evacuation, "The fates come along");
        }

        [Test]
        public void NobodyRespawns_OnceTheShuttleHasLeft() =>
            StringAssert.Contains("shuttle has left", RespawnRules.Refusal(true, true, true, 0, arrivalsClosed: true));

        [TestCase(-1, false)]
        [TestCase(0, true)]
        [TestCase(100, true)]
        [TestCase(101, false)]
        public void TheAutomaticCallsShare_IsAPercentage(int percent, bool valid)
        {
            ServerSettings settings = ServerSettings.Default;
            Assert.AreEqual(20, settings.AutoEvacuationPercent, "On by default");
            settings.AutoEvacuationPercent = percent;
            Assert.AreEqual(valid, settings.IsValid);
        }
    }
}
