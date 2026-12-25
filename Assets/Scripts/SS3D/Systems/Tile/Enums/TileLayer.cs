using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Enum that defines every layer that should be present on each tile.
    /// </summary>
    public enum TileLayer
    {
        Plenum,
        Turf,
        Wire,
        Disposal,
        PipeSurface,
        WallMountHigh,
        WallMountLow,
        FurnitureBase,
        FurnitureTop,
        PipeMiddle,
        PipeLeft,
        PipeRight,
        PipeManifold,
        /// <summary>The firelock standing in a doorway, around the airlock on the Turf layer if there is one.</summary>
        Firelock,
        /// <summary>Glass panes standing on the sides of an open tile, up to four (<see cref="GlassPaneRules"/>).</summary>
        GlassPane,
    }
}