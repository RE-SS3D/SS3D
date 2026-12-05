using SS3D.Data.AssetDatabases;
using SS3D.Systems.Tile.FloorVisuals;
using SS3D.Systems.Tile.GasMarkers;
using SS3D.Systems.Tile.SpawnPoints;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>What a palette entry looks like and is called: its render, a decal or marker, or its tab's glyph.</summary>
    internal static class MapEditorEntryVisuals
    {
        /// <summary>Whether a catalog key stands for something other than a tile or item asset (decal, marker, paint swatch).</summary>
        public static bool IsVirtual(MapEditorCatalogEntry entry) =>
            MapEditorFloorDecalCatalog.TryDecode(entry.AssetName, out _)
            || MapEditorSpawnCatalog.IsSpawnKey(entry.AssetName)
            || MapEditorGasMarkerCatalog.TryDecode(entry.AssetName, out _)
            || MapEditorFloorPaintCatalog.TryDecode(entry.AssetName, out _);

        public static string Tooltip(MapEditorCatalogEntry entry)
        {
            if (MapEditorFloorDecalCatalog.TryDecode(entry.AssetName, out ushort decalId)
                && FloorDecalCatalog.Get()?.TryGet(decalId, out FloorDecalDefinition decal) == true)
                return decal.DisplayName;

            if (MapEditorSpawnCatalog.IsSpawnKey(entry.AssetName))
                return MapEditorSpawnCatalog.DisplayName(entry.AssetName);

            if (MapEditorFloorPaintCatalog.TryDecode(entry.AssetName, out int paintIndex))
                return FloorPaint.NameOf(paintIndex);

            return entry.AssetName;
        }

        /// <summary>Draws what the entry looks like into <paramref name="icon"/>: its render, a decal or marker, or the tab's glyph.</summary>
        public static void Style(VisualElement icon, MapEditorIconsSo icons, MapEditorCatalogEntry entry, GenericObjectSo asset)
        {
            bool isFloorDecal = MapEditorFloorDecalCatalog.TryDecode(entry.AssetName, out ushort decalId);
            bool isSpawn = MapEditorSpawnCatalog.IsSpawnKey(entry.AssetName);
            bool isGasMarker = MapEditorGasMarkerCatalog.TryDecode(entry.AssetName, out GasMarkerKind gasKind);
            bool isFloorPaint = MapEditorFloorPaintCatalog.TryDecode(entry.AssetName, out int paintIndex);

            FloorDecalDefinition floorDecal = null;
            if (isFloorDecal)
                FloorDecalCatalog.Get()?.TryGet(decalId, out floorDecal);

            if (floorDecal?.Texture != null)
            {
                icon.style.backgroundImage = new StyleBackground(floorDecal.Texture);
            }
            else if (isSpawn && icons?.GetSpawnIcon(entry.AssetName) is VectorImage spawnIcon)
            {
                icon.style.backgroundImage = new StyleBackground(spawnIcon);
                bool antagonist = MapEditorSpawnCatalog.TryDecode(entry.AssetName, out SpawnPointKind kind, out _, out _)
                                  && kind == SpawnPointKind.Antagonist;
                icon.AddToClassList(antagonist ? "map-editor-slot__icon--spawn-antag" : "map-editor-slot__icon--spawn-job");
            }
            else if (isGasMarker && icons?.GetSubcategoryIcon(MapEditorSubcategory.StartingAir) is VectorImage gasIcon)
            {
                icon.style.backgroundImage = new StyleBackground(gasIcon);
                icon.style.unityBackgroundImageTintColor = MapEditorGasMarkerCatalog.PinColor(gasKind);
                icon.AddToClassList("map-editor-slot__icon--marker");
            }
            else if (isFloorPaint)
            {
                icon.style.backgroundColor = (Color)FloorPaint.ColorOf(paintIndex);
                icon.AddToClassList("map-editor-slot__icon--paint");
            }
            else if (asset?.icon != null)
            {
                icon.style.backgroundImage = new StyleBackground(asset.icon);
            }
            else if (icons?.GetSubcategoryIcon(entry.Subcategory) is VectorImage glyph)
            {
                // No render (most tiles have no icon sprite): the sub-tab's glyph at the empty-slot alpha.
                icon.style.backgroundImage = new StyleBackground(glyph);
                icon.AddToClassList("map-editor-slot__icon--glyph");
            }
        }
    }
}
