namespace SS3D.Interactions.Interfaces
{
    /// <summary>A component next to a <see cref="GenericToggleInteractionTarget"/> that can refuse switching it on.</summary>
    public interface IToggleGate
    {
        bool MayTurnOn { get; }
    }
}
