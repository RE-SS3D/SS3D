namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// A held item that isn't a gun but is aimed like one: holding the right button shows what it will do where the cursor
    /// points, and the throw key turns that (<see cref="OwnerIntent"/>). Aiming one leaves the intent alone.
    /// </summary>
    public interface IAimedTool
    {
        /// <summary>Owner: the right button started or stopped holding it aimed.</summary>
        void SetAimed(bool aimed);

        /// <summary>Server: its holder turned what it does, or, with <paramref name="flip"/>, mirrored it.</summary>
        void ServerTurn(bool flip);
    }
}
