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
        public void CtrlOverThePersonYouDragShowsTheClosedHandWhileTheGripCanGetTighter()
        {
            Assert.AreEqual(HoverHand.Closed, HoverHandRules.Resolve(dragModifierHeld: true, dragging: true, canGrab: false, canDrag: true, canTighten: true));
        }

        [Test]
        public void AClickThatWouldOpenAPanelShowsThePressingFinger()
        {
            Assert.AreEqual(HoverHand.Use, HoverHandRules.Resolve(dragModifierHeld: false, dragging: false, canGrab: false, canDrag: false, canUse: true));
        }

        [Test]
        public void AGrabWinsOverAPanelBecauseTheClickPicksItUp()
        {
            Assert.AreEqual(HoverHand.Open, HoverHandRules.Resolve(dragModifierHeld: false, dragging: false, canGrab: true, canDrag: false, canUse: true));
        }

        [Test]
        public void CtrlOverAMachineShowsNoFingerBecauseTheClickIsADragClick()
        {
            Assert.AreEqual(HoverHand.None, HoverHandRules.Resolve(dragModifierHeld: true, dragging: false, canGrab: false, canDrag: false, canUse: true));
        }

        [TestCase(HeldClick.Tool, HoverHand.Tool)]
        [TestCase(HeldClick.Use, HoverHand.Use)]
        [TestCase(HeldClick.Place, HoverHand.None)]
        [TestCase(HeldClick.None, HoverHand.None)]
        public void WithAnItemInHandItsClickPicksTheWrenchOrTheFinger(HeldClick click, HoverHand expected)
        {
            Assert.AreEqual(expected, HoverHandRules.WithHeldClick(HoverHand.None, click));
        }

        [Test]
        public void AHandTheHandProbeFoundStaysOverTheHeldItemsClick()
        {
            Assert.AreEqual(HoverHand.Open, HoverHandRules.WithHeldClick(HoverHand.Open, HeldClick.Tool));
        }

        [Test]
        public void WithoutCtrlADragIsNeverShown()
        {
            Assert.AreEqual(HoverHand.None, HoverHandRules.Resolve(dragModifierHeld: false, dragging: false, canGrab: false, canDrag: true));
        }
    }
}
