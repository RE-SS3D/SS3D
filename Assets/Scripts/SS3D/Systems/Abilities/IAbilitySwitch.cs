namespace SS3D.Systems.Abilities
{
    /// <summary>
    /// An ability that turns something on and off: an item you activate, such as internals, magboots or a suit's helmet
    /// (<c>main-hud.md</c> §8a). <see cref="IAbilitySource.IsActive"/> is "on": the slot is green while on and dimmed while
    /// <see cref="IsLocked"/>.
    /// </summary>
    public interface IAbilitySwitch : IAbilitySource
    {
        /// <summary>True while the body can't work the switch (its arms are out): the slot dims and a press does nothing.</summary>
        bool IsLocked { get; }
    }
}
