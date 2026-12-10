using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Furniture that can be secured to the floor (<c>FloorBolts</c>). Loose, it may stand anywhere, so nothing that works
    /// by tile (the power grid) counts it.
    /// </summary>
    public interface IFloorAnchor
    {
        bool Anchored { get; }
    }

    public static class FloorAnchor
    {
        /// <summary>Whether <paramref name="component"/>'s object has floor bolts and they are undone.</summary>
        public static bool IsLoose(Component component) =>
            component != null && component.TryGetComponent(out IFloorAnchor anchor) && !anchor.Anchored;
    }
}
