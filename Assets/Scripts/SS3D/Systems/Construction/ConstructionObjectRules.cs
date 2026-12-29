using System;
using SS3D.Core;
using SS3D.Data;
using SS3D.Systems.Assembly;
using SS3D.Systems.Construction.Posters;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Which placed tile objects a tile step in <see cref="AssemblyRecipes"/> acts on. Shared by
    /// <see cref="TileAssemblyHost"/>, hover outlines, <c>CanInteract</c> and server completion checks.
    /// </summary>
    public static class ConstructionObjectRules
    {
        /// <summary>Damaged or Cracked; for a glazed dual-grid window, its glass or its frame (<see cref="WindowFrameIntegrity"/>).</summary>
        public static bool IsDamaged(PlacedTileObject placed) =>
            placed.IntegrityStage is StructuralIntegrityStage.Damaged or StructuralIntegrityStage.Cracked
            || (placed.TryGetComponent(out WindowFrameIntegrity frame)
                && frame.Stage is StructuralIntegrityStage.Damaged or StructuralIntegrityStage.Cracked);

        /// <summary>The rule of its own the prefab of <paramref name="result"/> has for where it goes; null for most things.</summary>
        internal static IPlacementRule PlacementRuleOf(TileObjectSo result)
        {
            GameObject prefab = result != null ? Assets.Get<GameObject>(result.PrefabAsset) : null;
            return prefab != null && prefab.TryGetComponent(out IPlacementRule rule) ? rule : null;
        }

        /// <summary>Whether <paramref name="placed"/> is the kind of object <paramref name="rule"/> acts on.</summary>
        /// <remarks>Cell steps (<see cref="AssemblyStepRule.ActsOnCell"/>) read the object's own map (<see cref="TileMaps.MapOf"/>).</remarks>
        public static bool Matches(AssemblyStepRule rule, PlacedTileObject placed)
        {
            if (rule != null && rule.ActsOnCell)
            {
                TileSubSystem tiles = ResolveTiles();
                return Matches(rule, placed, tiles != null ? TileMaps.MapOf(placed) : null, tiles != null ? tiles.HasWreckage : null);
            }

            return Matches(rule, placed, null, null);
        }

        /// <summary><see cref="Matches(AssemblyStepRule, PlacedTileObject)"/> against an explicit map (EditMode tests).</summary>
        public static bool Matches(AssemblyStepRule rule, PlacedTileObject placed, TileMap map,
            Func<TileCoord, TileLayer, bool> hasWreckage)
        {
            if (rule == null || rule.IsCellAction || placed == null || placed.tileObjectSO == null)
            {
                return false;
            }

            if (rule.ActsOnCell)
            {
                TileMap resolvedMap = map;
                Func<TileCoord, TileLayer, bool> resolvedWreckage = hasWreckage;
                if (resolvedMap == null)
                {
                    TileSubSystem tiles = ResolveTiles();
                    resolvedMap = tiles != null ? TileMaps.MapOf(placed) : null;
                    resolvedWreckage ??= tiles != null ? tiles.HasWreckage : null;
                }

                return IsCellHost(rule, placed)
                    && ConstructionCellRules.Matches(resolvedMap, rule, ConstructionApply.GridWorld(placed), resolvedWreckage);
            }

            // What goes up on a wall is on its own layer, not the wall's.
            if (rule.FromNode == AssemblyNodes.WallFace)
            {
                return IsWallFace(placed);
            }

            if (placed.Layer != rule.Layer)
            {
                return false;
            }

            return rule.FromNode switch
            {
                // Only floors with a tile item to hand back (D17); grass or carpet would just vanish.
                AssemblyNodes.FloorTurf => placed.GenericType == TileObjectGenericType.Floor
                    && ConstructionFloorTiles.IsPryable(placed.NameString),
                AssemblyNodes.DamagedPlenum => placed.GenericType == TileObjectGenericType.Plenum && IsDamaged(placed),
                AssemblyNodes.DamagedStructure => placed.GenericType == TileObjectGenericType.Wall && IsDamaged(placed),
                // Machine frames handle their own nodes via FrameAssembly.
                AssemblyNodes.FrameEmpty or AssemblyNodes.FrameWired or AssemblyNodes.FrameBoarded
                    or AssemblyNodes.MachineFinished => false,
                // Deconstruction runs from Intact only, and only once the wall's panelling is pried off. A dual-grid
                // wall or window answers to its classic name (ExperimentalWallRules.ClassicFor).
                _ => ExperimentalWallRules.ClassicFor(placed.NameString) == rule.FromNode
                    && (!rule.RequiresIntact || (!IsDamaged(placed) && !WallPanels.IsPanelled(placed)))
                    && (!rule.RefusesReinforced || !placed.tileObjectSO.reinforced),
            };
        }

        /// <summary>A finished wall, on whose faces things can hang.</summary>
        public static bool IsWallFace(PlacedTileObject placed) => placed != null && placed.Layer == TileLayer.Turf
            && PosterHangRules.IsFinishedWall(placed.GenericType, placed.NameString);

        /// <summary>
        /// Why a matched cell step cannot run on <paramref name="placed"/>'s cell (wreckage in the way,
        /// furniture), or null when it can. Object steps that are not cell steps always pass.
        /// </summary>
        public static string CellFailure(AssemblyStepRule rule, PlacedTileObject placed, TileMap explicitMap = null,
            Func<TileCoord, TileLayer, bool> explicitHasWreckage = null, Direction facing = Direction.North)
        {
            if (rule == null || !rule.ActsOnCell || placed == null)
            {
                return null;
            }

            TileSubSystem tiles = ResolveTiles();
            TileMap map = explicitMap != null ? explicitMap : (tiles != null ? TileMaps.MapOf(placed) : null);
            Func<TileCoord, TileLayer, bool> hasWreckage = explicitHasWreckage ?? (tiles != null ? tiles.HasWreckage : null);
            if (map == null)
            {
                return "No map";
            }

            string resultName = ConstructionApply.ResultNameFor(rule, (string)null, tiles);
            TileObjectSo result = tiles != null && !string.IsNullOrEmpty(resultName) ? tiles.GetAsset(resultName) as TileObjectSo : null;
            return ConstructionCellRules.Validate(map, rule, ConstructionApply.GridWorld(placed), result,
                checkStation: false, hasWreckage, facing);
        }

        /// <summary>
        /// The hovered object a cell step is offered on: the plating for a floor tile or wreckage, the floor
        /// tile or bare plating for a girder or machine frame.
        /// </summary>
        private static bool IsCellHost(AssemblyStepRule rule, PlacedTileObject placed)
        {
            bool plating = placed.Layer == TileLayer.Plenum && placed.GenericType == TileObjectGenericType.Plenum
                && placed.NameString.Contains(ConstructionNames.Plenum);
            bool floor = placed.Layer == TileLayer.Turf && placed.GenericType == TileObjectGenericType.Floor;

            return rule.FromNode switch
            {
                AssemblyNodes.BarePlating => plating,
                AssemblyNodes.ClearFloor or AssemblyNodes.Wreckage => plating || floor,
                _ => false,
            };
        }

        private static TileSubSystem ResolveTiles() =>
            UnityEngine.Application.isPlaying && SubSystems.TryGet(out TileSubSystem tiles) ? tiles : null;
    }
}
