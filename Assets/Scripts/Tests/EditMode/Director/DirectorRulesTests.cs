using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Director;
using SS3D.Systems.Evacuation;
using SS3D.Systems.Rounds;

namespace EditorTests.Director
{
    /// <summary>The director's rules one by one (event-director.md §2–§4, §6): tension, the wave and the picker.</summary>
    public sealed class DirectorRulesTests
    {
        private static readonly StorytellerRules CentralCommand = StorytellerRules.For(Storyteller.CentralCommand);

        [Test]
        public void Tension_IsTheSumOfItsParts_PerLivingCrew()
        {
            Assert.That(Tension.Of(new StationReading { LivingCrew = 10, Critical = 1 }).Total, Is.EqualTo(10f).Within(0.01f));
            Assert.That(Tension.Of(new StationReading { LivingCrew = 2, Critical = 1 }).Total, Is.EqualTo(50f).Within(0.01f), "half the crew");
            Assert.That(Tension.Of(new StationReading { LivingCrew = 4, Downed = 1, InDangerousAir = 2 }).Total, Is.EqualTo(40f).Within(0.01f));
            Assert.That(Tension.Of(new StationReading { LivingCrew = 4, HostilesNearCrew = 30 }).Total, Is.EqualTo(DirectorTuning.HostileCap));
            Assert.That(Tension.Of(new StationReading { LivingCrew = 4, UnpoweredDepartments = 9 }).Total,
                Is.EqualTo(DirectorTuning.UnpoweredDepartmentCap));
            Assert.IsTrue(Tension.Of(new StationReading { LivingCrew = 30, NukeArmed = true }).IsMaximum);
            Assert.IsTrue(Tension.Of(new StationReading { LivingCrew = 30, EngineFailing = true }).IsMaximum);
            Assert.That(Tension.Of(new StationReading(), 1000f).Total, Is.EqualTo(100f), "capped, and no crew divides by nothing");
        }

        [TestCase(0f, 25f)]
        [TestCase(150f, 12.5f)]
        [TestCase(400f, 0f)]
        public void ADeath_FadesOverFiveMinutes(float age, float expected)
        {
            Assert.That(Tension.Of(new StationReading { LivingCrew = 4, DeathAges = new[] { age } }).Total, Is.EqualTo(expected).Within(0.01f));
        }

        [Test]
        public void TheWave_GoesFromSettlingInToTheNextBuildUp()
        {
            DirectorWave wave = new(CentralCommand, 0f);
            Assert.IsFalse(Step(wave, 299f, 0f));
            Assert.AreEqual("settling in", wave.Quiet(Of(0f)));
            Assert.IsTrue(Step(wave, 300f, 0f));
            Assert.AreEqual(DirectorPhase.BuildUp, wave.Phase);

            Step(wave, 300f + CentralCommand.LongestBuildUp, 0f);
            Assert.AreEqual(DirectorPhase.Peak, wave.Phase);
            wave.Note(StationEventSize.Medium, 730f);
            wave.Note(StationEventSize.Medium, 740f);
            Assert.IsNotNull(wave.Quiet(Of(0f)), "two medium events are a peak");

            Step(wave, 750f, 0f, running: true);
            Assert.AreEqual(DirectorPhase.Peak, wave.Phase, "while they go on");
            Step(wave, 760f, 0f);
            Assert.AreEqual(DirectorPhase.Recovery, wave.Phase);

            float rested = 760f + CentralCommand.RestAfter(1);
            Step(wave, rested, 30f);
            Assert.AreEqual(DirectorPhase.Recovery, wave.Phase, "not calm yet");
            Step(wave, rested + 1f, 10f);
            Assert.AreEqual(DirectorPhase.BuildUp, wave.Phase);
            Assert.AreEqual(2, wave.Number);
        }

        [Test]
        public void ABuildUpTheStationPeaksByItself_GetsNoMoreEvents()
        {
            DirectorWave wave = InBuildUp();
            Step(wave, 310f, 65f);
            Assert.AreEqual(DirectorPhase.Peak, wave.Phase);
            Assert.IsNotNull(wave.Quiet(Of(65f)));
        }

        [Test]
        public void APeakWithNothingToStart_Ends()
        {
            DirectorWave wave = InBuildUp();
            Step(wave, 720f, 0f);
            Step(wave, 720f + DirectorTuning.PeakPatience, 0f);
            Assert.AreEqual(DirectorPhase.Recovery, wave.Phase);
        }

