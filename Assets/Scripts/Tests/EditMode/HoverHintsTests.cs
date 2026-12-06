using NUnit.Framework;
using SS3D.Systems.Selection;

namespace SS3D.Tests
{
    /// <summary>
    /// The hover-hints flag is what the outline view and the cursor name label read; the player setting and its key push it.
    /// </summary>
    public class HoverHintsTests
    {
        [SetUp]
        [TearDown]
        public void TurnOn() => HoverHints.SetEnabled(true);

        [Test]
        public void OnUntilSomethingTurnsThemOff()
        {
            Assert.That(HoverHints.Enabled, Is.True);
        }

        [Test]
        public void ChangedFiresOncePerFlipWithTheNewValue()
        {
            System.Collections.Generic.List<bool> seen = new();
            void Record(bool on) => seen.Add(on);
            HoverHints.Changed += Record;
            try
            {
                HoverHints.SetEnabled(false);
                HoverHints.SetEnabled(false);
                HoverHints.SetEnabled(true);
            }
            finally
            {
                HoverHints.Changed -= Record;
            }

            Assert.That(seen, Is.EqualTo(new[] { false, true }), "setting the same value again is not a change");
            Assert.That(HoverHints.Enabled, Is.True);
        }
    }
}
