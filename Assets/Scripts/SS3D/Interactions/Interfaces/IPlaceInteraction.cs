namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// A verb that puts the held item somewhere: drop it, store it in a container, put it down a disposal chute. The game
    /// cursor presses the placing cross in when the click is sent (<c>CursorConfirm.Place</c>), so a new place verb gets
    /// that by saying what it is, whatever it is called.
    /// </summary>
    public interface IPlaceInteraction : IInteraction
    {
    }
}
