namespace SS3D.Systems.Cargo
{
    /// <summary>What CentCom pays or fines Cargo for besides its orders and exports (cargo.md §6b).</summary>
    public sealed partial class CargoLedger
    {
        /// <summary>
        /// Puts <paramref name="delta"/> in the budget, or takes it. As in /tg/, a fine the budget can't pay in full takes nothing.
        /// Returns what moved.
        /// </summary>
        public int PostCentCom(int roundSeconds, string text, int delta)
        {
            int moved = delta + Balance < 0 && delta < 0 ? 0 : delta;
            Post(roundSeconds, CargoLedgerKind.CentCom, text, moved);
            return moved;
        }
    }
}
