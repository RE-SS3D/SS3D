using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// The owning client's side of the radial menu, extracted from <see cref="InteractionController"/>: opens the wheel on a list
    /// of entries (a target in the world, or an inventory slot), routes the pick, and cancels or closes it. A targeted verb arms
    /// the cursor instead of running; the controller only says how a picked instant verb runs. One pending pick at a time.
    /// The wheel itself (staying up after a click, the angle that picks a verb, the hold that closes on release) is
    /// <see cref="RadialInteractionSubSystem"/>'s.
    /// </summary>
    public sealed class RadialMenuFlow
    {
        private readonly RadialInteractionSubSystem _view;
        private readonly ArmedInteractionSubSystem _armedSystem;
        private Action<IInteraction> _pendingSelection;

        public RadialMenuFlow(RadialInteractionSubSystem view, ArmedInteractionSubSystem armedSystem)
        {
            _view = view;
            _armedSystem = armedSystem;
        }

        /// <summary>There is a wheel to open (the radial subsystem is in the scene).</summary>
        public bool IsAvailable => _view != null;

        /// <summary>
        /// The right button was pressed: takes an open wheel down, as a second right click cancels what the first opened. The
        /// controller asks this first, before the over-the-interface check, since the open wheel covers the screen.
        /// </summary>
        public bool TryCancel() => _view != null && _view.TryCancel();

        /// <summary>
        /// Takes the wheel down now. It stays up until it is picked from or cancelled, and it is a full-screen overlay: one left
        /// open when the owner's body goes (a session ending) would sit over the main menu.
        /// </summary>
        public void Close()
        {
            if (_view != null)
            {
                _view.Close();
            }
        }

        /// <summary>
        /// Opens the wheel on <paramref name="entries"/>. A picked instant verb goes to <paramref name="run"/> with its entry and
        /// <paramref name="interactionEvent"/>; a targeted one arms the cursor. Does nothing with no entries. Given the active
        /// hand's well (<paramref name="heldWell"/>, panel space), the entries are its held item's own and open as the row over it.
        /// </summary>
        public void Open(List<InteractionEntry> entries, InteractionEvent interactionEvent, Action<InteractionEntry, InteractionEvent> run, Rect? heldWell = null)
        {
            List<IInteraction> interactions = entries.Select(entry => entry.Interaction).ToList();
            if (interactions.Count <= 0)
            {
                return;
            }

            void handleInteractionSelected(IInteraction interaction)
            {
                _view.OnInteractionSelected -= handleInteractionSelected;

                if (!TryRoute(interaction, interactionEvent))
                {
                    return;
                }

                InteractionEntry entry = entries.Find(e => e.Interaction == interaction);
                if (entry.Interaction == null)
                {
                    return;
                }

                run(entry, interactionEvent);
            }

            _view.SetInteractions(interactions, interactionEvent, Mouse.current.position.ReadValue());
            SubscribeSelection(handleInteractionSelected);
            _view.ShowInteractionsMenu(heldWell);
        }

        /// <summary>
        /// One pending selection at a time. A menu closed without a pick leaves its handler subscribed; drop it before the next
        /// menu so a later pick can't also run against the old menu's entries.
        /// </summary>
        private void SubscribeSelection(Action<IInteraction> handler)
        {
            if (_pendingSelection != null)
            {
                _view.OnInteractionSelected -= _pendingSelection;
            }

            _pendingSelection = handler;
            _view.OnInteractionSelected += handler;
        }

        /// <summary>True for an instant verb, which runs now; a targeted one arms the cursor and waits for its target.</summary>
        private bool TryRoute(IInteraction interaction, InteractionEvent interactionEvent)
        {
            string interactionName = interaction.GetName(interactionEvent);
            InteractionTier tier = interaction.GetInteractionTier(interactionEvent);

            if (tier == InteractionTier.Instant)
            {
                return true;
            }

            _armedSystem.Arm(interaction, interactionEvent, tier, interactionName);
            return false;
        }
    }
}