        [Test]
        public void NothingBiggerAllowed_SkipsThePeak()
        {
            DirectorWave wave = InBuildUp();
            Step(wave, 720f, 0f, canPeak: false);
            Assert.AreEqual(DirectorPhase.Recovery, wave.Phase);
        }

        [Test]
        public void Holding_LastsUntilTheWorstIsOver_AndSixMinutesAtMost()
        {
            DirectorWave wave = InBuildUp();
            Step(wave, 400f, 85f);
            Assert.AreEqual(DirectorPhase.Holding, wave.Phase);
            Assert.IsNotNull(wave.Quiet(Of(85f)));
            Step(wave, 410f, 70f);
            Assert.AreEqual(DirectorPhase.Holding, wave.Phase, "still over the peak");
            Step(wave, 420f, 50f);
            Assert.AreEqual(DirectorPhase.Recovery, wave.Phase);

            wave = InBuildUp();
            Step(wave, 400f, 85f);
            Step(wave, 400f + CentralCommand.LongestHold, 85f);
            Assert.AreEqual(DirectorPhase.BuildUp, wave.Phase, "a doomed station still gets something");
            Assert.IsTrue(wave.SmallOnly);
            Step(wave, 800f, 85f);
            Assert.AreEqual(DirectorPhase.BuildUp, wave.Phase, "it doesn't hold again at once");
            Step(wave, 801f, 100f);
            Assert.AreEqual(DirectorPhase.Holding, wave.Phase);
            Step(wave, 5000f, 100f);
            Assert.AreEqual(DirectorPhase.Holding, wave.Phase, "at maximum tension it waits as long as it takes");
        }

        [Test]
        public void TheShuttle_AllowsSmallEventsOnly_ThenNone_AndARecallRests()
        {
            DirectorWave wave = InBuildUp();
            StationReading called = new() { ShuttleCalled = true };
            wave.Step(350f, Of(0f), called, false, true);
            Assert.AreEqual(DirectorPhase.ShuttleCalled, wave.Phase);
            Assert.IsNull(wave.Refuses(StationEventSize.Small, request: false));
            Assert.IsNotNull(wave.Refuses(StationEventSize.Medium, request: false));
            Assert.IsNotNull(wave.Refuses(StationEventSize.Small, request: true));

            Step(wave, 360f, 0f);
            Assert.AreEqual(DirectorPhase.Recovery, wave.Phase, "recalled");

            wave.Step(370f, Of(0f), new StationReading { ShuttleHere = true }, false, true);
            Assert.AreEqual(DirectorPhase.Stopped, wave.Phase);
            Assert.IsNotNull(wave.Quiet(Of(0f)));
        }

        [Test]
        public void SettlingIn_FinishesFirst_WhateverTheShuttleDoes()
        {
            DirectorWave wave = new(CentralCommand, 0f);
            wave.Step(10f, Of(0f), new StationReading { ShuttleCalled = true }, false, true);
            Assert.AreEqual(DirectorPhase.SettlingIn, wave.Phase);
            wave.Step(300f, Of(0f), new StationReading { ShuttleCalled = true }, false, true);
            Assert.AreEqual(DirectorPhase.ShuttleCalled, wave.Phase);
        }

        [TestCase(EvacPhase.Idle, false)]
        [TestCase(EvacPhase.Called, false)]
        [TestCase(EvacPhase.Docked, true)]
        [TestCase(EvacPhase.InTransit, true)]
        [TestCase(EvacPhase.Arrived, true)]
        [TestCase(EvacPhase.Returning, false)]
        public void TheShuttle_IsHere_FromTheDockOn(EvacPhase phase, bool here)
        {
            Assert.AreEqual(here, StationSense.IsHere(phase));
        }

        [Test]
        public void HowOften_StretchesTheBuildUpAndTheRest()
        {
            DirectorWave wave = InBuildUp();
            wave.Pace = DirectorTuning.GapFactor(EventFrequency.Rare);
            Step(wave, 300f + CentralCommand.LongestBuildUp, 0f);
            Assert.AreEqual(DirectorPhase.BuildUp, wave.Phase, "rarer disasters too, not only rarer small events");
            float peak = 300f + (CentralCommand.LongestBuildUp * wave.Pace);
            Step(wave, peak, 0f, canPeak: false);
            Assert.AreEqual(DirectorPhase.Recovery, wave.Phase);
            Step(wave, peak + CentralCommand.RestAfter(1), 0f);
            Assert.AreEqual(DirectorPhase.Recovery, wave.Phase);
            Step(wave, peak + (CentralCommand.RestAfter(1) * wave.Pace), 0f);
            Assert.AreEqual(DirectorPhase.BuildUp, wave.Phase);
        }

