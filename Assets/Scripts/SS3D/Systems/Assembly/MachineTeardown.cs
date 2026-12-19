using System.Collections.Generic;
using FishNet;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Engineering;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Teardown host on a finished machine (construction.md §9a, decision 15). Sits beside a
    /// <see cref="MaintenancePanel"/>: with the panel open, a crowbar empties every container on the
    /// machine, swaps it to a bolted wired <c>AssemblyFrame</c> holding 5 cable, and drops the board and parts.
    /// On a table there is no room for a frame, so the machine comes apart into the frame's steel and cable as well.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlacedTileObject), typeof(MaintenancePanel))]
    public sealed class MachineTeardown : MonoBehaviour, IInteractionTarget, IAssemblyHost, IExamineContentProvider
    {
        private static readonly List<AssemblyStepRule> StepsScratch = new(2);

        [Tooltip("Optional machine catalog name override; defaults to PlacedTileObject.NameString.")]
        [SerializeField] private string _machineAssetName = string.Empty;

        private PlacedTileObject _placed;
        private MaintenancePanel _panel;

        public string MachineAssetName =>
            !string.IsNullOrEmpty(_machineAssetName)
                ? _machineAssetName
                : (_placed != null ? _placed.NameString : string.Empty);

        public string Node => AssemblyNodes.MachineFinished;

        public string BoardAssetName =>
            AssemblyRecipes.TryGetBoardForMachine(MachineAssetName, out AssemblyBoardRecipe board)
                ? board.BoardAssetName
                : string.Empty;

        public bool Anchored => true;

        public bool HasMechanism => true;

        public bool PanelOpen => _panel != null && _panel.IsOpen;

        /// <summary>Running machines (e.g. PACMAN generator) must be switched off before teardown.</summary>
        public bool IsRunning => TryGetComponent(out GenericToggleInteractionTarget toggle) && toggle.GetState();

        public Vector3 Position => transform.position;

        public Item HostItem => null;

        private void Awake()
        {
            _placed = GetComponent<PlacedTileObject>();
            _panel = GetComponent<MaintenancePanel>();
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            if (string.IsNullOrEmpty(BoardAssetName))
            {
                return System.Array.Empty<IInteraction>();
            }

            return AssemblyStepInteraction.CreateForHost(this, StepsScratch);
        }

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
            if (_placed == null || _placed.IsLifted || string.IsNullOrEmpty(resultAssetName))
            {
                return false;
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null || tiles.Construction == null)
            {
                return false;
            }

            if (tiles.GetAsset(resultAssetName) is not TileObjectSo frameSo)
            {
                return false;
            }

            if (!TileRelocation.TryGetWorkCell(tiles.CurrentMap, _placed, Bolted, transform.position, out Vector2Int cell))
            {
                return false;
            }

            Vector3 world = new(cell.x, 0f, cell.y);
            if (IsOnTable(tiles.CurrentMap, world))
            {
                return true;
            }

            return tiles.CurrentMap.EvaluateBuild(frameSo, world, _placed.Direction, replaceExisting: true).Length == 0;
        }

        public bool TryReplace(string resultAssetName) => false;

        public bool TryTeardown(AssemblyBoardRecipe board, Vector3? toward)
        {
            if (board == null || _placed == null || _placed.IsLifted || !InstanceFinder.IsServerStarted || !PanelOpen || IsRunning)
            {
                return false;
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null || tiles.Construction == null
                || tiles.GetAsset(AssemblyNames.AssemblyFrame) is not TileObjectSo frameSo)
            {
                return false;
            }

            // A loose machine comes apart where it stands now, which may not be where it was put down.
            bool bolted = Bolted;
            if (!TileRelocation.TryRegisterAtWorkCell(tiles.CurrentMap, _placed, bolted, transform.position))
            {
                return false;
            }

            Vector3 world = new(_placed.WorldOrigin.x, 0f, _placed.WorldOrigin.y);
            Direction direction = _placed.Direction;
            float yaw = _placed.YawOffset;

            if (IsOnTable(tiles.CurrentMap, world))
            {
                return TryTakeApartOnTable(tiles, board, world, direction, new AssemblyDropSpots(transform, toward, 0f));
            }

            // Clear of the frame left in its place.
            AssemblyDropSpots spots = new(transform, toward, 0.5f);

            if (tiles.CurrentMap.EvaluateBuild(frameSo, world, direction, replaceExisting: true).Length != 0)
            {
                return false;
            }

            // Release every machine-owned container first (so a charger's cell drops instead of being purged on despawn).
            List<Item> released = ReleaseMachineContainers();

            PlaceResult placed = tiles.Construction.TryPlaceTile(frameSo, world, direction, replaceExisting: true, yaw: yaw);
            if (!placed.Success)
            {
                return false;
            }

            for (int i = 0; i < released.Count; i++)
            {
                AssemblyItemSpawner.PlaceLooseAt(released[i], spots.Next());
            }

            if (placed.Instance != null)
            {
                // The frame prefab starts loose; it is left as bolted as the machine was (/tg/'s spawn_frame).
                if (bolted && placed.Instance.TryGetComponent(out FloorBolts bolts))
                {
                    bolts.ServerSetBolted(tiles.CurrentMap, true);
                }

                if (placed.Instance.TryGetComponent(out FrameAssembly frame))
                {
                    frame.ServerInitializeWired();
                }
            }

            DropBoardAndParts(board, spots);
            return true;
        }

        // Machines without floor bolts are fixed where they stand.
        private bool Bolted => !TryGetComponent(out FloorBolts bolts) || bolts.Anchored;

        private bool IsOnTable(TileMap map, Vector3 world) => FurnitureStacking.HeightAt(map, _placed.tileObjectSO, world) > 0f;

        private bool TryTakeApartOnTable(TileSubSystem tiles, AssemblyBoardRecipe board, Vector3 world, Direction direction, AssemblyDropSpots spots)
        {
            List<Item> released = ReleaseMachineContainers();
            if (!tiles.Construction.TryClearTile(world, _placed.Layer, direction).Success)
            {
                return false;
            }

            for (int i = 0; i < released.Count; i++)
            {
                AssemblyItemSpawner.PlaceLooseAt(released[i], spots.Next());
            }

            AssemblyStepRule weldApart = AssemblyRecipes.GetByGenericName("ConstructionWeldMachineFrame");
            AssemblyItemSpawner.SpawnDropped(weldApart.ReturnAssetName, weldApart.ReturnCount, spots.Next());
            AssemblyItemSpawner.SpawnDropped(AssemblyNames.ElectricalCable, AssemblyRecipes.WiringCableCount, spots.Next());
            DropBoardAndParts(board, spots);
            return true;
        }

        private void DropBoardAndParts(AssemblyBoardRecipe board, AssemblyDropSpots spots)
        {
            AssemblyItemSpawner.SpawnDropped(board.BoardAssetName, 1, spots.Next());
            IFrameBuiltMachine[] machines = GetComponentsInChildren<IFrameBuiltMachine>(true);
            for (int i = 0; i < board.Parts.Count; i++)
            {
                AssemblyPartRequirement part = board.Parts[i];
                // A part the machine held in its own container (an SMES's megacells) already dropped with it.
                if (!KeptByMachine(machines, part.AssetName))
                {
                    AssemblyItemSpawner.SpawnDropped(part.AssetName, part.Count, spots.Next());
                }
            }
        }

        private static bool KeptByMachine(IFrameBuiltMachine[] machines, string partAssetName)
        {
            foreach (IFrameBuiltMachine machine in machines)
            {
                if (machine.KeepsPart(partAssetName))
                {
                    return true;
                }
            }

            return false;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (sections != null && PanelOpen && !string.IsNullOrEmpty(BoardAssetName))
            {
                if (IsRunning)
                {
                    sections.Add(new ExamineSection(ExamineText.Get(
                        AssemblyExamineKeys.MachineRunningHint, AssemblyExamineKeys.MachineRunningHintFallback)));
                }
                else
                {
                    sections.Add(new ExamineSection(ExamineText.Get(
                        AssemblyExamineKeys.MachineTeardownHint, AssemblyExamineKeys.MachineTeardownHintFallback)));
                }
            }
        }

        private List<Item> ReleaseMachineContainers()
        {
            List<Item> released = new();
            foreach (AttachedContainer container in GetComponentsInChildren<AttachedContainer>(true))
            {
                if (container == null || container.GetComponentInParent<Item>(true) != null)
                {
                    continue;
                }

                foreach (Item item in container.Items)
                {
                    if (item != null)
                    {
                        released.Add(item);
                    }
                }

                container.ReleaseForDestruction();
            }

            return released;
        }
    }
}
