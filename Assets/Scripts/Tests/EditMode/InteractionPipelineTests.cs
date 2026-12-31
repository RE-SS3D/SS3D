using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Interactions;
using SS3D.Tests;
using UnityEngine;

namespace EditorTests
{
    public class InteractionPipelineTests : EditModeTest
    {
        [Test]
        public void GetViableInteractions_OnADespawnedObject_AreNone()
        {
            Assert.IsEmpty(InteractionDiscovery.GetViableInteractionsFromTarget(
                new StubInteractionSource(), null, Vector3.zero, IntentType.Help, out _));
        }

        [Test]
        public void FilterAndSort_OrdersByPriorityDescending()
        {
            StubInteractionSource source = new();
            List<InteractionEntry> entries = new()
            {
                CreateEntry("Low", 5),
                CreateEntry("High", 100),
                CreateEntry("Mid", 50),
            };

            List<InteractionEntry> viable = InteractionPipeline.FilterAndSort(source, entries, Vector3.zero, Vector3.up, IntentType.Help);

            Assert.AreEqual(3, viable.Count);
            Assert.AreEqual("High", viable[0].Interaction.Id.Name);
            Assert.AreEqual("Mid", viable[1].Interaction.Id.Name);
            Assert.AreEqual("Low", viable[2].Interaction.Id.Name);
        }

        // Playtest 2026-12-30: pointing at the PDA a body wore showed CPR three times, once for each of the PDA's targets.
        [Test]
        public void FilterAndSort_ListsOneVerbOnce_HoweverManyTargetsItIsOfferedFor()
        {
            NamedInteraction cpr = new("Cpr", 10);
            List<InteractionEntry> entries = new()
            {
                CreateEntry(cpr, "Cpr"), CreateEntry(cpr, "Cpr"), CreateEntry(cpr, "Cpr"), CreateEntry("Other", 5), CreateEntry("Other", 5),
            };

            List<InteractionEntry> viable = InteractionPipeline.FilterAndSort(new StubInteractionSource(), entries, Vector3.zero, Vector3.up, IntentType.Help);

            Assert.AreEqual(3, viable.Count, "Two verbs that only share a name both stay");
            Assert.AreSame(entries[0].Target, viable[0].Target, "The first target stands for them all");
        }

        [Test]
        public void ExplainNotViable_NamesTheFailingCheck()
        {
            StubInteractionSource source = new();
            InteractionEvent e = new(source, null, Vector3.zero, Vector3.up);
            List<InteractionEntry> entries = new()
            {
                CreateEntry(new HarmOnlyInteraction(), "Hit"),
                CreateEntry("Pickup", 10),
                CreateEntry(new RefusingInteraction(), "Drop"),
            };
            InteractionIdentifier drop = Ident("Drop", InteractionIdentifier.SyntheticTargetIndex);
            InteractionIdentifier hit = Ident("Hit", InteractionIdentifier.SyntheticTargetIndex);
            InteractionIdentifier pickup = Ident("Pickup", InteractionIdentifier.SyntheticTargetIndex);
            InteractionIdentifier missing = Ident("Climb", InteractionIdentifier.SyntheticTargetIndex);

            Assert.AreEqual(InteractionPipeline.ViabilityFailure.WrongIntent,
                InteractionPipeline.ExplainNotViable(source, entries, e, IntentType.Help, hit));
            Assert.AreEqual(InteractionPipeline.ViabilityFailure.None,
                InteractionPipeline.ExplainNotViable(source, entries, e, IntentType.Help, pickup));
            Assert.AreEqual(InteractionPipeline.ViabilityFailure.CannotInteract,
                InteractionPipeline.ExplainNotViable(source, entries, e, IntentType.Help, drop));
            Assert.AreEqual(InteractionPipeline.ViabilityFailure.NoSuchInteraction,
                InteractionPipeline.ExplainNotViable(source, entries, e, IntentType.Help, missing));
        }

        [Test]
        public void FilterAndSort_ExcludesInteractionsThatFailIntent()
        {
            StubInteractionSource source = new();
            List<InteractionEntry> entries = new()
            {
                CreateEntry(new HarmOnlyInteraction(), "Hit"),
                CreateEntry("Pickup", 10),
            };

            List<InteractionEntry> viable = InteractionPipeline.FilterAndSort(source, entries, Vector3.zero, Vector3.up, IntentType.Help);

            Assert.AreEqual(1, viable.Count);
            Assert.AreEqual("Pickup", viable[0].Interaction.Id.Name);
        }

