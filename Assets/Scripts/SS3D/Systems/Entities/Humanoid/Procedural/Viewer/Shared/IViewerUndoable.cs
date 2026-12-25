namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>A mode whose edits the bar's UNDO and REDO and Ctrl+Z step through.</summary>
    internal interface IViewerUndoable
    {
        bool CanUndo { get; }

        bool CanRedo { get; }

        void Undo();

        void Redo();
    }
}
