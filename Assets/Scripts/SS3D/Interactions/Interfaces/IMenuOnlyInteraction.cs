namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// An interaction offered only in the radial menu: a plain click never runs it, even when it's the
    /// highest-priority (or only) one available. For deliberate actions that would surprise as a click, such as
    /// crumpling or folding a sheet of paper. See <see cref="InteractionPipeline.DefaultIndex"/>.
    /// </summary>
    public interface IMenuOnlyInteraction
    {
    }
}
