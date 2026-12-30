using NUnit.Framework;
using SS3D.Systems.Rounds;
using UnityEngine;

namespace EditorTests
{
    public class ServerSettingsTests
    {
        [TestCase(0, 90, false)]
        [TestCase(257, 90, false)]
        [TestCase(32, 0, false)]
        [TestCase(32, 1441, false)]
        [TestCase(1, 1, true)]
        [TestCase(256, 1440, true)]
        public void ValidatesServerResourceLimits(int cap, int minutes, bool expected)
        {
            ServerSettings settings = ServerSettings.Default;
            settings.PlayerCap = cap;
            settings.RoundLengthMinutes = minutes;
            Assert.AreEqual(expected, settings.IsValid);
        }

        [Test]
        public void TheOfficialListsDefaultIsTheDefaultMap()
        {
            Assert.AreEqual("classic-ministation", ServerSettingsService.DefaultStation(
                new[] { "AtmosTest", "Firststation", "classic-ministation" }, fallback: "classic-ministation"));
        }

        [Test]
        public void DefaultMapFallsBackToTheFirstSavedMap()
        {
            Assert.AreEqual("AtmosTest", ServerSettingsService.DefaultStation(new[] { "AtmosTest", "Firststation" }, fallback: "classic-ministation"));
            Assert.AreEqual("", ServerSettingsService.DefaultStation(System.Array.Empty<string>()));
        }

        [Test]
        public void MapFlag_PicksASavedStation_ElseTheUsualDefault()
        {
            string[] maps = { "Firststation", "classic-ministation", "my map" };
            Assert.AreEqual("Firststation", ServerSettingsService.MapFrom(new[] { "game", "-nukeops", "-map=Firststation" }));
            Assert.IsNull(ServerSettingsService.MapFrom(new[] { "game", "-map=" }));
            Assert.IsNull(ServerSettingsService.MapFrom(new[] { "game" }));

            Assert.AreEqual("Firststation", ServerSettingsService.DefaultStation(maps, "firststation"), "matches regardless of case");
            Assert.AreEqual("classic-ministation", ServerSettingsService.DefaultStation(maps, "nowhere", "classic-ministation"));
            Assert.AreEqual("classic-ministation", ServerSettingsService.DefaultStation(maps, null, "classic-ministation"));
        }

        [Test]
        public void EventSettings_SurviveAWholeFormSave_AndTheSavedFile()
        {
            ServerSettings current = ServerSettings.Default;
            current.EventDirector.Storyteller = Storyteller.Ian;
            current.EventDirector = current.EventDirector.With("meteor-shower", enabled: false);
            Assert.AreEqual(Storyteller.Ian, ServerSettings.Default.WithRulesOf(current).EventDirector.Storyteller);

            SavedServerInfo saved = new() { hasEventDirector = true, eventDirector = current.EventDirector };
            EventDirectorSettings loaded = JsonUtility.FromJson<SavedServerInfo>(JsonUtility.ToJson(saved)).EventDirector;
            Assert.AreEqual(Storyteller.Ian, loaded.Storyteller);
            Assert.IsTrue(loaded.IsDisabled("meteor-shower"));
            Assert.IsFalse(loaded.With("meteor-shower", enabled: true).IsDisabled("meteor-shower"));

            EventDirectorSettings old = JsonUtility.FromJson<SavedServerInfo>("{\"serverName\":\"Old\"}").EventDirector;
            Assert.AreEqual(DirectorMode.On, old.Mode, "a file from before the director gets it switched on");
            Assert.AreEqual(StationEventSize.Large, old.LargestSize);
        }

        [Test]
        public void EventSettings_FromAClient_AreMadeSane()
        {
            EventDirectorSettings wild = new()
            {
                Mode = (DirectorMode)99, Storyteller = (Storyteller)99, Frequency = (EventFrequency)99, LargestSize = (StationEventSize)99,
                Disabled = new[] { "a", "a", "", null, new string('x', 500) },
            };
            EventDirectorSettings sane = wild.Sanitized();
            Assert.AreEqual(EventDirectorSettings.Default.Mode, sane.Mode);
            Assert.AreEqual(EventFrequency.Normal, sane.Frequency);
            Assert.AreEqual(new[] { "a" }, sane.Disabled);
        }

        [Test]
        public void OneEventSetting_LeavesTheOthersAsTheServerHasThem()
        {
            EventDirectorSettings server = EventDirectorSettings.Default.With("meteor-shower", enabled: false);
            server.Storyteller = Storyteller.Ian;
            EventDirectorSettings stale = EventDirectorSettings.Default;
            stale.Frequency = EventFrequency.Rare;
            Assert.IsTrue(server.TryMerge(ServerSetting.EventFrequency, stale, out EventDirectorSettings merged));
            Assert.AreEqual(EventFrequency.Rare, merged.Frequency);
            Assert.AreEqual(Storyteller.Ian, merged.Storyteller);
            Assert.IsTrue(merged.IsDisabled("meteor-shower"));

            stale.Disabled = new[] { "rats" };
            Assert.IsTrue(merged.TryMerge(ServerSetting.EventOff, stale, out merged));
            Assert.IsTrue(merged.IsDisabled("rats") && merged.IsDisabled("meteor-shower"));
            Assert.IsTrue(merged.TryMerge(ServerSetting.EventOn, stale, out merged));
            Assert.IsFalse(merged.IsDisabled("rats"));
            Assert.IsFalse(merged.TryMerge(ServerSetting.Map, stale, out _));
        }

        [Test]
        public void PlayersSeeTheStoryteller_OnlyWhileEventsCanHappen()
        {
            EventDirectorSettings settings = EventDirectorSettings.Default;
            settings.Mode = DirectorMode.Shadow;
            Assert.IsEmpty(settings.PublicStoryteller);
            settings.Mode = DirectorMode.On;
            Assert.AreEqual("Central Command", settings.PublicStoryteller);
        }
    }
}