        [Test]
        public void FilterAndSort_HarmExcludesUnrestrictedWorldVerbs()
        {
            StubInteractionSource source = new();
            List<InteractionEntry> entries = new()
            {
                CreateEntry(new HarmOnlyInteraction(), "Hit"),
                CreateEntry("Pickup", 10),
                CreateEntry("Drop", 5),
            };

            List<InteractionEntry> viable = InteractionPipeline.FilterAndSort(source, entries, Vector3.zero, Vector3.up, IntentType.Harm);

            Assert.AreEqual(1, viable.Count);
            Assert.AreEqual("Hit", viable[0].Interaction.Id.Name);
        }

        [Test]
        public void FilterAndSort_HelpExcludesHarmOnlyInteractions()
        {
            StubInteractionSource source = new();
            List<InteractionEntry> entries = new()
            {
                CreateEntry(new HarmOnlyInteraction(), "Hit"),
                CreateEntry("Open", 20),
            };

            List<InteractionEntry> help = InteractionPipeline.FilterAndSort(source, entries, Vector3.zero, Vector3.up, IntentType.Help);
            List<InteractionEntry> harm = InteractionPipeline.FilterAndSort(source, entries, Vector3.zero, Vector3.up, IntentType.Harm);

            Assert.AreEqual(1, help.Count);
            Assert.AreEqual("Open", help[0].Interaction.Id.Name);
            Assert.AreEqual(1, harm.Count);
            Assert.AreEqual("Hit", harm[0].Interaction.Id.Name);
        }

        [Test]
        public void TryResolve_MatchesTargetComponentIndex()
        {
            CreateGameObject(out GameObject targetObject, out TargetComponent firstTarget);
            TargetComponent secondTarget = targetObject.AddComponent<TargetComponent>();
            instantiated.Add(targetObject);

            secondTarget.GenericName = "Second";
            firstTarget.GenericName = "First";

            List<InteractionEntry> entries = new()
            {
                InteractionEntry.Create(firstTarget, new NamedInteraction(firstTarget.GenericName, 0), targetObject),
                InteractionEntry.Create(secondTarget, new NamedInteraction(secondTarget.GenericName, 0), targetObject),
            };

            InteractionIdentifier secondId = Ident("Second", 1);

            Assert.IsTrue(InteractionEntry.TryResolve(entries, secondId, out InteractionEntry resolved));
            Assert.AreEqual("Second", resolved.Interaction.Id.Name);
            Assert.AreEqual(1, resolved.Id.TargetComponentIndex);
        }

        [Test]
        public void TryResolve_MatchesGenericNameNotDisplayName()
        {
            StubInteractionTarget target = new();
            NamedInteraction interaction = new("Pickup", 0)
            {
                DisplayName = "Pick up the shiny thing",
            };

            List<InteractionEntry> entries = new()
            {
                new InteractionEntry(target, interaction, InteractionIdentifier.SyntheticTargetIndex),
            };

            InteractionIdentifier id = Ident("Pickup", InteractionIdentifier.SyntheticTargetIndex);

            Assert.IsTrue(InteractionEntry.TryResolve(entries, id, out InteractionEntry resolved));
            Assert.AreEqual("Pick up the shiny thing", resolved.Interaction.GetName(new InteractionEvent(new StubInteractionSource(), target)));
        }

        [Test]
        public void InteractionIdentifier_DistinguishesSameGenericNameOnDifferentTargets()
        {
            InteractionIdentifier first = Ident("Open", 0);
            InteractionIdentifier second = Ident("Open", 1);

            Assert.AreNotEqual(first, second);
        }

        [Test]
        public void FilterForOutline_ExcludesSourceOnlyEntries()
        {
            StubInteractionTarget target = new();
            List<InteractionEntry> entries = new()
            {
                InteractionEntry.SourceOnly(new NamedInteraction("Drop", 5)),
                new InteractionEntry(target, new NamedInteraction("Pickup", 10), InteractionIdentifier.SyntheticTargetIndex),
            };

            Assert.IsTrue(entries[0].IsSourceOnly);
            Assert.IsFalse(entries[1].IsSourceOnly);

            List<InteractionEntry> outlineEntries = InteractionPipeline.FilterForOutline(entries);

            Assert.AreEqual(1, outlineEntries.Count);
            Assert.AreEqual("Pickup", outlineEntries[0].Interaction.Id.Name);
        }

