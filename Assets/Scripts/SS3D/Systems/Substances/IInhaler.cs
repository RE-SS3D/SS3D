namespace SS3D.Systems.Substances
{
    /// <summary>
    /// What smoke is drawn into (health's <c>BodyReagents</c>), as Substances sees it: a smoke reaches the blood through this, as
    /// a syringe does through <see cref="IInjectable"/> (chemistry.md §9).
    /// </summary>
    public interface IInhaler
    {
        /// <summary>
        /// Server: up to <paramref name="volumeMl"/> of what <paramref name="smoke"/> holds goes through the lungs into the blood, no
        /// more than it has room for, and the smoke wears them by <paramref name="lungWear"/> % of their function. Returns the mL
        /// that reached the blood.
        /// </summary>
        float ServerInhaleFrom(SubstanceContainer smoke, float volumeMl, float lungWear);
    }
}
