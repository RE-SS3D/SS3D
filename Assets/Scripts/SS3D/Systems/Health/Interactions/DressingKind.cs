namespace SS3D.Systems.Health.Interactions
{
    /// <summary>
    /// The damage a dressing heals (<see cref="DressingItemExtension"/>). Serialized on each patch prefab: keep the values,
    /// and Burn at 0, which is what the burn patch read before the field existed.
    /// </summary>
    public enum DressingKind
    {
        Burn = 0,
        Brute = 1,
    }
}
