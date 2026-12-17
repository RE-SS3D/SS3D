using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// One action's clip as the viewer edits it: a working copy of the saved clip (null: the take's arms play), played by the
    /// body through <see cref="HumanoidActionLibrary.Preview"/> and written into the library only by <see cref="Save"/>, and its
    /// <see cref="ViewerClipHistory"/>. States go in and out as JSON (<see cref="JsonUtility"/>), so an undo leaves nothing
    /// shared between the clip and its steps.
    /// </summary>
    internal sealed class ViewerClipDocument
    {
        private readonly HumanoidActionLibrary _library;
        private bool _dirty;

        internal ViewerClipDocument(HumanoidActionLibrary library, string name)
        {
            _library = library;
            Name = name;
            if (library.TryGetSavedClip(name, out ActionClip saved))
            {
                Working = saved.Clone();
                Working.EnsureKeyIds();
            }

            History = new ViewerClipHistory(Json());
            // A clip saved with keys between frames opens with them on frames, unsaved.
            Tidied = Working?.SnapKeys(ViewerActionStage.FrameSeconds) ?? 0;
            Refresh();
            library.Preview(name, Working);
        }

        /// <summary>The clip's name in the library (the action's take's, or the interaction's own).</summary>
        internal string Name { get; }

        /// <summary>The clip being edited, or null while the action plays its take's arms.</summary>
        internal ActionClip Working { get; private set; }

        internal ViewerClipHistory History { get; }

        /// <summary>How many keys were put on frames as the clip was opened.</summary>
        internal int Tidied { get; }

        /// <summary>The clip is not as last saved (as of the last finished edit, undo, redo or save).</summary>
        internal bool Dirty => _dirty;

        /// <summary>The working clip as JSON, null without one.</summary>
        internal string Json() => Working != null ? JsonUtility.ToJson(Working) : null;

        /// <summary><paramref name="clip"/> becomes the working clip (a conversion or a paste; null drops it).</summary>
        internal void Use(ActionClip clip)
        {
            Working = clip;
            Working?.EnsureKeyIds();
            _library.Preview(Name, Working);
        }

        /// <summary>The working clip becomes <paramref name="json"/>'s (an undo, redo or revert): read into the same clip when there is one.</summary>
        internal void Load(string json)
        {
            if (json == null)
            {
                Use(null);
                return;
            }

            ActionClip clip = Working ?? new ActionClip(Name, null);
            JsonUtility.FromJsonOverwrite(json, clip);
            clip.TouchTiming();
            Use(clip);
        }

        /// <summary>The working clip into the library (or the saved one dropped, the take playing again).</summary>
        internal void Save()
        {
            if (Working != null)
            {
                _library.SetClip(Working.Clone());
            }
            else
            {
                _library.RemoveClip(Name);
            }

            History.MarkSaved(Json());
            Refresh();
        }

        /// <summary>Works out again whether the clip differs from the saved one.</summary>
        internal void Refresh() => _dirty = !History.IsSaved(Json());
    }
}
