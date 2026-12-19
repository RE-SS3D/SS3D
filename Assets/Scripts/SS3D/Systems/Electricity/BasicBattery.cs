using FishNet.CodeGenerating;
using FishNet.Object.Synchronizing;
using SS3D.Systems.Tile.Connections;
using System;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// A basic implementation of the IPowerStorage interface.
    /// </summary>
    public class BasicBattery : BasicElectricDevice, IPowerStorage
    {
        [SerializeField][AllowMutableSyncType]
        private SyncVar<float> _maxCapacityKwh = new(100f);

        [SerializeField][AllowMutableSyncType]
        private SyncVar<float> _storedEnergyKwh = new();

        [SerializeField][AllowMutableSyncType]
        private SyncVar<float> _maxDischargeRateKw = new(50f);

        [SerializeField][AllowMutableSyncType]
        private SyncVar<float> _maxChargeRateKw = new(50f);

        protected readonly SyncVar<bool> _isOn = new(true);

        protected override void OnAwake()
        {
            base.OnAwake();
            _isOn.OnChange += HandleSyncEnabled;
        }

        public float StoredEnergyKwh
        {
            get => _storedEnergyKwh.Value;
            set
            {
                _storedEnergyKwh.Value = Mathf.Clamp(value, 0f, MaxCapacityKwh);
                OnStoredEnergyChanged();
            }
        }

        public float MaxCapacityKwh => _maxCapacityKwh.Value;

        public float RemainingCapacityKwh => Mathf.Max(0f, _maxCapacityKwh.Value - _storedEnergyKwh.Value);

        public float MaxDischargeRateKw => _maxDischargeRateKw.Value;

        public float MaxChargeRateKw
        {
            get => _maxChargeRateKw.Value;
            set => _maxChargeRateKw.Value = Mathf.Max(0f, value);
        }

        public float MaxDeliverableKw(float tickSeconds) =>
            PowerStorageMath.MaxDeliverableKw(_storedEnergyKwh.Value, _maxDischargeRateKw.Value, tickSeconds, _isOn.Value);

        public bool IsOn
        {
            get => _isOn.Value;
            set
            {
                if (_isOn.Value == value)
                    return;

                _isOn.Value = value;
                PowerStateVersion.Bump();
            }
        }

        public void Init(float maxDischargeRateKw, float maxCapacityKwh, float storedEnergyKwh, float maxChargeRateKw = -1f)
        {
            _maxDischargeRateKw.Value = Mathf.Max(0f, maxDischargeRateKw);
            _maxCapacityKwh.Value = Mathf.Max(0f, maxCapacityKwh);
            _maxChargeRateKw.Value = maxChargeRateKw < 0f ? _maxDischargeRateKw.Value : Mathf.Max(0f, maxChargeRateKw);
            StoredEnergyKwh = storedEnergyKwh;
        }

        /// <summary>Server: a new capacity and charge, leaving the rate limits as they are.</summary>
        protected void SetCapacity(float maxCapacityKwh, float storedEnergyKwh)
        {
            _maxCapacityKwh.Value = Mathf.Max(0f, maxCapacityKwh);
            StoredEnergyKwh = storedEnergyKwh;
        }

        public float AddPowerKw(float requestedKw, float tickSeconds)
        {
            float stored = _storedEnergyKwh.Value;
            float added = PowerStorageMath.AddPowerKw(
                ref stored,
                _maxCapacityKwh.Value,
                _maxChargeRateKw.Value,
                requestedKw,
                tickSeconds,
                _isOn.Value);
            _storedEnergyKwh.Value = stored;
            OnStoredEnergyChanged();
            return added;
        }

        public float RemovePowerKw(float requestedKw, float tickSeconds)
        {
            float stored = _storedEnergyKwh.Value;
            float removed = PowerStorageMath.RemovePowerKw(
                ref stored,
                _maxDischargeRateKw.Value,
                requestedKw,
                tickSeconds,
                _isOn.Value);
            _storedEnergyKwh.Value = stored;
            OnStoredEnergyChanged();
            return removed;
        }

        protected virtual void HandleSyncEnabled(bool oldValue, bool newValue, bool asServer) { }

        /// <summary>Server: the stored energy was written, for a battery that keeps it in something.</summary>
        protected virtual void OnStoredEnergyChanged() { }
    }
}
