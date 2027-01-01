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
        public void Random_DrawsOneOfTheThree_AndKeepsItForTheRound()
        {
            EventDirectorSettings settings = EventDirectorSettings.Default;
            settings.Storyteller = Storyteller.Random;
            HashSet<Storyteller> drawn = new();
            for (int seed = 0; seed < 60; seed++)
            {
                DirectorRun run = new(new IStationEvent[] { new FakeStationEvent("dust", StationEventSize.Small, "Engineer") }, settings, seed, 0f);
                Storyteller first = run.Teller;
                drawn.Add(first);
                StringAssert.EndsWith("(Random)", run.TellerName);
                EventDirectorSettings rarer = settings;
                rarer.Frequency = EventFrequency.Rare;
                run.Apply(rarer);
                Assert.AreEqual(first, run.Teller, "another setting doesn't draw again");
            }

            CollectionAssert.AreEquivalent(new[] { Storyteller.CentralCommand, Storyteller.Ian, Storyteller.Honkmother }, drawn);
        }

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
            Assert.IsTrue(run.Demand.Work.All(job => job.Value > 0 || job.Key == "Doctor"), "work for every main job; nobody is hurt, so the Doctor has none");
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
        public void AnAnnouncedEvent_GivesTheCrewItsLead_ThenStartsAndSteps()
        {
            FakeStationEvent storm = new("storm", StationEventSize.Small, "Engineer") { CanAct = true, Lead = 60f, Announcement = new StationNews("A storm") };
            DirectorRun run = new(new IStationEvent[] { storm }, With(DirectorMode.On), 1, 0f);
            List<string> told = new();
            run.StationTold += news => told.Add(news.Text);
            StepUntilPending(run);
            Assert.IsEmpty(told, "only admins hear of it in their time to cancel it");
            Step(run, (int)DirectorTuning.Warning);
            CollectionAssert.AreEqual(new[] { "A storm" }, told);
            Assert.IsTrue(run.Active.Single().IsComing);

            Step(run, 59);
            Assert.Zero(storm.Starts);
            storm.Fixed = true;
            Step(run, 1);
            Assert.AreEqual(1, storm.Starts);
            storm.Fixed = false;
            Step(run, 5);
            Assert.AreEqual(5f, storm.Stepped);
            storm.Fixed = true;
            Step(run, 1);
            Assert.IsEmpty(run.Active);
            Assert.AreEqual(1, told.Count);
        }

        [Test]
        public void AnAnnouncedEvent_WhoseTargetIsGone_IsDropped()
        {
            FakeStationEvent storm = new("storm", StationEventSize.Small, "Engineer") { CanAct = true, Lead = 60f, StartRefusal = "gone" };
            DirectorRun run = new(new IStationEvent[] { storm }, With(DirectorMode.On), 1, 0f);
            StepUntilPending(run);
            Step(run, (int)DirectorTuning.Warning + 60);
            Assert.IsEmpty(run.Active);
            Assert.IsTrue(run.Journal.Lines.Any(line => line.EndsWith("Dropped storm: gone")));
        }

        [Test]
        public void ARareEvent_IsInFewRounds_ButAnAdminCanAlwaysStartIt()
        {
            int rounds = 0;
            for (int seed = 0; seed < 400; seed++)
            {
                FakeStationEvent rare = new("rare", StationEventSize.Small, "Engineer") { CanAct = true, RoundChance = 0.05f };
                DirectorRun run = new(new IStationEvent[] { rare }, With(DirectorMode.On), seed, 0f);
                Step(run, 700);
                rounds += rare.Starts > 0 ? 1 : 0;
                Assert.IsNull(run.StartByHand(rare));
            }

            Assert.That(rounds, Is.InRange(8, 35), "about 20 of 400");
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
        public void AnEventThatOnlyPretended_DoesntUseUpItsShare()
        {
            FakeStationEvent dust = new("dust", StationEventSize.Small, "Engineer") { CanAct = true, MaxPerRound = 1 };
            DirectorRun run = new(new IStationEvent[] { dust }, DirectorRulesTests.Shadow, 1, 0f);
            StepUntilPending(run);
            Step(run, (int)DirectorTuning.Warning);
            Assert.IsTrue(run.Active.Single().Shadow);
            run.Apply(With(DirectorMode.On));
            StepUntilPending(run);
            Assert.AreSame(dust, run.Pending.Event);
        }

        [Test]
        public void SwitchedOffAndOn_ItRemembersTheRound_AndTellsWhoWatches()
        {
            FakeStationEvent dust = new("dust", StationEventSize.Small, "Engineer") { CanAct = true, MaxPerRound = 1 };
            FakeStationEvent rats = new("rats", StationEventSize.Small, "Janitor") { CanAct = true, MaxPerRound = 1, Occupies = StationSystem.Vents };
            DirectorRun run = new(new IStationEvent[] { dust, rats }, With(DirectorMode.On), 1, 0f);
            StepUntilPending(run);
            FakeStationEvent first = (FakeStationEvent)run.Pending.Event;
            Step(run, (int)DirectorTuning.Warning);
            StepUntilPending(run);
            List<string> told = new();
            run.Journal.Announced += told.Add;

            run.Apply(With(DirectorMode.Off));
            Assert.IsNull(run.Pending);
            Assert.AreEqual(1, told.Count, "a watching admin hears it won't come");
            Assert.AreEqual(1, run.Active.Count, "what started goes on");
            first.Fixed = true;
            Step(run, 1200);
            Assert.IsEmpty(run.Active, "and is over once fixed");
            Assert.IsNull(run.Pending, "nothing new while off");

            run.Apply(With(DirectorMode.On));
            StepUntilPending(run);
            Assert.AreNotSame(first, run.Pending.Event, "it had its share before");
        }

        [Test]
        public void ANewStoryteller_IsInTheLog()
        {
            DirectorRun run = NewRun();
            EventDirectorSettings settings = DirectorRulesTests.Shadow;
            settings.Storyteller = Storyteller.Ian;
            run.Apply(settings);
            Assert.IsTrue(run.Journal.Lines.Any(line => line.EndsWith("Ian takes over")));
        }

        [Test]
        public void ASmallEventPendingAsThePeakBegins_DoesntCostThePeak()
        {
            for (int seed = 0; seed < 40; seed++)
            {
                DirectorRun run = NewRun(seed);
                while (run.Wave.Phase != DirectorPhase.Peak)
                {
                    run.Step(1f, Reading());
                }

                bool medium = false;
                while (run.Wave.Phase == DirectorPhase.Peak)
                {
                    run.Step(1f, Reading());
                    medium |= run.Active.Any(running => running.Event.Size == StationEventSize.Medium);
                }

                Assert.IsTrue(medium, $"seed {seed}: a peak with nothing in it");
            }
        }

        [Test]
        public void Paused_AnEventStartedByHand_GoesByWhoIsThereNow()
        {
            FakeStationEvent dust = new("dust", StationEventSize.Small, "Engineer") { CanAct = true };
            DirectorRun run = NewRealRun(dust);
            run.Paused = true;
            run.Step(1f, Reading());
            Assert.IsNull(run.StartByHand(dust));
            Assert.AreEqual(8, dust.PlannedFor.LivingCrew);
        }

        [Test]
        public void AnEventWithoutATarget_IsLogged_AndAnotherIsTriedAtOnce()
        {
            FakeStationEvent lost = new("lost", StationEventSize.Small, "Engineer") { NoTarget = "nowhere to go", Weight = 100000f };
            FakeStationEvent found = new("found", StationEventSize.Small, "Engineer") { Weight = 1f };
            DirectorRun run = new(new IStationEvent[] { lost, found }, DirectorRulesTests.Shadow, 1, 0f);
            StepUntilPending(run);
            Assert.AreSame(found, run.Pending.Event);
            Assert.IsTrue(run.Journal.Lines.Any(line => line.EndsWith("No target for lost: nowhere to go")));
        }

        [Test]
        public void SwitchedOn_AnEventStartsForReal_IsAnnouncedThen_AndIsOverOnceFixed()
        {
            FakeStationEvent dust = new("dust", StationEventSize.Small, "Engineer") { CanAct = true, Announcement = new StationNews("Look out."), EndAnnouncement = new StationNews("All clear.") };
            DirectorRun run = NewRealRun(dust);
            List<string> told = new();
            run.StationTold += news => told.Add(news.Text);
            StepUntilPending(run);
            Assert.IsEmpty(told, "the warning is for admins");
            Assert.AreEqual(0, dust.Starts);

            Step(run, (int)DirectorTuning.Warning);
            Assert.AreEqual(1, dust.Starts);
            CollectionAssert.AreEqual(new[] { "Look out." }, told);
            Assert.IsFalse(run.Active.Single().Shadow);

            Step(run, 300);
            Assert.AreEqual(1, run.Active.Count, "nobody fixed it");
            dust.Fixed = true;
            Step(run, 1);
            Assert.IsEmpty(run.Active);
            CollectionAssert.AreEqual(new[] { "Look out.", "All clear." }, told);
        }

        [Test]
        public void AnIgnoredEvent_StopsHoldingItsSystem_After10Minutes()
        {
            DirectorRun run = NewRealRun(new FakeStationEvent("dust", StationEventSize.Small, "Engineer") { CanAct = true, MaxPerRound = 1 });
            StepUntilPending(run);
            Step(run, (int)DirectorTuning.Warning + (int)DirectorTuning.LongestOccupation - 1);
            Assert.AreEqual(1, run.Active.Count);
            Step(run, 1);
            Assert.IsEmpty(run.Active);
        }

        [Test]
        public void AnEventThatCantStartAfterAll_IsDropped_AndNotAnnounced()
        {
            FakeStationEvent dust = new("dust", StationEventSize.Small, "Engineer") { CanAct = true, Announcement = new StationNews("Look out."), StartRefusal = "it is gone" };
            DirectorRun run = NewRealRun(dust);
            run.StationTold += _ => Assert.Fail("nothing happened");
            StepUntilPending(run);
            Step(run, (int)DirectorTuning.Warning);
            Assert.IsNull(run.Pending);
            Assert.IsEmpty(run.Active);
            Assert.IsTrue(run.Journal.Lines.Any(line => line.EndsWith("Dropped dust: it is gone")));
        }

        [Test]
        public void AnAdmin_StartsAnEventAtOnce_InShadowModeToo()
        {
            FakeStationEvent dust = new("dust", StationEventSize.Large, "Engineer") { CanAct = true };
            DirectorRun run = new(new IStationEvent[] { dust }, DirectorRulesTests.Shadow, 1, 0f);
            run.Step(1f, Reading());
            Assert.IsNull(run.StartByHand(dust), "settling in or not");
            Assert.AreEqual(1, dust.Starts);
            Assert.IsFalse(run.Active.Single().Shadow);

            dust.Refusal = "no hull";
            Assert.AreEqual("no hull", run.StartByHand(dust));
            Assert.AreEqual(1, run.Active.Count);
        }

        private static EventDirectorSettings With(DirectorMode mode)
        {
            EventDirectorSettings settings = EventDirectorSettings.Default;
            settings.Mode = mode;
            return settings;
        }

        private static DirectorRun NewRealRun(IStationEvent stationEvent)
        {
            EventDirectorSettings on = EventDirectorSettings.Default;
            on.Mode = DirectorMode.On;
            return new DirectorRun(new[] { stationEvent }, on, 1, 0f);
        }

        private static void Step(DirectorRun run, int seconds)
        {
            for (int second = 0; second < seconds; second++)
            {
                run.Step(1f, Reading());
            }
        }

        private static DirectorRun NewRun(int seed = 1) => new(new IStationEvent[]
        {
            new FakeStationEvent("pipe", StationEventSize.Small, "Engineer") { Occupies = StationSystem.Pipes },
            new FakeStationEvent("rats", StationEventSize.Small, "Janitor") { Occupies = StationSystem.Vents },
            new FakeStationEvent("dust", StationEventSize.Small, "Engineer", "Doctor") { Occupies = StationSystem.Hull },
            new FakeStationEvent("carp", StationEventSize.Medium, "Security", "Doctor") { Occupies = StationSystem.Space },
            new FakeStationEvent("leak", StationEventSize.Medium, "Engineer", "Doctor") { Occupies = StationSystem.Pipes },
        }, DirectorRulesTests.Shadow, seed, 0f);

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
