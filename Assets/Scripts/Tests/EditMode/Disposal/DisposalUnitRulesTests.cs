using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Furniture.Disposal;

namespace EditorTests.Disposal
{
    /// <summary>A disposal unit's pump, handle and flush (design disposal.md §2).</summary>
    public class DisposalUnitRulesTests
    {
        private sealed class Room : IDisposalRoom
        {
            public float Kelvin { get; set; } = AtmosConstants.StandardTemperature;

            public float Taken { get; private set; }

            public void Draw(float moles, DisposalAir air)
            {
                Taken += moles;
                air.Add(0, moles, Kelvin);
            }
        }

        private const float Step = 0.5f;

        [Test]
        public void EmptyUnit_PumpsItselfReady_InAboutNinetySeconds()
        {
            DisposalUnitRules rules = new();
            Room room = new();
            rules.SetPump(true);

            float seconds = 0f;
            while (!rules.Full && seconds < 200f)
            {
                rules.Step(Step, false, room);
                seconds += Step;
            }

            Assert.That(seconds, Is.EqualTo(88f).Within(4f));
            Assert.That(rules.Charging, Is.False);
            Assert.That(rules.Air.PressureKpa(DisposalUnitRules.VolumeLitres), Is.GreaterThanOrEqualTo(DisposalUnitRules.ReadyKpa));
            Assert.That(rules.Air.Moles, Is.EqualTo(room.Taken).Within(0.001f), "What the unit holds came out of the room.");
        }

        [Test]
        public void Unpowered_TakesNoAir_ButAReadyUnitStillFlushes()
        {
            Room room = new();
            DisposalUnitRules empty = new();
            empty.SetPump(true);
            for (float t = 0f; t < 30f; t += Step)
            {
                empty.Step(Step, true, room, false);
            }

            Assert.That(room.Taken, Is.Zero);
            Assert.That(empty.Full, Is.False);

            DisposalUnitRules ready = new();
            ready.StartReady();
            ready.SetHandle(true);
            for (float t = 0f; t < DisposalUnitRules.HandleDelaySeconds + DisposalUnitRules.FlushSeconds + 0.5f; t += Step)
            {
                ready.Step(Step, true, room, false);
            }

            Assert.That(ready.Full, Is.False, "The flush spent the pressure it had.");
            Assert.That(ready.Handle, Is.False);
            Assert.That(room.Taken, Is.Zero);
        }

        [Test]
        public void PumpOff_TakesNoAir()
        {
            DisposalUnitRules rules = new();
            Room room = new();

            Run(rules, room, 30f, false);

            Assert.That(room.Taken, Is.Zero);
            Assert.That(rules.Full, Is.False);
        }

        [Test]
        public void NoAirAround_NeverPressurizes()
        {
            DisposalUnitRules rules = new();
            Room room = new() { Kelvin = 0f };
            rules.SetPump(true);

            Run(rules, room, 200f, true);

            Assert.That(rules.Full, Is.False);
        }

        [Test]
        public void Handle_FlushesOnceReady_ThenPumpsAgain()
        {
            DisposalUnitRules rules = new();
            Room room = new();
            rules.StartReady();
            rules.SetHandle(true);

            // A pulled handle takes its time, which is what lets someone get in after pulling it.
            Run(rules, room, DisposalUnitRules.HandleDelaySeconds - Step, true);
            Assert.That(rules.Flushing, Is.False);
            rules.Step(Step, true, room);
            Assert.That(rules.Flushing, Is.True);

            DisposalStep first = rules.Step(Step, true, room);
            DisposalStep second = rules.Step(Step, true, room);
            DisposalStep third = rules.Step(Step, true, room);

            Assert.That(first, Is.EqualTo(DisposalStep.None));
            Assert.That(second, Is.EqualTo(DisposalStep.FlushSound));
            Assert.That(third, Is.EqualTo(DisposalStep.Leave));
            Assert.That(rules.Handle, Is.False);
            Assert.That(rules.Full, Is.False);
            Assert.That(rules.Charging, Is.True);
        }

        [Test]
        public void LiftingTheHandle_StartsItsCountdownOver()
        {
            DisposalUnitRules rules = new();
            Room room = new();
            rules.StartReady();
            rules.SetHandle(true);
            Run(rules, room, DisposalUnitRules.HandleDelaySeconds - Step, true);
            rules.SetHandle(false);
            rules.SetHandle(true);

            Run(rules, room, DisposalUnitRules.HandleDelaySeconds - Step, true);
            Assert.That(rules.Flushing, Is.False);
            rules.Step(Step, true, room);
            Assert.That(rules.Flushing, Is.True);
        }

        [Test]
        public void Handle_WaitsForPressure()
        {
            DisposalUnitRules rules = new();
            Room room = new();
            rules.SetPump(true);
            rules.SetHandle(true);

            Run(rules, room, 20f, true);
            Assert.That(rules.Flushing, Is.False);
            Assert.That(rules.Handle, Is.True, "The handle stays down until it can flush.");
        }

        [Test]
        public void LoadedReadyUnit_FlushesItself_AndAnEmptyOneNever()
        {
            DisposalUnitRules loaded = new();
            loaded.StartReady();
            DisposalUnitRules empty = new();
            empty.StartReady();
            Room room = new();

            Run(loaded, room, DisposalUnitRules.AutoFlushCheckSeconds - Step, true);
            Assert.That(loaded.Flushing, Is.False);
            loaded.Step(Step, true, room);
            Assert.That(loaded.Flushing, Is.True);

            Run(empty, room, DisposalUnitRules.AutoFlushCheckSeconds * 3f, false);
            Assert.That(empty.Flushing, Is.False);
            Assert.That(empty.Full, Is.True);
        }

        [Test]
        public void FullUnit_IgnoresThePump_AndAFlushingOneTheHandle()
        {
            DisposalUnitRules rules = new();
            rules.StartReady();
            rules.SetPump(true);
            Assert.That(rules.Charging, Is.False);

            rules.SetHandle(true);
            Run(rules, new Room(), DisposalUnitRules.HandleDelaySeconds, true);
            rules.SetHandle(false);
            Assert.That(rules.Handle, Is.True);
        }

        private static void Run(DisposalUnitRules rules, IDisposalRoom room, float seconds, bool loaded)
        {
            for (float t = 0f; t < seconds - 0.001f; t += Step)
            {
                rules.Step(Step, loaded, room);
            }
        }
    }
}
