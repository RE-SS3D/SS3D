namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// One kind of thing the viewer edits that lives on disk (item holds, seat poses, action clips, the body settings). Every kind is
    /// one of these, in <see cref="ViewerDocuments"/>: SAVE ALL, its count and the question when the viewer stops then cover all
    /// of them.
    /// </summary>
    internal interface IViewerDocument
    {
        /// <summary>What it holds, in the words of the question (<c>item holds</c>).</summary>
        string Title { get; }

        /// <summary>How many edits are not saved: items, poses, clips.</summary>
        int DirtyCount();

        /// <summary>Saves every unsaved edit; false, with the reason in the panel's status, when one could not be saved.</summary>
        bool SaveAll();

        /// <summary>The viewer goes: what is not saved is dropped, and what the game reads is as it is on disk.</summary>
        void Close();
    }
}
