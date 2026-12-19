using NUnit.Framework;
using SS3D.Systems.Rounds;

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
    }
}
