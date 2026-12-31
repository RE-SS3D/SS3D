using SS3D.Data.AssetDatabases;
using SS3D.Systems.Tile.GasMarkers;
using SS3D.Systems.Tile.MapEditor.Gases;
using SS3D.Systems.Tile.MapEditor.Liquids;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using SS3D.Systems.Tile.SpawnPoints;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>
    /// Builds invertible commands from client DTOs. Previous occupants / decal ids are
    /// snapshotted from the live map so the client does not need to send prior state.
    /// </summary>
    public static class MapEditorCommandFactory
    {
        public static IMapEditorCommand FromDto(MapEditorCommandDto dto, MapEditorCommandContext ctx)
        {
            return dto.Kind switch
            {
                MapEditorCommandKind.PlaceTile => CreatePlaceTile(dto, ctx),
                MapEditorCommandKind.PlaceItem =>
                    new PlaceItemCommand(dto.AssetName, dto.Position, dto.Direction, dto.Setup,
                        MapEditorPlacementRules.SanitizeItemYaw(dto.Yaw), onSurface: true),
                MapEditorCommandKind.ClearTile =>
                    new ClearTileCommand(dto.AssetName, dto.Position, dto.Direction),
                MapEditorCommandKind.ClearItem =>
                    new ClearItemCommand(dto.AssetName, dto.Position, dto.Direction, MapEditorPlacementRules.SanitizeItemYaw(dto.Yaw)),
                MapEditorCommandKind.MoveTile =>
                    new MoveTileCommand(dto.AssetName, dto.PreviousPosition, dto.Position, dto.Direction),
                MapEditorCommandKind.SetFloorDecal =>
                    CreateSetFloorDecal(dto.Position, dto.DecalId, ctx),
                MapEditorCommandKind.ClearFloorDecal =>
                    CreateSetFloorDecal(dto.Position, 0, ctx),
                MapEditorCommandKind.PlaceSpawnPoint =>
                    CreatePlaceSpawnPoint(dto, ctx),
                MapEditorCommandKind.ClearSpawnPoint =>
                    CreateClearSpawnPoint(dto.Position, ctx),
                MapEditorCommandKind.SetPatrolBeacon =>
                    new EditPatrolBeaconCommand(dto.Position, dto.BeaconName, dto.BeaconNext),
                MapEditorCommandKind.SetDeliveryBeacon =>
                    new EditDeliveryBeaconCommand(dto.Position, dto.BeaconName, dto.Direction),
                MapEditorCommandKind.PlaceGasMarker =>
                    CreatePlaceGasMarker(dto.GasMarker, ctx),
                MapEditorCommandKind.ClearGasMarker =>
                    CreateClearGasMarker(dto.Position, ctx),
                MapEditorCommandKind.SetObjectSetup =>
                    new SetObjectSetupCommand(dto.AssetName, dto.Position, dto.Direction, dto.PreviousSetup, dto.Setup),
                MapEditorCommandKind.SetFloorPaint =>
                    new SetFloorPaintCommand(dto.Position, dto.PaintMask, dto.PaintColor),
                MapEditorCommandKind.MoveCells =>
                    new MoveCellsCommand(dto.Cells, dto.PreviousPosition, dto.Position, GridTurn.QuartersOf(dto.Direction), dto.KeepUnderEmpty),
                MapEditorCommandKind.PlaceTileGroup =>
                    new PlaceTileGroupCommand(dto.AssetName, TileGroupStore.Load(dto.AssetName), dto.Position,
                        GridTurn.QuartersOf(dto.Direction), dto.KeepUnderEmpty),
                MapEditorCommandKind.BuildRoom =>
                    new BuildRoomCommand(dto.PreviousPosition, dto.Position, dto.AssetName, dto.SecondaryAssetName, dto.AutoSubfloor),
                MapEditorCommandKind.ClearCells =>
                    new ClearCellsCommand(dto.Cells),
                MapEditorCommandKind.SetWallPanels =>
                    new SetWallPanelsCommand(dto.Position, dto.PanelSides, (WallPanelKind)dto.PanelKind),
                MapEditorCommandKind.StoreItems =>
                    new StoreItemsCommand(dto.AssetName, dto.Amount, dto.SecondaryAssetName, dto.Position, dto.Direction, dto.Setup),
                MapEditorCommandKind.PlaceLiquid =>
                    new PlaceLiquidCommand(dto.Position, MapEditorLiquidCatalog.TryDecode(dto.AssetName, out string liquidId) ? liquidId : null, dto.Litres),
                MapEditorCommandKind.ClearLiquid =>
                    new ClearLiquidCommand(dto.Position, dto.Litres),
                MapEditorCommandKind.PlaceGasCloud =>
                    new PlaceGasCloudCommand(dto.Position, MapEditorGasCatalog.TryDecode(dto.AssetName, out string gasId) ? gasId : null, dto.Moles),
                MapEditorCommandKind.ClearGasCloud =>
                    new ClearGasCloudCommand(dto.Position, dto.Moles),
                _ => throw new ArgumentOutOfRangeException(nameof(dto), dto.Kind, "Not an edit a client can ask for."),
            };
        }

        /// <summary>The edits that place something, which <see cref="TryCreatePlaceCommands"/> builds (a subfloor may go first).</summary>
        public static bool IsPlaceKind(MapEditorCommandKind kind) => kind is MapEditorCommandKind.PlaceTile
            or MapEditorCommandKind.PlaceItem or MapEditorCommandKind.SetFloorDecal or MapEditorCommandKind.PlaceSpawnPoint
            or MapEditorCommandKind.PlaceGasMarker or MapEditorCommandKind.SetFloorPaint or MapEditorCommandKind.SetWallPanels
            or MapEditorCommandKind.PlaceLiquid or MapEditorCommandKind.PlaceGasCloud;

        /// <summary>
        /// Whether a client may ask for this kind of edit: the ones <see cref="FromDto"/> builds, bar a setup change, which
        /// only the server makes. An undefined number, a move of an item and a compound are none of them.
        /// </summary>
        public static bool IsClientKind(MapEditorCommandKind kind) => kind is
            MapEditorCommandKind.PlaceTile or MapEditorCommandKind.PlaceItem or MapEditorCommandKind.ClearTile
            or MapEditorCommandKind.ClearItem or MapEditorCommandKind.MoveTile or MapEditorCommandKind.SetFloorDecal
            or MapEditorCommandKind.ClearFloorDecal or MapEditorCommandKind.PlaceSpawnPoint
            or MapEditorCommandKind.ClearSpawnPoint or MapEditorCommandKind.SetPatrolBeacon or MapEditorCommandKind.SetDeliveryBeacon or MapEditorCommandKind.PlaceGasMarker
            or MapEditorCommandKind.ClearGasMarker or MapEditorCommandKind.SetFloorPaint
            or MapEditorCommandKind.MoveCells or MapEditorCommandKind.BuildRoom or MapEditorCommandKind.ClearCells
            or MapEditorCommandKind.SetWallPanels or MapEditorCommandKind.StoreItems
            or MapEditorCommandKind.PlaceLiquid or MapEditorCommandKind.ClearLiquid
            or MapEditorCommandKind.PlaceGasCloud or MapEditorCommandKind.ClearGasCloud
            or MapEditorCommandKind.PlaceTileGroup;

        public static bool TryCreatePlaceCommands(
            MapEditorCommandDto dto,
            MapEditorCommandContext ctx,
            List<IMapEditorCommand> into)
        {
            if (dto.Kind == MapEditorCommandKind.PlaceLiquid)
            {
                // Whether the liquid exists and the tile is open floor is checked as it is placed.
                if (!PlaceLiquidCommand.IsAmount(dto.Litres) || !MapEditorLiquidCatalog.TryDecode(dto.AssetName, out _))
                    return false;

                into.Add(FromDto(dto, ctx));
                return true;
            }

            if (dto.Kind == MapEditorCommandKind.PlaceGasCloud)
            {
                // Likewise whether the gas exists and the tile has a floor.
                if (!PlaceGasCloudCommand.IsAmount(dto.Moles) || !MapEditorGasCatalog.TryDecode(dto.AssetName, out _))
                    return false;

                into.Add(FromDto(dto, ctx));
                return true;
            }

            if (dto.Kind is not (MapEditorCommandKind.PlaceTile or MapEditorCommandKind.PlaceItem
                or MapEditorCommandKind.SetFloorDecal or MapEditorCommandKind.PlaceSpawnPoint
                or MapEditorCommandKind.PlaceGasMarker or MapEditorCommandKind.SetFloorPaint
                or MapEditorCommandKind.SetWallPanels))
            {
                into.Add(FromDto(dto, ctx));
                return true;
            }

            if (dto.Kind == MapEditorCommandKind.SetWallPanels)
            {
                // Only real kinds, only a panellable wall, and only its faces that meet open floor, each widened to the
                // sides its panel covers (a classic corner, end or pillar is panelled whole).
                if (!System.Enum.IsDefined(typeof(WallPanelKind), (WallPanelKind)dto.PanelKind))
                    return false;

                IWallPanelSides wall = SetWallPanelsCommand.WallAt(dto.Position);
                if (wall == null)
                    return false;

                int open = WallPanelSides.Widen(wall, dto.PanelSides);
                if (open == 0)
                    return false;

                dto.PanelSides = (byte)open;
                into.Add(FromDto(dto, ctx));
                return true;
            }

            if (dto.Kind == MapEditorCommandKind.PlaceTile)
                return TryCreatePlaceTileCommands(dto, ctx, into);

            if (dto.Kind == MapEditorCommandKind.SetFloorPaint)
            {
                // Only floors and airlocks take paint, only palette colours exist, and an empty mask paints nothing.
                if ((dto.PaintMask & 0xF) == 0 || (dto.PaintColor != 0 && !FloorVisuals.FloorPaint.IsPaint(dto.PaintColor))
                    || !FloorVisuals.FloorPaintMap.CanPaint(ctx.Map, dto.Position))
                    return false;

                into.Add(FromDto(dto, ctx));
                return true;
            }

            if (dto.Kind == MapEditorCommandKind.SetFloorDecal)
            {
                if (ctx.Map == null)
                    return false;

                if (!ctx.Map.TryGetTileLocation(TileLayer.Plenum, dto.Position, out ITileLocation plenum)
                    || plenum.IsFullyEmpty())
                    return false;

                into.Add(CreateSetFloorDecal(dto.Position, dto.DecalId, ctx));
                return true;
            }

            if (dto.Kind == MapEditorCommandKind.PlaceSpawnPoint)
            {
                if (ctx.Map == null || ctx.SpawnPoints == null)
                    return false;

                if (!ctx.Map.TryGetTileLocation(TileLayer.Plenum, dto.Position, out ITileLocation plenum)
                    || plenum.IsFullyEmpty())
                    return false;

                if (!MapEditorSpawnCatalog.TryDecode(dto.AssetName, out _, out _, out _))
                    return false;

                into.Add(CreatePlaceSpawnPoint(dto, ctx));
                return true;
            }

            if (dto.Kind == MapEditorCommandKind.PlaceGasMarker)
            {
                if (ctx.Map == null || ctx.GasMarkers == null || !dto.GasMarker.IsValid)
                    return false;

                if (!ctx.Map.TryGetTileLocation(TileLayer.Plenum, dto.GasMarker.Position, out ITileLocation plenum)
                    || plenum.IsFullyEmpty())
                    return false;

                into.Add(CreatePlaceGasMarker(dto.GasMarker, ctx));
                return true;
            }

            into.Add(new PlaceItemCommand(dto.AssetName, dto.Position, dto.Direction, dto.Setup,
                MapEditorPlacementRules.SanitizeItemYaw(dto.Yaw), onSurface: true));
            return true;
        }

        /// <summary>
        /// A tile place, checked against the live map by <see cref="MapEditorPlacementRules"/>. Every place in a gesture is
        /// checked before any of them runs, so a subfloor the object needs is added here, ahead of the object, rather than
        /// sent by the client: the object's own check would fail before the subfloor existed. Both land in the gesture's
        /// one compound, which undoes in reverse, so a single undo takes the object and then its subfloor.
        /// </summary>
        private static bool TryCreatePlaceTileCommands(
            MapEditorCommandDto dto,
            MapEditorCommandContext ctx,
            List<IMapEditorCommand> into)
        {
            if (GlassPanelRules.IsSet(dto.AssetName))
                return TryCreatePlaceSetCommands(dto, ctx, into);

            GenericObjectSo asset = ctx.ResolveAsset(dto.AssetName);
            if (asset is not TileObjectSo tile || ctx.Map == null || ctx.Construction == null)
                return false;

            // Only furniture and machines may turn off the grid; anything else a client sends is placed square.
            dto.Yaw = MapEditorPlacementRules.SanitizeYaw(tile, dto.Yaw);
            PlacementPlan plan = MapEditorPlacementRules.Plan(
                ctx.Map, tile, dto.Position, dto.Direction, dto.ReplaceExisting, dto.AutoSubfloor, dto.Yaw);
            if (!plan.CanPlace)
                return false;

            // A wall painted over the grille clears it first; undo puts it back after the wall comes off.
            if (plan.ClearsGrille)
            {
                Vector3 cell = TileHelper.GetClosestPosition(dto.Position);
                PlacedTileObject grille = MapEditorPlacementRules.GrilleAt(ctx.Map, cell);
                if (grille == null)
                    return false;

                into.Add(new ClearTileCommand(grille.NameString, cell, grille.Direction));
            }

            if (plan.Subfloor.Count > 0)
            {
                if (ctx.ResolveAsset(MapEditorPlacementRules.SubfloorAssetName) is not TileObjectSo subfloor)
                    return false;

                foreach (SubfloorCell cell in plan.Subfloor)
                {
                    into.Add(CreatePlaceTile(new MapEditorCommandDto
                    {
                        Kind = MapEditorCommandKind.PlaceTile,
                        AssetName = subfloor.NameString,
                        Position = cell.Position,
                        Direction = Direction.North,
                        ReplaceExisting = cell.ReplacesGrating,
                    }, ctx));
                }
            }

            dto.ReplaceExisting = plan.Replace;
            into.Add(CreatePlaceTile(dto, ctx));
            return true;
        }

        /// <summary>
        /// A glass + grille set (<see cref="GlassPanelRules.IsSet"/>) is a library entry only: it places the glass, then
        /// the grille under it, in the gesture's one compound. Every plan reads the map before any place runs, so the
        /// grille's own plan would still see a wall the glass is about to replace. Where the glass is placed, the grille
        /// goes in after it on an empty furniture slot instead; the glass's check already refused any furniture but a
        /// grille, and a grille already there stays. Where the glass isn't placed (it is already there, or blocked), the
        /// grille is planned on its own, so the set over its lone glass adds the grille.
        /// </summary>
        private static bool TryCreatePlaceSetCommands(
            MapEditorCommandDto dto,
            MapEditorCommandContext ctx,
            List<IMapEditorCommand> into)
        {
            MapEditorCommandDto glass = dto;
            glass.AssetName = GlassPanelRules.GlassOf(dto.AssetName);
            MapEditorCommandDto grille = dto;
            grille.AssetName = GlassPanelRules.Grille;
            grille.Yaw = 0f;

            if (!TryCreatePlaceTileCommands(glass, ctx, into))
                return TryCreatePlaceTileCommands(grille, ctx, into);

            if (ctx.Map.TryGetTileLocation(TileLayer.FurnitureBase, TileHelper.GetClosestPosition(dto.Position), out ITileLocation furniture)
                && furniture.IsFullyEmpty())
            {
                grille.ReplaceExisting = false;
                into.Add(CreatePlaceTile(grille, ctx));
            }

            return true;
        }

        private static PlaceTileCommand CreatePlaceTile(MapEditorCommandDto dto, MapEditorCommandContext ctx)
        {
            string previousName = null;
            Direction previousDir = Direction.North;
            float previousYaw = 0f;

            // The turn is taken here too, not only where the placement is planned: whatever builds this command, a
            // tile that may not turn is placed square and one that may never gets a NaN.
            GenericObjectSo asset = ctx?.ResolveAsset(dto.AssetName);
            if (dto.ReplaceExisting && ctx?.Map != null
                && asset is TileObjectSo tile
                && ctx.Map.TryGetTileLocation(tile.layer, dto.Position, out ITileLocation location)
                && location.TryGetPlacedObject(out PlacedTileObject placed, dto.Direction)
                && placed != null)
            {
                previousName = placed.NameString;
                previousDir = placed.Direction;
                previousYaw = placed.YawOffset;
            }

            return new PlaceTileCommand(
                dto.AssetName,
                dto.Position,
                dto.Direction,
                dto.ReplaceExisting,
                previousName,
                previousDir,
                dto.Setup,
                MapEditorPlacementRules.SanitizeYaw(asset as TileObjectSo, dto.Yaw),
                previousYaw);
        }

        private static SetFloorDecalCommand CreateSetFloorDecal(
            Vector3 position, ushort decalId, MapEditorCommandContext ctx)
        {
            ushort previous = 0;
            if (ctx?.Map != null && ctx.Map.TryGetFloorDecalId(position, out ushort existing))
                previous = existing;

            return new SetFloorDecalCommand(position, decalId, previous);
        }

        private static IMapEditorCommand CreatePlaceSpawnPoint(
            MapEditorCommandDto dto, MapEditorCommandContext ctx)
        {
            if (string.Equals(dto.AssetName, MapEditorSpawnCatalog.BeaconKey, StringComparison.OrdinalIgnoreCase))
                return new PlacePatrolBeaconCommand(dto.Position, dto.Direction);

            if (string.Equals(dto.AssetName, MapEditorSpawnCatalog.DeliveryKey, StringComparison.OrdinalIgnoreCase))
                return new PlaceDeliveryBeaconCommand(dto.Position, dto.Direction);

            SpawnPointRecord record = MapEditorSpawnCatalog.ToRecord(dto.AssetName, dto.Position, dto.Direction);
            SpawnPointRecord previous = default;
            bool hadPrevious = ctx?.SpawnPoints != null &&
                               ctx.SpawnPoints.TryGetAt(dto.Position, out previous);
            return new PlaceSpawnPointCommand(record, hadPrevious, previous);
        }

        private static PlaceGasMarkerCommand CreatePlaceGasMarker(GasMarkerRecord record, MapEditorCommandContext ctx)
        {
            GasMarkerRecord previous = default;
            bool hadPrevious = ctx?.GasMarkers != null && ctx.GasMarkers.TryGetAt(record.Position, out previous);
            return new PlaceGasMarkerCommand(record, hadPrevious, previous);
        }

        private static ClearGasMarkerCommand CreateClearGasMarker(Vector3 position, MapEditorCommandContext ctx)
        {
            GasMarkerRecord previous = default;
            bool hadPrevious = ctx?.GasMarkers != null && ctx.GasMarkers.TryGetAt(position, out previous);
            return new ClearGasMarkerCommand(position, hadPrevious, previous);
        }

        private static IMapEditorCommand CreateClearSpawnPoint(
            Vector3 position, MapEditorCommandContext ctx)
        {
            SpawnPointRecord previous = default;
            bool hadPrevious = ctx?.SpawnPoints != null &&
                               ctx.SpawnPoints.TryGetAt(position, out previous);
            if (hadPrevious && PatrolBeaconRoute.IsBeacon(previous))
                return new RemovePatrolBeaconCommand(position);

            return new ClearSpawnPointCommand(position, hadPrevious, previous);
        }
    }
}
