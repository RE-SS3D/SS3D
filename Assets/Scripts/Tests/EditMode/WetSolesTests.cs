using NUnit.Framework;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// What a sole picks up in a pool and gives back step by step, the dirt that stays on it until water rinses it, and who
    /// slips on a wet floor: a runner on water, a walker too on lube, nobody on blood.
    /// </summary>
    public sealed class WetSolesTests
    {
        private const byte Blood = 1;
        private const byte Water = 2;
        private const byte Oil = 3;
        private const byte Lube = 4;
        private const byte WetStain = 5;

        private const float Walk = 1.5f;
        private const float Run = 4f;

        private static readonly FloorLiquidTraits[] Kinds =
        {
            new(),
            new(1f, 1f, FloorLiquidDrying.Stains, 300f),
            new(0.5f, 1.3f, FloorLiquidDrying.DriesUp, 120f, FloorLiquidSlip.Water),
            new(1f, 1f, FloorLiquidDrying.Stays, 300f, FloorLiquidSlip.Water),
            new(1f, 1f, FloorLiquidDrying.Stays, 300f, FloorLiquidSlip.Lube),
            new(1f, 1f, FloorLiquidDrying.Stains, 300f, FloorLiquidSlip.Water),
        };

        [Test]
        public void ACleanSole_PrintsNothing()
        {
            Sole sole = default;

            Assert.That(sole.TryPrint(out _, out _), Is.False);
        }

        [Test]
        public void AfterAPool_PrintsFade_ThenStop()
        {
            Sole sole = default;
            sole.TreadIn(new FloorLiquidMix(Blood, 0.8f), Kinds);

            int prints = 0;
            float last = float.MaxValue;
            while (prints < 100 && sole.TryPrint(out FloorLiquidMix mix, out float strength))
            {
                Assert.That(mix.Main, Is.EqualTo(Blood));
                Assert.That(strength, Is.LessThan(last));
                last = strength;
                prints++;
            }

            Assert.That(prints, Is.InRange(8, 25));
            Assert.That(sole.Dirtiness, Is.GreaterThan(0f), "the dirt stays once the prints have stopped");
        }

        [Test]
        public void Water_LeavesNoDirt_AndRinsesWhatIsThere()
        {
            Sole sole = default;
            sole.TreadIn(new FloorLiquidMix(Water, 0.8f), Kinds);
            Assert.That(sole.Wetness, Is.GreaterThan(0f));
            Assert.That(sole.Dirtiness, Is.EqualTo(0f));

            sole.TreadIn(new FloorLiquidMix(Blood, 0.8f), Kinds);
            float dirty = sole.Dirtiness;
            for (int step = 0; step < 6; step++)
            {
                sole.TreadIn(new FloorLiquidMix(Water, 0.8f), Kinds);
            }

            Assert.That(sole.Dirtiness, Is.LessThan(dirty * 0.1f));
        }

        [Test]
        public void AnotherPool_TakesOverThePrints()
        {
            Sole sole = default;
            sole.TreadIn(new FloorLiquidMix(Blood, 0.8f), Kinds);
            sole.TreadIn(new FloorLiquidMix(Oil, 0.8f), Kinds);

            Assert.That(sole.TryPrint(out FloorLiquidMix mix, out _), Is.True);
            Assert.That(mix.Main, Is.EqualTo(Oil));
            Assert.That(mix.LitresOf(Blood), Is.GreaterThan(0f), "some of the first is still there");
        }

        [TestCase(Blood, Run, false)]
        [TestCase(Water, Walk, false)]
        [TestCase(Water, Run, true)]
        [TestCase(Oil, Run, true)]
        [TestCase(Lube, Walk, true)]
        [TestCase(Lube, 0.3f, false)]
        public void Slips(byte kind, float speed, bool slips)
        {
            FloorLiquidSlip slip = WetFloor.SlipOf(Kinds, new FloorLiquidMix(kind, 0.5f), 0f);

            Assert.That(WetFloor.Slips(slip, speed, Walk), Is.EqualTo(slips));
        }

        [Test]
        public void ATraceOfWater_SlipsNobody()
        {
            Assert.That(WetFloor.SlipOf(Kinds, new FloorLiquidMix(Water, 0.01f), 0f), Is.EqualTo(FloorLiquidSlip.None));

            FloorLiquidMix mostlyBlood = new(Blood, 1f);
            mostlyBlood.TryAdd(Water, 0.1f);
            Assert.That(WetFloor.SlipOf(Kinds, mostlyBlood, 0f), Is.EqualTo(FloorLiquidSlip.None));
        }

        [Test]
        public void ADriedStain_SlipsNobody()
        {
            FloorLiquidMix stain = new(WetStain, 0.5f);

            Assert.That(WetFloor.SlipOf(Kinds, stain, 0f), Is.EqualTo(FloorLiquidSlip.Water));
            Assert.That(WetFloor.SlipOf(Kinds, stain, 0.9f), Is.EqualTo(FloorLiquidSlip.None));
        }
    }
}
