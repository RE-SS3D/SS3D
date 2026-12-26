using NUnit.Framework;
using SS3D.Systems.Smoking;

namespace SS3D.Tests.EditMode
{
    /// <summary>What a burning smoke gives off, by how much of it burnt and how much of that was pulled on (smoking.md §2a).</summary>
    public sealed class SmokeDoseTests
    {
        [Test]
        public void ItBurnsAwayEvenly_WhateverIsTakenWhen([Values(1, 3, 40)] int takes)
        {
            var dose = new SmokeDose();
            float left = 15f;
            for (int i = 0; i < takes; i++)
            {
                dose.Burn(0.5f / takes, isPulled: true);
                left -= left * dose.Take().OfContents;
            }

            Assert.AreEqual(7.5f, left, 0.01f);
        }

        [Test]
        public void OnlyWhatIsPulledOn_CountsAsPulled()
        {
            var dose = new SmokeDose();
            dose.Burn(0.1f, isPulled: false);
            dose.Burn(0.3f, isPulled: true);

            SmokeDose.Burning burning = dose.Take();

            Assert.AreEqual(0.4f, burning.OfContents, 1e-4f);
            Assert.AreEqual(0.75f, burning.Pulled, 1e-4f);
            Assert.AreEqual(0.3f, burning.PulledOfWhole, 1e-4f);
            Assert.AreEqual(0.4f, burning.OfWhole, 1e-4f, "all of it makes smoke");
            Assert.AreEqual(0f, dose.Take().OfContents, "nothing burnt since");
        }

        [Test]
        public void ItEndsAtTheWhole_AndGivesOffAllThatIsLeft()
        {
            var dose = new SmokeDose();
            dose.Burn(0.9f, isPulled: false);
            dose.Take();
            dose.Burn(5f, isPulled: true);

            SmokeDose.Burning burning = dose.Take();

            Assert.AreEqual(1f, dose.Burnt);
            Assert.AreEqual(1f, burning.OfContents, 1e-4f);
            Assert.AreEqual(0.1f, burning.PulledOfWhole, 1e-4f);
        }
    }
}
