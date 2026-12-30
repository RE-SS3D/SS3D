namespace SS3D.Systems.Evacuation
{
    /// <summary>
    /// A console the shuttle is called from. The server's are in <c>SceneRegistry&lt;IEvacConsole&gt;</c> while they stand;
    /// one without power still counts, as in /tg/.
    /// </summary>
    public interface IEvacConsole
    {
        /// <summary>On the station, not aboard a shuttle.</summary>
        bool IsOnStation { get; }
    }
}
