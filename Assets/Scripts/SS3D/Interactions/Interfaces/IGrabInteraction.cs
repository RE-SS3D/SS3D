namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// A verb that takes something into a hand or onto a rope: pick it up, take it out of a container, start dragging it.
    /// The game cursor shakes the closed hand when the click is sent (<c>CursorConfirm.Grab</c>), so a new grab verb gets
    /// that by saying what it is, whatever it is called.
    /// </summary>
    public interface IGrabInteraction : IInteraction
    {
    }
}
