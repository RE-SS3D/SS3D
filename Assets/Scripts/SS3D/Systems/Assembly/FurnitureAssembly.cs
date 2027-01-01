#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using FishNet;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Reusable <see cref="ITileAssemblyHost"/> for ordinary furniture and intermediate furniture frames
    /// (tables, table frames, chairs, lockers, booths). Reads identity from <see cref="PlacedTileObject"/>,
    /// anchoring from <see cref="FloorBolts"/>, open/lock state from <see cref="Locker"/>, and container
    /// emptiness from owned <see cref="AttachedContainer"/>s so every furniture type shares one host
    /// without bespoke per-object assembly components.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlacedTileObject))]
    public sealed class FurnitureAssembly : MonoBehaviour, IInteractionTarget, ITileAssemblyHost, IExamineContentProvider
    {
        private static readonly List<AssemblyStepRule> StepsScratch = new(4);

        [RoundScoped]
        private static readonly List<Item> SceneItemsScratch = new(32);

        private const float SurfacePaddingXZ = 0.04f;
        private const float SurfaceMinHeightAboveBottom = 0.35f;
        private const float SurfaceMaxHeightAboveTop = 0.45f;

        [Tooltip("Optional graph node override; when empty, uses PlacedTileObject.NameString.")]
        [SerializeField] private string _nodeOverride = string.Empty;

        [Tooltip("When true, refuses replacing or dismantling while loose items rest on this furniture's surface, or someone stands on it (tables).")]
        [SerializeField] private bool _checkSurfaceClutter;

        private PlacedTileObject _placed;
        private FloorBolts _bolts;
        private Locker _locker;
        private AttachedContainer[] _containers;

        public string Node
        {
            get
            {
                if (!string.IsNullOrEmpty(_nodeOverride))
                {
                    return _nodeOverride;
                }

                if (_placed == null)
                {
                    _placed = GetComponent<PlacedTileObject>();
                }

                return _placed != null && _placed.tileObjectSO != null ? _placed.NameString : name;
            }
        }

        public string BoardAssetName => string.Empty;

        public bool Anchored => _bolts != null && _bolts.Anchored;

        public bool PanelOpen => false;

        public bool IsOpen => _locker == null || _locker.IsOpen.Value;

        public bool IsLocked => _locker != null && _locker.IsLocked.Value;

        public bool IsStorageEmpty
        {
            get
            {
                // Someone shut in it would be left standing in its place.
                if (_locker != null && _locker.People != null && !_locker.People.IsEmpty)
                {
                    return false;
                }

                EnsureContainers();
                for (int i = 0; i < _containers.Length; i++)
                {
                    AttachedContainer container = _containers[i];
                    if (container == null || container.GetComponentInParent<Item>(true) != null)
                    {
                        continue;
                    }

                    if (!container.Empty)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        public bool IsSurfaceClear => !_checkSurfaceClutter || !(HasLooseItemOnSurface() || HasMachineOnTop() || (TryGetComponent(out Climbable climbable) && climbable.HasBodyOnTop));

        public Vector3 Position => transform.position;

        public Item HostItem => null;

        private void Awake()
        {
            _placed = GetComponent<PlacedTileObject>();
            _bolts = GetComponent<FloorBolts>();
            _locker = GetComponent<Locker>();
            EnsureContainers();
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            AssemblyStepInteraction.CreateForHost(this, StepsScratch);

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

        public bool TryDryRunReplace(string resultAssetName)
        {
            if (_placed == null || string.IsNullOrEmpty(resultAssetName))
            {
                return false;
            }

            TileMap map = TileMaps.MapOf(_placed);
            if (!SubSystems.TryGet(out TileSubSystem tiles) || map == null || tiles.Construction == null)
            {
                return false;
            }

            if (tiles.GetAsset(resultAssetName) is not TileObjectSo nextSo)
            {
                return false;
            }

            Vector3 world = GridWorld(_placed);
            return map.EvaluateBuild(nextSo, world, _placed.Direction, replaceExisting: true).Length == 0;
        }

        public bool TryReplace(string resultAssetName) => false;

        public bool TryTeardown(AssemblyBoardRecipe board, Vector3? toward) => false;

        public bool CanApplyTileStep(AssemblyStepRule step, AssemblyInputInfo input)
        {
            if (step == null || _placed == null)
            {
                return false;
            }

            return step.Outcome switch
            {
                AssemblyOutcomeKind.ReplaceTile => TryDryRunReplace(step.ResultAssetName),
                AssemblyOutcomeKind.RemoveTile => SubSystems.TryGet(out TileSubSystem tiles) && tiles.Construction != null,
                _ => false,
            };
        }

        public bool TryPlaceTile(AssemblyStepRule step, IAssemblyInput input, Hand actorHand) => false;

        public bool TryReplaceTile(AssemblyStepRule step, IAssemblyInput input, Hand actorHand)
        {
            if (step == null || _placed == null || !InstanceFinder.IsServerStarted
                || !TryDryRunReplace(step.ResultAssetName))
            {
                return false;
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.Construction == null
                || tiles.GetAsset(step.ResultAssetName) is not TileObjectSo nextSo)
            {
                return false;
            }

            Vector3 world = GridWorld(_placed);
            Direction direction = _placed.Direction;
            float yaw = _placed.YawOffset;
            Vector3 dropPosition = transform.position;

            PlaceResult placed = tiles.Construction.On(_placed.MapId).TryPlaceTile(nextSo, world, direction, replaceExisting: true, yaw: yaw);
            if (!placed.Success)
            {
                return false;
            }

            ContainerStartingContents.ServerLeaveOut(placed.Instance);
            GiveReturns(step, actorHand, dropPosition);
            return true;
        }

        public bool TryRemoveTile(AssemblyStepRule step, Hand actorHand)
        {
            if (step == null || _placed == null || !InstanceFinder.IsServerStarted)
            {
                return false;
            }

            if (step.RequiresEmptyStorage && !IsStorageEmpty)
            {
                return false;
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.Construction == null)
            {
                return false;
            }

            Vector3 world = GridWorld(_placed);
            Vector3 dropPosition = DropSpot();
            bool givesNothing = step.NoReturnWhenCracked && _placed.IntegrityStage == StructuralIntegrityStage.Cracked;
            if (!tiles.Construction.On(_placed.MapId).TryClearTile(world, step.Layer, _placed.Direction).Success)
            {
                return false;
            }

            if (!givesNothing)
            {
                GiveReturns(step, actorHand, dropPosition);
            }

            return true;
        }

        /// <summary>Where its materials land: on it, or for a thing on a wall on the floor in front.</summary>
        private Vector3 DropSpot() => _placed.Layer is TileLayer.WallMountHigh or TileLayer.WallMountLow
            ? TileMaps.CentreOf(new TileCoord(_placed.MapId,
                _placed.WorldOrigin + TileHelper.CoordinateDifferenceInFrontFacingDirection(_placed.Direction)))
            : transform.position;

        public bool TryRepairTile(AssemblyStepRule step) => false;

        public bool TryClearWreckage(AssemblyStepRule step, Hand actorHand) => false;

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (sections == null)
            {
                return;
            }

            string node = Node;
            if (AssemblyFurnitureRecipes.TryGetTableExamineHint(node, out string tableKey, out string tableFallback, out bool checkClutter))
            {
                sections.Add(new ExamineSection(ExamineText.Get(tableKey, tableFallback)));
                if (checkClutter && !IsSurfaceClear)
                {
                    sections.Add(new ExamineSection(ExamineText.Get(
                        AssemblyExamineKeys.SurfaceClutteredHint, AssemblyExamineKeys.SurfaceClutteredHintFallback)));
                }

                return;
            }

            if (AssemblyFurnitureFamilies.TryGetFamily(node, out FurnitureFamilySpec family))
            {
                if (family.UsesLockerExamineHints)
                {
                    AppendLockerHint(sections);
                    return;
                }

                if (!string.IsNullOrEmpty(family.ExamineHintKey))
                {
                    sections.Add(new ExamineSection(ExamineText.Get(family.ExamineHintKey, family.ExamineHintFallback)));
                    if (family.CheckSurfaceClutter && !IsSurfaceClear)
                    {
                        sections.Add(new ExamineSection(ExamineText.Get(
                            AssemblyExamineKeys.SurfaceClutteredHint, AssemblyExamineKeys.SurfaceClutteredHintFallback)));
                    }
                }

                return;
            }

            if (_locker != null)
            {
                AppendLockerHint(sections);
            }
        }

        private void AppendLockerHint(List<ExamineSection> sections)
        {
            if (!IsOpen)
            {
                return;
            }

            if (!IsStorageEmpty)
            {
                sections.Add(new ExamineSection(ExamineText.Get(
                    AssemblyExamineKeys.LockerNotEmptyHint, AssemblyExamineKeys.LockerNotEmptyHintFallback)));
            }
            else if (Anchored)
            {
                sections.Add(new ExamineSection(ExamineText.Get(
                    AssemblyExamineKeys.LockerBoltedHint, AssemblyExamineKeys.LockerBoltedHintFallback)));
            }
            else if (!IsLocked)
            {
                sections.Add(new ExamineSection(ExamineText.Get(
                    AssemblyExamineKeys.LockerDismantleHint, AssemblyExamineKeys.LockerDismantleHintFallback)));
            }
        }

        private static void GiveReturns(AssemblyStepRule step, Hand actorHand, Vector3 dropPosition)
        {
            if (!string.IsNullOrEmpty(step.ReturnAssetName) && step.ReturnCount > 0)
            {
                AssemblyItemSpawner.GiveOrDrop(step.ReturnAssetName, step.ReturnCount, actorHand, dropPosition);
            }

            if (!string.IsNullOrEmpty(step.SecondaryReturnAssetName) && step.SecondaryReturnCount > 0)
            {
                AssemblyItemSpawner.GiveOrDrop(step.SecondaryReturnAssetName, step.SecondaryReturnCount, actorHand, dropPosition);
            }
        }

        private void EnsureContainers()
        {
            _containers ??= GetComponentsInChildren<AttachedContainer>(true);
        }

        private bool HasMachineOnTop() =>
            _placed != null && FurnitureStacking.TryGetTabletop(TileMaps.MapOf(_placed), GridWorld(_placed), out _);

        private bool HasLooseItemOnSurface()
        {
            Bounds footprint = ResolveBounds();
            float minX = footprint.min.x - SurfacePaddingXZ;
            float maxX = footprint.max.x + SurfacePaddingXZ;
            float minZ = footprint.min.z - SurfacePaddingXZ;
            float maxZ = footprint.max.z + SurfacePaddingXZ;
            float minY = footprint.min.y + SurfaceMinHeightAboveBottom;
            float maxY = footprint.max.y + SurfaceMaxHeightAboveTop;

            SceneItemsScratch.Clear();
            SceneRegistry<Item>.CopyTo(SceneItemsScratch);
            for (int i = 0; i < SceneItemsScratch.Count; i++)
            {
                Item item = SceneItemsScratch[i];
                if (item == null || item.IsInContainer() || item.transform.IsChildOf(transform))
                {
                    continue;
                }

                Vector3 p = item.transform.position;
                if (p.x >= minX && p.x <= maxX && p.z >= minZ && p.z <= maxZ && p.y >= minY && p.y <= maxY)
                {
                    return true;
                }
            }

            return false;
        }

        private Bounds ResolveBounds()
        {
            Collider[] colliders = GetComponentsInChildren<Collider>(false);
            bool hasBounds = false;
            Bounds bounds = default;
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider col = colliders[i];
                if (col == null || col.isTrigger)
                {
                    continue;
                }

                if (!hasBounds)
                {
                    bounds = col.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(col.bounds);
                }
            }

            if (hasBounds)
            {
                return bounds;
            }

            return new Bounds(transform.position + Vector3.up * 0.4f, new Vector3(0.9f, 0.8f, 0.9f));
        }

        private static Vector3 GridWorld(PlacedTileObject placed) => new(placed.WorldOrigin.x, 0f, placed.WorldOrigin.y);

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            SceneItemsScratch.Clear();
            return 0;
        }
    }
}
