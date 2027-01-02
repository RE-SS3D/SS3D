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

            TileMap map = TileMaps.MapUnder(_placed);
            if (!SubSystems.TryGet(out TileSubSystem tiles) || map == null || tiles.Construction == null)
            {
                return false;
            }

            if (tiles.GetAsset(resultAssetName) is not TileObjectSo frameSo)
            {
                return false;
            }

            if (!TileRelocation.TryGetWorkCell(map, _placed, Bolted, transform.position, out Vector2Int cell))
            {
                return false;
            }

            Vector3 world = new(cell.x, 0f, cell.y);
            if (IsOnTable(map, world))
            {
                return true;
            }

            return map.EvaluateBuild(frameSo, world, _placed.Direction, replaceExisting: true).Length == 0;
        }

        public bool TryReplace(string resultAssetName) => false;

        public bool TryTeardown(AssemblyBoardRecipe board, Vector3? toward)
        {
            if (board == null || _placed == null || _placed.IsLifted || !InstanceFinder.IsServerStarted || !PanelOpen || IsRunning)
            {
                return false;
            }

            TileMap map = TileMaps.MapUnder(_placed);
            if (!SubSystems.TryGet(out TileSubSystem tiles) || map == null || tiles.Construction == null
                || tiles.GetAsset(AssemblyNames.AssemblyFrame) is not TileObjectSo frameSo)
            {
                return false;
            }

            // A loose machine comes apart where it stands now, which may not be where it was put down.
            bool bolted = Bolted;
            if (!TileRelocation.TryRegisterAtWorkCell(map, _placed, bolted, transform.position))
            {
                return false;
            }

            Vector3 world = new(_placed.WorldOrigin.x, 0f, _placed.WorldOrigin.y);
            Direction direction = _placed.Direction;
            float yaw = _placed.YawOffset;

            if (IsOnTable(map, world))
            {
                return TryTakeApartOnTable(tiles, board, world, direction, new AssemblyDropSpots(transform, toward, 0f));
            }

            // Clear of the frame left in its place.
            AssemblyDropSpots spots = new(transform, toward, 0.5f);

            if (map.EvaluateBuild(frameSo, world, direction, replaceExisting: true).Length != 0)
            {
                return false;
            }

            // Release every machine-owned container first (so a charger's cell drops instead of being purged on despawn).
            List<Item> kept = KeptParts();
            List<Item> released = ReleaseMachineContainers();

            PlaceResult placed = tiles.Construction.On(_placed.MapId).TryPlaceTile(frameSo, world, direction, replaceExisting: true, yaw: yaw);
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
                    bolts.ServerSetBolted(map, true);
                }

                if (placed.Instance.TryGetComponent(out FrameAssembly frame))
                {
                    frame.ServerInitializeWired();
                }
            }

            DropBoardAndParts(board, kept, spots);
            return true;
        }

        // Machines without floor bolts are fixed where they stand.
        private bool Bolted => !TryGetComponent(out FloorBolts bolts) || bolts.Anchored;

        private bool IsOnTable(TileMap map, Vector3 world) => FurnitureStacking.HeightAt(map, _placed.tileObjectSO, world) > 0f;

        private bool TryTakeApartOnTable(TileSubSystem tiles, AssemblyBoardRecipe board, Vector3 world, Direction direction, AssemblyDropSpots spots)
        {
            List<Item> kept = KeptParts();
            List<Item> released = ReleaseMachineContainers();
            if (!tiles.Construction.On(_placed.MapId).TryClearTile(world, _placed.Layer, direction).Success)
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
            DropBoardAndParts(board, kept, spots);
            return true;
        }

        private void DropBoardAndParts(AssemblyBoardRecipe board, List<Item> kept, AssemblyDropSpots spots)
        {
            // The machine's own parts container already let go of the board and the parts it holds (any grade, cells with
            // their charge); only what it never held is made anew: the stacks, and parts of a machine missing some.
            Dictionary<string, int> held = new(System.StringComparer.Ordinal);
            foreach (Item item in kept)
            {
                string slot = item != null ? StockPartCatalog.SlotKey(AssemblyToolCheck.ResolveAssetName(item)) : null;
                if (!string.IsNullOrEmpty(slot))
                {
                    held[slot] = (held.TryGetValue(slot, out int n) ? n : 0) + (item.IsStackable ? System.Math.Max(1, item.StackCount) : 1);
                }
            }

            if (Take(held, board.BoardAssetName, 1) < 1)
            {
                AssemblyItemSpawner.SpawnDropped(board.BoardAssetName, 1, spots.Next());
            }

            for (int i = 0; i < board.Parts.Count; i++)
            {
                AssemblyPartRequirement part = board.Parts[i];
                int missing = part.Count - Take(held, part.AssetName, part.Count);
                if (missing > 0)
                {
                    AssemblyItemSpawner.SpawnDropped(part.AssetName, missing, spots.Next());
                }
            }
        }

        // Counts up to want of the released items filling a slot, and uses them up so a slot listed twice isn't covered twice.
        private static int Take(Dictionary<string, int> held, string slot, int want)
        {
            if (!held.TryGetValue(slot, out int have) || have <= 0)
            {
                return 0;
            }

            int taken = System.Math.Min(have, want);
            held[slot] = have - taken;
            return taken;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (sections != null && PanelOpen && !string.IsNullOrEmpty(BoardAssetName))
            {
                // /tg/ shows a machine's parts to a research scanner (display_parts); SS3D has none yet, so an open panel
                // shows them (owner 2026-12-18, construction.md §9a).
                MachineComponentParts parts = GetComponentInChildren<MachineComponentParts>(true);
                if (parts != null && parts.PartNames.Count > 0)
                {
                    sections.Add(new ExamineSection(ExamineText.Get(
                        AssemblyExamineKeys.MachineParts, AssemblyExamineKeys.MachinePartsFallback,
                        MachineComponentParts.DescribeParts(parts.PartNames))));
                }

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

        // What the machine's parts container holds, read before the containers let go of everything.
        private List<Item> KeptParts()
        {
            List<Item> kept = new();
            MachineComponentParts parts = GetComponentInChildren<MachineComponentParts>(true);
            if (parts != null && parts.Container != null)
            {
                foreach (Item item in parts.Container.Items)
                {
                    if (item != null)
                    {
                        kept.Add(item);
                    }
                }
            }

            return kept;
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

            foreach (IMachineStock stock in GetComponentsInChildren<IMachineStock>(true))
            {
                stock.ServerReleaseStock(released);
            }

            return released;
        }
    }
}
