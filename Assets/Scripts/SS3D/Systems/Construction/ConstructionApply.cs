using SS3D.Core;
using SS3D.Data.Persistence;
using SS3D.Systems.Assembly;
using SS3D.Systems.Construction.Posters;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Construction
{
    /// <summary>A placed object that acts on whoever set it down by hand (a live cable shocks them).</summary>
    public interface IHandPlaced
    {
        /// <summary>Server: <paramref name="body"/> just finished the step that placed this.</summary>
        void ServerPlacedBy(Entity body);
    }

    /// <summary>
    /// Server-side tile mutation helpers invoked by <see cref="TileAssemblyHost"/> via <see cref="AssemblyEngine"/>:
    /// applies the tile outcome and hands back returns. Material spending and completion audio are handled by
    /// <see cref="AssemblyEngine"/> and <see cref="AssemblyStepInteraction"/> (nothing is spent when placement fails).
    /// </summary>
    public static class ConstructionApply
    {
        /// <summary>Applies a cell action at <paramref name="cell"/>, facing <paramref name="direction"/> of its map.</summary>
        public static bool TryApplyCell(AssemblyStepRule rule, TileCoord cell, TileObjectSo result, Item item, Hand hand,
            Direction direction = Direction.North)
        {
            if (rule == null || !SubSystems.TryGet(out TileSubSystem tiles) || tiles.Construction == null)
            {
                return false;
            }

            TileMap map = TileMaps.MapWithId(cell.MapId);
            Vector3 grid = new(cell.Grid.x, 0f, cell.Grid.y);
            switch (rule.Outcome)
            {
                case AssemblyOutcomeKind.PlaceTile:
                {
                    if (result == null || map == null)
                    {
                        return false;
                    }

                    bool replace = ConstructionCellRules.ReplacesExisting(map, rule, grid);
                    using (tiles.KeepWreckage())
                    {
                        PlaceResult placed = tiles.Construction.On(cell.MapId).TryPlaceTile(result, grid, direction, replace);
                        if (!placed.Success)
                        {
                            return false;
                        }

                        ContainerStartingContents.ServerLeaveOut(placed.Instance);
                    }

                    break;
                }
                case AssemblyOutcomeKind.ClearWreckage:
                {
                    if (map == null || !tiles.RemoveWreckage(cell, TileLayer.Turf))
                    {
                        return false;
                    }

                    break;
                }
                default:
                    return false;
            }

            GiveReturns(rule.ReturnAssetName, rule.ReturnCount, hand, TileMaps.CentreOf(cell));
            return true;
        }

        /// <summary>
        /// Applies a tile step on <paramref name="target"/>. Re-checks the target first. <paramref name="facing"/> is which way
        /// a placed result is turned.
        /// </summary>
        public static bool TryApplyObject(AssemblyStepRule rule, PlacedTileObject target, Item item, Hand hand,
            Direction facing = Direction.North)
        {
            if (rule == null || target == null || !ConstructionObjectRules.Matches(rule, target)
                || !SubSystems.TryGet(out TileSubSystem tiles) || tiles.Construction == null)
            {
                return false;
            }

            Vector3 grid = GridWorld(target);
            IConstructionService construction = tiles.Construction.On(target.MapId);

            // "Construct girder" on a floor tile, "Build machine frame", "Clear wreckage" on plating: the outcome lands on the cell.
            if (rule.ActsOnCell || rule.FromNode == AssemblyNodes.WallFace)
            {
                string resultName = ResultNameFor(rule, item, tiles);
                TileObjectSo result = string.IsNullOrEmpty(resultName) ? null : tiles.GetAsset(resultName) as TileObjectSo;
                return TryApplyCell(rule, new TileCoord(target.MapId, target.WorldOrigin), result, item, hand, facing);
            }

            bool cracked = target.IntegrityStage == StructuralIntegrityStage.Cracked;
            string returnName = ReturnNameFor(rule, target);
            // A loose object that was pulled away still clears at its registered cell, but returns drop where it stands.
            Vector3 dropWorld = target.transform.position;

            switch (rule.Outcome)
            {
                case AssemblyOutcomeKind.RepairTile:
                    Repair(target, TileMaps.NotifyTileStateChanged);
                    break;
                case AssemblyOutcomeKind.RemoveTile:
                {
                    if (!construction.TryClearTile(grid, rule.Layer, target.Direction).Success)
                    {
                        return false;
                    }

                    break;
                }
                case AssemblyOutcomeKind.ReplaceTile:
                {
                    // A stage step swaps the tile (D1): identity syncs, saves and reaches late joiners.
                    if (tiles.GetAsset(ResultNameFor(rule, item, tiles)) is not TileObjectSo next)
                    {
                        return false;
                    }

                    // The wall's setup goes with it: a glazed frame keeps its panelling. Steps that would drop a
                    // setup the next stage can't hold (a panelled wall to a girder) refuse panelled walls instead.
                    SavedSetupEntry[] setup = ObjectSetup.Capture(target.gameObject);
                    using (tiles.KeepWreckage())
                    {
                        if (!construction.TryPlaceTile(next, grid, target.Direction, replaceExisting: true,
                                setup: setup).Success)
                        {
                            return false;
                        }
                    }

                    break;
                }
                default:
                    return false;
            }

            if (!(cracked && rule.NoReturnWhenCracked))
            {
                GiveReturns(returnName, rule.ReturnCount, hand, dropWorld);
            }

            return true;
        }

        /// <summary>
        /// Weld repair (structural plan Phase 6): straight back to Intact at full integrity. The presenter
        /// clears the stage overlays from <see cref="PlacedTileObject.ServerSetIntegrity"/>; a Cracked wall
        /// leaked, so <paramref name="notifyStateChanged"/> lets atmos and occupancy see it sealed again.
        /// </summary>
        public static void Repair(PlacedTileObject target, System.Action<TileCoord> notifyStateChanged)
        {
            StructuralIntegrityStage previous = target.IntegrityStage;
            target.ServerSetIntegrity(StructuralIntegrityRules.ResolveMaxIntegrity(target.tileObjectSO),
                StructuralIntegrityStage.Intact);

            // A glazed window's frame is welded back with its glass.
            if (target.TryGetComponent(out WindowFrameIntegrity frame))
            {
                frame.ServerSet(frame.MaxIntegrity, StructuralIntegrityStage.Intact);
            }

            if (target.Layer == TileLayer.Turf && StructuralIntegrityRules.LeaksAtmosphere(previous))
            {
                notifyStateChanged?.Invoke(new TileCoord(target.MapId, target.WorldOrigin));
            }
        }

        /// <summary>
        /// Hands back what a step returns (a pried tile, pulled sheets): into a free or matching hand,
        /// else onto the floor at <paramref name="world"/>. Salvage sets its count explicitly (D12).
        /// </summary>
        public static void GiveReturns(string itemName, int count, Hand hand, Vector3 world) =>
            AssemblyItemSpawner.GiveOrDrop(itemName, count, hand, world);

        /// <summary>Server: the way back from <see cref="ConstructionStep.LayCable"/>: snips <paramref name="cable"/> out and hands its length back. False when it is already gone.</summary>
        public static bool ServerTakeUpCable(PlacedTileObject cable, Hand hand)
        {
            Vector3 grid = GridWorld(cable);
            TileMap map = TileMaps.MapOf(cable);
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.Construction == null || map == null
                // A cut cable lives to the end of the frame, and clearing an empty layer succeeds: two cuts would hand back two lengths.
                || !map.TryGetTileLocation(cable.Layer, grid, out ITileLocation location)
                || !location.TryGetPlacedObject(out PlacedTileObject laid) || laid != cable
                || !tiles.Construction.On(cable.MapId).TryClearTile(grid, cable.Layer, cable.Direction).Success)
            {
                return false;
            }

            Vector3 world = TileMaps.CentreOf(cable);
            GiveReturns(AssemblyNames.ElectricalCable, 1, hand, world);
            AssemblyToolAudio.ServerPlayWirecutters(world);
            return true;
        }

        /// <summary>
        /// The tile a step places: the floor matching the held tile item, else the rule's result in the current map's wall
        /// set (<see cref="ResultNameOnMap"/>).
        /// </summary>
        public static string ResultNameFor(AssemblyStepRule rule, Item item, TileSubSystem tiles)
        {
            string itemName = item != null && item.Asset != null && tiles != null
                ? tiles.GetAsset(item.Asset)?.NameString
                : null;
            return ResultNameFor(rule, itemName, tiles);
        }

        public static string ResultNameFor(AssemblyStepRule rule, string itemName, TileSubSystem tiles)
        {
            if (rule == null)
            {
                return null;
            }

            if (rule.Requirement == AssemblyRequirementKind.FloorTile && !string.IsNullOrEmpty(itemName))
            {
                return ConstructionFloorTiles.TurfFor(itemName);
            }

            return ResultNameOnMap(rule, tiles != null && tiles.HasMapTag(ExperimentalWallRules.MapTag));
        }

        /// <summary>
        /// The rule's result on a map with or without the experimental walls tag. The ladder names the classic wall and
        /// window; a tagged map refuses those (<c>WallSetNotForThisMap</c>), so it builds their dual-grid counterparts
        /// instead (<see cref="ExperimentalWallRules.ForMap"/>).
        /// </summary>
        public static string ResultNameOnMap(AssemblyStepRule rule, bool experimentalWallsMap) =>
            ExperimentalWallRules.ForMap(rule.ResultAssetName, experimentalWallsMap);

        /// <summary>What a step hands back: the tile matching the pried floor (none for dirt or carpet), else the rule's item.</summary>
        public static string ReturnNameFor(AssemblyStepRule rule, PlacedTileObject target)
        {
            if (rule == null)
            {
                return string.Empty;
            }

            if (rule.FromNode == AssemblyNodes.FloorTurf)
            {
                return target != null ? ConstructionFloorTiles.ItemFor(target.NameString) ?? string.Empty : string.Empty;
            }

            return rule.ReturnAssetName;
        }

        /// <summary>Its tile's middle in its own map's coordinates (<see cref="TileMaps.CentreOf(PlacedTileObject)"/> is where that lies).</summary>
        public static Vector3 GridWorld(PlacedTileObject placed) => new(placed.WorldOrigin.x, 0f, placed.WorldOrigin.y);

        /// <summary>Cardinal direction from <paramref name="fromCell"/> facing toward the builder (+Z North, +X East).</summary>
        public static Direction FacingTowards(Vector3 fromCell, Vector3 builderPosition, Vector3 builderForward)
        {
            Vector3 toBuilder = builderPosition - fromCell;
            toBuilder.y = 0f;
            if (toBuilder.sqrMagnitude < 1e-4f)
            {
                toBuilder = -builderForward;
                toBuilder.y = 0f;
            }

            if (toBuilder.sqrMagnitude < 1e-4f)
            {
                return Direction.North;
            }

            if (Mathf.Abs(toBuilder.x) > Mathf.Abs(toBuilder.z))
            {
                return toBuilder.x >= 0f ? Direction.East : Direction.West;
            }

            return toBuilder.z >= 0f ? Direction.North : Direction.South;
        }

        /// <summary>
        /// Which way <paramref name="rule"/> turns what it places on <paramref name="target"/>'s tile, on that tile's own map.
        /// False when it can't be placed from there: a wall face the builder doesn't stand straight in front of.
        /// </summary>
        /// <param name="body">The builder's body; null for none.</param>
        /// <param name="clicked">Where they clicked, in the world; null when that isn't known.</param>
        public static bool TryResolveFacing(AssemblyStepRule rule, PlacedTileObject target, Transform body, Vector3? clicked,
            out Direction facing)
        {
            facing = Direction.North;
            if (rule == null || target == null || rule.Facing == AssemblyFacing.North)
            {
                return true;
            }

            if (body == null)
            {
                return rule.Facing != AssemblyFacing.WallFace;
            }

            MapFrame frame = TileMaps.FrameOf(target.MapId);
            Vector3 cell = GridWorld(target);
            if (rule.Facing == AssemblyFacing.WallFace)
            {
                return PosterHangRules.TryFaceFor(target.WorldOrigin,
                    TileRelocation.CellAt(TileMaps.MapOf(target), body.position), out facing);
            }

            if (rule.Facing == AssemblyFacing.ClickedSide && clicked.HasValue)
            {
                facing = SideNearest(cell, frame.ToMap(clicked.Value));
                return true;
            }

            facing = FacingTowards(cell, frame.ToMap(body.position), frame.DirectionToMap(body.forward));
            return true;
        }

        /// <summary>The way the result of <paramref name="rule"/> will face on <paramref name="target"/>'s own map, for its ghost.</summary>
        public static Direction PlacedDirection(AssemblyStepRule rule, PlacedTileObject target, Transform body, Vector3? pointed) =>
            !rule.ActsOnCell && rule.Facing != AssemblyFacing.WallFace ? target.Direction
            : TryResolveFacing(rule, target, body, pointed, out Direction facing) ? facing : Direction.North;

        /// <summary>The side of <paramref name="cell"/> that <paramref name="point"/> lies nearest.</summary>
        public static Direction SideNearest(Vector3 cell, Vector3 point) => FacingTowards(cell, point, Vector3.back);
    }
}
