namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// A held item's verb that steps an amount it keeps (a vessel's pour amount) up (1) or down (-1): what the "Pour amount up"
    /// and "Pour amount down" keys run on the active hand's item. Never listed in a menu, which lists the amounts themselves;
    /// one that is also <see cref="IMenuOnlyInteraction"/> never runs on the use key either.
    /// </summary>
    public interface IAmountStepInteraction
    {
        /// <summary>1 up, -1 down; 0 for the use key's own step, which wraps.</summary>
        int Direction { get; }
    }
}