        [Test]
        public void EachPhase_AllowsItsSizes()
        {
            DirectorWave wave = InBuildUp();
            Assert.IsNull(wave.Refuses(StationEventSize.Small, request: false));
            Assert.IsNull(wave.Refuses(StationEventSize.Small, request: true));
            Assert.IsNotNull(wave.Refuses(StationEventSize.Medium, request: false));

            Step(wave, 720f, 0f);
            Assert.IsNotNull(wave.Refuses(StationEventSize.Small, request: false));
            Assert.IsNull(wave.Refuses(StationEventSize.Medium, request: false));
            Assert.IsNotNull(wave.Refuses(StationEventSize.Large, request: false), "none in the first wave");

            Step(wave, 1000f, 0f);
            Assert.AreEqual(DirectorPhase.Recovery, wave.Phase);
            Assert.IsNotNull(wave.Refuses(StationEventSize.Small, request: false));
            Assert.IsNull(wave.Refuses(StationEventSize.Small, request: true));
        }

        [Test]
        public void Storytellers_DifferAsDesigned()
        {
            StorytellerRules ian = StorytellerRules.For(Storyteller.Ian);
            Assert.AreEqual(StationEventSize.Medium, ian.Largest);
            Assert.AreEqual(ian.RestAfter(1), ian.RestAfter(9), "his rest never shrinks");
            Assert.Greater(CentralCommand.RestAfter(1), CentralCommand.RestAfter(2));
            Assert.AreEqual(CentralCommand.ShortestRest, CentralCommand.RestAfter(20));

            DirectorWave honk = new(StorytellerRules.For(Storyteller.Honkmother), 0f);
            Step(honk, 300f, 95f);
            Assert.AreEqual(DirectorPhase.AnythingGoes, honk.Phase);
            Assert.IsNull(honk.Refuses(StationEventSize.Large, request: false));
            Step(honk, 5000f, 95f);
            Assert.AreEqual(DirectorPhase.AnythingGoes, honk.Phase, "she doesn't let up");
            Step(honk, 5001f, 100f);
            Assert.AreEqual(DirectorPhase.Holding, honk.Phase);
        }

        [Test]
        public void ThePicker_SaysWhyNot_OneByOne()
        {
            FakeStationEvent small = new("small", StationEventSize.Small, "Engineer");
            Assert.IsNull(EventPicker.WhyNot(small, Context()));

            PickContext off = Context();
            off.Settings = off.Settings.With("small", enabled: false);
            Assert.AreEqual("switched off", EventPicker.WhyNot(small, off));

            PickContext on = Context();
            on.Settings.Mode = DirectorMode.On;
            Assert.AreEqual("it can't act yet", EventPicker.WhyNot(small, on));

            FakeStationEvent crowd = new("crowd", StationEventSize.Small, "Engineer") { MinCrew = 9 };
            Assert.AreEqual("too few crew alive", EventPicker.WhyNot(crowd, Context()));

            PickContext busy = Context();
            busy.Occupied = new[] { small.Occupies };
            Assert.AreEqual("another event is on the same system", EventPicker.WhyNot(small, busy));

            small.Refusal = "no reason";
            Assert.AreEqual("no reason", EventPicker.WhyNot(small, Context()));
        }

        [Test]
        public void MediumAndLargeEvents_NeedTheirMainJob_AndCrew()
        {
            FakeStationEvent carp = new("carp", StationEventSize.Medium, "Security", "Engineer");
            PickContext peak = Context();
            Step(peak.Wave, 720f, 0f);
            Assert.AreEqual("no Security alive", EventPicker.WhyNot(carp, peak));
            peak.Reading = Crew(2, "Security");
            Assert.AreEqual("too few crew alive", EventPicker.WhyNot(carp, peak));
            peak.Reading = Crew(3, "Security");
            Assert.IsNull(EventPicker.WhyNot(carp, peak));
            peak.Settings.LargestSize = StationEventSize.Small;
            Assert.AreEqual("larger than the server allows", EventPicker.WhyNot(carp, peak));
        }

