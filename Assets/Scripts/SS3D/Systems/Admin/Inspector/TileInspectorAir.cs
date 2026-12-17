using System.Collections.Generic;
using System.Globalization;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// Server: the Tile kind's Atmosphere section, on the one atmos cell of the tile. Pressure scales the cell's moles, so
    /// the mix keeps its shares; Normal air and Vacuum hold the cell at a mix, and undo puts the old one back. The room
    /// evens it out from there, as it would a breach or a canister.
    /// </summary>
    public static class TileInspectorAir
    {
        public const string PressureKey = "tile.air.pressure";
        public const string TemperatureKey = "tile.air.temperature";
        public const string NormalKey = "tile.air.normal";
        public const string VacuumKey = "tile.air.vacuum";
        public const string IgniteKey = "tile.air.ignite";

        public const float MaxPressure = 10000f;
        public const float MaxCelsius = 10000f;
        private const float Kelvin = 273.15f;
        /// <summary>Well past plasma's ignition point, as a welder's flame is.</summary>
        private const float IgniteTemperature = 1000f;
        private const float ShownShare = 0.005f;

        /// <summary>The cell's pressure in kPa, or false when the tile has no air (outside the map's cells, or a wall).</summary>
        public static bool TryRead(TileCoord coord, out AtmosCellDebugInfo info)
        {
            info = default;
            return SubSystems.TryGet(out AtmosSubSystem atmos) && atmos.Simulation != null
                && atmos.Simulation.TryGetCellDebugInfo(coord, out info) && info.State != AtmosCellState.Blocked;
        }

        public static void Build(InspectBuilder builder, TileCoord coord)
        {
            InspectSectionBuilder section = builder.Section("Atmosphere", "gas", "atmos");
            if (!TryRead(coord, out AtmosCellDebugInfo info))
            {
                section.Text("Air", "None: a wall fills it, or it is off the station's air");
                return;
            }

            AtmosSimulation simulation = SubSystems.Get<AtmosSubSystem>().Simulation;
            AtmosLedgerSite cells = SubSystems.Get<AtmosSubSystem>().LedgerSite;
            float pressure = Mathf.Round(info.Pressure * 10f) / 10f;
            float celsius = Mathf.Round((info.Temperature - Kelvin) * 10f) / 10f;
            section.Number(PressureKey, "Pressure", pressure, 0f, MaxPressure, "kPa", kpa => SetPressure(cells, coord, kpa));
            section.Number(TemperatureKey, "Temperature", celsius, -Kelvin, MaxCelsius, "°C", c => cells.SetKelvinNow(coord, c + Kelvin, MatterAccount.Admin));
            section.Meter("Mix", OxygenShare(simulation, coord), MixOf(simulation, coord), "atmos");
            section.UndoableAction(NormalKey, "Normal air", () => Hold(cells, coord, StationAir(1f), AtmosConstants.StandardTemperature, "Normal air"))
                .WithIcon("wind");
            section.Action(IgniteKey, "Ignite", () => Ignite(coord)).WithIcon("burn");
            section.UndoableAction(VacuumKey, "Vacuum", () => Hold(cells, coord, new float[GasCount()], info.Temperature, "Vacuum"), danger: true)
                .WithIcon("xCircle");
            if (pressure < 10f)
            {
                builder.SetStatus("Vacuum", "warn", "xCircle");
            }
            else if (info.BurnIntensity > 0f)
            {
                builder.SetStatus("Burning", "danger", "burn");
            }
        }

        /// <summary>
        /// Scales the cell's moles to <paramref name="kpa"/>; an empty cell gets station air at that pressure. Admin edits go
        /// through the ledger from the admin account (Decision 72).
        /// </summary>
        private static void SetPressure(AtmosLedgerSite cells, TileCoord coord, float kpa)
        {
            AtmosSimulation simulation = cells.Simulation;
            float[] moles = MolesOf(simulation, coord);
            float now = simulation.GetCellPressure(coord);
            simulation.TryGetCellTemperature(coord, out float temperature);
            if (now <= 0.01f)
            {
                cells.HoldNow(coord, StationAir(kpa / AtmosConstants.StandardPressure), temperature, MatterAccount.Admin);
                return;
            }

            float scale = kpa / now;
            for (int i = 0; i < moles.Length; i++)
            {
                moles[i] *= scale;
            }

            cells.HoldNow(coord, moles, temperature, MatterAccount.Admin);
        }

        /// <summary>Holds the cell at a mix once; undo puts back the mix and temperature it had.</summary>
        private static InspectDone Hold(AtmosLedgerSite cells, TileCoord coord, float[] moles, float temperature, string what)
        {
            AtmosSimulation simulation = cells.Simulation;
            float[] before = MolesOf(simulation, coord);
            simulation.TryGetCellTemperature(coord, out float beforeTemperature);
            cells.HoldNow(coord, moles, temperature, MatterAccount.Admin);
            return new InspectDone(what, () =>
            {
                cells.HoldNow(coord, before, beforeTemperature, MatterAccount.Admin);
                return "the air it had";
            });
        }

        private static string Ignite(TileCoord coord)
        {
            if (!SubSystems.Get<AtmosSubSystem>().ServerExposeHeat(coord, IgniteTemperature))
            {
                throw new InspectRefusedException("Nothing here catches: it needs oxygen and plasma, and not to be burning already");
            }

            return "Set it alight";
        }

        /// <summary>Each gas over half a percent, by its symbol: "O₂ 21 · N₂ 79".</summary>
        /// <summary>Oxygen's share of the cell's moles: the Mix bar's coloured part, as the bible draws it.</summary>
        private static float OxygenShare(AtmosSimulation simulation, TileCoord coord)
        {
            float[] moles = MolesOf(simulation, coord);
            float total = 0f;
            foreach (float m in moles)
            {
                total += m;
            }

            int oxygen = AtmosConstants.Oxygen.Value;
            return total > 0f && oxygen < moles.Length ? moles[oxygen] / total : 0f;
        }

        private static string MixOf(AtmosSimulation simulation, TileCoord coord)
        {
            float[] moles = MolesOf(simulation, coord);
            float total = 0f;
            foreach (float m in moles)
            {
                total += m;
            }

            if (total <= 0f)
            {
                return "Vacuum";
            }

            List<string> parts = new();
            IReadOnlyList<ReagentDefinition> gases = SubSystems.Get<AtmosSubSystem>().Reagents.Gases;
            for (int slot = 0; slot < gases.Count; slot++)
            {
                ReagentDefinition gas = gases[slot];
                float share = slot < moles.Length ? moles[slot] / total : 0f;
                if (share >= ShownShare)
                {
                    parts.Add(string.Concat(gas.Symbol, " ", Mathf.RoundToInt(share * 100f).ToString(CultureInfo.InvariantCulture)));
                }
            }

            return string.Join(" · ", parts);
        }

        private static float[] MolesOf(AtmosSimulation simulation, TileCoord coord)
        {
            float[] moles = new float[GasCount()];
            for (int i = 0; i < moles.Length; i++)
            {
                simulation.TryGetGasMoles(coord, new GasId((ushort)i), out moles[i]);
            }

            return moles;
        }

        /// <summary>Station air (O₂ and N₂ in the station's shares), <paramref name="scale"/> times a standard cell's.</summary>
        private static float[] StationAir(float scale)
        {
            float[] moles = new float[GasCount()];
            moles[AtmosConstants.Oxygen.Value] = AtmosConstants.StationOxygenMoles * scale;
            moles[AtmosConstants.Nitrogen.Value] = AtmosConstants.StationNitrogenMoles * scale;
            return moles;
        }

        private static int GasCount() => Mathf.Max(AtmosConstants.DefaultGasCount, AtmosGasTable.SlotCount(SubSystems.Get<AtmosSubSystem>().Reagents));
    }
}
