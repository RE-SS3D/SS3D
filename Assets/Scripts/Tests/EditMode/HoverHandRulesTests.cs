using NUnit.Framework;
using SS3D.Systems.Interactions;

namespace EditorTests
{
    public class HoverHandRulesTests
    {
        [Test]
        public void ANormalClickOnAGrabbableItemShowsTheOpenHand()
        {
            Assert.AreEqual(HoverHand.Open, HoverHandRules.Resolve(dragModifierHeld: false, dragging: false, canGrab: true, canDrag: true));
        }

        [Test]
        public void NothingToGrabShowsNoHand()
        {
            Assert.AreEqual(HoverHand.None, HoverHandRules.Resolve(dragModifierHeld: false, dragging: false, canGrab: false, canDrag: true));
        }

        [Test]
        public void CtrlOverSomethingDraggableShowsTheClosedHandEvenWhenItCouldAlsoBePickedUp()
        {
            Assert.AreEqual(HoverHand.Closed, HoverHandRules.Resolve(dragModifierHeld: true, dragging: false, canGrab: true, canDrag: true));
        }

        [Test]
        public void CtrlOverSomethingThatCannotBeDraggedShowsNoHandBecauseTheClickDoesNothing()
        {
            // The Ctrl click is swallowed (DragRules.ClassifyClick): it never turns into a pickup.
            Assert.AreEqual(HoverHand.None, HoverHandRules.Resolve(dragModifierHeld: true, dragging: false, canGrab: true, canDrag: false));
        }

        [Test]
        public void CtrlWhileAlreadyDraggingShowsNoHandBecauseTheClickLetsGo()
        {
            Assert.AreEqual(HoverHand.None, HoverHandRules.Resolve(dragModifierHeld: true, dragging: true, canGrab: false, canDrag: true));
        }

        [Test]
        public void WithoutCtrlADragIsNeverShown()
        {
            Assert.AreEqual(HoverHand.None, HoverHandRules.Resolve(dragModifierHeld: false, dragging: false, canGrab: false, canDrag: true));
        }
    }
}
