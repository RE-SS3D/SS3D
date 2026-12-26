using System.Collections.Generic;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Tile;
using Unity.Collections;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Air through a dock (<see cref="TileSeams"/>). A cell keeps the flow of its north and east edges, and two maps
    /// joined at any quarter turn don't agree which way those are, so a seam keeps no flow: its two cells are one volume,
    /// evened out every substep.
    /// </summary>
    public struct AtmosSeamFlow
    {
        /// <summary>Closer than this the two are level (kelvin), so a calm dock lets its cells fall asleep.</summary>
        private const float LevelKelvin = 0.5f;

        public NativeArray<float> Moles;
        public NativeArray<float> MolesWrite;
        public NativeArray<AtmosCellMeta> Cells;
        public NativeArray<AtmosCellMeta> CellsWrite;
        public NativeArray<float> SpecificHeats;

        /// <summary><see cref="AtmosLosses.Vented"/>: what goes to a side that is space.</summary>
        public NativeArray<double> Vented;
        public int GasTypeCount;

        /// <summary>
        /// The two cells of every seam that air passes. A shut door's cell keeps its gas, so its state doesn't tell: its edges
        /// do, as between two tiles of one map.
        /// </summary>
        public static void FindOpen(TileSeams seams, IReadOnlyDictionary<TileCoord, int> indices, ITileQueryService query,
            List<(int A, int B)> open)
        {
            open.Clear();
            for (int i = 0; seams != null && i < seams.All.Count; i++)
            {
                TileSeam seam = seams.All[i];
                if (indices.TryGetValue(seam.A.Tile, out int a) && indices.TryGetValue(seam.B.Tile, out int b)
                    && !IsShut(seam.A, query) && !IsShut(seam.B, query))
                {
                    open.Add((a, b));
                }
            }
        }

        private static bool IsShut(TileEdge edge, ITileQueryService query) =>
            query.TryGetOccupancy(edge.Tile, out TileOccupancy occupancy)
            && (occupancy.BlockedEdges & (1 << AtmosNeighbourBuilder.DirectionToEdgeIndex(edge.Outward))) != 0;

        /// <summary>Evens out the two cells of every open seam; those that weren't level go into <paramref name="activate"/>.</summary>
        public void MixAll(List<(int A, int B)> open, HashSet<int> activate)
        {
            foreach ((int a, int b) in open)
            {
                if (Mix(a, b))
                {
                    activate.Add(a);
                    activate.Add(b);
                }
            }
        }

        /// <summary>Evens out two cells; false when they were level, or one lets no air in.</summary>
        private bool Mix(int a, int b)
        {
            bool spaceA = Cells[a].State == AtmosCellState.Vacuum;
            bool spaceB = Cells[b].State == AtmosCellState.Vacuum;
            if (Cells[a].State == AtmosCellState.Blocked || Cells[b].State == AtmosCellState.Blocked || (spaceA && spaceB))
                return false;

            if (spaceA || spaceB)
                return Vent(spaceA ? b : a);

            if (IsLevel(a, b))
                return false;

            float energy = Energy(a) + Energy(b);
            for (int gas = 0; gas < GasTypeCount; gas++)
            {
                float half = (Moles[Slot(a, gas)] + Moles[Slot(b, gas)]) * 0.5f;
                SetMoles(a, gas, half);
                SetMoles(b, gas, half);
            }

            Settle(a, energy * 0.5f);
            Settle(b, energy * 0.5f);
            return true;
        }

        private bool Vent(int cell)
        {
            float energy = Energy(cell) * 0.5f;
            if (energy <= 0f)
                return false;

            for (int gas = 0; gas < GasTypeCount; gas++)
            {
                float half = Moles[Slot(cell, gas)] * 0.5f;
                Vented[gas] += half;
                SetMoles(cell, gas, half);
            }

            Vented[AtmosConstants.MaxGasTypes] += energy;
            Settle(cell, energy);
            return true;
        }

        private bool IsLevel(int a, int b)
        {
            if (Mathf.Abs(Cells[a].Temperature - Cells[b].Temperature) > LevelKelvin)
                return false;

            for (int gas = 0; gas < GasTypeCount; gas++)
            {
                float difference = AtmosFluxConstants.PressureKpa(Moles[Slot(a, gas)], Cells[a].Temperature, Cells[a].Volume)
                    - AtmosFluxConstants.PressureKpa(Moles[Slot(b, gas)], Cells[b].Temperature, Cells[b].Volume);
                if (Mathf.Abs(difference) > AtmosFluxConstants.PartialPressureEpsilon)
                    return false;
            }

            return true;
        }

        private float Energy(int cell) =>
            AtmosThermo.HeatCapacity(Moles, SpecificHeats, cell, AtmosConstants.MaxGasTypes, GasTypeCount) * Cells[cell].Temperature;

        private void Settle(int cell, float energy)
        {
            AtmosCellMeta meta = Cells[cell];
            meta.Temperature = AtmosThermo.ResolveTemperature(energy,
                AtmosThermo.HeatCapacity(Moles, SpecificHeats, cell, AtmosConstants.MaxGasTypes, GasTypeCount),
                AtmosThermo.TotalMoles(Moles, cell, AtmosConstants.MaxGasTypes, GasTypeCount), AtmosConstants.SpaceTemperature);
            meta.State = AtmosCellState.Active;
            Cells[cell] = meta;
            CellsWrite[cell] = meta;
        }

        private void SetMoles(int cell, int gas, float moles)
        {
            Moles[Slot(cell, gas)] = moles;
            MolesWrite[Slot(cell, gas)] = moles;
        }

        private static int Slot(int cell, int gas) => (cell * AtmosConstants.MaxGasTypes) + gas;
    }
}
