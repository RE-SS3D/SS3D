using NUnit.Framework;
using SS3D.Systems.StationAi;

namespace EditorTests.StationAi
{
    /// <summary>The conversations the AI starts itself: seldom, with one person, and never in the way of anything else.</summary>
    [TestFixture]
    public class StationAiCompanyTests
    {
        private static readonly StationAiSighting Ana = new("acc", "Ana Reyes", "Medbay", null, "holding crowbar");
        private static readonly StationAiSighting Milo = new("other", "Milo Finch", "Storage", null, "");

        private ScriptedModel _model;
        private RecordedBody _body;
        private FakeEyes _eyes;
        private ScriptedSense _equipment;
        private StationAiMind _mind;
        private double _now;

        [SetUp]
        public void SetUp()
        {
            _now = 0;
            _model = new ScriptedModel();
            _body = new RecordedBody();
            _eyes = new FakeEyes();
            _equipment = new ScriptedSense();
            StationAiDoors doors = new(new[] { new StationAiKnownDoor("Medbay to Storage", "Doctor", false, new FakeDoor()) });
            StationAiCameras cameras = new(_eyes, new[] { "Medbay", "Storage" });
            _mind = new StationAiMind(_model, _body, new StationAiBrief("{name}", new[] { "Medbay", "Storage" }, doors.All, cameras.Rooms),
                new StationAiWords(new[] { "badword" }), StationAiPrices.Default, StationAiCharacter.Vesper, new[] { "General", "Medical" },
                "some-model", 0.5, new IStationSense[] { doors, _equipment, cameras }, doors, new StationAiAir(new StationAiKnownAir[0]), cameras,
                new StationAiAnnouncements(new StationAiAlarms(() => new StationAiRoomReading[0]), () => null, _ => true), new StationAiCompany(_eyes));
        }

        [Test]
        public void InAQuietMoment_ItStartsWithSomeoneAlone_AndTheyCanAnswerWithoutItsName()
        {
            _eyes.People.Add(Ana);
            RunTo(StationAiCompany.FirstAfter - 1);
            Assert.IsEmpty(_model.Requests, "not as the round begins");
            RunTo(StationAiCompany.FirstAfter + 6);
            Assert.AreEqual(1, _model.Open);
            StringAssert.Contains("Doctor Reyes (Ana Reyes) has been alone in Medbay for a while, holding crowbar.", _model.Last.Situation);
            _model.Say(("Aloud in Medbay", "What is the crowbar for, Doctor?"));
            Assert.AreEqual(new[] { ("Medbay", "acc", "What is the crowbar for, Doctor?", false) }, _body.Aloud);

            _mind.HearAloud("acc", "Ana Reyes", "Medbay", "A crate that won't open");
            RunTo(_now + 2);
            StringAssert.Contains("Waiting for you: Doctor Reyes", _model.Last.Situation);
        }

        [Test]
        public void ItIsSeldom_AndNotTheSamePersonEachTime()
        {
            _eyes.People.Add(Ana);
            _eyes.People.Add(Milo);
            StartWithSilence();
            double first = _now;
            RunTo(first + StationAiCompany.BetweenSeconds - 10);
            Assert.AreEqual(1, _model.Requests.Count, "a silence uses up its turn too");
            RunTo(first + StationAiCompany.BetweenSeconds + 30);
            Assert.AreEqual(2, _model.Requests.Count);
            StringAssert.Contains("alone in Storage", _model.Last.Situation);
            _model.Say();
            RunTo(first + (2 * StationAiCompany.BetweenSeconds) + 60);
            Assert.AreEqual(2, _model.Requests.Count, "it has had both of them");
        }

        [Test]
        public void ItLeavesPeopleTogether_AndThoseWhoCantTalk_Alone()
        {
            _eyes.People.Add(Ana);
            _eyes.People.Add(new StationAiSighting("other", "Milo Finch", "Medbay", null, "", false));
            _eyes.People.Add(new StationAiSighting("third", "Jo Park", "Storage", null, "", false));
            RunTo(StationAiCompany.FirstAfter + 100);
            Assert.IsEmpty(_model.Requests);
        }

