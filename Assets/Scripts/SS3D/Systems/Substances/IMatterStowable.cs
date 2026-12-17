namespace SS3D.Systems.Substances
{
    /// <summary>
    /// What carries a container, for matter's sake: one stowed in storage (a bag, a locker, a belt) doesn't boil off, one
    /// loose or in a hand does (2026-12_matter-model.md Decision 71). The item implements it, so Substances needs no inventory.
    /// </summary>
    public interface IMatterStowable
    {
        bool IsStowed { get; }
    }
}
