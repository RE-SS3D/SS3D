using SS3D.Attributes;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// One kind of reservoir as the ledger sees it (2026-12_matter-model.md, Decision 63): each kind implements this once, over
    /// every site of its kind, by index, in its own unit inside. Matter crosses as moles of a reagent index and the joules they
    /// carry; temperature is heat over heat capacity. The ledger is the only caller that changes anything through it.
    /// </summary>
    public interface IMatterReservoirs
    {
        /// <summary>Moles of <paramref name="reagent"/> the site holds now: the most a transfer can take.</summary>
        float Available(int site, ushort reagent);

        /// <summary>Whether the site can take <paramref name="reagent"/> now (a gas cell takes only gases; a missing site nothing).</summary>
        bool Accepts(int site, ushort reagent);

        /// <summary>Removes <paramref name="moles"/> (at most <see cref="Available"/>) and returns the joules they carried.</summary>
        [SingleWriter("SS3D.Systems.Substances.MatterLedger", "SS3D.Systems.Substances.MatterHolderReservoirs")]
        float Take(int site, ushort reagent, float moles);

        /// <summary>Adds <paramref name="moles"/> carrying <paramref name="joules"/>; the site's temperature follows.</summary>
        [SingleWriter("SS3D.Systems.Substances.MatterLedger", "SS3D.Systems.Substances.MatterHolderReservoirs")]
        void Put(int site, ushort reagent, float moles, float joules);

        /// <summary>The joules <paramref name="moles"/> of <paramref name="reagent"/> hold here at <paramref name="kelvin"/>, in the site's phase.</summary>
        float HeatOf(int site, ushort reagent, float moles, float kelvin);

        /// <summary>The site's temperature and heat capacity in J/K; false where it holds nothing that takes heat.</summary>
        bool TryGetHeat(int site, out float kelvin, out float capacity);

        /// <summary>Moles of <paramref name="reagent"/> over every site of the kind, for <see cref="MatterAudit"/>'s census.</summary>
        double Total(ushort reagent);

        /// <summary>Adds <paramref name="joules"/> of heat (negative takes it out).</summary>
        [SingleWriter("SS3D.Systems.Substances.MatterLedger", "SS3D.Systems.Substances.MatterHolderReservoirs")]
        void AddHeat(int site, float joules);
    }
}
