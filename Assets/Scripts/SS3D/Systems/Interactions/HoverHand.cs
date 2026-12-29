namespace SS3D.Systems.Interactions
{
    /// <summary>Which hand (or the wrench, for tool work) the game cursor shows over the hovered world object.</summary>
    public enum HoverHand
    {
        /// <summary>Neither: the plain dot.</summary>
        None = 0,

        /// <summary>A click would pick the hovered item up (in range, free hand, Help).</summary>
        Open = 1,

        /// <summary>Ctrl is held and a click would start dragging the hovered object.</summary>
        Closed = 2,

        /// <summary>
        /// A click would operate the hovered object: open its panel, its door or lid, lock it, flip its switch (the
        /// pressing finger).
        /// </summary>
        Use = 3,

        /// <summary>A click would work on the hovered object with the held tool or material: pry, weld, screw, cut, build (the wrench).</summary>
        Tool = 4,
    }

    /// <summary>
    /// The pure half of <see cref="HoverHandProbe"/>. The hand always says what the next click does, so it follows
    /// the same split as <c>InteractionController.HandleRunPrimary</c>: with Ctrl held the click is a drag click
    /// (it starts a drag, tightens or lets go of the one you hold, or does nothing), without it the click is a plain interaction.
    /// </summary>
    public static class HoverHandRules
    {
        /// <param name="dragModifierHeld">Ctrl is down.</param>
        /// <param name="dragging">The body already drags something: a Ctrl click lets go instead of starting one.</param>
        /// <param name="canGrab">A pick-up is viable on the hovered object.</param>
        /// <param name="canDrag">Starting a drag is viable on the hovered object.</param>
        /// <param name="canUse">A plain click would open a panel on the hovered object (it is the click's default entry).</param>
        /// <param name="canTighten">A tighter grip is viable on the hovered person, whom the body drags.</param>
        public static HoverHand Resolve(bool dragModifierHeld, bool dragging, bool canGrab, bool canDrag, bool canUse = false,
            bool canTighten = false)
        {
            if (dragModifierHeld)
            {
                return (dragging ? canTighten : canDrag) ? HoverHand.Closed : HoverHand.None;
            }

            if (canGrab)
            {
                return HoverHand.Open;
            }

            return canUse ? HoverHand.Use : HoverHand.None;
        }

        /// <summary>
        /// The hand with the held item's click (<see cref="HoverClickProbe"/>) folded in: whatever <paramref name="hand"/>
        /// already shows stays, and otherwise a click that would work on the hovered object shows the wrench, one that
        /// would operate it the finger. A placing is the cross's business (<see cref="PlaceCursorRules"/>), not a hand's.
        /// </summary>
        public static HoverHand WithHeldClick(HoverHand hand, HeldClick click)
        {
            if (hand != HoverHand.None)
            {
                return hand;
            }

            return click switch
            {
                HeldClick.Tool => HoverHand.Tool,
                HeldClick.Use => HoverHand.Use,
                _ => HoverHand.None,
            };
        }
    }
}
