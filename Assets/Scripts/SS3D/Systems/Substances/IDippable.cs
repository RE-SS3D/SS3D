using SS3D.Interactions.Interfaces;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// A held thing that is dipped in a vessel instead of poured (a cigarette). The clicked vessel offers its verb, so it works on
    /// one in the other hand's slot as on one standing about: a click on a slot acts from the hand, not from what it holds.
    /// </summary>
    public interface IDippable
    {
        /// <summary>The verb that dips this in <paramref name="vessel"/>; it says itself when it applies.</summary>
        IInteraction DipInto(SubstanceContainer vessel);
    }
}
