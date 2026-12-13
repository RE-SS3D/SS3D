using NUnit.Framework;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Interactions;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// What the cursor makes of the verb a click with the held item would run (owner's request 2026-12-08: an icon
    /// over what a held tool would work on, and the finger over doors, lockers, crates and switches).
    /// </summary>
    public sealed class HoverClickProbeTests
    {
        [Test]
        public void ADropPlaces()
        {
            Assert.AreEqual(HeldClick.Place, HoverClickProbe.Classify(new DropInteraction()));
        }

        [Test]
        public void PlacingWhatTheBodyDragsPlaces()
        {
            Assert.AreEqual(HeldClick.Place, HoverClickProbe.Classify(new DragPlaceInteraction()));
        }

        [Test]
        public void ToolWorkShowsTheWrench()
        {
            Assert.AreEqual(HeldClick.Tool, HoverClickProbe.Classify(new CursorTestToolInteraction("PryAirlock")));
        }

        [Test]
        public void OperatingSomethingShowsTheFinger()
        {
            Assert.AreEqual(HeldClick.Use, HoverClickProbe.Classify(new CursorTestUseInteraction("OpenLocker")));
        }

        [Test]
        public void AnyOtherVerbOrNoneHasNoIcon()
        {
            Assert.AreEqual(HeldClick.None, HoverClickProbe.Classify(new CursorTestInteraction("PourSubstance")));
            Assert.AreEqual(HeldClick.None, HoverClickProbe.Classify(null));
        }
    }
}
