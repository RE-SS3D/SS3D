#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Admin.Inspector;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using UnityEngine;

namespace SS3D.UI.AdminInspector
{
    /// <summary>
    /// The tile objects a layer row's search lists, from this client's tile assets (what the map editor places), named as
    /// its palette names them. Only the picked asset name goes to the server, which looks it up in its own
    /// (<see cref="InspectTiles.Resolve"/>).
    /// </summary>
    internal static class InspectTileCatalog
    {
        private static readonly Dictionary<string, List<InspectItemCatalog.Entry>> ByCatalog = new();

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            ByCatalog.Clear();
            return 0;
        }

        /// <summary>The tiles a tile catalog names (<see cref="InspectCatalogs.TilePrefix"/>): one layer's, or all.</summary>
        public static IReadOnlyList<InspectItemCatalog.Entry> For(string catalog)
        {
            if (!InspectCatalogs.TryParseTiles(catalog, out TileLayer? layer))
            {
                return Array.Empty<InspectItemCatalog.Entry>();
            }

            if (ByCatalog.TryGetValue(catalog, out List<InspectItemCatalog.Entry> cached))
            {
                return cached;
            }

            // Before the map's assets load there is nothing to list; don't remember that.
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.Loader == null || tiles.Loader.Assets == null)
            {
                return Array.Empty<InspectItemCatalog.Entry>();
            }

            List<InspectItemCatalog.Entry> entries = Of(tiles.Loader.Assets, layer);
            ByCatalog[catalog] = entries;
            return entries;
        }

        /// <summary>The tile objects among <paramref name="assets"/> on <paramref name="layer"/> (every layer when null), by name.</summary>
        public static List<InspectItemCatalog.Entry> Of(IEnumerable<GenericObjectSo> assets, TileLayer? layer)
        {
            List<InspectItemCatalog.Entry> entries = new();
            foreach (GenericObjectSo asset in assets)
            {
                if (asset is TileObjectSo tile && tile.PrefabAsset != null && (layer == null || tile.layer == layer.Value))
                {
                    entries.Add(new InspectItemCatalog.Entry(tile.NameString, MapEditorCatalog.PaletteLabel(tile.NameString)));
                }
            }

            entries.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            return entries;
        }
    }
}
