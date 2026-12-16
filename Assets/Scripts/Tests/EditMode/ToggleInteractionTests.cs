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

        [Test]
        public void ToggleWithoutADevice_HasNoNameWithoutAToggleableTarget()
        {
            Assert.IsNull(new ToggleInteraction().GetName(new InteractionEvent(null, null)));
        }
    }
}
