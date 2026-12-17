namespace SS3D.Systems.Abilities
{
    /// <summary>
    /// An ability that turns something on and off: an item you activate, such as internals, magboots or a suit's helmet
    /// (<c>main-hud.md</c> §8a). <see cref="IAbilitySource.IsActive"/> is "on": the bar draws the slot green while on
    /// (owner, 2026-12-16), where a panel ability open is only a light fill.
    /// </summary>
    public interface IAbilitySwitch : IAbilitySource
    {
    }
}
