using SS3D.Attributes;
using System.Collections.Generic;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// One connected gas pipe network with a well-mixed mole pool (design §6).
    /// </summary>
    [MatterReservoir]
    public sealed class GasPipeNetworkRecord
    {
        public GasPipeNetworkId Id { get; }
        public HashSet<GasPipeSegmentKey> Segments { get; }

        /// <summary>The segments that trade heat with their tile (<see cref="HeatExchangePipe"/>); rebuilt with the network.</summary>
        public List<GasPipeSegmentKey> HeatExchangeSegments { get; } = new();
        [SingleWriter("SS3D.Systems.Atmospherics.Pipes.GasPipeNetworkRegistry", "SS3D.Systems.Atmospherics.Pipes.PipeReservoirs", "SS3D.Systems.Atmospherics.Pipes.AtmosPipeSimulation")]
        public float[] Moles { get; }
        [SingleWriter("SS3D.Systems.Atmospherics.Pipes.GasPipeNetworkRegistry", "SS3D.Systems.Atmospherics.Pipes.PipeReservoirs", "SS3D.Systems.Atmospherics.Pipes.AtmosPipeSimulation")]
        public float Temperature { get; set; }
        public float Volume { get; set; }

        /// <summary>The glow its heat-exchange pipes were last told (<see cref="HeatGlowPublisher"/>), or null for none yet.</summary>
        public byte? SentGlow { get; set; }

        public GasPipeNetworkRecord(GasPipeNetworkId id, int gasTypeCount)
        {
            Id = id;
            Segments = new HashSet<GasPipeSegmentKey>();
            Moles = new float[gasTypeCount];
            Temperature = AtmosConstants.StandardTemperature;
        }

        public float GetPressure(int gasTypeCount) =>
            AtmosPipeThermo.GetPressure(Moles, Temperature, Volume, gasTypeCount);

        public float GetTotalMoles(int gasTypeCount) =>
            AtmosPipeThermo.GetTotalMoles(Moles, gasTypeCount);

        public float GetHeatCapacity(float[] specificHeats, int gasTypeCount) =>
            AtmosPipeThermo.GetHeatCapacity(Moles, specificHeats, gasTypeCount);

        public void RecalculateVolume()
        {
            Volume = Segments.Count * AtmosPipeConstants.SegmentVolume;
        }
    }
}
