using SS3D.Attributes;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// One reservoir that keeps its own stock (a canister, a gas tank), as <see cref="MatterHolderReservoirs"/> gives it to the
    /// ledger: the per-site half of <see cref="IMatterReservoirs"/>, in moles of a registry index and joules. Only the ledger
    /// calls these.
    /// </summary>
    public interface IMatterHolder
    {
        /// <summary>The slot <see cref="MatterHolderReservoirs"/> gave it, or -1.</summary>
        int LedgerSlot { get; set; }

        float Available(ushort reagent);

        bool Accepts(ushort reagent);

        /// <summary>Removes <paramref name="moles"/> (at most <see cref="Available"/>) and returns the joules they carried.</summary>
        [SingleWriter("SS3D.Systems.Substances.MatterLedger", "SS3D.Systems.Substances.MatterHolderReservoirs")]
        float Take(ushort reagent, float moles);

        [SingleWriter("SS3D.Systems.Substances.MatterLedger", "SS3D.Systems.Substances.MatterHolderReservoirs")]
        void Put(ushort reagent, float moles, float joules);

        float HeatOf(ushort reagent, float moles, float kelvin);

        bool TryGetHeat(out float kelvin, out float capacity);

        [SingleWriter("SS3D.Systems.Substances.MatterLedger", "SS3D.Systems.Substances.MatterHolderReservoirs")]
        void AddHeat(float joules);
    }
}
