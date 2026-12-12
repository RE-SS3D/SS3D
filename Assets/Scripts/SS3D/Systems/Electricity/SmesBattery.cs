using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.Serialization;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// An SMES. As in /tg/, it is built with five high-capacity megacells inside and holds what they add up to; the numbers
    /// it syncs are their totals. Nothing takes them out yet. The rest drives the indicators on the model.
    /// </summary>
    public class SmesBattery : BasicBattery, IAmbientLoopState, IStorageAccessGate
    {
        /// <summary>/tg/ circuitboard/machine/smes: five megacells.</summary>
        public const int CellCount = 5;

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
                ContainerContentsSetup.DeleteAllContents(gameObject);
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
