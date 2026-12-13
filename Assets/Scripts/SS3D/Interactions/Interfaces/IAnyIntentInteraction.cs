namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// An interaction offered and run under every intent. Without this or <see cref="IIntentRestrictedInteraction"/> an
    /// interaction is Help-only (<see cref="InteractionPipeline.MatchesIntent"/>); this is for what has nothing to do with
    /// harming or helping, and must work while aiming, such as changing how a gun is held.
    /// </summary>
    public interface IAnyIntentInteraction
    {
    }
}
