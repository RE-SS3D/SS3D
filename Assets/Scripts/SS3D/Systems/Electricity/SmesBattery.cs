using FishNet;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Data.Persistence;
using SS3D.Systems.Audio;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// An SMES. Its cells sit with its other parts in the machine's parts container (<see cref="IMachineParts"/>): as in
    /// /tg/, a mapped one comes with five high-capacity megacells, one built from a frame runs on the megacells that went
    /// into it, and an RPED can swap them. It holds what its cells add up to, and its input and output limits grow with
    /// its capacitor's grade (/tg/ <c>smes.dm</c> <c>RefreshParts</c>: 200 kW per capacitor grade, here today's rate per
    /// grade). It tells clients whether it is charging, for the lamps on the model (<c>SmesIndicators</c>).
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

        private readonly SyncVar<bool> _charging = new();

        // Server: what moved since the last tick. A unit can do both in one.
        private float _lastSeenKwh;
        private bool _chargedThisTick;
        private bool _dischargedThisTick;

        /// <summary>Power went into its cells on the last tick (/tg/ <c>inputting</c>).</summary>
        public bool IsCharging => _charging.Value;

        /// <summary>
        /// It is switched on with charge and a rate to give, whether or not the grid needs any now (/tg/ <c>outputting</c>,
        /// which stays on while <c>restore()</c> hands back what the grid didn't use).
        /// </summary>
        public bool IsOutputReady => IsOn && StoredEnergyKwh > 0f && MaxDischargeRateKw > 0f;

        /// <summary>Server: power came out of its cells on the last tick.</summary>
        public bool IsDischarging { get; private set; }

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
            _lastSeenKwh = StoredEnergyKwh;
            SubSystems.Get<ElectricitySubSystem>().OnTick += ServerPublishFlow;
            _parts = GetComponentInChildren<IMachineParts>(true);
            if (_parts != null)
            {
                _parts.PartsChanged += ServerRefreshParts;
                ServerRefreshParts();
            }
        }

        public override void OnStopServer()
        {
            if (SubSystems.TryGet(out ElectricitySubSystem electricity))
            {
                electricity.OnTick -= ServerPublishFlow;
            }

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

        // The tick has moved the power by the time this runs.
        private void ServerPublishFlow()
        {
            _charging.Value = _chargedThisTick;
            IsDischarging = _dischargedThisTick;
            _chargedThisTick = false;
            _dischargedThisTick = false;
        }

        // The charge lives in the cells, filled one after another.
        protected override void OnStoredEnergyChanged()
        {
            _chargedThisTick |= StoredEnergyKwh > _lastSeenKwh;
            _dischargedThisTick |= StoredEnergyKwh < _lastSeenKwh;
            _lastSeenKwh = StoredEnergyKwh;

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

        [Serializable]
        private sealed class LegacyCellSetup
        {
            public List<string> cells;
        }
    }
}
