namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// A target that gets something ready while a player points at it, as a shut locker works out how its contents lie. Told
    /// on that player's own client only, about ten times a second (<c>InteractionOutlineDriver</c>), so
    /// <see cref="IInteractionTarget.CreateTargetInteractions"/>, which the server's click check asks too, starts no work.
    /// </summary>
    public interface IPointedAtTarget
    {
        /// <summary>The player points at this. The event holds what they would act with and the point under the cursor.</summary>
        void OnPointedAt(InteractionEvent interactionEvent);
    }
}
