using System.Linq;
using NUnit.Framework;
using SS3D.Systems.StationAi;

namespace EditorTests.StationAi
{
    /// <summary>What the AI is told of the station's power supply, so that it can tell a true warning from a lie.</summary>
    [TestFixture]
    public class StationAiPowerTests
    {
        private StationAiPowerReading? _reading;
        private StationAiPower _power;

        [SetUp]
        public void SetUp()
        {
            _reading = new StationAiPowerReading(80f, 100f, 0f);
            _power = new StationAiPower(() => _reading);
        }

        [Test]
        public void NothingGenerates_ItSaysHowLongTheBatteriesLast()
        {
            _power.Sense(0).ToList();
            _reading = new StationAiPowerReading(76f, 100f, 0f);
            Assert.IsEmpty(_power.Sense(60));
            Assert.AreEqual("Power supply: Nothing generates power now. The station's batteries hold 76 % charge and are draining: "
                + "at this rate they last about 19 minutes.", _power.Standing.Single());
        }

        [Test]
        public void AFedGrid_IsSaidToFill()
        {
            _power.Sense(0).ToList();
            _reading = new StationAiPowerReading(84f, 100f, 250f);
            _power.Sense(30).ToList();
            Assert.AreEqual("Power supply: Generators make 250 kW. The station's batteries hold 84 % charge and are filling.", _power.Standing.Single());
        }

        [Test]
        public void AlmostEmpty_IsDangerOnce()
        {
            _power.Sense(0).ToList();
            _reading = new StationAiPowerReading(19f, 100f, 0f);
            StationAiReport report = _power.Sense(60).Single();
            Assert.IsTrue(report.IsDanger);
            _reading = new StationAiPowerReading(22f, 100f, 0f);
            Assert.IsEmpty(_power.Sense(65));
            _reading = new StationAiPowerReading(18f, 100f, 0f);
            Assert.IsEmpty(_power.Sense(70), "around the edge it says it once");
        }

        [Test]
        public void EmptyAsTheRoundBegins_OrNoGrid_IsNoNews()
        {
            _reading = new StationAiPowerReading(5f, 100f, 0f);
            Assert.IsEmpty(_power.Sense(0));
            Assert.IsEmpty(_power.Sense(10));
            _reading = null;
            Assert.IsEmpty(_power.Sense(20));
            StringAssert.Contains("nothing reports", _power.Standing.Single());
        }
    }
}
