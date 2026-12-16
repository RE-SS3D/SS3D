namespace SS3D.Systems.Substances
{
    /// <summary>
    /// What a body drinks into (health's <c>BodyReagents</c>), as Substances sees it: Health uses Substances, so the drink verb
    /// reaches the stomach through this.
    /// </summary>
    public interface IIngestor
    {
        /// <summary>Server: mL the stomach has room for now.</summary>
        float StomachRoomMl { get; }

        /// <summary>
        /// Server: drinks up to <paramref name="volumeMl"/> of what pours from <paramref name="vessel"/>, no more than the stomach
        /// has room for. Returns the mL drunk.
        /// </summary>
        float ServerIngestFrom(SubstanceContainer vessel, float volumeMl);
    }
}
