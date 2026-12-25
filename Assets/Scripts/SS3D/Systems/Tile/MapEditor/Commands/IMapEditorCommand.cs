namespace SS3D.Systems.Tile.MapEditor.Commands
{
    public interface IMapEditorCommand
    {
        MapEditorCommandDto ToDto();
        void Apply(MapEditorCommandContext ctx);
        void Revert(MapEditorCommandContext ctx);
    }

    /// <summary>
    /// A command that knows whether its last <see cref="IMapEditorCommand.Apply"/> changed the map (tech-debt P2.4).
    /// One that changed nothing reverts to nothing, and <see cref="MapEditorCommandService.Execute"/> doesn't push it
    /// as an undo step. Commands without it always count as changed.
    /// </summary>
    public interface IReportsChange
    {
        bool Changed { get; }
    }

    /// <summary>
    /// A command the map can refuse, when someone stands where a wall would land. A refused redo stays next in line
    /// (<see cref="MapEditorUndoStack.TryRedo"/>), as the steps after it count on what it built.
    /// </summary>
    public interface IMayBeRefused
    {
        /// <summary>Why the last <see cref="IMapEditorCommand.Apply"/> did nothing; null when it wasn't refused.</summary>
        string Refusal { get; }
    }

    /// <summary>A command whose builder hears how it went (a room's summary, why a move was refused); null says nothing.</summary>
    public interface IToastsResult
    {
        string Toast { get; }
    }
}
