using System;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inputs;
using SS3D.Systems.Selection;
using UnityEngine;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// The owner's Ctrl+click (<see cref="DragRules.ClassifyClick"/>), asked by <see cref="InteractionController"/> before a
    /// primary click's interaction: it drags what is under the cursor through the same Discover/RPC path as the radial
    /// petal, tightens the grip on the person the body already drags, or lets go of what it drags anywhere else. With nothing draggable under it the click
    /// does nothing, rather than falling through to a pickup or an attack.
    /// </summary>
    public static class DragClickInput
    {
        /// <summary>Finds the viable interaction named <paramref name="genericName"/> on the selection under the cursor.</summary>
        public delegate bool EntryFinder(Type interactionType, out InteractionEntry entry, out InteractionEvent interactionEvent);

        /// <summary>
        /// The drag key (<see cref="InputSubSystem.DragModifier"/>, Ctrl by default) is down. False while an admin holds the
        /// inspector's Ctrl+Shift (<see cref="InspectClickInput"/>).
        /// </summary>
        /// <param name="inputSystem">The input subsystem, or null before the controller has it.</param>
        public static bool IsModifierHeld(InputSubSystem inputSystem)
        {
            return inputSystem != null && inputSystem.DragModifier.enabled && HeldKey.IsDown(inputSystem.DragModifier) && !InspectClickInput.IsClaimed();
        }

        /// <summary>Handles a primary click if it is a drag click, and returns whether it was one.</summary>
        /// <param name="controller">The owner's interaction controller, under the body that drags.</param>
        /// <param name="inputSystem">Holds the drag key.</param>
        /// <param name="cursor">The game cursor, which confirms a let-go.</param>
        /// <param name="findEntry">Finds the Drag entry under the cursor.</param>
        /// <param name="runEntry">Sends an entry to the server the way a click does.</param>
        public static bool TryHandle(
            Component controller,
            InputSubSystem inputSystem,
            HoverCursorTracker cursor,
            EntryFinder findEntry,
            Func<InteractionEntry, InteractionEvent, bool> runEntry)
        {
            bool modifierHeld = IsModifierHeld(inputSystem);
            HumanoidLivingController body = controller.GetComponentInParent<HumanoidLivingController>();
            bool dragging = body != null && body.IsDragging;
            BodyDraggable person = modifierHeld && dragging ? body.DragTarget as BodyDraggable : null;
            InteractionEntry entry = default;
            InteractionEvent interactionEvent = null;
            bool offered = modifierHeld && !dragging
                && findEntry(typeof(DragInteraction), out entry, out interactionEvent);

            switch (DragRules.ClassifyClick(modifierHeld, dragging, offered, person != null && IsUnderCursor(person)))
            {
                case DragClick.NotADragClick:
                    return !modifierHeld && dragging && TrySlam(body, cursor, findEntry, runEntry);
                case DragClick.Release:
                    body.CmdReleaseDrag();
                    cursor.Confirm(CursorConfirm.Release);
                    return true;
                case DragClick.Tighten:
                    // Nothing tighter to offer, or it is tightening already: the click does nothing, so a hasty one never lets go of them.
                    if (findEntry(typeof(TightenGrabInteraction), out entry, out interactionEvent)
                        && person.Grab.TakeAsk(controller is InteractionController { HasActiveDelayedInteraction: true }))
                    {
                        runEntry(entry, interactionEvent);
                    }

                    return true;
                case DragClick.Start:
                    runEntry(entry, interactionEvent);
                    return true;
                default:
                    return true;
            }
        }

        /// <summary>A plain click on a table by someone who holds a person, in harm: it slams them on it instead of swinging.</summary>
        private static bool TrySlam(HumanoidLivingController body, HoverCursorTracker cursor, EntryFinder findEntry, Func<InteractionEntry, InteractionEvent, bool> runEntry)
        {
            if (!BodyGrab.MeansHarm(body) || BodyGrab.StageHeldBy(body.NetworkObject) == GrabStage.Drag
                || !findEntry(typeof(SlamOnTableInteraction), out InteractionEntry entry, out InteractionEvent interactionEvent))
            {
                return false;
            }

            cursor.Confirm(CursorConfirm.Place);
            return runEntry(entry, interactionEvent);
        }

        private static bool IsUnderCursor(BodyDraggable person)
        {
            Selectable hovered = SubSystems.TryGet(out SelectionSubSystem selection) ? selection.GetCurrentSelectable() : null;
            return hovered != null && hovered.GetComponentInParent<BodyDraggable>() == person;
        }
    }
}
