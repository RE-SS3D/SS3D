namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// What a cryptographic sequencer (/tg/ emag) does something to. There is no sequencer item yet; whatever becomes one
    /// calls this.
    /// </summary>
    public interface IEmaggable
    {
        bool Emagged { get; }

        /// <summary>Server: breaks its safeties. False when it was already done.</summary>
        bool ServerEmag();
    }
}
