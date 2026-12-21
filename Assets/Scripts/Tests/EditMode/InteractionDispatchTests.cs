using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Interactions;
using SS3D.Tests;
using UnityEngine;

namespace EditorTests
{
    public class InteractionDispatchTests : EditModeTest
    {
        [Test]
        public void TryResolveDispatched_FallsBackToTheIdWhenIndexMismatches()
        {
            StubTarget target = new();
            NamedInteraction interaction = new("Search", 10);
            List<InteractionEntry> entries = new()
            {
                new InteractionEntry(target, interaction, targetComponentIndex: 0),
            };

            // Client hovered a child Selectable (index 3); server rediscovers on root (index 0).
            InteractionIdentifier mismatched = Ident("Search", 3);

            Assert.IsFalse(InteractionEntry.TryResolve(entries, mismatched, out _));
            Assert.IsTrue(InteractionDispatch.TryResolveDispatchedInteraction(entries, mismatched, out InteractionEntry resolved));
            Assert.AreEqual("Search", resolved.Interaction.Id.Name);
            Assert.AreEqual(0, resolved.Id.TargetComponentIndex);
        }

        private static InteractionIdentifier Ident(string name, int targetComponentIndex) =>
            new(InteractionId.Of(typeof(NamedInteraction), name), targetComponentIndex);

        private sealed class StubTarget : IInteractionTarget
        {
            public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => System.Array.Empty<IInteraction>();
        }

        private sealed class NamedInteraction : IInteraction
        {
            public NamedInteraction(string genericName, int priority)
            {
                GenericName = genericName;
                Priority = priority;
            }

            public int Priority { get; }

            private string GenericName { get; }

            /// <summary>One id per name, whatever the fake's type, so a test can name it (<see cref="Ident"/>).</summary>
            public InteractionId Id => InteractionId.Of(typeof(NamedInteraction), GenericName);

            public string GetName(InteractionEvent interactionEvent) => GenericName;

            public Sprite GetIcon(InteractionEvent interactionEvent) => null;

            public bool CanInteract(InteractionEvent interactionEvent) => true;

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference) => true;
        }
    }
}
