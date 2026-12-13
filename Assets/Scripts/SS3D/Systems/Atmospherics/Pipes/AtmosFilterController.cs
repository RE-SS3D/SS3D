using SS3D.Data.Persistence;
using FishNet.Object;
using System;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Splits a stream (design §6): selected gases leave by the side port, the rest carry straight
    /// on. If either outlet is full it stops.
    /// </summary>
    public sealed class AtmosFilterController : AtmosThreeWayDeviceBase
    {
        private const ulong AllGases = ulong.MaxValue;

        private int _flowLitresPerSecond = AtmosPortConstants.FilterDefaultLitresPerSecond;

        // Bit n selects gas id n, so a tick reads it without allocating.
        private ulong _selectedGases;

        public int FlowLitresPerSecond => _flowLitresPerSecond;

        public ulong SelectedGases => _selectedGases;

        public bool IsSelected(GasId gasId) => (_selectedGases & GasBit(gasId)) != 0UL;

        /// <summary>
        /// Whether either outlet has reached <see cref="AtmosPortConstants.FilterOutletLimitKpa"/>.
        /// </summary>
        public static bool IsStalled(float outletPressureKpa, float sidePressureKpa) =>
            outletPressureKpa >= AtmosPortConstants.FilterOutletLimitKpa
            || sidePressureKpa >= AtmosPortConstants.FilterOutletLimitKpa;

        /// <summary>
        /// Share of the inlet's mix to move this tick: the set flow rate, up to the rated moles.
        /// </summary>
        public static float ComputeFraction(GasPipeNetworkRecord inlet, int litresPerSecond, float deltaTime)
        {
            float inletMoles = inlet.GetTotalMoles(AtmosConstants.DefaultGasCount);
            if (inletMoles <= 0f)
                return 0f;

            float drawn = AtmosPortFlow.ComputeVolumeMoles(inletMoles, inlet.Volume, litresPerSecond, deltaTime);
            return Mathf.Min(drawn, AtmosPortConstants.FilterRatedFlowMolesPerSecond * deltaTime) / inletMoles;
        }

        [Server]
        public void ServerSetFlowLitresPerSecond(int litresPerSecond)
        {
            _flowLitresPerSecond = Mathf.Clamp(litresPerSecond, 0, AtmosPortConstants.FilterMaxLitresPerSecond);
        }

        [Server]
        public void ServerToggleGas(GasId gasId)
        {
            _selectedGases ^= GasBit(gasId);
        }

        [Serializable]
        private sealed class FilterSetup : PortSetup
        {
            public int flowLitresPerSecond = AtmosPortConstants.FilterDefaultLitresPerSecond;
            public ulong selectedGases;
        }

        /// <summary>The Settings panel sees one switch per gas; the save keeps the bitmask.</summary>
        public override object DescribeSetup() => new FilterEdit
        {
            enabled = IsEnabled,
            flowLitresPerSecond = _flowLitresPerSecond,
            oxygen = IsSelected(AtmosConstants.Oxygen),
            nitrogen = IsSelected(AtmosConstants.Nitrogen),
            carbonDioxide = IsSelected(AtmosConstants.CarbonDioxide),
            plasma = IsSelected(AtmosConstants.Plasma),
        };

        public override void ApplyEditedSetup(object setup)
        {
            if (setup is not FilterEdit edit)
                return;

            ulong gases = (edit.oxygen ? GasBit(AtmosConstants.Oxygen) : 0UL)
                | (edit.nitrogen ? GasBit(AtmosConstants.Nitrogen) : 0UL)
                | (edit.carbonDioxide ? GasBit(AtmosConstants.CarbonDioxide) : 0UL)
                | (edit.plasma ? GasBit(AtmosConstants.Plasma) : 0UL);
            ApplySetup(new FilterSetup { enabled = edit.enabled, flowLitresPerSecond = edit.flowLitresPerSecond, selectedGases = gases });
        }

        protected override PortSetup DefaultSetup() => new FilterSetup();

        // Owner hand test, 2026-12-13: the panel had no way to pick what a filter takes.
        [Serializable]
        private sealed class FilterEdit
        {
            [SetupField("On")]
            public bool enabled = true;

            [SetupField("Flow", Min = 0, Max = AtmosPortConstants.FilterMaxLitresPerSecond, Step = 5, Unit = "L/s")]
            public int flowLitresPerSecond = AtmosPortConstants.FilterDefaultLitresPerSecond;

            [SetupField("Takes O₂")]
            public bool oxygen;

            [SetupField("Takes N₂")]
            public bool nitrogen;

            [SetupField("Takes CO₂")]
            public bool carbonDioxide;

            [SetupField("Takes plasma")]
            public bool plasma;
        }

        protected override PortSetup CurrentSetup() => new FilterSetup
        {
            enabled = IsEnabled,
            flowLitresPerSecond = _flowLitresPerSecond,
            selectedGases = _selectedGases,
        };

        protected override void ApplySetup(PortSetup setup)
        {
            base.ApplySetup(setup);
            if (setup is not FilterSetup filter)
                return;

            ServerSetFlowLitresPerSecond(filter.flowLitresPerSecond);
            _selectedGases = filter.selectedGases;
        }

        /// <summary>
        /// One tick's work, split out so tests can drive it without a tile map.
        /// </summary>
        public float Filter(
            GasPipeNetworkRegistry registry,
            GasPipeNetworkRecord inlet,
            GasPipeNetworkRecord outlet,
            GasPipeNetworkRecord side,
            float deltaTime)
        {
            LastStalled = IsStalled(
                outlet.GetPressure(AtmosConstants.DefaultGasCount),
                side.GetPressure(AtmosConstants.DefaultGasCount));

            if (LastStalled)
                return 0f;

            float fraction = ComputeFraction(inlet, _flowLitresPerSecond, deltaTime);
            return registry.MoveGases(inlet, side, _selectedGases, fraction)
                + registry.MoveGases(inlet, outlet, AllGases & ~_selectedGases, fraction);
        }

        protected override bool RunThreeWayTick(
            GasPipeNetworkRegistry registry,
            GasPipeNetworkRecord back,
            GasPipeNetworkRecord front,
            GasPipeNetworkRecord side,
            float deltaTime) =>
            RecordFlow(Filter(registry, back, front, side, deltaTime), deltaTime);

        private static ulong GasBit(GasId gasId) => 1UL << gasId.Value;
    }
}
