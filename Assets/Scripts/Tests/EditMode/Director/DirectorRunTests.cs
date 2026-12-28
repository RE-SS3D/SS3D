using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Director;
using SS3D.Systems.Rounds;

namespace EditorTests.Director
{
    /// <summary>Whole rounds of the director over made-up readings (event-director.md §3, §4, §7).</summary>
    public sealed class DirectorRunTests
    {
        private static readonly string[] Jobs = { "Engineer", "Doctor", "Security", "Janitor" };

        [Test]
        public void AShadowRound_HasWaves_AndEveryEventRunsItsCourse()
        {
            DirectorRun run = NewRun();
            HashSet<DirectorPhase> phases = new();
            for (int second = 1; second <= 45 * 60; second++)
            {
                run.Step(1f, Reading());
                phases.Add(run.Wave.Phase);
                Assert.AreEqual(run.Active.Count, run.Active.Select(running => running.Event.Occupies).Distinct().Count(), "one event a system");
            }

            CollectionAssert.IsSupersetOf(phases, new[] { DirectorPhase.BuildUp, DirectorPhase.Peak, DirectorPhase.Recovery });
            Assert.GreaterOrEqual(run.Wave.Number, 2, "the second wave, where large events come, falls inside a round");
            Assert.That(run.Demand.Work.Values, Is.All.GreaterThan(0), "work for every job the events serve");
            Assert.IsTrue(run.Journal.Lines.Any(line => line.Contains("shadow: nothing happens")));
        }

        [Test]
        public void TheSameSeed_MakesTheSameRound()
        {
            Assert.AreEqual(Play(7), Play(7));
            Assert.AreNotEqual(Play(7), Play(8));

            static string Play(int seed)
            {
                DirectorRun run = NewRun(seed);
                for (int second = 0; second < 1800; second++)
                {
                    run.Step(1f, Reading());
                }

                return string.Join("\n", run.Journal.Lines);
            }
        }

        [Test]
        public void APick_WarnsFor30Seconds_AndCanBeCancelled()
        {
            DirectorRun run = NewRun();
            List<string> told = new();
            run.Journal.Announced += told.Add;
            StepUntilPending(run);
            Assert.AreEqual(1, told.Count);
            Assert.That(run.Pending.At - run.Now, Is.EqualTo(DirectorTuning.Warning));

            Assert.IsTrue(run.Cancel());
            Assert.IsNull(run.Pending);
            Assert.IsFalse(run.Cancel(), "nothing left to cancel");
            for (int second = 0; second < 40; second++)
            {
                run.Step(1f, Reading());
            }

            Assert.IsEmpty(run.Active, "and it never started");

            StepUntilPending(run);
            for (int second = 0; second < 30; second++)
            {
                run.Step(1f, Reading());
            }

            Assert.AreEqual(1, run.Active.Count);
            Assert.IsTrue(run.Active[0].Shadow);
        }

        [Test]
        public void Paused_NothingMoves()
        {
            DirectorRun run = NewRun();
            StepUntilPending(run);
            float now = run.Now;
            run.Paused = true;
            for (int second = 0; second < 100; second++)
            {
                run.Step(1f, Reading());
            }

            Assert.AreEqual(now, run.Now);
            Assert.IsNotNull(run.Pending);
        }

        [Test]
        public void LeavingShadowMode_DropsWhatOnlyPretended()
        {
            DirectorRun run = NewRun();
            StepUntilPending(run);
            for (int second = 0; second < 31; second++)
            {
                run.Step(1f, Reading());
            }

            Assert.IsNotEmpty(run.Active);
            EventDirectorSettings on = EventDirectorSettings.Default;
            on.Mode = DirectorMode.On;
            run.Apply(on);
            Assert.IsEmpty(run.Active);
            for (int second = 0; second < 1200; second++)
            {
                run.Step(1f, Reading());
                Assert.IsNull(run.Pending, "nothing that can't act is picked for real");
            }
        }

        [Test]
        public void AnEventWithoutATarget_IsLogged_AndAnotherIsTriedAtOnce()
        {
            FakeStationEvent lost = new("lost", StationEventSize.Small, "Engineer") { NoTarget = "nowhere to go", Weight = 100000f };
            FakeStationEvent found = new("found", StationEventSize.Small, "Engineer") { Weight = 1f };
            DirectorRun run = new(new IStationEvent[] { lost, found }, EventDirectorSettings.Default, 1, 0f);
            StepUntilPending(run);
            Assert.AreSame(found, run.Pending.Event);
            Assert.IsTrue(run.Journal.Lines.Any(line => line.EndsWith("No target for lost: nowhere to go")));
        }

        private static DirectorRun NewRun(int seed = 1) => new(new IStationEvent[]
        {
            new FakeStationEvent("pipe", StationEventSize.Small, "Engineer") { Occupies = StationSystem.Pipes },
            new FakeStationEvent("rats", StationEventSize.Small, "Janitor") { Occupies = StationSystem.Vents },
            new FakeStationEvent("dust", StationEventSize.Small, "Engineer", "Doctor") { Occupies = StationSystem.Hull },
            new FakeStationEvent("carp", StationEventSize.Medium, "Security", "Doctor") { Occupies = StationSystem.Space },
            new FakeStationEvent("leak", StationEventSize.Medium, "Engineer", "Doctor") { Occupies = StationSystem.Pipes },
        }, EventDirectorSettings.Default, seed, 0f);

        private static StationReading Reading() => DirectorRulesTests.Crew(8, Jobs);

        private static void StepUntilPending(DirectorRun run)
        {
            for (int second = 0; second < 1200 && run.Pending == null; second++)
            {
                run.Step(1f, Reading());
            }

            Assert.IsNotNull(run.Pending);
        }
    }
}
