using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Director;
using SS3D.Systems.Npc;
using SS3D.Systems.Rounds;
using SS3D.Systems.Tile;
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
        private const int Draws = 10;
        private const int Rounds = 12;

        protected override string StationFixture => "Builds/Game/Data/StationTemplates/Firststation.json";

        protected override bool ChecksRoomAir => false;

        protected override bool FreshBodyPerScenario => false;

        // Guards: an event whose target is gone from the map would silently never come.
        [UnityTest]
        public IEnumerator EveryEvent_FindsATargetInARoom()
        {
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
            yield return null;
            int creatures = SceneRegistry<NpcActor>.All.Count;
            HashSet<string> picked = new();
            for (int seed = 1; seed <= Rounds; seed++)
            {
                DirectorRun run = new(StationEvents.All, EventDirectorSettings.Default, seed, 0f);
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

            CollectionAssert.AreEquivalent(StationEvents.All.Select(stationEvent => stationEvent.Id), picked, "an event that never comes");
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

            yield return Console.Expect("director start space-dust", "can't act yet");
            yield return Console.Expect("director cancel", "no event is about to start");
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
