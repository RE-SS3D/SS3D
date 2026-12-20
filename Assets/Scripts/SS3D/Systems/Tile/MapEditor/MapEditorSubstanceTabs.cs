using System;
using SS3D.Systems.Tile.MapEditor.Gases;
using SS3D.Systems.Tile.MapEditor.Liquids;
using SS3D.Systems.Tile.MapEditor.UI;
using SS3D.Systems.Tile.TileMapCreator;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// The Substances tab's amount sub-tabs together (Liquids, Gases), for <see cref="MapEditorSubSystem"/>: each acts only on
    /// its own sub-tab and its own entries, so the hub asks them all.
    /// </summary>
    public sealed class MapEditorSubstanceTabs
    {
        private readonly MapEditorSubstanceTab[] _tabs;

        /// <param name="openPopover">Opens the popover with a key (<see cref="MapEditorView.OpenPopover"/>).</param>
        public MapEditorSubstanceTabs(MapEditorViewModel viewModel, ConstructionHologramManager holograms, Action<string> openPopover)
        {
            _tabs = new MapEditorSubstanceTab[]
            {
                new MapEditorLiquidTab(viewModel, holograms, openPopover),
                new MapEditorGasTab(viewModel, holograms, openPopover),
            };
        }

        /// <summary>A liquid or gas picked in the library: hold it and show its amount. False for any other entry.</summary>
        public bool TrySelect(string assetName)
        {
            foreach (MapEditorSubstanceTab tab in _tabs)
            {
                if (tab.TrySelect(assetName))
                    return true;
            }

            return false;
        }

        /// <summary>"Water, 5 L" or "Plasma, 50 mol" while <paramref name="entry"/> is a substance, else null.</summary>
        public string Label(MapEditorCatalogEntry entry)
        {
            foreach (MapEditorSubstanceTab tab in _tabs)
            {
                if (tab.Label(entry) is { } label)
                    return label;
            }

            return null;
        }

        /// <summary><paramref name="label"/> with what the tile under the cursor holds, on the substance sub-tab that is open.</summary>
        public string WithTile(string label)
        {
            foreach (MapEditorSubstanceTab tab in _tabs)
                label = tab.WithTile(label);

            return label;
        }

        /// <summary>Runs every frame: true while the wheel changes an amount, so the camera leaves it alone.</summary>
        public bool Scroll(bool mouseOverUI)
        {
            bool counts = false;

            // Every tab, each frame: one off its sub-tab forgets a part-turned notch.
            foreach (MapEditorSubstanceTab tab in _tabs)
                counts |= tab.Scroll(mouseOverUI);

            return counts;
        }

        /// <summary>Dropper on a substance sub-tab: hold what is over the tile and as much. False elsewhere.</summary>
        public bool TryCopy(MapEditorCatalog catalog, Vector3 position)
        {
            foreach (MapEditorSubstanceTab tab in _tabs)
            {
                if (tab.TryCopy(catalog, position))
                    return true;
            }

            return false;
        }
    }
}
