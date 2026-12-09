namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// A verb a click runs to operate the target itself: open its panel (a machine's interface, its wires, a held
    /// device's screen, a sheet of paper), open, close, lock or unlock its door or lid, flip its switch. The game cursor
    /// shows the pressing finger over what a plain click would do this way (under an <see cref="IUseTarget"/>), and jabs
    /// it when the click is sent. Work done with a held tool is <see cref="IToolInteraction"/> instead.
    /// </summary>
    public interface IUseInteraction : IInteraction
    {
    }
}
