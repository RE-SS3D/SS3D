using System.Collections.Generic;
using SS3D.Interactions.Interfaces;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Interactions
{
    /// <summary>
    /// Shared discovery and filtering for client interaction menus and server RPC re-validation.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Discover</b> produces candidates: target-bound entries (<c>Target != null</c>) and optional
    /// source-only entries (<c>Target == null</c>, e.g. Drop). Discover may pre-filter; it does not
    /// mean “already viable for the menu.”
    /// </para>
    /// <para>
    /// <b>FilterAndSort</b> is the sole full viability gate for menus/RPC
    /// (<see cref="IInteraction.CanInteract"/>, intent, <see cref="IInteractionSource.CanExecuteInteraction"/>).
    /// </para>
    /// <para>
    /// Hover outlines use <see cref="TryEvaluateOutlineInteractability"/> (target-bound only).
    /// </para>
    /// </remarks>
    public static class InteractionPipeline
    {
        private static readonly ProfilerMarker DiscoverPerformanceMarker = new("SS3D.Interactions.Discover");

        public static List<InteractionEntry> GetViableInteractions(
            IInteractionSource source,
            List<IInteractionTarget> targets,
            InteractionEvent interactionEvent,
            IntentType intent = IntentType.Help)
        {
            List<InteractionEntry> discovered = Discover(source, targets, interactionEvent);

            return FilterAndSort(source, discovered, interactionEvent, intent);
        }

        public static List<InteractionEntry> Discover(
            IInteractionSource source,
            List<IInteractionTarget> targets,
            InteractionEvent interactionEvent)
        {
            using (DiscoverPerformanceMarker.Auto())
            {
                List<InteractionEntry> interactions = new();
                GameObject targetGameObject = ResolveTargetGameObject(targets);

                foreach (IInteractionTarget target in targets)
                {
                    InteractionEvent e = interactionEvent.WithTarget(target);
                    IInteraction[] targetInteractions = target.CreateTargetInteractions(e);

                    foreach (IInteraction interaction in targetInteractions)
                    {
                        interactions.Add(InteractionEntry.Create(target, interaction, targetGameObject));
                    }
                }

                source.CreateSourceInteractions(targets.ToArray(), interactions, interactionEvent);
                RebuildEntryIndices(interactions, targetGameObject);

                return interactions;
            }
        }

        /// <summary>
        /// Hover-outline probe: target-bound interactions only (no source-only Drop/etc.), no sort,
        /// no wire-index rebuild. For LateUpdate feedback — not RPC dispatch.
        /// </summary>
        /// <returns>
        /// False when nothing target-bound was discovered (caller should hide outline).
        /// True when at least one target-bound interaction exists; <paramref name="hasViableInteractions"/>
        /// distinguishes green vs yellow outline.
        /// </returns>
        public static bool TryEvaluateOutlineInteractability(
            IInteractionSource source,
            List<IInteractionTarget> targets,
            InteractionEvent interactionEvent,
            IntentType intent,
            out bool hasViableInteractions)
        {
            hasViableInteractions = false;
            bool hasTargetBound = false;

            if (source == null || targets == null || targets.Count == 0 || interactionEvent == null)
            {
                return false;
            }

            IInteractionTarget previousTarget = interactionEvent.Target;

            // A held tool or stack (welder, sheets) lights green only what it can act on; a door that opens
            // whatever is held stays yellow, interactable but not with this.
            bool toolOnly = HasOutlineExtensions(source);

            foreach (IInteractionTarget target in targets)
            {
                if (target == null)
                {
                    continue;
                }

                // Mutate Target in place — WithTarget allocates a new InteractionEvent every call.
                interactionEvent.Target = target;
                IInteraction[] targetInteractions = target.CreateTargetInteractions(interactionEvent);

                foreach (IInteraction interaction in targetInteractions)
                {
                    hasTargetBound = true;

                    if (hasViableInteractions || (toolOnly && interaction is not IHeldItemInteraction))
                    {
                        continue;
                    }

                    if (!interaction.CanInteract(interactionEvent))
                    {
                        continue;
                    }

                    if (!MatchesIntent(interaction, intent))
                    {
                        continue;
                    }

                    if (!source.CanExecuteInteraction(interaction))
                    {
                        continue;
                    }

                    hasViableInteractions = true;
                }

                if (!hasViableInteractions)
                {
                    EvaluateSourceOutlineExtensions(source, interactionEvent, intent, ref hasTargetBound, ref hasViableInteractions);
                }

                if (hasTargetBound && hasViableInteractions)
                {
                    interactionEvent.Target = previousTarget;
                    return true;
                }
            }

            interactionEvent.Target = previousTarget;
            return hasTargetBound;
        }

        /// <summary>
        /// Whether one of the <paramref name="targets"/> offers a target-bound interaction of type
        /// <typeparamref name="T"/> that is viable right now: the checks a click makes (<see cref="IInteraction.CanInteract"/>,
        /// intent, <see cref="IInteractionSource.CanExecuteInteraction"/>), without Discover's lists or sort. For hover
        /// feedback that depends on what a click would do (the grab and drag hand cursors), at the outline's rate.
        /// <paramref name="interactionEvent"/> is aimed at each target in turn and put back afterwards.
        /// </summary>
        public static bool HasViableInteraction<T>(
            IInteractionSource source,
            List<IInteractionTarget> targets,
            InteractionEvent interactionEvent,
            IntentType intent)
            where T : class, IInteraction
        {
            if (source == null || targets == null || interactionEvent == null)
            {
                return false;
            }

            IInteractionTarget previousTarget = interactionEvent.Target;
            bool found = false;
            for (int t = 0; t < targets.Count && !found; t++)
            {
                IInteractionTarget target = targets[t];
                if (target == null)
                {
                    continue;
                }

                interactionEvent.Target = target;
                IInteraction[] targetInteractions = target.CreateTargetInteractions(interactionEvent);
                for (int i = 0; i < targetInteractions.Length && !found; i++)
                {
                    IInteraction interaction = targetInteractions[i];
                    found = interaction is T
                        && interaction.CanInteract(interactionEvent)
                        && MatchesIntent(interaction, intent)
                        && source.CanExecuteInteraction(interaction);
                }
            }

            interactionEvent.Target = previousTarget;
            return found;
        }

        private static readonly List<IOutlineSourceExtension> OutlineExtensionsScratch = new(4);

        private static bool HasOutlineExtensions(IInteractionSource source)
        {
            if (source is not IGameObjectProvider provider || provider.GameObject == null)
            {
                return false;
            }

            provider.GameObject.GetComponents(OutlineExtensionsScratch);
            bool any = OutlineExtensionsScratch.Count > 0;
            OutlineExtensionsScratch.Clear();
            return any;
        }
        private static readonly List<IInteraction> OutlineInteractionsScratch = new(8);

        /// <summary>Reused by <see cref="PlainClickIndex"/>: main-thread only, not re-entrant.</summary>
        private static readonly List<IInteractionTarget> ObjectTargetsScratch = new(4);

        /// <summary>
        /// Tool-side interactions for the current target (a welder on a cracked wall), asked of the held
        /// item's <see cref="IOutlineSourceExtension"/>s. Only the hovered target is asked: no candidate scan.
        /// </summary>
        private static void EvaluateSourceOutlineExtensions(IInteractionSource source, InteractionEvent interactionEvent,
            IntentType intent, ref bool hasTargetBound, ref bool hasViableInteractions)
        {
            if (source is not IGameObjectProvider provider || provider.GameObject == null)
            {
                return;
            }

            provider.GameObject.GetComponents(OutlineExtensionsScratch);
            for (int e = 0; e < OutlineExtensionsScratch.Count && !hasViableInteractions; e++)
            {
                OutlineInteractionsScratch.Clear();
                OutlineExtensionsScratch[e].CollectOutlineInteractions(interactionEvent, OutlineInteractionsScratch);

                for (int i = 0; i < OutlineInteractionsScratch.Count; i++)
                {
                    IInteraction interaction = OutlineInteractionsScratch[i];
                    hasTargetBound = true;

                    if (interaction.CanInteract(interactionEvent)
                        && MatchesIntent(interaction, intent)
                        && source.CanExecuteInteraction(interaction))
                    {
                        hasViableInteractions = true;
                        break;
                    }
                }
            }

            OutlineExtensionsScratch.Clear();
            OutlineInteractionsScratch.Clear();
        }

        /// <summary>
        /// Legacy overload for callers that only have a point/normal. Prefer the
        /// <see cref="InteractionEvent"/> overload so unresolved hits keep <see cref="InteractionEvent.HasPoint"/> false.
        /// </summary>
        public static bool TryEvaluateOutlineInteractability(
            IInteractionSource source,
            List<IInteractionTarget> targets,
            Vector3 point,
            Vector3 normal,
            IntentType intent,
            out bool hasViableInteractions)
        {
            if (source == null)
            {
                hasViableInteractions = false;
                return false;
            }

            InteractionEvent interactionEvent = new(source, null, point, normal);
            return TryEvaluateOutlineInteractability(source, targets, interactionEvent, intent, out hasViableInteractions);
        }

        /// <summary>Why <see cref="ExplainNotViable"/> found a requested interaction not viable.</summary>
        public enum ViabilityFailure
        {
            None,
            NoSuchInteraction,
            CannotInteract,
            WrongIntent,
            SourceRefused,
        }

        /// <summary>
        /// Diagnostics (tech-debt P1.9, #192): which <see cref="FilterAndSort"/> check refuses the entry with
        /// <paramref name="id"/> among the <paramref name="discovered"/> (unfiltered) entries. <see cref="ViabilityFailure.None"/>
        /// when it would pass. Not for gameplay decisions.
        /// </summary>
        public static ViabilityFailure ExplainNotViable(
            IInteractionSource source,
            List<InteractionEntry> discovered,
            InteractionEvent interactionEvent,
            IntentType intent,
            InteractionIdentifier id)
        {
            foreach (InteractionEntry entry in discovered)
            {
                if (entry.Id != id)
                {
                    continue;
                }

                if (!entry.Interaction.CanInteract(interactionEvent.WithTarget(entry.Target)))
                {
                    return ViabilityFailure.CannotInteract;
                }

                if (!MatchesIntent(entry.Interaction, intent))
                {
                    return ViabilityFailure.WrongIntent;
                }

                return source.CanExecuteInteraction(entry.Interaction) ? ViabilityFailure.None : ViabilityFailure.SourceRefused;
            }

            return ViabilityFailure.NoSuchInteraction;
        }

        public static List<InteractionEntry> FilterAndSort(
            IInteractionSource source,
            List<InteractionEntry> entries,
            InteractionEvent interactionEvent,
            IntentType intent = IntentType.Help)
        {
            List<InteractionEntry> viable = new();

            foreach (InteractionEntry entry in entries)
            {
                InteractionEvent e = interactionEvent.WithTarget(entry.Target);

                if (!entry.Interaction.CanInteract(e))
                {
                    continue;
                }

                if (!MatchesIntent(entry.Interaction, intent))
                {
                    continue;
                }

                if (!source.CanExecuteInteraction(entry.Interaction))
                {
                    continue;
                }

                viable.Add(entry);
            }

            viable.Sort((a, b) => b.Interaction.Priority.CompareTo(a.Interaction.Priority));

            return viable;
        }

        /// <summary>
        /// The entry a plain click runs: the first (highest-priority) one that isn't
        /// <see cref="IMenuOnlyInteraction"/>, or -1 when every one is menu-only.
        /// </summary>
        public static int DefaultIndex(List<InteractionEntry> sorted)
        {
            for (int i = 0; i < sorted.Count; i++)
            {
                if (sorted[i].Interaction is not IMenuOnlyInteraction)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// The entry a plain click runs (<see cref="DefaultIndex"/>), or -1 when the click does nothing. It also does
        /// nothing when the object under it has an <see cref="IScaledReachInteraction"/> ranked above that entry and just
        /// out of its reach: that click ran the higher verb before its reach was cut, and must not fall through to a lower
        /// one (a C4's Arm, a flashlight's switch). The radial menu still offers those.
        /// </summary>
        /// <param name="sorted">The viable entries, highest priority first.</param>
        /// <param name="interactionEvent">The click's event; its source is the active hand or what it holds.</param>
        /// <remarks>
        /// It asks every interaction target on the entry target's object, not the entry's own target alone: a
        /// flashlight's switch comes from its light and picking it up from its item. Each target creates its
        /// interactions again for this, so it runs per click or at the hover probes' rate, never per frame.
        /// </remarks>
        public static int PlainClickIndex(List<InteractionEntry> sorted, InteractionEvent interactionEvent)
        {
            int index = DefaultIndex(sorted);
            if (index < 0 || sorted[index].Target is not Component entryTarget || entryTarget == null)
            {
                return index;
            }

            int priority = sorted[index].Interaction.Priority;
            ObjectTargetsScratch.Clear();
            entryTarget.GetComponents(ObjectTargetsScratch);
            bool justOutOfReach = false;
            for (int i = 0; i < ObjectTargetsScratch.Count && !justOutOfReach; i++)
            {
                InteractionEvent onTarget = interactionEvent.WithTarget(ObjectTargetsScratch[i]);
                foreach (IInteraction interaction in ObjectTargetsScratch[i].CreateTargetInteractions(onTarget))
                {
                    if (interaction is IScaledReachInteraction scaled && scaled.Priority > priority && scaled.IsJustOutOfReach(onTarget))
                    {
                        justOutOfReach = true;
                        break;
                    }
                }
            }

            ObjectTargetsScratch.Clear();
            return justOutOfReach ? -1 : index;
        }

        /// <summary>
        /// Legacy overload. Point/normal always set <see cref="InteractionEvent.HasPoint"/> true.
        /// Prefer the <see cref="InteractionEvent"/> overload.
        /// </summary>
        public static List<InteractionEntry> FilterAndSort(
            IInteractionSource source,
            List<InteractionEntry> entries,
            Vector3 point,
            Vector3 normal = default,
            IntentType intent = IntentType.Help)
        {
            InteractionEvent interactionEvent = new(source, null, point, normal);
            return FilterAndSort(source, entries, interactionEvent, intent);
        }

        /// <summary>
        /// Hover outlines only reflect interactions that target the hovered object.
        /// Source-only entries (e.g. Drop) must not light up every Selectable under the cursor.
        /// </summary>
        public static List<InteractionEntry> FilterForOutline(List<InteractionEntry> entries)
        {
            List<InteractionEntry> targeted = new();

            foreach (InteractionEntry entry in entries)
            {
                if (entry.IsSourceOnly)
                {
                    continue;
                }

                targeted.Add(entry);
            }

            return targeted;
        }

        public static bool MatchesIntent(IInteraction interaction, IntentType intent)
        {
            if (interaction is IAnyIntentInteraction)
            {
                return true;
            }

            if (interaction is IIntentRestrictedInteraction restricted)
            {
                return restricted.AllowedIntent == intent;
            }

            // Unrestricted world verbs (Drop, Open, MI, …) are Help-default.
            // Harm (and other exclusive modes) must opt in via IIntentRestrictedInteraction.
            return intent == IntentType.Help;
        }

        private static GameObject ResolveTargetGameObject(List<IInteractionTarget> targets)
        {
            foreach (IInteractionTarget target in targets)
            {
                if (target is IGameObjectProvider provider)
                {
                    return provider.GameObject;
                }

                if (target is Component component)
                {
                    return component.gameObject;
                }
            }

            return null;
        }

        private static void RebuildEntryIndices(List<InteractionEntry> interactions, GameObject targetGameObject)
        {
            for (int i = 0; i < interactions.Count; i++)
            {
                InteractionEntry entry = interactions[i];
                interactions[i] = InteractionEntry.Create(entry.Target, entry.Interaction, targetGameObject);
            }
        }
    }
}
