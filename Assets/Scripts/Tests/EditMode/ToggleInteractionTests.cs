using NUnit.Framework;
using SS3D.Interactions;

namespace EditorTests
{
    public class ToggleInteractionTests
    {
        private sealed class Switch : IToggleable
        {
            public bool On { get; set; }

            public bool GetState() => On;

            public void Toggle() => On = !On;
        }

        // The wheel names every petal against one target; on a machine with a panel that target isn't the switch.
        [Test]
        public void ToggleWithADevice_IsNamedFromIt_WhateverTheEventTargets()
        {
            Switch device = new();
            ToggleInteraction toggle = new() { Device = device };
            InteractionEvent interactionEvent = new(null, null);

            Assert.AreEqual("Turn on", toggle.GetName(interactionEvent));
            toggle.Start(interactionEvent, default);
            Assert.IsTrue(device.On);
            Assert.AreEqual("Turn off", toggle.GetName(interactionEvent));
        }

        // The stun baton refuses without a cell and tells whoever tried, so its switch needs the event, not just Toggle().
        [Test]
        public void ToggleWithACallback_SwitchesThroughIt_AndIsStillNamedFromTheDevice()
        {
            Switch device = new();
            InteractionEvent heard = null;
            ToggleInteraction toggle = new() { Device = device, ToggleCallback = switching => heard = switching };
            InteractionEvent interactionEvent = new(null, null);

            Assert.AreEqual("Turn on", toggle.GetName(interactionEvent));
            toggle.Start(interactionEvent, default);

            Assert.AreSame(interactionEvent, heard);
            Assert.IsFalse(device.On, "the callback decides; Toggle isn't called as well");
        }

        [Test]
        public void ToggleWithoutADevice_HasNoNameWithoutAToggleableTarget()
        {
            Assert.IsNull(new ToggleInteraction().GetName(new InteractionEvent(null, null)));
        }
    }
}
