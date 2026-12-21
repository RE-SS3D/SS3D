using SS3D.Data.Persistence;
using FishNet.Object.Synchronizing;
using FishNet.Object;
using System;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Audio;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Pumps its line's gas into the room (/tg/ <c>vent_pump.dm</c>). It can check the room's pressure, its line's, both or
    /// neither: on the room it fills up to a target, as rooms want; on its line it empties that down to a minimum whatever the
    /// room holds, as an engine's chamber wants.
    /// </summary>
    public sealed class VentController : AtmosPortControllerBase, IAmbientLoopState
    {
        private static readonly int VentActiveId = Animator.StringToHash("ventActive");

        private const int DefaultTargetPressureKpa = 101;

        private readonly SyncVar<int> _targetPressureKpa = new(DefaultTargetPressureKpa);

        private bool _checksRoom = true;
        private bool _checksLine;
        private int _lineMinimumKpa;

        public int TargetPressureKpa => _targetPressureKpa.Value;

        /// <summary>/tg/'s external check: stops at <see cref="TargetPressureKpa"/> in the room.</summary>
        public bool ChecksRoom => _checksRoom;

        /// <summary>/tg/'s internal check: leaves <see cref="LineMinimumKpa"/> in its line.</summary>
        public bool ChecksLine => _checksLine;

        public int LineMinimumKpa => _lineMinimumKpa;

        public static bool ShouldVentToTurf(float turfPressureKpa, int targetPressureKpa) =>
            targetPressureKpa > 0 && turfPressureKpa < targetPressureKpa;

        /// <summary>
        /// Moles to push out this tick, up to the rated flow. It pumps, so a line under the room's pressure still empties.
        /// </summary>
        /// <param name="roomTargetKpa">Null when it doesn't check the room.</param>
        /// <param name="lineMinimumKpa">Null when it doesn't check its line.</param>
        public static float ComputeVentMoles(
            float roomKpa,
            int? roomTargetKpa,
            float lineKpa,
            int? lineMinimumKpa,
            float lineKelvin,
            float lineVolume,
            float deltaTime)
        {
            if (roomKpa >= AtmosPortConstants.VentMaxPressureKpa || deltaTime <= 0f || lineKelvin <= 0f)
                return 0f;

            float moles = AtmosPortConstants.VentRatedFlowMolesPerSecond * deltaTime;
            if (roomTargetKpa is int target)
            {
                moles = ShouldVentToTurf(roomKpa, target)
                    ? Mathf.Min(moles, AtmosPipeThermo.GetMolesForPressure(target - roomKpa, lineKelvin, AtmosConstants.CellVolume))
                    : 0f;
            }

            if (lineMinimumKpa is int minimum)
            {
                moles = lineKpa > minimum
                    ? Mathf.Min(moles, AtmosPipeThermo.GetMolesForPressure(lineKpa - minimum, lineKelvin, lineVolume))
                    : 0f;
            }

            return moles;
        }

        /// <summary>
        /// A pressure setting after <paramref name="delta"/> steps of <see cref="AtmosPortConstants.VentStepKpa"/>, landing on
        /// round numbers: one step up from 101 is 110, and one down is 100.
        /// </summary>
        public static int StepPressureKpa(int currentKpa, float delta)
        {
            int steps = Mathf.RoundToInt(delta);
            if (steps == 0)
                return ClampPressureKpa(currentKpa);

            float from = currentKpa / (float)AtmosPortConstants.VentStepKpa;
            return ClampPressureKpa(((steps > 0 ? Mathf.FloorToInt(from) : Mathf.CeilToInt(from)) + steps) * AtmosPortConstants.VentStepKpa);
        }

        public void ServerSetTargetPressureKpa(int targetKpa)
        {
            if (this.RefuseOnClient()) return;
            _targetPressureKpa.Value = ClampPressureKpa(targetKpa);
        }

        public void ServerSetLineMinimumKpa(int minimumKpa)
        {
            if (this.RefuseOnClient()) return;
            _lineMinimumKpa = ClampPressureKpa(minimumKpa);
        }

        /// <summary>Everything an air alarm's mode sets but the switch.</summary>
        public void ServerApplyOrder(VentOrder order)
        {
            if (this.RefuseOnClient()) return;
            ServerSetTargetPressureKpa(order.TargetKpa);
            ServerSetChecks(room: true, line: false);
        }

        public void ServerSetChecks(bool room, bool line)
        {
            if (this.RefuseOnClient()) return;
            _checksRoom = room;
            _checksLine = line;
        }

        [Serializable]
        private sealed class VentSetup : PortSetup
        {
            [SetupField("Room target", Min = 0, Max = AtmosPortConstants.VentMaxPressureKpa, Step = 5, Unit = "kPa")]
            public int targetPressureKpa = DefaultTargetPressureKpa;

            [SetupField("Checks the room")]
            public bool checksRoom = true;

            [SetupField("Checks its pipe")]
            public bool checksLine;

            [SetupField("Pipe minimum", Min = 0, Max = AtmosPortConstants.VentMaxPressureKpa, Step = 5, Unit = "kPa")]
            public int lineMinimumKpa;
        }

        protected override PortSetup DefaultSetup() => new VentSetup();

        protected override PortSetup CurrentSetup() => new VentSetup
        {
            enabled = IsEnabled,
            targetPressureKpa = _targetPressureKpa.Value,
            checksRoom = _checksRoom,
            checksLine = _checksLine,
            lineMinimumKpa = _lineMinimumKpa,
        };

        protected override void ApplySetup(PortSetup setup)
        {
            base.ApplySetup(setup);
            if (setup is not VentSetup vent)
                return;

            ServerSetTargetPressureKpa(vent.targetPressureKpa);
            ServerSetLineMinimumKpa(vent.lineMinimumKpa);
            ServerSetChecks(vent.checksRoom, vent.checksLine);
        }

        public override TileLayer[] PipeLayers => AtmosDevicePipeResolver.VentLayers;

        protected override bool RunPortTick(
            AtmosPipeSimulation pipeSimulation,
            AtmosSimulation turfSimulation,
            float deltaTime)
        {
            if (!TryGetConnectedNetwork(out GasPipeNetworkId networkId)
                || !pipeSimulation.Registry.TryGetNetwork(networkId, out GasPipeNetworkRecord network))
            {
                return false;
            }

            float budgetMoles = ComputeVentMoles(
                turfSimulation.GetCellPressure(OriginTile),
                _checksRoom ? _targetPressureKpa.Value : null,
                network.GetPressure(AtmosConstants.DefaultGasCount),
                _checksLine ? _lineMinimumKpa : null,
                network.Temperature,
                network.Volume,
                deltaTime);

            return ReleaseToTurf(pipeSimulation, networkId, network, budgetMoles);
        }

        protected override void ApplyDeviceSpecificAnimatorState(bool flowing)
        {
            if (_animator == null)
                return;

            _animator.SetBool(VentActiveId, flowing);
        }

        public static int ClampPressureKpa(int kpa) => Mathf.Clamp(kpa, 0, AtmosPortConstants.VentMaxPressureKpa);
    }
}
