using UnityEngine.UIElements;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// A mode's plates in the panel's grid (<see cref="ViewerWorkbenchPanel"/>, which shows them only while the mode does): the tools
    /// along the top, what can be picked on the left, what is edited on the right, and what is docked at the bottom.
    /// </summary>
    internal interface IViewerModePanel
    {
        void BuildBar(VisualElement top);

        void BuildBrowser(VisualElement middle);

        void BuildInspector(VisualElement middle);

        void BuildDock(VisualElement dock);
    }
}