        [Test]
        public void TryEvaluateOutlineInteractability_IgnoresSourceOnlyAndReportsViable()
        {
            StubInteractionSource source = new();
            OfferingTarget target = new(new NamedInteraction("Pickup", 10));
            List<IInteractionTarget> targets = new() { target };
            InteractionEvent interactionEvent = new(source, target, Vector3.zero, Vector3.up);

            bool found = InteractionPipeline.TryEvaluateOutlineInteractability(
                source,
                targets,
                interactionEvent,
                IntentType.Help,
                out bool hasViable);

            Assert.IsTrue(found);
            Assert.IsTrue(hasViable);
        }

        [Test]
        public void TryEvaluateOutlineInteractability_HarmHidesUnrestrictedWorldVerbs()
        {
            StubInteractionSource source = new();
            OfferingTarget target = new(new NamedInteraction("Pickup", 10));
            List<IInteractionTarget> targets = new() { target };
            InteractionEvent interactionEvent = new(source, target, Vector3.zero, Vector3.up);

            bool found = InteractionPipeline.TryEvaluateOutlineInteractability(
                source,
                targets,
                interactionEvent,
                IntentType.Harm,
                out bool hasViable);

            Assert.IsTrue(found);
            Assert.IsFalse(hasViable);
        }

        [Test]
        public void HasViableInteraction_FindsOnlyTheRequestedKindThatIsViable()
        {
            StubInteractionSource source = new();
            OfferingTarget target = new(new NamedInteraction("Pickup", 30), new RefusingInteraction());
            List<IInteractionTarget> targets = new() { target };
            InteractionEvent interactionEvent = new(source, null, Vector3.zero, Vector3.up);

            Assert.IsTrue(InteractionPipeline.HasViableInteraction<NamedInteraction>(source, targets, interactionEvent, IntentType.Help));
            Assert.IsFalse(
                InteractionPipeline.HasViableInteraction<RefusingInteraction>(source, targets, interactionEvent, IntentType.Help),
                "A kind that is offered but refuses (out of range, hand full) is not viable");
            Assert.IsFalse(
                InteractionPipeline.HasViableInteraction<HarmOnlyInteraction>(source, targets, interactionEvent, IntentType.Help),
                "A kind nothing offers is not viable");
        }

        [Test]
        public void HasViableInteraction_FollowsTheIntentGateLikeAClick()
        {
            StubInteractionSource source = new();
            OfferingTarget target = new(new NamedInteraction("Pickup", 30), new HarmOnlyInteraction());
            List<IInteractionTarget> targets = new() { target };
            InteractionEvent interactionEvent = new(source, null, Vector3.zero, Vector3.up);

            Assert.IsTrue(InteractionPipeline.HasViableInteraction<NamedInteraction>(source, targets, interactionEvent, IntentType.Help));
            Assert.IsFalse(
                InteractionPipeline.HasViableInteraction<HarmOnlyInteraction>(source, targets, interactionEvent, IntentType.Help));
            Assert.IsTrue(InteractionPipeline.HasViableInteraction<HarmOnlyInteraction>(source, targets, interactionEvent, IntentType.Harm));
        }

        [Test]
        public void HasViableInteraction_LeavesTheEventsTargetAsItFoundIt()
        {
            StubInteractionSource source = new();
            OfferingTarget offering = new(new NamedInteraction("Pickup", 30));
            OfferingTarget original = new();
            InteractionEvent interactionEvent = new(source, original, Vector3.zero, Vector3.up);

            InteractionPipeline.HasViableInteraction<NamedInteraction>(
                source, new List<IInteractionTarget> { offering }, interactionEvent, IntentType.Help);

            Assert.AreSame(original, interactionEvent.Target);
        }

        [Test]
        public void HasViableInteraction_NeedsASourceAndTargets()
        {
            StubInteractionSource source = new();
            InteractionEvent interactionEvent = new(source, null, Vector3.zero, Vector3.up);

            Assert.IsFalse(InteractionPipeline.HasViableInteraction<NamedInteraction>(null, new List<IInteractionTarget>(), interactionEvent, IntentType.Help));
            Assert.IsFalse(InteractionPipeline.HasViableInteraction<NamedInteraction>(source, new List<IInteractionTarget>(), interactionEvent, IntentType.Help));
            Assert.IsFalse(InteractionPipeline.HasViableInteraction<NamedInteraction>(source, null, interactionEvent, IntentType.Help));
        }

