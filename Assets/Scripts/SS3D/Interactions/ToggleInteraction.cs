using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using System;
using UnityEngine;

namespace SS3D.Interactions
{
    /// <summary>
    /// Utility class for toggle interactions
    /// </summary>
    public class ToggleInteraction : IUseInteraction, IClientInteractionSource, INarratedInteraction
    {
        public string Name;
        public Sprite Icon;
        /// <summary>
        /// The icon when state is true
        /// </summary>
        public Sprite IconOn;
        /// <summary>
        /// The icon when state is false
        /// </summary>
        public Sprite IconOff;

        /// <summary>
        /// The device this switches, when it's known up front. The interaction wheel names every petal against one
        /// target, which on an object with several interaction targets (a machine with a panel) may not be this
        /// toggle's, so without it the petal shows no "Turn on / Turn off".
        /// </summary>
        public IToggleable Device { get; set; }
        /// <summary>
        /// Checks if the interaction should be possible
        /// </summary>
        public Predicate<InteractionEvent> CanInteractCallback { get; set; } = _ => true;

        /// <summary>
        /// Switches the device knowing who did it, for one that may refuse and tell them why (the stun baton without a
        /// cell). Null calls the device's own <see cref="IToggleable.Toggle"/>.
        /// </summary>
        public Action<InteractionEvent> ToggleCallback { get; set; }

        /// <summary>
        /// The name for the interaction when state is true
        /// </summary>
        public string OnName { get; set; } = "Turn off";

        /// <summary>
        /// The name for the interaction when state is false
        /// </summary>
        public string OffName { get; set; } = "Turn on";

        /// <summary>
        /// Action line key narrated to onlookers after a toggle (action-messages.md §2), or null for none.
        /// </summary>
        public string NarrationKey { get; set; }

        /// <summary>
        /// If the interaction should be range limited
        /// </summary>
        public bool RangeCheck { get; set; } = true;

        public string GetName(InteractionEvent interactionEvent)
        {
            if (Toggled(interactionEvent) is { } toggle)
            {
                return toggle.GetState() ? OnName : OffName;
            }

            return null;
        }

        /// <summary>The body's gesture: none, unless the device sets one (a light switch).</summary>
        public InteractionClip Clip { get; set; } = InteractionClip.None;

        /// <summary>
        /// World device toggles (generators, switches) sit above inventory fallbacks but below machine UI panels.
        /// A toggle on a carried item lowers it so picking the item up wins.
        /// </summary>
        public int Priority { get; set; } = 40;

        public Sprite GetIcon(InteractionEvent interactionEvent)
        {
            Sprite stateIcon = null;
            if (Toggled(interactionEvent) is { } toggle)
            {
                stateIcon = toggle.GetState() ? IconOn : IconOff;
            }

            if (stateIcon)
            {
                return stateIcon;
            }

            return Icon ? Icon : InteractionIconLookup.Power;
        }

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (RangeCheck && !InteractionExtensions.RangeCheck(interactionEvent))
            {
                return false;
            }

            return CanInteractCallback.Invoke(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (ToggleCallback != null)
            {
                ToggleCallback(interactionEvent);
            }
            else if (Toggled(interactionEvent) is { } toggle1)
            {
                toggle1.Toggle();
            }
            else if (interactionEvent.Source is IToggleable toggle)
            {
                toggle.Toggle();
            }

            return false;
        }

        private IToggleable Toggled(InteractionEvent interactionEvent) => Device ?? interactionEvent.Target as IToggleable;

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = default;
            if (string.IsNullOrEmpty(NarrationKey))
            {
                return false;
            }

            narration = new InteractionNarration(NarrationKey, 0,
                InteractionNarration.ActorOf(interactionEvent), InteractionNarration.TargetOf(interactionEvent), null);
            return true;
        }
    }
}
