namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// A component whose target interactions include an <see cref="IUseInteraction"/>: a machine, a door, a locker, a
    /// crate, a switch, a sheet of paper. With an empty hand the game cursor's hover asks the pipeline about use verbs
    /// only under one of these, so walls, floors and everything else never pay for the question.
    /// </summary>
    public interface IUseTarget
    {
    }
}
