namespace SS3D.Systems.Substances
{
    /// <summary>
    /// What a body is injected into (health's <c>BodyReagents</c>), as Substances sees it: Health uses Substances, so the
    /// syringe reaches the blood through this, as a drink reaches the stomach through <see cref="IIngestor"/>.
    /// </summary>
    public interface IInjectable
    {
        /// <summary>Server: mL of reagents the blood has room for now.</summary>
        float BloodRoomMl { get; }

        /// <summary>
        /// Server: injects up to <paramref name="volumeMl"/> of what pours from <paramref name="vessel"/> into the blood, no more
        /// than it has room for. Returns the mL injected.
        /// </summary>
        float ServerInjectFrom(SubstanceContainer vessel, float volumeMl);
    }
}
