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

        /// <summary>A crowbar pries a closed cover; it needs no access (no lock, electricity.md §4).</summary>
        public static bool CanPryCover(bool coverOpen, bool holdingCrowbar, bool actorCanAct) =>
            !coverOpen && holdingCrowbar && actorCanAct;

        /// <summary>An open cover shuts again, with a crowbar or an empty hand. A broken APC's cover is gone and stays off.</summary>
        public static bool CanCloseCover(bool coverOpen, bool broken, bool crowbarOrEmptyHand, bool actorCanAct) =>
            coverOpen && !broken && crowbarOrEmptyHand && actorCanAct;

        /// <summary>An empty hand takes the cell out of a reachable slot.</summary>
        public static bool CanTakeCell(bool slotReleasesCell, bool handEmpty, bool actorCanAct) =>
            slotReleasesCell && handEmpty && actorCanAct;

        /// <summary>A held power cell goes into a reachable, empty slot.</summary>
        public static bool CanInsertCell(bool slotAcceptsCell, bool itemIsPowerCell, bool actorCanAct) =>
            slotAcceptsCell && itemIsPowerCell && actorCanAct;

        /// <summary>
        /// A charger takes a cell into a free slot while it works and is powered: /tg/ refuses a broken charger, a taken slot
        /// and a charger whose equipment power is off ("blinks red"). Taking a cell out is never refused.
        /// </summary>
        public static bool ChargerAcceptsCell(bool slotFree, bool broken, bool powered) =>
            slotFree && !broken && powered;
    }
}
