using System.Collections.Generic;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// One object (or floor-decal / spawn-point slot) the map editor Delete tool should clear.
    /// </summary>
    public readonly struct MapEditorDeleteTarget
    {
        public string AssetName { get; init; }
        public TileLayer Layer { get; init; }
        public Direction Direction { get; init; }
        public bool IsFloorDecal { get; init; }
        public bool IsSpawnPoint { get; init; }

        public static MapEditorDeleteTarget Tile(string assetName, TileLayer layer, Direction direction) =>
            new()
            {
                AssetName = assetName,
                Layer = layer,
                Direction = direction,
                IsFloorDecal = false,
                IsSpawnPoint = false,
            };

        public static MapEditorDeleteTarget FloorDecal =>
            new() { IsFloorDecal = true };

        public static MapEditorDeleteTarget SpawnPoint =>
            new() { IsSpawnPoint = true };
    }

    /// <summary>
    /// Resolves a sub-tab's <see cref="MapEditorDeleteScope"/> to the placed tile objects the Delete tool clears.
    /// </summary>
    public static class MapEditorDeleteTargeting
    {
        private static readonly TileLayer[] PipeLayers =
        {
            TileLayer.PipeLeft,
            TileLayer.PipeRight,
            TileLayer.PipeMiddle,
            TileLayer.PipeSurface,
            TileLayer.PipeManifold,
        };

        public static bool TargetsItem(MapEditorSubcategory subcategory, GenericObjectSo selected) =>
            selected is ItemObjectSo || ScopeOf(subcategory) == MapEditorDeleteScope.ItemUnderCursor;

        public static MapEditorDeleteScope ScopeOf(MapEditorSubcategory subcategory) =>
            MapEditorSubTabs.TryGet(subcategory, out MapEditorSubTab row) ? row.DeleteScope : MapEditorDeleteScope.None;

        /// <summary>
        /// True for scopes that resolve against tile layers here; floor decals, markers, items and rooms
        /// are cleared by the caller from their own registries.
        /// </summary>
        public static bool IsTileScope(MapEditorDeleteScope scope) =>
            scope is MapEditorDeleteScope.FloorTurf
                or MapEditorDeleteScope.WallTurf
                or MapEditorDeleteScope.DoorTurf
                or MapEditorDeleteScope.WallMountFace
                or MapEditorDeleteScope.FurnitureLayers
                or MapEditorDeleteScope.Plenum
                or MapEditorDeleteScope.Wire
                or MapEditorDeleteScope.PipeLayers
                or MapEditorDeleteScope.Disposal;

        public static void Resolve(
            MapEditorSubcategory subcategory,
            Direction direction,
            ITileLocation[] locations,
            List<MapEditorDeleteTarget> into,
            string pickedAssetName = null) =>
            Resolve(ScopeOf(subcategory), direction, locations, into, pickedAssetName);

        /// <summary>
        /// Resolves tile objects to clear for <paramref name="scope"/>. Wall mounts are filtered to
        /// <paramref name="direction"/> only. Non-tile scopes (<see cref="IsTileScope"/>) resolve empty.
        /// <paramref name="pickedAssetName"/> is what the library holds; on Walls &amp; Windows it picks between the
        /// glass panel and the grille (<see cref="CollectWalls"/>).
        /// </summary>
        public static void Resolve(
            MapEditorDeleteScope scope,
            Direction direction,
            ITileLocation[] locations,
            List<MapEditorDeleteTarget> into,
            string pickedAssetName = null)
        {
            into.Clear();
            if (locations == null)
                return;

            switch (scope)
            {
                case MapEditorDeleteScope.FloorTurf:
                    CollectTurf(locations, TileObjectGenericType.Floor, into);
                    break;
                case MapEditorDeleteScope.WallTurf:
                    // With the pane picked, only the one on the side aimed at.
                    if (GlassPaneRules.IsPane(pickedAssetName))
                        CollectWallMountFace(locations, TileLayer.GlassPane, direction, into);
                    else
                        CollectWalls(locations, pickedAssetName, into);
                    break;
                case MapEditorDeleteScope.DoorTurf:
                    CollectTurf(locations, TileObjectGenericType.Door, into);
                    CollectLayer(locations, TileLayer.Firelock, into);
                    break;
                case MapEditorDeleteScope.WallMountFace:
                    CollectWallMountFace(locations, TileLayer.WallMountLow, direction, into);
                    CollectWallMountFace(locations, TileLayer.WallMountHigh, direction, into);
                    break;
                case MapEditorDeleteScope.FurnitureLayers:
                    CollectLayer(locations, TileLayer.FurnitureBase, into);
                    CollectLayer(locations, TileLayer.FurnitureTop, into);
                    break;
                case MapEditorDeleteScope.Plenum:
                    CollectLayer(locations, TileLayer.Plenum, into);
                    break;
                case MapEditorDeleteScope.Wire:
                    CollectLayer(locations, TileLayer.Wire, into);
                    break;
                case MapEditorDeleteScope.PipeLayers:
                    foreach (TileLayer layer in PipeLayers)
                        CollectLayer(locations, layer, into);
                    break;
                case MapEditorDeleteScope.Disposal:
                    CollectLayer(locations, TileLayer.Disposal, into);
                    break;
            }
        }

        /// <summary>
        /// What Delete narrows to (<see cref="PickedPiece"/>): the held object while erasing from Construct, else the
        /// library slot still picked under the Delete tool.
        /// </summary>
        public static string PickedAssetName(GenericObjectSo held, MapEditorSubSystem editor) =>
            held != null ? held.NameString : editor != null ? editor.SelectedAssetName : null;

        /// <summary>
        /// The one piece Delete takes on <paramref name="scope"/> because of what the library holds ("grille", "glass"),
        /// or null when it takes the whole scope (<see cref="CollectWalls"/>).
        /// </summary>
        public static string PickedPiece(MapEditorDeleteScope scope, string pickedAssetName)
        {
            if (scope != MapEditorDeleteScope.WallTurf)
                return null;

            if (GlassPanelRules.IsGrille(pickedAssetName))
                return "grille";

            if (GlassPaneRules.IsPane(pickedAssetName))
                return "glass pane";

            return GlassPanelRules.IsGrilleGlass(pickedAssetName) ? "glass" : null;
        }

        /// <summary>The "nothing here" toast, naming the sub-tab by its path ("Upper → Wall Mounts").</summary>
        public static string EmptyHint(MapEditorSubcategory subcategory, Direction direction)
        {
            string path = MapEditorSubTabs.PathOf(subcategory);
            if (ScopeOf(subcategory) == MapEditorDeleteScope.WallMountFace)
                return $"Nothing to delete on {path} ({direction})";

            return $"Nothing to delete on {path}";
        }

        /// <summary>
        /// The asset the red Delete ghost shows for <paramref name="targets"/>: the glass's set when the click
        /// takes both, else the first target. Null when there is none or it is a decal or marker slot.
        /// </summary>
        public static string GhostAssetOf(IReadOnlyList<MapEditorDeleteTarget> targets)
        {
            if (targets == null || targets.Count == 0 || targets[0].IsFloorDecal || targets[0].IsSpawnPoint)
                return null;

            string set = null;
            bool grille = false;
            foreach (MapEditorDeleteTarget target in targets)
            {
                set ??= GlassPanelRules.SetOf(target.AssetName);
                grille |= GlassPanelRules.IsGrille(target.AssetName);
            }

            return set != null && grille ? set : targets[0].AssetName;
        }

        /// <summary>
        /// Walls &amp; Windows: the walls on Turf and the grille, which is placed from this tab but stands on FurnitureBase.
        /// The piece picked in the library narrows it (owner, 2026-12-04: "if I select only the grille ... I should be able
        /// to remove only the grille, same with the glass"): the grille takes only grilles, the glass panel or shuttle window only walls.
        /// Anything else, the set included, takes the glass first, then the grille, in one click, and every glass pane on
        /// the tile's sides (<see cref="GlassPaneRules"/>).
        /// </summary>
        private static void CollectWalls(ITileLocation[] locations, string pickedAssetName, List<MapEditorDeleteTarget> into)
        {
            if (!GlassPanelRules.IsGrille(pickedAssetName))
                CollectTurf(locations, TileObjectGenericType.Wall, into);

            if (!GlassPanelRules.IsGrilleGlass(pickedAssetName))
                CollectGrille(locations, into);

            if (!GlassPanelRules.IsGrille(pickedAssetName) && !GlassPanelRules.IsGrilleGlass(pickedAssetName))
                CollectLayer(locations, TileLayer.GlassPane, into);
        }

        private static void CollectGrille(ITileLocation[] locations, List<MapEditorDeleteTarget> into)
        {
            int index = (int)TileLayer.FurnitureBase;
            if (index >= locations.Length || locations[index] == null)
                return;

            foreach (PlacedTileObject placed in locations[index].GetAllPlacedObject())
            {
                if (placed != null && GlassPanelRules.IsGrille(placed.NameString))
                    into.Add(MapEditorDeleteTarget.Tile(placed.NameString, placed.Layer, placed.Direction));
            }
        }

        private static void CollectTurf(
            ITileLocation[] locations,
            TileObjectGenericType genericType,
            List<MapEditorDeleteTarget> into)
        {
            ITileLocation location = locations[(int)TileLayer.Turf];
            if (location == null)
                return;

            foreach (PlacedTileObject placed in location.GetAllPlacedObject())
            {
                if (placed != null && placed.GenericType == genericType)
                    into.Add(MapEditorDeleteTarget.Tile(placed.NameString, placed.Layer, placed.Direction));
            }
        }

        private static void CollectLayer(
            ITileLocation[] locations,
            TileLayer layer,
            List<MapEditorDeleteTarget> into)
        {
            int index = (int)layer;
            if (index < 0 || index >= locations.Length)
                return;

            ITileLocation location = locations[index];
            if (location == null)
                return;

            foreach (PlacedTileObject placed in location.GetAllPlacedObject())
            {
                if (placed != null)
                    into.Add(MapEditorDeleteTarget.Tile(placed.NameString, placed.Layer, placed.Direction));
            }
        }

        private static void CollectWallMountFace(
            ITileLocation[] locations,
            TileLayer layer,
            Direction direction,
            List<MapEditorDeleteTarget> into)
        {
            int index = (int)layer;
            if (index < 0 || index >= locations.Length)
                return;

            ITileLocation location = locations[index];
            if (location == null)
                return;

            foreach (PlacedTileObject placed in location.GetAllPlacedObject())
            {
                if (placed != null && placed.Direction == direction)
                    into.Add(MapEditorDeleteTarget.Tile(placed.NameString, placed.Layer, placed.Direction));
            }
        }
    }
}
