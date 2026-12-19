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
    /// An SMES. As in /tg/, a mapped one comes with five high-capacity megacells inside, one built from a frame runs on the
    /// five megacells that went into it, and it holds what they add up to; the numbers
    /// it syncs are their totals. Nothing takes them out yet. A saved station keeps which cells it holds (setup), not their
    /// charge: like every stored resource, that starts at its default, full. The rest drives the indicators on the model.
    /// </summary>
    public class SmesBattery : BasicBattery, IAmbientLoopState, IStorageAccessGate, IFrameBuiltMachine, IPersistentSetup
    {
        /// <summary>/tg/ circuitboard/machine/smes: five megacells.</summary>
        public const int CellCount = 5;

        /// <summary>The megacell its circuit board asks for; a frame-built SMES keeps them as its cells.</summary>
        // AssemblyNames.Megacell, the SMES board's cell part; AssemblyGraphTests holds the two equal.
        public const string BoardCellName = "Megacell";

        // Nothing takes a megacell out of the bank, the inventory's container commands included.
        public bool AllowsStorageAccess => false;

        [SerializeField]
        [Tooltip("The hidden slots its megacells sit in.")]
        private AttachedContainer _cellBank;

        [SerializeField]
        [Tooltip("The megacell it is built with, five of them.")]
        private GameObject _startingCell;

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

        public bool IsLoopRunning => _isOn.Value && StoredEnergyKwh > 0f;

        public override void OnStartServer()
        {
            base.OnStartServer();
            PackStartingCells();
        }

        public override void OnStopServer()
        {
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

        public bool KeepsPart(string partAssetName) => partAssetName == BoardCellName;

        // Built from a frame, it runs on the megacells that went into the frame, charged as they were, not on free ones.
        public void ServerBuiltFromFrame(List<Item> frameParts)
        {
            if (_cellBank == null || frameParts == null)
            {
                return;
            }

            ItemLifecycle.ServerDeleteContents(_cellBank.gameObject);

            float capacityKwh = 0f;
            float storedKwh = 0f;
            for (int i = frameParts.Count - 1; i >= 0; i--)
            {
                Item item = frameParts[i];
                if (item != null && item.TryGetComponent(out PowerCellItem cell) && _cellBank.AddItem(item))
                {
                    capacityKwh += cell.MaxCapacityKwh;
                    storedKwh += cell.StoredEnergyKwh;
                    frameParts.RemoveAt(i);
                }
            }

            Init(MaxDischargeRateKw, capacityKwh, storedKwh, MaxChargeRateKw);
        }

        public string SetupKey => "smesCells";

        // Which cells sit in the bank, when they aren't the five it is mapped with: a frame-built SMES's megacells.
        public string CaptureSetup()
        {
            List<string> held = HeldCellIds();
            List<string> stock = StartingCellIds();
            return held == null || held.SequenceEqual(stock) ? null : JsonUtility.ToJson(new CellSetup { cells = held });
        }

        public void RestoreSetup(string json)
        {
            if (!IsServerInitialized || _cellBank == null || !SubSystems.TryGet(out ItemSubSystem items))
            {
                return;
            }

            List<string> wanted = StartingCellIds();
            if (!string.IsNullOrEmpty(json))
            {
                CellSetup setup = new();
                JsonUtility.FromJsonOverwrite(json, setup);
                wanted = setup.cells ?? new List<string>();
            }

            if (wanted.SequenceEqual(HeldCellIds()))
            {
                return;
            }

            ItemLifecycle.ServerDeleteContents(_cellBank.gameObject);
            float capacityKwh = 0f;
            foreach (string id in wanted)
            {
                Item item = items.SpawnItemInContainer(id, _cellBank);
                if (item != null && item.TryGetComponent(out PowerCellItem cell))
                {
                    capacityKwh += cell.MaxCapacityKwh;
                }
            }

            Init(MaxDischargeRateKw, capacityKwh, capacityKwh, MaxChargeRateKw);
        }

        private List<string> HeldCellIds()
        {
            if (_cellBank == null)
            {
                return null;
            }

            List<string> ids = new();
            foreach (Item item in _cellBank.Items)
            {
                if (item != null && item.Asset != null)
                {
                    ids.Add(item.Asset.Id);
                }
            }

            ids.Sort(StringComparer.Ordinal);
            return ids;
        }

        private List<string> StartingCellIds()
        {
            List<string> ids = new();
            if (_startingCell != null && _startingCell.TryGetComponent(out Item cell) && cell.Asset != null)
            {
                for (int i = 0; i < CellCount; i++)
                {
                    ids.Add(cell.Asset.Id);
                }
            }

            return ids;
        }

        [Serializable]
        private sealed class CellSetup
        {
            public List<string> cells;
        }

        // New cells come full, so a new SMES does too.
        private void PackStartingCells()
        {
            if (_cellBank == null || !_cellBank.Empty || _startingCell == null || !SubSystems.TryGet(out ItemSubSystem items))
            {
                return;
            }

            float capacityKwh = 0f;
            for (int i = 0; i < CellCount; i++)
            {
                Item item = items.SpawnItemInContainer(_startingCell, _cellBank);
                if (item != null && item.TryGetComponent(out PowerCellItem cell))
                {
                    capacityKwh += cell.MaxCapacityKwh;
                }
            }

            Init(MaxDischargeRateKw, capacityKwh, capacityKwh, MaxChargeRateKw);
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
    }
}
