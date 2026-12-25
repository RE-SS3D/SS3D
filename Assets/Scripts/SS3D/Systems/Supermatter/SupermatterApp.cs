using System.IO;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Computers;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// The supermatter monitor as an app (pda.md §3; /tg/ <c>sm_monitor.dm</c>): the crystal's state read over the network, and
    /// an alert when it starts to delaminate, for a device told to watch it.
    /// </summary>
    public sealed class SupermatterApp : ComputerApp
    {
        public const string AppId = "supermatter";

        /// <summary><see cref="ComputerInput.Value"/> 1: alert this device; 0: don't.</summary>
        public const byte Watch = 1;

        /// <summary>Gases under this share of the mix are left out.</summary>
        private const float LeastShare = 0.001f;

        private SupermatterCrystal _crystal;
        private float _shownClock;
        private bool _watches;

        public override string Id => AppId;

        public override void Write(BinaryWriter data)
        {
            SupermatterReading reading = new() { Watched = _watches };
            SupermatterCrystal crystal = Crystal();
            if (crystal != null)
            {
                Fill(reading, crystal);
            }

            reading.Write(data);
        }

        public override void Input(in ComputerInput input)
        {
            if (input.Action == Watch)
            {
                _watches = input.Value != 0;
                Changed();
            }
        }

        public override void Run(float seconds)
        {
            if (!IsOpen)
            {
                return;
            }

            SupermatterCrystal crystal = Crystal();
            float clock = crystal != null ? crystal.Model.Clock : -1f;
            if (!Mathf.Approximately(clock, _shownClock))
            {
                _shownClock = clock;
                Changed();
            }
        }

        protected override void OnRemoved() => Follow(null);

        private static void Fill(SupermatterReading reading, SupermatterCrystal crystal)
        {
            SupermatterModel model = crystal.Model;
            reading.HasCrystal = true;
            reading.Status = model.Status;
            reading.Integrity = model.IntegrityPercent;
            reading.Energy = model.InternalEnergy;
            reading.Moles = model.Gas.TotalMoles;
            reading.Kelvin = model.Gas.Temperature;
            reading.KelvinLimit = model.TemperatureLimit;
            reading.Waste = model.WasteMultiplier;
            reading.Countdown = model.CountingDown ? Mathf.Max(0f, crystal.CountdownRemainingSeconds) : 0f;

            ReagentRegistry reagents = SubSystems.TryGet(out AtmosSubSystem atmos) ? atmos.Reagents : null;
            for (int gas = 0; reagents != null && gas < reagents.Gases.Count && reading.Moles > 0f; gas++)
            {
                float share = model.Gas.MolesOf(gas) / reading.Moles;
                if (share >= LeastShare)
                {
                    reading.Gases.Add((reagents.Gases[gas].DisplayName, share));
                }
            }

            reading.Gases.Sort((a, b) => b.Share.CompareTo(a.Share));
        }

        /// <summary>The nearest crystal, as at the monitoring console; kept until it is gone.</summary>
        private SupermatterCrystal Crystal()
        {
            if (_crystal != null && _crystal.isActiveAndEnabled)
            {
                return _crystal;
            }

            SupermatterCrystal nearest = null;
            float best = float.MaxValue;
            foreach (SupermatterCrystal candidate in SceneRegistry<SupermatterCrystal>.All)
            {
                if (candidate == null)
                {
                    continue;
                }

                float distance = (candidate.transform.position - Device.transform.position).sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    nearest = candidate;
                }
            }

            Follow(nearest);
            return nearest;
        }

        private void Follow(SupermatterCrystal crystal)
        {
            if (!ReferenceEquals(_crystal, null))
            {
                _crystal.AlarmSounded -= HandleAlarm;
            }

            _crystal = crystal;
            if (crystal != null)
            {
                crystal.AlarmSounded += HandleAlarm;
            }
        }

        private void HandleAlarm(SupermatterAlarm alarm)
        {
            if (_watches && alarm != SupermatterAlarm.None && Device.HasSignal)
            {
                Device.ServerAlert();
            }
        }
    }
}
