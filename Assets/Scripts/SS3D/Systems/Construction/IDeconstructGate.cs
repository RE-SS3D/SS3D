namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Optional veto on a placed tile object that blocks construction deconstruction steps
    /// (e.g. a machine frame that is still bolted or holds wiring, a board or parts).
    /// Declared in <c>Construction</c> so <c>Assembly</c> depends on <c>Construction</c>, never the reverse.
    /// </summary>
    public interface IDeconstructGate
    {
        bool CanDeconstruct { get; }
    }
}
