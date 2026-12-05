namespace SS3D.Systems.Interactions
{
    /// <summary>Which hand the game cursor shows over the hovered world object.</summary>
    public enum HoverHand
    {
        /// <summary>Neither: the plain dot.</summary>
        None = 0,

        /// <summary>A click would pick the hovered item up (in range, free hand, Help).</summary>
        Open = 1,

        /// <summary>Ctrl is held and a click would start dragging the hovered object.</summary>
        Closed = 2,
    }

    /// <summary>
    /// The pure half of <see cref="HoverHandProbe"/>. The hand always says what the next click does, so it follows
    /// the same split as <c>InteractionController.HandleRunPrimary</c>: with Ctrl held the click is a drag click
    /// (it starts a drag, lets go of the one you hold, or does nothing), without it the click is a plain interaction.
    /// </summary>
    public static class HoverHandRules
    {
        /// <param name="dragModifierHeld">Ctrl is down.</param>
        /// <param name="dragging">The body already drags something: a Ctrl click lets go instead of starting one.</param>
        /// <param name="canGrab">A pick-up is viable on the hovered object.</param>
        /// <param name="canDrag">Starting a drag is viable on the hovered object.</param>
        public static HoverHand Resolve(bool dragModifierHeld, bool dragging, bool canGrab, bool canDrag)
        {
            if (dragModifierHeld)
            {
                return !dragging && canDrag ? HoverHand.Closed : HoverHand.None;
            }

            return canGrab ? HoverHand.Open : HoverHand.None;
        }
    }
}
