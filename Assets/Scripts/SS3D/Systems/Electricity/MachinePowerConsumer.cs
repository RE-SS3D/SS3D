using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Tile.Connections;
using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace SS3D.Systems.Electricity
{
    public class MachinePowerConsumer : BasicElectricDevice, IRatedPowerConsumer, IExamineContentProvider
    {
        [SerializeField]
        private float _powerConsumptionIdle = 1f;
        [SerializeField]
        private float _powerConsumptionInUse = 1f;

        [SerializeField, FormerlySerializedAs("isIdle")]
        private bool _isIdle = true;
        private bool _machineUsedOnce;

        private readonly SyncVar<PowerStatus> _powerStatus = new();

        protected override void OnAwake()
        {
            base.OnAwake();
            _powerStatus.OnChange += SyncPowerStatus;
        }
        private float _inUseScale = 1f;

        /// <summary>Server: whether it draws its idle or its in-use power.</summary>
        public bool IsIdle
        {
            get => _isIdle;
            set
            {
                if (_isIdle != value)
                {
                    _isIdle = value;
                    NotifyDrawChanged();
                }
            }
        }

        public float PowerNeeded 
        {
            get
            {
                return _isIdle ? _powerConsumptionIdle : _powerConsumptionInUse * _inUseScale;
            }
        }

        public float RatedPowerKw => Mathf.Max(_powerConsumptionIdle, _powerConsumptionInUse * _inUseScale);

        /// <summary>
        /// Server: how many times its in-use draw it runs at, from its parts (a cell charger's capacitor grade). Never below 1.
        /// </summary>
        public float InUseScale
        {
            get => _inUseScale;
            set
            {
                _inUseScale = Mathf.Max(1f, value);
                NotifyDrawChanged();
            }
        }
        
        public event EventHandler<PowerStatus> OnPowerStatusUpdated;
        public PowerStatus PowerStatus
        {
            get => _powerStatus.Value;
            set
            {
                // Allow EditMode/offline; block pure clients only.
                // NetworkObject first — IsServer NREs when _networkObjectCache is null.
                if (NetworkObject != null && NetworkObject.IsSpawned && !IsServerInitialized)
                {
                    return;
                }

                _powerStatus.Value = value;
            }
        }

        public PowerChannel Channel => PowerChannel.Equipment;

        /// <summary>Server: a cable on its tile feeds it instead of its room's APC (/tg/ conveyor <c>wire_mode</c>).</summary>
        public bool PrefersCable { get; private set; }

        public void ServerPreferCable(bool prefers)
        {
            if (this.RefuseOnClient()) return;
            PrefersCable = prefers;
            if (SubSystems.TryGet(out ElectricitySubSystem electricity))
            {
                electricity.InvalidateAreaConsumerIndex();
            }
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            OnPowerStatusUpdated?.Invoke(this, _powerStatus.Value);
        }

        private void NotifyDrawChanged()
        {
            if (SubSystems.TryGet(out ElectricitySubSystem electricity))
            {
                electricity.NotifyDrawChanged(this);
            }
        }

        private void SyncPowerStatus(PowerStatus oldValue, PowerStatus newValue, bool asServer)
        {
            OnPowerStatusUpdated?.Invoke(this, newValue);
        }

        public void UseMachineOnce()
        {
            IsIdle = false;
            _machineUsedOnce = true;
            SubSystems.Get<ElectricitySubSystem>().OnTick += HandleMachineWasUsed;
        }
        
        private void HandleMachineWasUsed()
        {
            IsIdle = true;
            _machineUsedOnce = false;
            SubSystems.Get<ElectricitySubSystem>().OnTick -= HandleMachineWasUsed;
        }

        /// <summary>Powered or unpowered on examine, at any range (examine.md §7).</summary>
        public virtual void AppendSections(IExaminable examinable, List<ExamineSection> sections) =>
            ExamineDeviceKeys.AppendPower(PowerStatus == PowerStatus.Powered, sections);
    }
}
