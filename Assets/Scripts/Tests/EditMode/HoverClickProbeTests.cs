using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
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

        // Owner, 2026-12-25: on the floor Drop is in the menu only. Same id, or the server would refuse a click on the edge.
        [Test]
        public void TheFloorsDropIsMenuOnlyAndTheSameInteraction()
        {
            IInteraction floor = new MenuOnlyDropInteraction();
            Assert.IsInstanceOf<IMenuOnlyInteraction>(floor);
            Assert.AreEqual(((IInteraction)new DropInteraction()).Id, floor.Id);
            Assert.AreEqual(InteractionId.Of<DropInteraction>(), floor.Id);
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
            Assert.AreEqual(HeldClick.None, HoverClickProbe.Classify(new CursorTestInteraction("PourInto")));
            Assert.AreEqual(HeldClick.None, HoverClickProbe.Classify(null));
        }
    }
}
