using System;
using System.Collections.Generic;
using System.Globalization;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// A tile of the map (Phase 5): its layers top to bottom (swap each from the tile catalog, remove it, or add to an empty
    /// layer), Clear tile, Spawn here for items and bodies, and Become here; its air (<see cref="TileInspectorAir"/>); its area. Layer changes go through the
    /// construction service as the map editor's do, and undo puts back what they took away (<see cref="InspectTiles"/>).
    /// </summary>
    public sealed class TileInspectorKind : IInspectorKind
    {
        public const string LayerKeyPrefix = "tile.layer.";
        public const string AddKey = "tile.add";
        public const string ClearKey = "tile.clear";
        public const string SpawnKey = "tile.spawn";
        public const string AreaKey = "tile.area";
        public const int MaxSpawn = 20;

        /// <summary>Beyond this a coordinate is refused before the map is asked (TECH_DEBT §1.19).</summary>
        public const int MaxCoordinate = 100000;

        /// <summary>The layers top to bottom, as the map editor stacks them.</summary>
        private static readonly TileLayer[] TopDown =
        {
            TileLayer.Firelock, TileLayer.GlassPane, TileLayer.FurnitureTop, TileLayer.FurnitureBase, TileLayer.WallMountHigh, TileLayer.WallMountLow,
            TileLayer.Turf, TileLayer.PipeSurface, TileLayer.Wire, TileLayer.Disposal, TileLayer.PipeManifold, TileLayer.PipeLeft,
            TileLayer.PipeMiddle, TileLayer.PipeRight, TileLayer.Plenum,
        };

        public int Order => 400;

        public bool Matches(InspectSubject subject) => subject.Target.Kind == InspectTargetKind.Tile;

        /// <summary>True when <paramref name="coord"/> is a tile of the loaded map: a chunk covers it (Decision 5).</summary>
        public static bool IsOnMap(TileCoord coord)
        {
            if (Math.Abs(coord.Grid.x) > MaxCoordinate || Math.Abs(coord.Grid.y) > MaxCoordinate
                || !SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null || coord.MapId != tiles.CurrentMap.MapId)
            {
                return false;
            }

            return tiles.CurrentMap.TryGetTileLocations(WorldOf(coord), out _);
        }

        public static string NameOf(TileCoord coord) =>
            string.Concat("Tile ", coord.Grid.x.ToString(CultureInfo.InvariantCulture), ", ", coord.Grid.y.ToString(CultureInfo.InvariantCulture));

        public void Build(InspectSubject subject, InspectBuilder builder)
        {
            TileCoord coord = subject.Target.Tile;
            SubSystems.TryGet(out AreaSubSystem areas);
            string area = areas != null && areas.TryGetAreaForTile(coord, out AreaRecord record) ? record.DisplayName : "No area";
            builder.Header(NameOf(coord), area, "hatch", "atmos");
            Layers(builder, subject, coord);
            TileInspectorAir.Build(builder, coord);
            if (areas != null)
            {
                Area(builder, areas, coord);
            }

            GenericInspectorKind.JumpTo(builder, subject.Connection, WorldOf(coord), NameOf(coord));
        }

        private static void Layers(InspectBuilder builder, InspectSubject subject, TileCoord coord)
        {
            InspectSectionBuilder section = builder.Section("Layers", "grid4", "access");
            List<PlacedTileObject> standing = Standing(coord);
            foreach (PlacedTileObject placed in standing)
            {
                PlacedTileObject each = placed;
                string key = string.Concat(LayerKeyPrefix, each.Layer.ToString(), ".", each.Direction.ToString());
                InspectTarget target = each.NetworkObject != null && each.NetworkObject.IsSpawned ? InspectTarget.ForObject(each.NetworkObject.ObjectId) : default;
                section.Layer(key, SlotName(each), InspectTiles.NameOf(each.tileObjectSO), target, InspectCatalogs.Tiles(each.Layer),
                    id => Swap(each, id), () => InspectTiles.Remove(each)).WithIcon(LayerIcon(each.Layer));
            }

            section.Layer(AddKey, "Add", string.Empty, default, InspectCatalogs.TilePrefix, id => Add(coord, id), null).WithIcon("plus");
            section.UndoableAction(ClearKey, "Clear tile", () => InspectTiles.ClearAll(standing), true,
                standing.Count == 0 ? "Nothing stands here" : null).WithIcon("trash");
            section.Search(SpawnKey, "Spawn here", MaxSpawn, (id, count) => SpawnHere(coord, id, count));
            InspectBodies.OnTile(section, subject, WorldOf(coord));
        }

        /// <summary>What stands on the tile, top layer first; an object on several tiles once.</summary>
        public static List<PlacedTileObject> Standing(TileCoord coord)
        {
            List<PlacedTileObject> standing = new();
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            if (!tiles.CurrentMap.TryGetTileLocations(WorldOf(coord), out ITileLocation[] locations))
            {
                return standing;
            }

            foreach (TileLayer layer in TopDown)
            {
                ITileLocation location = locations[(int)layer];
                if (location == null)
                {
                    continue;
                }

                foreach (PlacedTileObject placed in location.GetAllPlacedObject())
                {
                    if (placed != null && placed.tileObjectSO != null && !standing.Contains(placed))
                    {
                        standing.Add(placed);
                    }
                }
            }

            return standing;
        }

        private static InspectDone Swap(PlacedTileObject placed, string id)
        {
            TileObjectSo next = InspectTiles.Resolve(id);
            if (next.layer != placed.Layer)
            {
                throw new InspectRefusedException(string.Concat(InspectTiles.NameOf(next), " goes on the ", next.layer.ToString(), " layer"));
            }

            return InspectTiles.Place(next, InspectTiles.OriginOf(placed), placed.Direction, true);
        }

        private static InspectDone Add(TileCoord coord, string id)
        {
            TileObjectSo tile = InspectTiles.Resolve(id);
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            if (tiles.QueryService.TryGetOccupant(coord, tile.layer, Direction.North, out ITileOccupant there) && there is PlacedTileObject taken)
            {
                throw new InspectRefusedException(string.Concat(InspectTiles.NameOf(taken.tileObjectSO), " stands on that layer: swap it"));
            }

            return InspectTiles.Place(tile, WorldOf(coord), Direction.North, false);
        }

        private static string SpawnHere(TileCoord coord, string id, int count)
        {
            Item prefab = InspectItems.Resolve(id);
            int spawned = InspectItems.SpawnAt(id, prefab, WorldOf(coord), count);
            if (spawned == 0)
            {
                throw new InspectRefusedException(string.Concat(prefab.Name, " couldn't be spawned"));
            }

            return string.Concat("Spawned ", spawned.ToString(CultureInfo.InvariantCulture), " ", prefab.Name);
        }

        /// <summary>The tile's room, from every room on the map; a pick paints this one tile into it (the map editor's brush).</summary>
        private static void Area(InspectBuilder builder, AreaSubSystem areas, TileCoord coord)
        {
            IReadOnlyList<AreaRecord> all = areas.GetAllAreas();
            string[] options = new string[all.Count + 1];
            ushort[] ids = new ushort[all.Count + 1];
            options[0] = "None";
            int index = 0;
            areas.TryGetAreaForTile(coord, out AreaRecord current);
            for (int i = 0; i < all.Count; i++)
            {
                options[i + 1] = all[i].DisplayName;
                ids[i + 1] = all[i].Id.Value;
                index = current != null && all[i].Id.Equals(current.Id) ? i + 1 : index;
            }

            builder.Section("Area", "door", "access").Choice(AreaKey, "Area", options, index, pick =>
            {
                if (!areas.TryPaintArea(ids[pick], new[] { coord.Grid }, out _, out string error))
                {
                    throw new InspectRefusedException(error);
                }
            });
        }

        /// <summary>The bible's icon for a layer (gameplay/new.js tileOverview).</summary>
        private static string LayerIcon(TileLayer layer) => layer switch
        {
            TileLayer.Plenum => "grid4",
            TileLayer.Turf => "hatch",
            TileLayer.Wire => "plug",
            TileLayer.FurnitureBase or TileLayer.FurnitureTop or TileLayer.WallMountHigh or TileLayer.WallMountLow or TileLayer.Firelock
                or TileLayer.GlassPane => "cube",
            _ => "pipe",
        };

        private static string SlotName(PlacedTileObject placed) => placed.Layer switch
        {
            TileLayer.Plenum => "Plating",
            TileLayer.Turf => placed.GenericType == TileObjectGenericType.Wall ? "Wall" : "Floor",
            TileLayer.Wire => "Wire",
            TileLayer.Disposal => "Disposal",
            TileLayer.FurnitureBase => "Furniture",
            TileLayer.FurnitureTop => "On top",
            TileLayer.WallMountHigh or TileLayer.WallMountLow => string.Concat("Wall, ", placed.Direction.ToString().ToLowerInvariant()),
            TileLayer.Firelock => "Firelock",
            TileLayer.GlassPane => string.Concat("Pane, ", placed.Direction.ToString().ToLowerInvariant()),
            _ => "Pipe",
        };

        private static Vector3 WorldOf(TileCoord coord) => new(coord.Grid.x, 0f, coord.Grid.y);
    }
}
