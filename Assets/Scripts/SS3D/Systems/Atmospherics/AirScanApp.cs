using System.Collections.Generic;
using System.IO;
using SS3D.Core;
using SS3D.Systems.Computers;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>The air round the device, read by a sensor of its own, so it needs no network (/tg/ <c>atmosscan.dm</c>).</summary>
    public sealed class AirScanApp : ComputerApp
    {
        public const string AppId = "atmos";

        /// <summary>Gases under this share are left out.</summary>
        private const float LeastShare = 0.001f;

        public override string Id => AppId;

        public override void Write(BinaryWriter data) => ReadAt(Device.transform.position).Write(data);

        public override void Run(float seconds) => Changed();

        /// <summary>Server: the air at a place, on the station or aboard a shuttle.</summary>
        public static AirReading ReadAt(Vector3 position)
        {
            AirReading air = new();
            AtmosSimulation simulation = SubSystems.TryGet(out AtmosSubSystem atmos) ? atmos.Simulation : null;
            if (simulation == null)
            {
                return air;
            }

            TileCoord coord = TileMaps.TileUnder(position);
            if (!simulation.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo cell) || cell.Pressure <= 0f)
            {
                return air;
            }

            air.HasAir = true;
            air.Kpa = Mathf.Round(cell.Pressure * 10f) / 10f;
            air.Kelvin = Mathf.Round(cell.Temperature);

            IReadOnlyList<ReagentDefinition> gases = atmos.Reagents.Gases;
            float total = 0f;
            for (int gas = 0; gas < gases.Count; gas++)
            {
                total += simulation.GetMoles(coord, new GasId((ushort)gas));
            }

            for (int gas = 0; gas < gases.Count && total > 0f; gas++)
            {
                float share = simulation.GetMoles(coord, new GasId((ushort)gas)) / total;
                if (share >= LeastShare)
                {
                    air.Gases.Add((gases[gas].DisplayName, Mathf.Round(share * 1000f) / 1000f, gases[gas].GasForm.IsToxic));
                }
            }

            air.Gases.Sort((a, b) => b.Share.CompareTo(a.Share));
            return air;
        }
    }
}
