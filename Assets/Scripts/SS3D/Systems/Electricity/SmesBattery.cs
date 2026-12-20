#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Data.Persistence;
using SS3D.Systems.Audio;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Serialization;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// An SMES. Its cells sit with its other parts in the machine's parts container (<see cref="IMachineParts"/>): as in
    /// /tg/, a mapped one comes with five high-capacity megacells, one built from a frame runs on the megacells that went
    /// into it, and an RPED can swap them. It holds what its cells add up to, and its input and output limits grow with
    /// its capacitor's grade (/tg/ <c>smes.dm</c> <c>RefreshParts</c>: 200 kW per capacitor grade, here today's rate per
    /// grade). The rest drives the indicators on the model.
    /// </summary>
    public class SmesBattery : BasicBattery, IAmbientLoopState, IStorageAccessGate, IPersistentSetup
    {
        /// <summary>
        /// The setup key a schema 8 save gave a frame-built SMES's cells. Schema 9 saves them with the rest of its parts, as
        /// its parts container's contents, and never writes this key; it is only read, so an older save keeps its cells.
        /// </summary>
        public const string LegacyCellsKey = "smesCells";

        /// <summary>/tg/ circuitboard/machine/smes: five megacells.</summary>
        public const int CellCount = 5;

        /// <summary>Slots in its parts container: five cells, the capacitor, the board, and one free for an RPED swap.</summary>
        public const int BankSlots = 8;

        // Nothing takes a megacell out of the bank, the inventory's container commands included.
        public bool AllowsStorageAccess => false;

        [SerializeField]
        [Tooltip("The machine's hidden parts container, where its megacells sit beside its board and capacitor.")]
        private AttachedContainer _cellBank;

        private IMachineParts _parts;

        [FormerlySerializedAs("SmesSkinnedMesh")]
        [SerializeField]
        private SkinnedMeshRenderer _smesSkinnedMesh;

        // Bunch of blend shape indexes.
        private const int ChargeblendIndex = 0;
        private const int OnBlendIndex = 12;
        private const int OffBlendIndex = 13;
        private float _previousEnergyStored;
        private int _currentLightOutput = 0;
        private int _lightOutputTarget = 0;

        /// <summary>
        /// How much tick before updating the output lights.
        /// </summary>
        [SerializeField]
        private int _updateLightPeriod = 3;
        private int _updateCount = 0;

        /// <summary>
        /// Server: the capacitor grades its parts hold, by which its panel multiplies its input and output limits (/tg/
        /// <c>RefreshParts</c>). 1 before its parts arrive. The panel (<c>SmesController</c>) is the only writer of the limits.
        /// </summary>
        public int RateScale { get; private set; } = 1;

        /// <summary>
        /// Server: all <see cref="CellCount"/> of its cells are in its parts container, so its capacity and charge are theirs.
        /// False until the last arrives: a restore spawns them one at a time.
        /// </summary>
        public bool HasAllCells { get; private set; }

        /// <summary>Server: its parts changed, so its capacity, charge and <see cref="RateScale"/> were worked out again.</summary>
        public event Action PartsRefreshed;

        public bool IsLoopRunning => _isOn.Value && StoredEnergyKwh > 0f;

        public override void OnStartServer()
        {
            base.OnStartServer();
            _parts = GetComponentInChildren<IMachineParts>(true);
            if (_parts != null)
            {
                _parts.PartsChanged += ServerRefreshParts;
                ServerRefreshParts();
            }
        }

        public override void OnStopServer()
        {
            if (_parts != null)
            {
                _parts.PartsChanged -= ServerRefreshParts;
            }

            // An SMES that leaves its floor takes its cells with it.
            if (InstanceFinder.IsServerStarted)
            {
                ItemLifecycle.ServerDeleteContents(gameObject);
            }

            base.OnStopServer();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            HandleSyncEnabled(false, _isOn.Value, false);

            SubSystems.Get<ElectricitySubSystem>().OnTick += HandleTick;
        }

        // A client that leaves the SMES's observer range and comes back runs OnStartClient again;
        // without this the first handler outlives the object and throws on its destroyed renderer.
        public override void OnStopClient()
        {
            base.OnStopClient();
            if (SubSystems.TryGet(out ElectricitySubSystem electricitySystem))
            {
                electricitySystem.OnTick -= HandleTick;
            }
        }

        protected override void OnDestroyed()
        {
            base.OnDestroyed();

            // Hub may already be unregistered during client disconnect teardown.
            if (SubSystems.TryGet(out ElectricitySubSystem electricitySystem))
            {
                electricitySystem.OnTick -= HandleTick;
            }
        }

        [Client]
        private void HandleTick()
        {
            AdjustBatteryLevel();
            AdjustBatteryOutput();
            AdjustBatteryInput();
            _previousEnergyStored = StoredEnergyKwh;
            _updateCount++;
        }

        /// <summary>
        /// Adjust the battery level, the liquid thingy going up and down, depending on the amount of stored power.
        /// </summary>
        [Client]
        private void AdjustBatteryLevel()
        {
            float chargeLevelNormalized = StoredEnergyKwh / MaxCapacityKwh;
            _smesSkinnedMesh.SetBlendShapeWeight(ChargeblendIndex, chargeLevelNormalized*100);
        }

        /// <summary>
        /// Just turn on the battery input light, if power was added. Turn it off if no power added, or power removed.
        /// </summary>
        [Client]
        private void AdjustBatteryInput()
        {
            float energyAdded = Mathf.Max(StoredEnergyKwh - _previousEnergyStored, 0f);

            if(energyAdded > 0f)
            {
                _smesSkinnedMesh.SetBlendShapeWeight(11, 100f);
            }
            else
            {
                _smesSkinnedMesh.SetBlendShapeWeight(11, 0f);
            }
        }

        /// <summary>
        /// Set the vertical line of output lights so that, at each update, the bar goes up and down toward the light it should reached.
        /// Do nothing if the target light is reached.
        /// </summary>
        [Client]
        private void AdjustBatteryOutput()
        {
            ComputeLightOutputTarget();

            if (_updateCount != _updateLightPeriod) return;

            _updateCount = 0;

            if (_currentLightOutput < _lightOutputTarget)
            {
                _currentLightOutput += 1;
                _smesSkinnedMesh.SetBlendShapeWeight(_currentLightOutput, 100);
            }
            else if(_currentLightOutput > _lightOutputTarget)
            {
                _smesSkinnedMesh.SetBlendShapeWeight(_currentLightOutput, 0);
                _currentLightOutput -= 1;
            }      
        }

        /// <summary>
        /// Calculate index of the light that should be turned on. Can be 0 and in that case no light should be on.
        /// Assumes the index of blendshapes for the output lights are from 1 to 11.
        /// </summary>
        [Client]
        private void ComputeLightOutputTarget()
        {
            float energyRemoved = Mathf.Max(_previousEnergyStored - StoredEnergyKwh, 0f);
            float removedKw = ElectricityUnits.KwhToKw(energyRemoved);
            // The strip has ten output lights, and the panel can set the rating to 0.
            _lightOutputTarget = MaxDischargeRateKw > 0f ? Mathf.Clamp((int)(10f * removedKw / MaxDischargeRateKw), 0, 10) : 0;
        }

        // The charge lives in the cells, filled one after another.
        protected override void OnStoredEnergyChanged()
        {
            if (_cellBank == null)
            {
                return;
            }

            float left = StoredEnergyKwh;
            foreach (Item item in _cellBank.Items)
            {
                if (item != null && item.TryGetComponent(out PowerCellItem cell))
                {
                    cell.ServerSetStoredEnergyKwh(left);
                    left = Mathf.Max(0f, left - cell.MaxCapacityKwh);
                }
            }
        }

        /// <summary>
        /// Server: /tg/ <c>RefreshParts</c>. Capacity and charge are its cells', charged as they are, and
        /// <see cref="RateScale"/> is its capacitor grades; the panel then applies its limits (<see cref="PartsRefreshed"/>).
        /// Before its parts arrive it keeps the prefab's numbers.
        /// </summary>
        private void ServerRefreshParts()
        {
            if (_cellBank == null || _parts == null || _parts.Count(StockPartFamily.Megacell) == 0)
            {
                return;
            }

            float capacityKwh = 0f;
            float storedKwh = 0f;
            foreach (Item item in _cellBank.Items)
            {
                if (item != null && item.TryGetComponent(out PowerCellItem cell))
                {
                    capacityKwh += cell.MaxCapacityKwh;
                    storedKwh += cell.StoredEnergyKwh;
                }
            }

            HasAllCells = _parts.Count(StockPartFamily.Megacell) >= CellCount;
            RateScale = Mathf.Max(1, _parts.TierSum(StockPartFamily.Capacitor));
            SetCapacity(capacityKwh, storedKwh);
            PowerStateVersion.Bump();
            PartsRefreshed?.Invoke();
        }

        public string SetupKey => LegacyCellsKey;

        // Schema 9 keeps the cells in the parts container's own setup, so nothing is written here.
        public string CaptureSetup() => null;

        /// <summary>
        /// Server: a schema 8 save's cells (<see cref="LegacyCellsKey"/>) take the place of the megacells in the parts
        /// container. Charge isn't saved, so they start full, as they did in schema 8. No cells listed leaves the parts alone.
        /// </summary>
        public void RestoreSetup(string json)
        {
            List<string> wanted = ReadLegacyCells(json);
            if (wanted == null || !IsServerInitialized)
            {
                return;
            }

            // A restore can come before OnStartServer has cached the parts.
            IMachineParts parts = _parts != null ? _parts : GetComponentInChildren<IMachineParts>(true);
            if (parts != null)
            {
                parts.ServerReplaceFamily(StockPartFamily.Megacell, wanted);
            }
        }

        /// <summary>The cell asset ids a schema 8 <see cref="LegacyCellsKey"/> entry lists, sorted; null when it lists none.</summary>
        public static List<string> ReadLegacyCells(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            LegacyCellSetup setup = new();
            JsonUtility.FromJsonOverwrite(json, setup);
            if (setup.cells == null || setup.cells.Count == 0)
            {
                return null;
            }

            List<string> cells = new(setup.cells);
            cells.Sort(StringComparer.Ordinal);
            return cells;
        }

        protected override void HandleSyncEnabled(bool oldValue, bool newValue, bool asServer)
        {
            if (asServer) return;

            if (newValue)
            {
                _smesSkinnedMesh.SetBlendShapeWeight(OnBlendIndex, 100);
                _smesSkinnedMesh.SetBlendShapeWeight(OffBlendIndex, 0);
            }
            else
            {
                _smesSkinnedMesh.SetBlendShapeWeight(OnBlendIndex, 0);
                _smesSkinnedMesh.SetBlendShapeWeight(OffBlendIndex, 100);
            }
        }

        [Serializable]
        private sealed class LegacyCellSetup
        {
            public List<string> cells;
        }
    }
}