        [Test]
        public void TryResolve_ReturnsFalseWhenIdentifierNotFound()
        {
            List<InteractionEntry> entries = new()
            {
                CreateEntry("Pickup", 10),
            };

            InteractionIdentifier missing = Ident("Drop", InteractionIdentifier.SyntheticTargetIndex);

            Assert.IsFalse(InteractionEntry.TryResolve(entries, missing, out _));
        }

        [Test]
        public void Discover_MergesTargetBoundAndSourceOnly()
        {
            SourceOnlyAwareSource source = new();
            OfferingTarget target = new(new NamedInteraction("Pickup", 10));
            List<IInteractionTarget> targets = new() { target };
            InteractionEvent interactionEvent = new(source, target, new Vector3(1f, 0f, 0f), Vector3.up);

            List<InteractionEntry> discovered = InteractionPipeline.Discover(source, targets, interactionEvent);

            Assert.AreEqual(2, discovered.Count);
            Assert.IsFalse(discovered[0].IsSourceOnly);
            Assert.AreEqual("Pickup", discovered[0].Interaction.Id.Name);
            Assert.IsTrue(discovered[1].IsSourceOnly);
            Assert.AreEqual("Drop", discovered[1].Interaction.Id.Name);
            Assert.AreEqual(InteractionIdentifier.SourceOnlyTargetIndex, discovered[1].Id.TargetComponentIndex);
            Assert.IsTrue(source.LastContext.HasPoint);
            Assert.AreEqual(new Vector3(1f, 0f, 0f), source.LastContext.Point);
        }

        [Test]
        public void Discover_PassesUnsetPointContextToSource()
        {
            SourceOnlyAwareSource source = new();
            OfferingTarget target = new(new NamedInteraction("Pickup", 10));
            List<IInteractionTarget> targets = new() { target };
            InteractionEvent interactionEvent = new(source, target);

            InteractionPipeline.Discover(source, targets, interactionEvent);

            Assert.IsNotNull(source.LastContext);
            Assert.IsFalse(source.LastContext.HasPoint);
        }

        [Test]
        public void InteractionEvent_WithTarget_PreservesHasPoint()
        {
            StubInteractionSource source = new();
            StubInteractionTarget first = new();
            StubInteractionTarget second = new();

            InteractionEvent withPoint = new(source, first, Vector3.zero, Vector3.up);
            InteractionEvent copied = withPoint.WithTarget(second);

            Assert.IsTrue(copied.HasPoint);
            Assert.AreEqual(Vector3.zero, copied.Point);
            Assert.AreSame(second, copied.Target);

            InteractionEvent withoutPoint = new(source, first);
            InteractionEvent copiedUnset = withoutPoint.WithTarget(second);

            Assert.IsFalse(copiedUnset.HasPoint);
            Assert.AreSame(second, copiedUnset.Target);
        }

        [Test]
        public void DefaultIndex_SkipsMenuOnlyInteractions()
        {
            StubInteractionSource source = new();
            List<InteractionEntry> entries = new()
            {
                CreateEntry(new MenuOnlyInteraction("Crumple", 50), "Crumple"),
                CreateEntry("Read", 5),
            };

            List<InteractionEntry> viable = InteractionPipeline.FilterAndSort(source, entries, Vector3.zero, Vector3.up, IntentType.Help);

            Assert.AreEqual("Crumple", viable[0].Interaction.Id.Name, "still first in the radial menu");
            Assert.AreEqual("Read", viable[InteractionPipeline.DefaultIndex(viable)].Interaction.Id.Name, "but a click reads");
            Assert.AreEqual(-1, InteractionPipeline.DefaultIndex(new List<InteractionEntry> { entries[0] }), "a click does nothing when only menu-only ones are left");
        }

        [Test]
        public void AnyIntentInteractions_PassUnderEveryIntent_OthersKeepTheirRules()
        {
            StubInteractionSource source = new();
            List<InteractionEntry> entries = new()
            {
                CreateEntry(new AnyIntentInteraction("Grip", 10), "Grip"),
                CreateEntry("Drop", 5),
                CreateEntry(new HarmOnlyInteraction(), "Hit"),
            };

            foreach (IntentType intent in new[] { IntentType.Help, IntentType.Harm })
            {
                List<InteractionEntry> viable = InteractionPipeline.FilterAndSort(source, entries, Vector3.zero, Vector3.up, intent);

                Assert.IsTrue(viable.Exists(e => e.Interaction.Id.Name == "Grip"), "offered under " + intent);
                Assert.AreEqual(intent == IntentType.Help, viable.Exists(e => e.Interaction.Id.Name == "Drop"), "an unmarked verb is still Help-only");
                Assert.AreEqual(intent == IntentType.Harm, viable.Exists(e => e.Interaction.Id.Name == "Hit"), "a restricted verb keeps its own intent");
            }

            Assert.IsTrue(InteractionPipeline.MatchesIntent(new AnyIntentInteraction("Grip", 10), IntentType.Harm));
        }