        [Test]
        public void AnEvent_WaitsItsGap_AndEndsWithItsShare_PerFamily()
        {
            FakeStationEvent few = new("few", StationEventSize.Small, "Engineer") { Family = "pair", MinGap = 100f, MaxPerRound = 2 };
            FakeStationEvent many = new("many", StationEventSize.Medium, "Engineer") { Family = "pair", MinGap = 100f, MaxPerRound = 2 };
            EventHistory history = new();
            history.Started(few, 0f);
            Assert.IsNotNull(history.Refuses(many, 99f), "its other size counts");
            Assert.IsNull(history.Refuses(many, 100f));
            history.Started(many, 100f);
            Assert.AreEqual("it had its share this round", history.Refuses(few, 9999f));
        }

        [Test]
        public void ThePick_GoesToTheJobThatWaitedLongest()
        {
            FakeStationEvent forEngineer = new("pipe", StationEventSize.Small, "Engineer") { Weight = 1000f };
            FakeStationEvent forJanitor = new("rats", StationEventSize.Small, "Janitor") { Weight = 1f };
            PickContext context = Context();
            context.Reading = Crew(4, "Engineer", "Janitor");
            context.Demand.Step(0f, context.Reading);
            context.Demand.Serve("Engineer", 290f);
            context.Now = 310f;
            List<PassedOver> passed = new();
            for (int seed = 0; seed < 20; seed++)
            {
                Assert.AreSame(forJanitor, EventPicker.Pick(new[] { forEngineer, forJanitor }, context, new Random(seed), passed));
                Assert.AreEqual("others have waited longer for work", passed.Single().Reason);
            }

            context.Rules = StorytellerRules.For(Storyteller.Honkmother);
            Assert.AreSame(forEngineer, EventPicker.Pick(new[] { forEngineer, forJanitor }, context, new Random(1), passed), "she doesn't care");
        }

        // Guards: a shower of meteors picked for an idle Doctor, and the Doctor marked as busy though nobody was hurt.
        [Test]
        public void ASideJob_CountsForHalf_AndIsOnlyServedByRealWork()
        {
            FakeStationEvent meteors = new("meteors", StationEventSize.Small, "Engineer", "Doctor");
            JobDemand demand = new();
            StationReading crew = Crew(4, "Engineer", "Doctor");
            demand.Step(0f, crew);
            demand.Serve("Engineer", 100f);
            Assert.AreEqual(100f, demand.WaitFor(meteors, 200f), "the Engineer's 100 s, or half the Doctor's 200");
            Assert.AreEqual(200f, demand.WaitFor(meteors, 300f), "the Engineer's 200, more than half the Doctor's 300");
            FakeStationEvent sickness = new("sickness", StationEventSize.Small, "Doctor");
            Assert.AreEqual(300f, demand.WaitFor(sickness, 300f), "nobody was hurt, so the Doctor still waits");

            crew.Downed = 1;
            demand.Step(300f, crew);
            Assert.Zero(demand.WaitFor(sickness, 300f), "a patient, whatever hurt them");
            Assert.AreEqual(1, demand.Work["Engineer"]);
            Assert.Zero(demand.Work["Doctor"]);
        }

        private static DirectorWave InBuildUp()
        {
            DirectorWave wave = new(CentralCommand, 0f);
            Step(wave, 300f, 0f);
            Assert.AreEqual(DirectorPhase.BuildUp, wave.Phase);
            return wave;
        }

        private static PickContext Context() => new()
        {
            Now = 310f, Reading = Crew(4, "Engineer"), Wave = InBuildUp(), Rules = CentralCommand, Settings = Shadow,
            History = new EventHistory(), Demand = new JobDemand(), Occupied = Array.Empty<StationSystem>(),
        };

        /// <summary>The defaults in shadow mode, which picks events that can't act too.</summary>
        internal static EventDirectorSettings Shadow
        {
            get
            {
                EventDirectorSettings settings = EventDirectorSettings.Default;
                settings.Mode = DirectorMode.Shadow;
                return settings;
            }
        }

        internal static StationReading Crew(int living, params string[] jobs) =>
            new() { LivingCrew = living, Jobs = jobs.ToDictionary(job => job, _ => 1) };

        // One person in this much trouble: a pretended part is the shortest way to any tension.
        private static Tension Of(float tension) => Tension.Of(new StationReading { LivingCrew = 1 }, tension);

        private static bool Step(DirectorWave wave, float now, float tension, bool running = false, bool canPeak = true) =>
            wave.Step(now, Of(tension), new StationReading { LivingCrew = 5 }, running, canPeak);
    }
}
