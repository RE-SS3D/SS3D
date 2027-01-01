using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// The gates on every power cell action, as pure functions so they test without a running game. Each takes
    /// <c>actorCanAct</c>: the hand's own rule (<see cref="Hand.CanUse"/>: working arm, not knocked down or getting up) and
    /// the body's (<see cref="Hand.CanActNow"/>: not dead, stunned or staggered). A dead, downed or staggered actor can do none
    /// of these (electricity.md §4).
    /// </summary>
    public static class PowerCellRules
    {
        /// <summary>The actor can use their hands now.</summary>
        public static bool ActorCanAct(bool armsWork, bool knockedDown, bool gettingUp, bool bodyCanAct) =>
            Hand.CanUse(armsWork, knockedDown, gettingUp) && bodyCanAct;

        /// <summary>A crowbar pries a closed cover while the wire panel is shut; it needs no access (no lock, electricity.md §4).</summary>
        public static bool CanPryCover(bool coverOpen, bool wirePanelOpen, bool holdingCrowbar, bool actorCanAct) =>
            !coverOpen && !wirePanelOpen && holdingCrowbar && actorCanAct;

        /// <summary>An open cover shuts again, with a crowbar or an empty hand. A broken APC's cover is gone and stays off.</summary>
        public static bool CanCloseCover(bool coverOpen, bool broken, bool crowbarOrEmptyHand, bool actorCanAct) =>
            coverOpen && !broken && crowbarOrEmptyHand && actorCanAct;

        /// <summary>An empty hand takes the cell out of a reachable slot.</summary>
        public static bool CanTakeCell(bool slotReleasesCell, bool handEmpty, bool actorCanAct) =>
            slotReleasesCell && handEmpty && actorCanAct;

        /// <summary>A held power cell of a size the slot takes goes into a reachable, empty slot.</summary>
        public static bool CanInsertCell(bool slotAcceptsCell, bool cellFitsSlot, bool actorCanAct) =>
            slotAcceptsCell && cellFitsSlot && actorCanAct;

        /// <summary>
        /// A charger takes a cell into a free slot unless it is broken. Power is not a gate (unlike /tg/, which refuses a cell
        /// while the charger's power is off): the cell sits there and charges once the grid reaches it. Taking one out is never
        /// refused.
        /// </summary>
        public static bool ChargerAcceptsCell(bool slotFree, bool broken) => slotFree && !broken;
    }
}
