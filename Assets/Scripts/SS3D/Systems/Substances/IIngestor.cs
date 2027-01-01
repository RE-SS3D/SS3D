namespace SS3D.Systems.Substances
{
    /// <summary>
    /// What a body drinks into (health's <c>BodyReagents</c>), as Substances sees it: Health uses Substances, so the drink verb
    /// reaches the stomach through this.
    /// </summary>
    public interface IIngestor
    {
        /// <summary>It can swallow at all: the unconscious can be given a pill, the dead can't.</summary>
        bool CanSwallow { get; }

        /// <summary>Server: mL the stomach has room for now.</summary>
        float StomachRoomMl { get; }

        /// <summary>
        /// Server: drinks up to <paramref name="volumeMl"/> of what pours from <paramref name="vessel"/>, no more than the stomach
        /// has room for. Returns the mL drunk. <paramref name="silent"/> leaves out the gulp, for what is eaten and not drunk.
        /// </summary>
        float ServerIngestFrom(SubstanceContainer vessel, float volumeMl, bool silent = false);
    }
}
