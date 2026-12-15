namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// A source extension on a hand whose interactions need the body, not a free hand: they are offered while the hand holds
    /// something too, through the held item (<see cref="InteractionSource.CreateSourceInteractions"/>).
    /// </summary>
    public interface IBodySourceExtension : IInteractionSourceExtension
    {
    }
}
