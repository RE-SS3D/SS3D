using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Substances;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The matter tick runs in the model's order (2026-12_matter-model.md, The matter tick, Decision 60 (4)): atmos, then floor
    /// liquid, then the exchange, then reactions, whichever system starts first. Each stage's channel comes
    /// from <see cref="MatterTick"/>; asking the clock for one under another order throws.
    /// </summary>
    public sealed class MatterTickOrderTests
    {
        [SetUp]
        [TearDown]
        public void Reset()
        {
            typeof(SimulationClock).GetMethod("ResetForNewSession", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
        }

        [Test]
        public void TheStages_FireInTheModelsOrder_WhicheverIsCreatedFirst()
        {
            var fired = new List<string>();
            MatterTick.Reactions.Subscribe(() => fired.Add("reactions"));
            MatterTick.Exchange.Subscribe(() => fired.Add("exchange"));
            MatterTick.Liquids.Subscribe(() => fired.Add("liquids"));
            SimulationClock.GetOrCreate("unrelated", MatterTick.Seconds, pausedByWorldSuspension: true).Subscribe(() => fired.Add("unrelated"));
            MatterTick.Atmos.Subscribe(() => fired.Add("atmos"));

            SimulationClock.Advance(MatterTick.Seconds);

            Assert.That(fired.IndexOf("atmos"), Is.LessThan(fired.IndexOf("liquids")), string.Join(", ", fired));
            Assert.That(fired.IndexOf("liquids"), Is.LessThan(fired.IndexOf("exchange")), string.Join(", ", fired));
            Assert.That(fired.IndexOf("exchange"), Is.LessThan(fired.IndexOf("reactions")), string.Join(", ", fired));
            Assert.That(fired.IndexOf("reactions"), Is.LessThan(fired.IndexOf("unrelated")), string.Join(", ", fired));
        }

        [Test]
        public void TheSystems_TakeTheirChannelsFromTheMatterTick()
        {
            Assert.That(AtmosSubSystem.Channel, Is.SameAs(MatterTick.Atmos));
            Assert.That(AtmosConstants.TickInterval, Is.EqualTo(MatterTick.Seconds));
        }

        [Test]
        public void AStageAskedForUnderAnotherOrder_Throws()
        {
            _ = MatterTick.Liquids;

            Assert.Throws<System.InvalidOperationException>(() =>
                SimulationClock.GetOrCreate(MatterTick.LiquidsName, MatterTick.Seconds, pausedByWorldSuspension: true));
        }
    }
}
