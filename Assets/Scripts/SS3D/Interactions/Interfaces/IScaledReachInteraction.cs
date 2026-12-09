namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// A target interaction that reaches less far than the hand's other verbs, such as picking an item up (half as far).
    /// Just past its own reach, inside the hand's full reach, a plain click it would have won does nothing rather than
    /// run a lower verb on the same object, such as arming a C4 or switching a flashlight; the radial menu still offers
    /// those. See <see cref="InteractionPipeline.PlainClickIndex"/>.
    /// </summary>
    public interface IScaledReachInteraction : IInteraction
    {
        /// <summary>The event's source could run this on its target at the hand's full reach, but not at this verb's own.</summary>
        bool IsJustOutOfReach(InteractionEvent interactionEvent);
    }
}
