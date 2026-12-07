#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>What the Item Icon Baker's panels ask of the window that hosts them.</summary>
    internal interface IItemIconHost
    {
        string FocusedPath { get; }

        bool WornPreview { get; }

        /// <summary>The focused item's working copy (<see cref="ItemIconDraft"/>): what camera edits change and the stage shows.</summary>
        Item Subject { get; }

        ItemIconBakeSettings Settings { get; set; }

        /// <param name="tone">null, "ok", "warn" or "danger": the status line's edge colour.</param>
        void SetStatus(string text, string tone);

        void FocusItem(string path, bool scrollTo);

        /// <summary>A prefab was saved: re-read it, render its icon (and its variants') again and rebuild the panel.</summary>
        void AfterPrefabEdit(string path);

        void RefreshDetail(bool rerender);

        /// <summary>The settings changed: save them and rebuild the panel, rendering the preview again if they show in it.</summary>
        void SettingsChanged(bool rerenderPreview);

        void BakeFocused();

        /// <summary>The working copy changed: show it at once (a quick preview) and save it after the next pause.</summary>
        void DraftChanged();

        /// <summary>Writes the working copy to its prefab now, if it changed.</summary>
        void FlushDraft();

        /// <summary>The items marked for a batch (at least two), in list order.</summary>
        List<ItemIconEntry> Marked();
    }

    /// <summary>The window's state that survives a domain reload (serialized on the window).</summary>
    [Serializable]
    internal sealed class ItemIconBakerState
    {
        public const string AllCategories = "All";

        public string Search = string.Empty;
        public string Category = AllCategories;
        public string FocusedPath;
        public int StepIndex = 1;
        public int Backdrop;
        public bool Guides = true;
        public bool PixelPreview;
        public bool HideLibrary;

        /// <summary>After a turn or a lens change: 0 leave the framing, 1 re-centre the silhouette, 2 re-fit it.</summary>
        public int KeepFramed = 2;
    }
}
#endif
