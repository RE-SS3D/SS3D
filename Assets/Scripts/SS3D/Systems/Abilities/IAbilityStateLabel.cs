namespace SS3D.Systems.Abilities
{
    /// <summary>
    /// An ability that steps through more than on and off: the bar puts <see cref="StateLabel"/> after its name, since the
    /// slot's fill can't tell the steps apart (<c>main-hud.md</c> §8a). Raise <see cref="IAbilitySource.StateChanged"/> when
    /// it changes.
    /// </summary>
    public interface IAbilityStateLabel : IAbilitySource
    {
        string StateLabel { get; }
    }
}
