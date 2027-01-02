using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Director;
using SS3D.Systems.Director.Events;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture;
using SS3D.Systems.Gravity;
using SS3D.Systems.Interactions;
using SS3D.Systems.Npc;
using SS3D.Systems.Rounds;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.SystemsView;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;
using Random = System.Random;

namespace SS3D.Tests
{
    /// <summary>
    /// The event director on Firststation (event-director.md §5, §7): its events still fit the shipped map as map and systems
    /// change, which no EditMode test can tell.
    /// </summary>
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Environment)]
    public class StationEventScenarios : ScenarioFixture
    {
        /// <summary>No scenario asks a real AI: this one stands in for it in Firststation's core.</summary>
        private StandInAi _ai;

        private const int Draws = 10;
        private const int Rounds = 12;

        /// <summary>A round draws a given large event about one time in seven, so a dozen rounds may well miss one.</summary>
        private const int MostRounds = 60;

        protected override string StationFixture => "Builds/Game/Data/StationTemplates/Firststation.json";

        protected override bool ChecksRoomAir => false;

        protected override bool FreshBodyPerScenario => false;

        [SetUp]
        public void MoveAnAiIn() => _ai = new StandInAi();

        [TearDown]
        public void MoveTheAiOut()
        {
            foreach (AiCore core in SceneRegistry<AiCore>.All)
            {
                core.Resident = null;
                if (core.IsServerInitialized) core.ServerSetFace(AiCoreFace.None);
            }
        }

        private AiCore Core()
        {
            AiCore core = SceneRegistry<AiCore>.All.Single();
            core.Resident = _ai;
            core.ServerSetFace(AiCoreFace.Calm);
            return core;
        }

        // Guards: an event whose target is gone from the map would silently never come.
        [UnityTest]
        public IEnumerator EveryEvent_FindsATargetInARoom()
        {
            Core();
            StationReading reading = FullCrew();
            foreach (IStationEvent stationEvent in StationEvents.All)
            {
                yield return null;
                Assert.IsNull(stationEvent.WhyNot(reading), stationEvent.Id);
                HashSet<TileCoord> tiles = new();
                float began = Time.realtimeSinceStartup;
                for (int seed = 0; seed < Draws; seed++)
                {
                    Assert.IsTrue(stationEvent.TryPlan(reading, new Random(seed), out EventPlan plan, out string whyNot), $"{stationEvent.Id}: {whyNot}");
                    Assert.AreNotEqual("no room", plan.Where, stationEvent.Id);
                    tiles.Add(plan.Tile);
                    if (seed < 3)
                    {
                        Debug.Log($"[Scenario] {stationEvent.Id}: {plan}");
                    }
                }

                Debug.Log($"[Scenario] {stationEvent.Id}: {(Time.realtimeSinceStartup - began) * 1000f / Draws:0.0} ms a plan, {tiles.Count} targets in {Draws}");
            }
        }

        // Guards: shadow mode is what the director is tuned with, so it must pick from everything and leave the station alone.
        [UnityTest]
        public IEnumerator WholeShadowRounds_PickEveryEvent_AndTouchNothing()
        {
            Core();
            yield return null;
            int creatures = SceneRegistry<NpcActor>.All.Count;
            HashSet<string> picked = new();
            EventDirectorSettings shadow = EventDirectorSettings.Default;
            shadow.Mode = DirectorMode.Shadow;
            string[] common = StationEvents.All.Where(stationEvent => stationEvent.RoundChance >= 1f).Select(stationEvent => stationEvent.Id).ToArray();
            for (int seed = 1; seed <= Rounds || (seed <= MostRounds && !picked.IsSupersetOf(common)); seed++)
            {
                DirectorRun run = new(StationEvents.All, shadow, seed, 0f);
                for (int second = 0; second < 45 * 60; second++)
                {
                    run.Step(1f, FullCrew());
                    picked.UnionWith(run.Active.Select(running => running.Event.Id));
                }

                Debug.Log($"[Scenario] shadow round {seed}\n{string.Join("\n", run.Journal.Lines)}\n"
                    + string.Join(", ", run.Demand.Work.Select(job => $"{job.Key} {job.Value}")));
                Assert.IsFalse(run.Journal.Lines.Any(line => line.Contains("No target for")), "every pick found something to hit");
                yield return null;
            }

            CollectionAssert.IsSubsetOf(common, picked, "an event that never comes");
            Assert.AreEqual(creatures, SceneRegistry<NpcActor>.All.Count);
            Assert.IsEmpty(SubSystems.Get<AtmosSubSystem>().PipeFaultSync.Faults.Entries);
        }

        // Guards: the running round's own director reads the station, and an admin can see, stop and re-tune it.
        [UnityTest]
        public IEnumerator TheRoundsDirector_Runs_AndAnswersAnAdmin()
        {
            DirectorSubSystem director = SubSystems.Get<DirectorSubSystem>();
            yield return WaitFor(() => director.Run is { Now: > 0f }, "the director steps");
            string status = director.Describe();
            Debug.Log($"[Scenario] {status}");
            StringAssert.Contains("Central Command, shadow mode", status);
            Assert.IsFalse(director.Run.Tension.IsMaximum, status);

            yield return Console.Expect("director pause", "Director paused");
            float now = director.Run.Now;
            yield return Hold(2.5f);
            Assert.AreEqual(now, director.Run.Now);
            yield return Console.Expect("director resume", "Director resumed");
            yield return WaitFor(() => director.Run.Now > now, "it goes on");

            yield return Console.Expect("director cancel", "no event is about to start");
            GravityGenerator generator = SceneRegistry<GravityGenerator>.All.Single();
            yield return Console.Expect("director start gravity-outage", "Started gravity-outage");
            Assert.IsFalse(generator.Breaker);
            Assert.AreEqual("gravity-outage", director.Run.Active.Single(running => !running.Shadow).Event.Id);
            generator.ServerSetBreaker(true);
            yield return WaitFor(() => director.Run.Active.All(running => running.Shadow), "it is over once an Engineer resets the breaker");
        }

        // Guards: what each event hits is found on one map and broken through another system; a room that stays lit, a wall that
        // still holds or a pipe that isn't torn would be an event nobody notices.
        [UnityTest]
        public IEnumerator BreakerTrip_DarkensItsRoom()
        {
            yield return null;
            (IStationEvent trip, EventPlan plan) = Begin("breaker-trip");
            AreaSubSystem areas = SubSystems.Get<AreaSubSystem>();
            AreaRecord room = areas.GetAllAreas().Single(area => area.Apc != null && area.Apc.OriginTile == plan.Tile);
            yield return WaitFor(() => !areas.IsAreaEquipmentPowered(room.Id), "the room goes dark");
            Assert.IsFalse(trip.IsOver(plan));
            Assert.IsNotNull(trip.Start(plan), "it is dark already");
        }

        // Guards: without an AI in the core its events never come; both kinds of ion storm sound the same to the crew, and hands at
        // the core end them (ai-cyborgs.md §4)
        [UnityTest]
        public IEnumerator IonStorms_ChangeTheAi_UntilSomeoneResetsItsCore()
        {
            yield return null;
            string[] ids = { "ion-storm", "ai-malfunction", "ai-link-lost" };
            foreach (string id in ids) Assert.AreEqual("no station AI is answering", StationEvents.Find(id).WhyNot(FullCrew()));

            AiCore core = Core();
            yield return WaitFor(() => core.IsInhabited, "the core runs", 20f);
            (IStationEvent storm, EventPlan stormPlan) = Begin("ion-storm");
            Assert.AreEqual(new[] { "odd" }, _ai.Laws);
            Assert.IsFalse(storm.IsOver(stormPlan));
            Assert.IsNotNull(StationEvents.Find("ai-malfunction").WhyNot(FullCrew()), "changed laws are left alone");
            Assert.AreEqual("AI Core", stormPlan.Where);

            InteractionController hands = Body.GetComponent<InteractionController>();
            string Reset() => hands.RunInteractionForTesting(core.gameObject, core.transform.position + Vector3.up, nameof(AiCoreResetInteraction), IntentType.Help);
            Vector3 before = core.transform.position + core.transform.forward;
            Teleport(Body, new Vector3(before.x, Body.transform.position.y, before.z));
            Body.transform.rotation = Quaternion.LookRotation(-core.transform.forward);
            Physics.SyncTransforms();
            yield return Hold(0.3f);
            Assert.IsNull(Reset());
            yield return WaitFor(() => _ai.Warned == 1, "the AI notices at once");
            yield return Hold(1f);
            hands.CancelActiveDelayedInteraction();
            yield return Hold(AiCoreResetInteraction.Seconds);
            Assert.IsFalse(storm.IsOver(stormPlan), "work broken off does nothing");

            Assert.IsNull(Reset());
            yield return WaitFor(() => storm.IsOver(stormPlan), "its laws are standard again", AiCoreResetInteraction.Seconds + 3f);
            Assert.AreEqual(2, _ai.Warned);

            (IStationEvent malfunction, EventPlan malfunctionPlan) = Begin("ai-malfunction");
            Assert.AreEqual(new[] { "odd", "murder" }, _ai.Laws, "with a silly law to admit to");
            Assert.AreSame(storm.AnnouncementOf(stormPlan), malfunction.AnnouncementOf(malfunctionPlan));
            _ai.ResetLaws();
            Assert.IsTrue(malfunction.IsOver(malfunctionPlan));

            (IStationEvent lost, EventPlan lostPlan) = Begin("ai-link-lost");
            Assert.That(_ai.CutOffFor, Is.InRange(120f, 240f));
            Assert.IsFalse(lost.IsOver(lostPlan));
            _ai.CutOffFor = 0f;
            Assert.IsTrue(lost.IsOver(lostPlan));
        }

        // Guards: fixtures hang on walls, whose tiles are in no room or another one; and a room relit must end the event.
        [UnityTest]
        public IEnumerator BlownLights_DarkenOneRoom_AndAreOverOnceReplaced()
        {
            yield return null;
            List<LightFixtureBulb> whole = LightFixtureBulb.All.Where(light => light.IsIntact).ToList();
            BlownLightsFault blown = new();
            EventPlan plan = Begin(blown);
            List<LightFixtureBulb> broken = whole.Where(light => light.State == LightBulbState.Broken).ToList();
            Assert.That(broken.Count, Is.InRange(2, 8));
            Assert.IsTrue(broken.All(light => StationRooms.NameAt(TileMaps.TileUnder(light.FrontPoint)) == plan.Where), plan.ToString());
            Assert.IsNotNull(blown.Start(plan), "they are out already");
            foreach (LightFixtureBulb light in broken)
            {
                Assert.IsFalse(blown.IsOver(plan), "until the last is replaced");
                Assert.IsTrue(light.ServerFit());
            }

            Assert.IsTrue(blown.IsOver(plan));
        }

        // Guards: a station-wide cut that takes the gravity or the engine with it, or a room that stays dark, would wreck the round.
        [UnityTest]
        public IEnumerator GridCheck_DarkensTheStation_AndEveryRoomComesBack()
        {
            yield return null;
            AreaSubSystem areas = SubSystems.Get<AreaSubSystem>();
            List<IApcMainBreaker> on = areas.GetAllAreas().Select(room => room.Apc).OfType<IApcMainBreaker>().Where(apc => apc.MainBreakerOn).ToList();
            GravityGenerator generator = SceneRegistry<GravityGenerator>.All.Single();
            float began = Time.realtimeSinceStartup;
            (IStationEvent check, EventPlan plan) = Begin("grid-check");
            float took = (Time.realtimeSinceStartup - began) * 1000f;
            List<IApcMainBreaker> failed = on.Where(apc => apc.PowerFails).ToList();
            Debug.Log($"[Scenario] grid-check: {failed.Count} of {on.Count} rooms, {took:0} ms");
            Assert.That(failed.Count, Is.GreaterThan(on.Count / 2));
            float worst = 0f;
            for (float until = Time.time + 5f; Time.time < until;)
            {
                yield return null;
                worst = Mathf.Max(worst, Time.unscaledDeltaTime);
            }

            Debug.Log($"[Scenario] grid-check: longest frame {worst * 1000f:0} ms");
            Assert.IsTrue(failed.All(apc => !apc.MainBreakerOn), "all of them go dark");
            Assert.IsFalse(check.IsOver(plan));
            bool hasGravityPower = generator.Powered;

            // Everything on again before the other scenarios, which need the station's power.
            foreach (IApcMainBreaker apc in failed)
            {
                ((ApcController)apc).ServerSetMainBreaker(true);
                Assert.IsFalse(apc.PowerFails, "reset by hand, it stays on");
            }

            Assert.IsTrue(hasGravityPower, "the gravity generator keeps its power");
            Assert.IsTrue(check.IsOver(plan));

            // Long enough that a slow frame, which runs several electricity ticks, can't hide it.
            failed[0].ServerFailPower(3f);
            yield return WaitFor(() => !failed[0].MainBreakerOn, "it cuts out", 10f);
            SystemsViewSimulationControl pause = SubSystems.Get<MapEditorSubSystem>().SimulationPause;
            try
            {
                pause.Apply(0, true, SystemsViewSimulationAction.Pause);
                yield return Hold(4f);
                Assert.IsFalse(failed[0].MainBreakerOn, "a paused round holds the failure too");
            }
            finally
            {
                pause.ResumeAll();
            }

            yield return WaitFor(() => failed[0].MainBreakerOn, "it comes back by itself", 10f);
            Assert.IsFalse(failed[0].PowerFails);

            failed[0].ServerFailPower(1f);
            failed[0].ServerTripMainBreaker();
            Assert.IsFalse(failed[0].PowerFails, "a tripped breaker waits for someone to reset it");
            ((ApcController)failed[0]).ServerSetMainBreaker(true);
        }

        // Guards: rocks that miss, hit one hole twice, come from another side than was announced, or break an APC for good.
        [UnityTest]
        public IEnumerator MeteorShower_OpensTheSideItNamed()
        {
            yield return null;
            ApcController[] apcs = SubSystems.Get<AreaSubSystem>().Apcs.OfType<ApcController>()
                .Where(apc => !apc.IsBroken).ToArray();
            Assert.IsNotEmpty(apcs);
            foreach (string id in new[] { "meteor-shower", "meteor-shower-large" })
            {
                HazardSubSystem hazards = SubSystems.Get<HazardSubSystem>();
                (IStationEvent shower, EventPlan plan) = Begin(id);
                StringAssert.Contains(plan.Where.Split(' ')[1], shower.AnnouncementOf(plan).Text);
                Assert.AreEqual(1, hazards.MeteorsInFlight);
                Assert.IsFalse(shower.IsOver(plan), "nothing has hit yet");
                float worst = 0f;
                // The first is on its way; one step for each of the others, and one to end the shower.
                int rocks = int.Parse(plan.What.Split(' ')[1]);
                for (int rock = 0; rock <= rocks; rock++)
                {
                    if (rock > 0)
                    {
                        shower.Step(plan, rock < rocks ? (rock * 45f / (rocks - 1)) + 0.1f : 50f);
                    }

                    for (float until = Time.time + HazardSubSystem.FlightSeconds + 0.3f; Time.time < until && hazards.MeteorsInFlight > 0;)
                    {
                        yield return null;
                        worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                    }

                    Assert.Zero(hazards.MeteorsInFlight);
                }

                Debug.Log($"[Scenario] {id}: {plan}, longest frame {worst * 1000f:0} ms");
                Assert.IsFalse(shower.IsOver(plan), "the hull is open");
                Assert.IsEmpty(apcs.Where(apc => apc == null || apc.IsBroken), "nobody can repair one");
            }
        }

        [UnityTest]
        public IEnumerator ElectricalStorm_StartsOneOrTwoKindsOfFault()
        {
            yield return null;
            IStationEvent storm = StationEvents.Find("electrical-storm");
            HashSet<string> kinds = new();
            for (int seed = 0; seed < 30; seed++)
            {
                Assert.IsTrue(storm.TryPlan(FullCrew(), new Random(seed), out EventPlan plan, out string whyNot), whyNot);
                string[] faults = plan.What.Split(';').Select(fault => fault.Trim().Split(' ')[0]).Distinct().ToArray();
                Assert.That(faults.Length, Is.InRange(1, 2), plan.What);
                kinds.UnionWith(faults);
            }

            CollectionAssert.AreEquivalent(new[] { "blows", "trips", "sends", "overcharges" }, kinds, "Firststation has a target for each");
        }

        [UnityTest]
        public IEnumerator APumpGoneWild_HammersAPipe_UntilItIsSwitchedOff()
        {
            yield return null;
            PipeFaultSync sync = SubSystems.Get<AtmosSubSystem>().PipeFaultSync;
            PumpSurgeFault surge = new();
            EventPlan plan = Begin(surge);
            AtmosPumpController pump = SubSystems.Get<AtmosSubSystem>().PortRegistry.Ports.OfType<AtmosPumpController>()
                .Single(each => each.OriginTile == plan.Tile);
            Assert.IsTrue(pump.IsEnabled);
            yield return WaitFor(() => sync.Faults.Entries.Any(entry => entry.Over), "a pipe creaks");
            surge.Step(plan, 5f);
            Assert.IsFalse(surge.IsOver(plan));

            // The director may be paused, so the pipe has to see it without a step of the event.
            pump.ServerSetEnabled(false);
            yield return WaitFor(() => sync.Faults.Entries.Count == 0, "the pipe recovers", 45f);
            surge.Step(plan, 10f);
            Assert.IsTrue(surge.IsOver(plan), "switched off in time");
        }

        // Guards: a blast that takes the APC with it, which nobody can repair.
        [UnityTest]
        public IEnumerator AnOverchargedCell_BurstsAndLeavesItsApc()
        {
            yield return null;
            CellOverloadFault overload = new();
            EventPlan plan = Begin(overload);
            ApcController apc = (ApcController)SubSystems.Get<AreaSubSystem>().GetAllAreas()
                .Single(area => area.Apc != null && area.Apc.OriginTile == plan.Tile).Apc;
            overload.Step(plan, 31f);
            Assert.IsTrue(apc.CellPresent);
            overload.Step(plan, 60f);
            yield return Hold(0.5f);
            Assert.IsFalse(apc.CellPresent);
            Assert.IsFalse(apc.IsBroken, "only the cell is lost");
            Assert.IsFalse(overload.IsOver(plan), "until the room has another cell");
        }

        [UnityTest]
        public IEnumerator BurstPipe_TearsAnOldPipe_AndIsOverOnceItIsWelded()
        {
            yield return null;
            PipeFaultSync sync = SubSystems.Get<AtmosSubSystem>().PipeFaultSync;
            (IStationEvent tear, EventPlan plan) = Begin("burst-pipe");
            PipeFaults.Entry torn = sync.Faults.Entries.Single(entry => entry.Ruptured);
            Assert.AreEqual(plan.Tile, torn.Key.Coord);
            Assert.IsFalse(tear.IsOver(plan));
            Assert.That(Mathf.Abs(sync.Faults.PressureInside(torn.Key)), Is.GreaterThan(40f), "a tear nobody would notice");
            Assert.IsTrue(sync.Repair(torn.Key.Coord, torn.Key.Layer));
            Assert.IsTrue(tear.IsOver(plan));

            StationReading none = FullCrew();
            none.OldPipes = new HashSet<PlacedTileObject>();
            Assert.IsFalse(tear.TryPlan(none, new Random(3), out _, out _), "never one a player laid");
        }

        [UnityTest]
        public IEnumerator Rats_ClimbOutOfTheirVent_AndAreOverOnceGone()
        {
            SubSystems.Get<NpcSubSystem>().ServerClearAll();
            yield return null;
            (IStationEvent rats, EventPlan plan) = Begin("vent-infestation");
            yield return null;
            List<NpcActor> came = SceneRegistry<NpcActor>.All.ToList();
            Assert.That(came.Count, Is.InRange(3, 5));
            Assert.IsFalse(rats.IsOver(plan));
            SubSystems.Get<NpcSubSystem>().ServerClearAll();
            yield return WaitFor(() => rats.IsOver(plan), "over once they are gone");
        }

        // Guards: a school starts past the map's edge, where a creature sleeps unless it is migrating and paths soon end.
        [UnityTest]
        public IEnumerator ASchoolOfCarp_SwimsInToTheWindow()
        {
            SubSystems.Get<NpcSubSystem>().ServerClearAll();
            yield return null;
            (_, EventPlan plan) = Begin("carp-migration-large");
            yield return null;
            List<NpcActor> school = SceneRegistry<NpcActor>.All.ToList();
            Assert.That(school.Count, Is.InRange(5, 8));
            float began = Time.time;
            Assert.That(school.Min(carp => Apart(carp, plan)), Is.GreaterThan(8f), "it comes from outside");
            yield return WaitFor(() => school.All(carp => Apart(carp, plan) < 6f || carp.BrainState == NpcBrainState.Chase),
                "all of them get to the window", 60f);
            Debug.Log($"[Scenario] {plan}: the school took {Time.time - began:0} s");
            SubSystems.Get<NpcSubSystem>().ServerClearAll();
        }

        private static float Apart(NpcActor carp, EventPlan plan)
        {
            Vector3 apart = carp.transform.position - plan.Tile.Centre;
            apart.y = 0f;
            return apart.magnitude;
        }

        /// <summary>Starts an event on the first target it finds.</summary>
        private static (IStationEvent Event, EventPlan Plan) Begin(string id)
        {
            IStationEvent stationEvent = StationEvents.Find(id);
            Assert.IsTrue(stationEvent.TryPlan(FullCrew(), new Random(3), out EventPlan plan, out string whyNot), $"{id}: {whyNot}");
            Assert.IsNull(stationEvent.Start(plan), $"{id}: {plan}");
            Debug.Log($"[Scenario] {id}: {plan}");
            return (stationEvent, plan);
        }

        private static EventPlan Begin(IStationFault fault)
        {
            Assert.IsTrue(fault.TryPlan(FullCrew(), new Random(3), out EventPlan plan, out string whyNot), whyNot);
            Assert.IsNull(fault.Start(plan), plan.ToString());
            Debug.Log($"[Scenario] {fault.GetType().Name}: {plan}");
            return plan;
        }

        private sealed class StandInAi : IAiCoreResident
        {
            public List<string> Laws { get; } = new();

            public int Warned { get; private set; }

            public float CutOffFor { get; set; }

            public bool IsAnswering => CutOffFor <= 0f;

            public bool HasStandardLaws => Laws.Count == 0;

            public string GiveOddLaw(Random random)
            {
                Laws.Add("odd");
                return null;
            }

            public string Malfunction()
            {
                Laws.Add("murder");
                return null;
            }

            public string CutOff(float seconds)
            {
                CutOffFor = seconds;
                return null;
            }

            public void NoticeReset() => Warned++;

            public void ResetLaws() => Laws.Clear();
        }

        private static StationReading FullCrew() => new()
        {
            LivingCrew = 9,
            Jobs = new Dictionary<string, int>
            {
                ["Captain"] = 1, ["Engineer"] = 2, ["Doctor"] = 1, ["Security"] = 1, ["Janitor"] = 1, ["Chemist"] = 1, ["Assistant"] = 2,
            },
        };
    }
}
