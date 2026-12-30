using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Examine;
using SS3D.Systems.Tile.Connections;
using System;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Script providing a basic implementation for IPowerConsumer.
    /// Can be used for things that need a constant amount of power at all time.
    /// </summary>
    public class BasicPowerConsumer : BasicElectricDevice, IPowerConsumer, IExamineContentProvider
    {
        /// <summary>Kilowatts drawn while powered; admins can change it in the inspector.</summary>
        [SerializeField, AdminEditable(nameof(SetPowerNeeded), Min = 0f, Max = MaxAdminPowerKw)]
        private float _powerConsumption = 1f;

        [SerializeField]
        private PowerChannel _channel = PowerChannel.Equipment;

        private readonly SyncVar<PowerStatus> _powerStatus = new();

        // kW on top of the standing draw, for the next tick only.
        private float _spendingKw;

        protected override void OnAwake()
        {
            base.OnAwake();
            _powerStatus.OnChange += SyncPowerStatus;
        }
        public float PowerNeeded => _powerConsumption + _spendingKw;
        public PowerChannel Channel => _channel;
        public event EventHandler<PowerStatus> OnPowerStatusUpdated;
        public PowerStatus PowerStatus
        {
            get => _powerStatus.Value;
            set
            {
                // SyncVar is server-authoritative — client assigns spam FishNet
                // "Cannot complete operation as server when server is not active".
                // Allow EditMode/offline (null or unspawned NetworkObject); block pure clients only.
                // NetworkObject first — IsServer NREs when _networkObjectCache is null.
                if (NetworkObject != null && NetworkObject.IsSpawned && !IsServerInitialized)
                {
                    return;
                }

                _powerStatus.Value = value;
            }
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            OnPowerStatusUpdated?.Invoke(this, _powerStatus.Value);
        }

        /// <summary>The highest draw an admin can set, in kilowatts.</summary>
        public const float MaxAdminPowerKw = 1000f;

        /// <summary>Server: a new draw in kilowatts; the circuit reads it on its next tick.</summary>
        public void SetPowerNeeded(float kilowatts)
        {
            _powerConsumption = MathF.Max(kilowatts, 0);
            NotifyDrawChanged();
        }

        public void Init(float powerConsumption, PowerChannel channel = PowerChannel.Equipment)
        {
            _powerConsumption = MathF.Max(powerConsumption, 0);
            _channel = channel;
            NotifyDrawChanged();
        }

        /// <summary>
        /// Server: draws <paramref name="joules"/> more from the room in the next tick (/tg/ <c>use_energy</c>), as an airlock
        /// does each time it moves.
        /// </summary>
        public void UseEnergyOnce(float joules)
        {
            if (!SubSystems.TryGet(out ElectricitySubSystem electricity))
            {
                return;
            }

            if (_spendingKw <= 0f)
            {
                electricity.OnTick += StopSpending;
            }

            _spendingKw += joules / 1000f / electricity.TickSeconds;
            electricity.NotifyDrawChanged(this);
        }

        /// <summary>
        /// <see cref="UseEnergyOnce(float)"/> for a device that may have no consumer, when <paramref name="when"/> holds.
        /// </summary>
        public static void UseEnergyOnce(BasicPowerConsumer consumer, bool when, float joules)
        {
            if (when && consumer != null)
            {
                consumer.UseEnergyOnce(joules);
            }
        }

        // OnTick comes after the tick has handed out power, so the draw was counted once.
        private void StopSpending()
        {
            _spendingKw = 0f;
            if (SubSystems.TryGet(out ElectricitySubSystem electricity))
            {
                electricity.OnTick -= StopSpending;
                electricity.NotifyDrawChanged(this);
            }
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

        /// <summary>Powered or unpowered on examine, at any range (examine.md §7).</summary>
        public void AppendSections(IExaminable examinable, List<ExamineSection> sections) =>
            ExamineDeviceKeys.AppendPower(PowerStatus == PowerStatus.Powered, sections);
    }
}
