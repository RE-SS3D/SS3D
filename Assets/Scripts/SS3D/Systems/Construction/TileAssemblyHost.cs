using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Assembly;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Lightweight <see cref="ITileAssemblyHost"/> adapter over a placed tile object (wall, window, girder,
    /// floor, plating) or an empty cell (hull hole). Feeds tile/cell states into the unified
    /// <see cref="AssemblyEngine"/> and <see cref="AssemblyStepInteraction"/> without adding a per-tile component.
    /// </summary>
    public sealed class TileAssemblyHost : ITileAssemblyHost
    {
        private readonly string _node;
        private readonly PlacedTileObject _placed;
        /// <summary>The cell's middle in its map's own coordinates.</summary>
        private readonly Vector3 _cell;
        private readonly TileMap _explicitMap;
        private readonly Func<TileCoord, TileLayer, bool> _explicitHasWreckage;
        private readonly bool _checkStation;

        /// <summary>Who builds and where they clicked: they decide which way some steps turn what they place.</summary>
        private readonly Transform _builder;
        private readonly Vector3? _clicked;

        public TileAssemblyHost(string node, PlacedTileObject placed, TileMap explicitMap = null,
            Func<TileCoord, TileLayer, bool> explicitHasWreckage = null, InteractionEvent use = null)
        {
            _builder = AssemblyNearby.BodyOf(use?.Source);
            _clicked = use is { HasPoint: true } ? use.Point : null;
            _node = node;
            _placed = placed;
            _cell = placed != null ? ConstructionApply.GridWorld(placed) : Vector3.zero;
            _explicitMap = explicitMap;
            _explicitHasWreckage = explicitHasWreckage;
            _checkStation = false;
        }

        private TileAssemblyHost(string node, Vector3 cell, TileMap explicitMap,
            Func<TileCoord, TileLayer, bool> explicitHasWreckage, bool checkStation)
        {
            _node = node;
            _placed = null;
            _cell = cell;
            _explicitMap = explicitMap;
            _explicitHasWreckage = explicitHasWreckage;
            _checkStation = checkStation;
        }

        public static TileAssemblyHost ForCell(string node, Vector3 cell, TileMap map,
            Func<TileCoord, TileLayer, bool> hasWreckage = null, bool checkStation = true) =>
            new(node, cell, map, hasWreckage, checkStation);

        public PlacedTileObject Target => _placed;

        public string Node => _node;

        public string BoardAssetName => string.Empty;

        public bool Anchored => true;

        public bool PanelOpen => false;

        public bool IsIntact => _placed != null
            && !ConstructionObjectRules.IsDamaged(_placed)
            && !WallPanels.IsPanelled(_placed);

        public bool IsReinforced => _placed != null && _placed.tileObjectSO != null && _placed.tileObjectSO.reinforced;

        public bool HasMechanism => _placed != null && StructuralMaterials.HasMechanism(_placed.tileObjectSO);

        public bool IsStorageEmpty => true;

        public Vector3 Position => _placed != null ? _placed.transform.position : _explicitMap != null ? _explicitMap.Frame.ToWorld(_cell) : _cell;

        public Item HostItem => null;

        public bool IsInHandsOf(IInteractionSource source) => false;

        public int GetStoredCount(string assetName) => 0;

        public bool CanStore(string assetName, int count) => false;

        public bool TryStore(string assetName, int count, IAssemblyInput input) => false;

        public void Release(string assetName, int count, Vector3? toward)
        {
        }

        public void SetNode(string node, string boardAssetName)
        {
        }

        public bool TryDryRunReplace(string resultAssetName) => false;

        public bool TryReplace(string resultAssetName) => false;

        public bool TryTeardown(AssemblyBoardRecipe board, Vector3? toward) => false;

        public bool CanApplyTileStep(AssemblyStepRule step, AssemblyInputInfo input)
        {
            if (step == null)
            {
                return false;
            }

            if (step.IsCellAction)
            {
                TileMap map = ResolveMap(out Func<TileCoord, TileLayer, bool> hasWreckage);
                if (map == null)
                {
                    return false;
                }

                TileObjectSo result = ResolveResultAsset(step, input.AssetName);
                return ConstructionCellRules.Validate(map, step, _cell, result, _checkStation, hasWreckage) == null;
            }

            if (_placed == null || _placed.tileObjectSO == null)
            {
                return false;
            }

            if (!ConstructionApply.TryResolveFacing(step, _placed, _builder, _clicked, out Direction facing))
            {
                return false;
            }

            if (step.ActsOnCell)
            {
                return ConstructionObjectRules.Matches(step, _placed, _explicitMap, _explicitHasWreckage)
                    && ConstructionObjectRules.CellFailure(step, _placed, _explicitMap, _explicitHasWreckage, facing) == null;
            }

            if (step.Facing == AssemblyFacing.WallFace)
            {
                TileMap map = ResolveMap(out _);
                TileObjectSo hung = ResolveResultAsset(step, input.AssetName);
                return map != null && hung != null && ConstructionObjectRules.IsWallFace(_placed)
                    && map.EvaluateBuild(hung, _cell, facing, replaceExisting: false).Length == 0;
            }

            return ConstructionObjectRules.Matches(step, _placed, _explicitMap, _explicitHasWreckage);
        }

        public bool TryPlaceTile(AssemblyStepRule step, IAssemblyInput input, Hand actorHand)
        {
            if (step == null)
            {
                return false;
            }

            if (step.IsCellAction)
            {
                TileMap map = ResolveMap(out _);
                if (map == null)
                {
                    return false;
                }

                TileObjectSo result = ResolveResultAsset(step, input?.Info.AssetName);
                return ConstructionApply.TryApplyCell(step, ConstructionCellRules.CoordOf(map, _cell), result, input?.HeldItem, actorHand);
            }

            if (_placed == null || RefusalOf(step) != null
                || !ConstructionApply.TryResolveFacing(step, _placed, _builder, _clicked, out Direction facing)
                || !ConstructionApply.TryApplyObject(step, _placed, input?.HeldItem, actorHand, facing))
            {
                return false;
            }

            PlacementRuleOf(step)?.ServerBuiltOn(_placed, _builder);
            return true;
        }

        public string RefusalOf(AssemblyStepRule step) =>
            _placed == null || _builder == null ? null : PlacementRuleOf(step)?.RefusalOn(_placed, _builder);

        public bool TryReplaceTile(AssemblyStepRule step, IAssemblyInput input, Hand actorHand) =>
            _placed != null && ConstructionApply.TryApplyObject(step, _placed, input?.HeldItem, actorHand);

        public bool TryRemoveTile(AssemblyStepRule step, Hand actorHand) =>
            _placed != null && ConstructionApply.TryApplyObject(step, _placed, null, actorHand);

        public bool TryRepairTile(AssemblyStepRule step) =>
            _placed != null && ConstructionApply.TryApplyObject(step, _placed, null, null);

        public bool TryClearWreckage(AssemblyStepRule step, Hand actorHand) =>
            _placed != null && ConstructionApply.TryApplyObject(step, _placed, null, actorHand);

        /// <summary>
        /// Collects the assembly graph nodes that <paramref name="placed"/> currently presents (a floor tile
        /// can simultaneously be <see cref="AssemblyNodes.FloorTurf"/>, <see cref="AssemblyNodes.ClearFloor"/>,
        /// and <see cref="AssemblyNodes.Wreckage"/>). Machine frames and teardown hosts manage their own nodes.
        /// </summary>
        public static void CollectNodes(PlacedTileObject placed, TileMap map,
            Func<TileCoord, TileLayer, bool> hasWreckage, List<string> into)
        {
            into.Clear();
            if (placed == null || placed.tileObjectSO == null)
            {
                return;
            }

            Vector3 cell = ConstructionApply.GridWorld(placed);

            if (placed.Layer == TileLayer.Plenum && placed.GenericType == TileObjectGenericType.Plenum)
            {
                if (ConstructionObjectRules.IsDamaged(placed))
                {
                    into.Add(AssemblyNodes.DamagedPlenum);
                }

                if (placed.NameString.Contains(ConstructionNames.Plenum) && map != null)
                {
                    if (ConstructionCellRules.MatchesNode(map, AssemblyNodes.BarePlating, cell, hasWreckage))
                    {
                        into.Add(AssemblyNodes.BarePlating);
                    }

                    if (ConstructionCellRules.MatchesNode(map, AssemblyNodes.ClearFloor, cell, hasWreckage))
                    {
                        into.Add(AssemblyNodes.ClearFloor);
                    }

                    if (ConstructionCellRules.MatchesNode(map, AssemblyNodes.Wreckage, cell, hasWreckage))
                    {
                        into.Add(AssemblyNodes.Wreckage);
                    }
                }

                return;
            }

            if (placed.Layer == TileLayer.Turf && placed.GenericType == TileObjectGenericType.Floor)
            {
                if (ConstructionFloorTiles.IsPryable(placed.NameString))
                {
                    into.Add(AssemblyNodes.FloorTurf);
                }
                else if (placed.NameString == AssemblyNames.ReinforcedFloor)
                {
                    into.Add(AssemblyNodes.ReinforcedFloor);
                }

                if (map != null)
                {
                    if (ConstructionCellRules.MatchesNode(map, AssemblyNodes.ClearFloor, cell, hasWreckage))
                    {
                        into.Add(AssemblyNodes.ClearFloor);
                    }

                    if (ConstructionCellRules.MatchesNode(map, AssemblyNodes.Wreckage, cell, hasWreckage))
                    {
                        into.Add(AssemblyNodes.Wreckage);
                    }
                }

                return;
            }

            if (placed.Layer == TileLayer.Turf && placed.GenericType == TileObjectGenericType.Wall)
            {
                if (ConstructionObjectRules.IsDamaged(placed))
                {
                    into.Add(AssemblyNodes.DamagedStructure);
                }

                if (ConstructionObjectRules.IsWallFace(placed))
                {
                    into.Add(AssemblyNodes.WallFace);
                }

                string classic = ExperimentalWallRules.ClassicFor(placed.NameString);
                if (!string.IsNullOrEmpty(classic))
                {
                    into.Add(classic);
                }
            }
        }

        private TileMap ResolveMap(out Func<TileCoord, TileLayer, bool> hasWreckage)
        {
            if (_explicitMap != null)
            {
                hasWreckage = _explicitHasWreckage;
                return _explicitMap;
            }

            if (UnityEngine.Application.isPlaying && SubSystems.TryGet(out TileSubSystem tiles))
            {
                hasWreckage = tiles.HasWreckage;
                return TileMaps.MapOf(_placed);
            }

            hasWreckage = null;
            return null;
        }

        private static IPlacementRule PlacementRuleOf(AssemblyStepRule step) =>
            ConstructionObjectRules.PlacementRuleOf(ResolveResultAsset(step, null));

        private static TileObjectSo ResolveResultAsset(AssemblyStepRule step, string heldItemName)
        {
            if (!UnityEngine.Application.isPlaying || !SubSystems.TryGet(out TileSubSystem tiles))
            {
                return null;
            }

            string resultName = ConstructionApply.ResultNameFor(step, heldItemName, tiles);
            return string.IsNullOrEmpty(resultName) ? null : tiles.GetAsset(resultName) as TileObjectSo;
        }
    }
}