        private static InteractionEntry CreateEntry(string genericName, int priority)
        {
            return CreateEntry(new NamedInteraction(genericName, priority), genericName);
        }

        private static InteractionEntry CreateEntry(IInteraction interaction, string genericName)
        {
            StubInteractionTarget target = new();
            return new InteractionEntry(target, interaction, InteractionIdentifier.SyntheticTargetIndex);
        }

        private static InteractionIdentifier Ident(string name, int targetComponentIndex) =>
            new(InteractionId.Of(typeof(NamedInteraction), name), targetComponentIndex);

        private class NamedInteraction : IInteraction
        {
            public NamedInteraction(string genericName, int priority)
            {
                GenericName = genericName;
                Priority = priority;
            }

            public string DisplayName { get; set; }

            public int Priority { get; }

            private string GenericName { get; }

            /// <summary>One id per name, whatever the fake's type, so a test can name it (<see cref="Ident"/>).</summary>
            public InteractionId Id => InteractionId.Of(typeof(NamedInteraction), GenericName);

            public string GetName(InteractionEvent interactionEvent) => DisplayName ?? GenericName;

            public Sprite GetIcon(InteractionEvent interactionEvent) => null;

            public bool CanInteract(InteractionEvent interactionEvent) => true;

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference) => false;
        }

        private sealed class MenuOnlyInteraction : NamedInteraction, IMenuOnlyInteraction
        {
            public MenuOnlyInteraction(string genericName, int priority) : base(genericName, priority)
            {
            }
        }

        private sealed class AnyIntentInteraction : NamedInteraction, IAnyIntentInteraction
        {
            public AnyIntentInteraction(string genericName, int priority) : base(genericName, priority)
            {
            }
        }

        private sealed class RefusingInteraction : NamedInteraction, IInteraction
        {
            public RefusingInteraction() : base("Drop", 5)
            {
            }

            bool IInteraction.CanInteract(InteractionEvent interactionEvent) => false;
        }

        private sealed class HarmOnlyInteraction : NamedInteraction, IIntentRestrictedInteraction
        {
            public HarmOnlyInteraction() : base("Hit", 100)
            {
            }

            public IntentType AllowedIntent => IntentType.Harm;
        }

        private sealed class StubInteractionTarget : IInteractionTarget
        {
            public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => System.Array.Empty<IInteraction>();
        }

        private sealed class OfferingTarget : IInteractionTarget
        {
            private readonly IInteraction[] _interactions;

            public OfferingTarget(params IInteraction[] interactions)
            {
                _interactions = interactions;
            }

            public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => _interactions;
        }

        private sealed class TargetComponent : MonoBehaviour, IInteractionTarget
        {
            public string GenericName = "First";

            public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
            {
                return new IInteraction[] { new NamedInteraction(GenericName, 0) };
            }
        }

        private class StubInteractionSource : IInteractionSource
        {
            public GameObject GameObject { get; } = new("StubSource");

            public FishNet.Object.NetworkObject NetworkObject => null;

            public IInteractionSource Source { get; set; }

            public bool CanExecuteInteraction(IInteraction interaction) => true;

            public bool CanContinueInteraction() => true;

            public bool CanInteractWithTarget(IInteractionTarget target) => true;

            public void CancelInteraction(InteractionReference reference)
            {
            }


            public void CancelInteraction(InteractionReference reference, DelayedCancelReason reason)

            {

            }

            public void ClientInteract(InteractionEvent interactionEvent, IInteraction interaction, InteractionReference reference)
            {
            }

            public virtual void CreateSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> entries, InteractionEvent context)
            {
            }

            public InteractionInstance GetInstanceFromReference(InteractionReference reference) => null;

            public bool HasInteraction(InteractionReference reference) => false;

            public InteractionReference Interact(InteractionEvent interactionEvent, IInteraction interaction) => new(1);
        }

        private sealed class SourceOnlyAwareSource : StubInteractionSource
        {
            public InteractionEvent LastContext { get; private set; }

            public override void CreateSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> entries, InteractionEvent context)
            {
                LastContext = context;
                entries.Add(InteractionEntry.SourceOnly(new NamedInteraction("Drop", 5)));
            }
        }
    }
}
