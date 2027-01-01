using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Electricity;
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
        public void TheTimeLeft_CountsToTheLastReading_NotToTheLastOneItKept()
        {
            _power.Sense(0).ToList();
            _reading = new StationAiPowerReading(79f, 100f, 0f);
            _power.Sense(6).ToList();
            _reading = new StationAiPowerReading(78f, 100f, 0f);
            _power.Sense(10).ToList();
            StringAssert.Contains("about 7 minutes", _power.Standing.Single(), "2 % in 10 s");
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
            _reading = new StationAiPowerReading(9f, 100f, 0f);
            StationAiReport report = _power.Sense(60).Single();
            Assert.IsTrue(report.IsDanger);
            _reading = new StationAiPowerReading(12f, 100f, 0f);
            Assert.IsEmpty(_power.Sense(65));
            _reading = new StationAiPowerReading(8f, 100f, 0f);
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

        [Test]
        public void AnApcSaysWhyItsRoomIsDark_AndTheRestOnlyToALook()
        {
            Dictionary<string, StationAiApcReading?> read = new()
            {
                ["Bar"] = new StationAiApcReading(true, ApcControlFlags.None, ApcControlFlags.None, 2f, 90f, 1.5f, 0f),
                ["Dock"] = new StationAiApcReading(true, ApcControlFlags.Lighting, ApcControlFlags.None, 2f, 80f, 12f, 12f),
                ["Gym"] = new StationAiApcReading(true, ApcControlFlags.None, ApcControlFlags.Equipment, 0.5f, 28f, 6f, 6f),
                ["Lab"] = new StationAiApcReading(false, ApcControlFlags.None, ApcControlFlags.All, 2f, 80f, 0f, 0f),
                ["Vault"] = default(StationAiApcReading), ["Void"] = null,
            };
            StationAiApcs apcs = new(read.Keys.ToList(), room => read[room]);
            Assert.AreEqual("Rooms that run on the cell in their APC, because the grid gives them too little: "
                + "Gym (28 %, about 5 minutes left); Dock (80 %, about 10 minutes left).", apcs.Standing.Single(), "the first to go dark leads");

            Assert.IsNull(apcs.Fault("Bar"));
            Assert.IsNull(apcs.Fault("Dock"), "its lights are off, but its equipment has power");
            Assert.AreEqual("the cell in its APC is down to 28 %", apcs.Fault("Gym"));
            Assert.AreEqual("the main breaker on its APC is off", apcs.Fault("Lab"));
            Assert.AreEqual("its APC doesn't answer", apcs.Fault("Vault"));
            Assert.IsNull(apcs.Fault("Void"));

            Assert.AreEqual("Its APC: its breakers are on; cell 90 %; the room draws 1.5 kW, from the grid.", apcs.About("Bar"));
            StringAssert.StartsWith("Its APC: breakers that are off: lights; cell 80 %, about 10 minutes left;", apcs.About("Dock"));
            StringAssert.Contains("its breakers are on; cut because the cell is low: equipment;", apcs.About("Gym"));
            Assert.AreEqual("Its APC: the main breaker is off; cell 80 %.", apcs.About("Lab"));
            StringAssert.Contains("doesn't answer", apcs.About("Vault"));
            Assert.IsNull(apcs.About("Void"));
            read["Dock"] = read["Gym"] = read["Bar"];
            Assert.IsEmpty(apcs.Standing, "a grid that covers every room is no status");
        }
    }
}
