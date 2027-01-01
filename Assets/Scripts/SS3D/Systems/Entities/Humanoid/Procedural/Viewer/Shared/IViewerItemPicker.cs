using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>A mode that works on one item prefab at a time, picked from the list of all of them (<see cref="ViewerItemBrowser"/>).</summary>
    internal interface IViewerItemPicker
    {
        /// <summary>The item being worked on, or null.</summary>
        GameObject PickedItem { get; }

        void Select(GameObject prefab);

        /// <summary>The item has edits of this mode's that are not saved.</summary>
        bool IsDirty(GameObject prefab);
    }
}