        [Test]
        public void SomeonePassingThroughIsLetPass()
        {
            _eyes.People.Add(Ana);
            for (double until = 200; until < 400; until += 10)
            {
                _eyes.People[0] = new StationAiSighting("acc", "Ana Reyes", until % 20 == 0 ? "Medbay" : "Storage", null, "");
                RunTo(until);
            }

            Assert.IsEmpty(_model.Requests);
        }

        [Test]
        public void AQuestionOrAnAlarmComesBeforeItsOwnIdea()
        {
            _eyes.People.Add(Ana);
            RunTo(StationAiCompany.FirstAfter + 6);
            _equipment.News.Enqueue(new StationAiReport("ALARM. Storage: fire alarm ringing.", true));
            RunTo(_now + 1);
            Assert.AreEqual(2, _model.Requests.Count, "it doesn't finish its thought first");
            _model.Say(("Aloud in Medbay", "I have been thinking."));
            Assert.IsEmpty(_body.Aloud);
            _model.Say(("General", "Fire in Storage."));
            Assert.AreEqual(1, _body.Said.Count);
        }

        [Test]
        public void ItsOwnIdeaIsOneLineToThem_AndNothingElse()
        {
            _eyes.People.Add(Ana);
            RunTo(StationAiCompany.FirstAfter + 6);
            _model.Reply(StationAiReply.Answered("{\"say\": [{\"channel\": \"Announcement\", \"text\": \"Hear me.\"}, {\"channel\": \"General\", "
                + "\"text\": \"Hello all.\"}], \"doors\": [{\"door\": \"Medbay to Storage\", \"do\": \"bolt\"}], \"look\": [\"Storage\"]}", default));
            Assert.IsEmpty(_body.AnnouncedAsItself, "though a head of staff stands there");
            Assert.IsEmpty(_body.Said);
            Assert.AreEqual(1, _model.Requests.Count);
            StringAssert.DoesNotContain("bolted", _mind.Log.Write());
        }

        [Test]
        public void IfTheyLeftOrGotCompanyMeanwhile_ItKeepsQuiet()
        {
            _eyes.People.Add(Ana);
            RunTo(StationAiCompany.FirstAfter + 6);
            _eyes.People.Add(new StationAiSighting("other", "Milo Finch", "Medbay", null, ""));
            _model.Say(("Aloud in Medbay", "You lied to me, Doctor."));
            Assert.IsEmpty(_body.Aloud);
        }

        [Test]
        public void AFailedIdeaIsNotTriedAgain()
        {
            _eyes.People.Add(Ana);
            RunTo(StationAiCompany.FirstAfter + 6);
            _model.Reply(StationAiReply.Fail("the service's reply is empty"));
            RunTo(_now + 60);
            Assert.AreEqual(1, _model.Requests.Count);
        }

        [Test]
        public void RightAfterATalkItIsQuietForAWhile()
        {
            _eyes.People.Add(Ana);
            RunTo(StationAiCompany.FirstAfter - 10);
            _mind.Hear("Medical", "other", "Milo Finch", "AI, hello");
            RunTo(_now + 2);
            _model.Say(("Medical", "Hello."));
            RunTo(_now + StationAiCompany.QuietSeconds - 5);
            Assert.AreEqual(1, _model.Requests.Count);
            RunTo(_now + 15);
            Assert.AreEqual(2, _model.Requests.Count);
        }

        private void StartWithSilence()
        {
            RunTo(StationAiCompany.FirstAfter + 6);
            Assert.AreEqual(1, _model.Open);
            _model.Say();
        }

        private void RunTo(double until)
        {
            for (; _now < until; _now += 0.5) _mind.Tick(_now);
        }
    }
}
