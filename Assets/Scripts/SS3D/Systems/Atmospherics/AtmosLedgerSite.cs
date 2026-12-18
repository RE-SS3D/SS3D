using Unity.Collections;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Atmos's gas cells as the exchange ledger sees them (2026-12_matter-model.md, Decision 63): a site per cell, by atmos's
    /// cell index; a reagent with a gas form moves as moles of its gas slot, carrying moles × its specific heat × the cell's
    /// temperature in joules. Cells take only reagents atmos carries.
    /// </summary>
    public sealed class AtmosLedgerSite : IMatterReservoirs
    {
        // A cell holding less than this many J/K (a near vacuum) takes no heat: it would swing wildly.
        public const float MinimumHeatCapacity = 1.2673513f;

        private const float CosmicBackgroundTemperature = 2.7f;
        private const float HoldTolerance = 1e-3f;

        private readonly AtmosSimulation _simulation;
        private readonly float[] _specificHeats;
        private readonly int[] _gasOfReagent;
        private readonly List<TileCoord> _coords = new();

        /// <param name="gasOfReagent">For each registry index, its gas slot, or -1 for a reagent atmos doesn't carry.</param>
        public AtmosLedgerSite(AtmosSimulation simulation, float[] specificHeats, int[] gasOfReagent)
        {
            _simulation = simulation;
            _specificHeats = specificHeats;
            _gasOfReagent = gasOfReagent ?? new int[0];
        }

        public AtmosSimulation Simulation => _simulation;

        private MatterLedger _ledger;

        /// <summary>
        /// The ledger these cells are bound to, every write between them and another place goes through it: the server's
        /// (<see cref="SubstancesSubSystem.Ledger"/>) unless one is set (tests).
        /// </summary>
        public MatterLedger Ledger
        {
            get => _ledger ?? (SubSystems.TryGet(out SubstancesSubSystem substances) ? substances.Ledger : null);
            set => _ledger = value;
        }

        /// <summary>
        /// Takes up to <paramref name="moles"/> of a gas from the cell at <paramref name="coord"/> to an External account at
        /// once, through the ledger; returns the moles moved.
        /// </summary>
        public float TakeGasNow(TileCoord coord, GasId gas, float moles, MatterAccount to)
        {
            ushort reagent = ReagentOf(gas.Value);
            return Ledger != null && reagent != ReagentRegistry.None && TryGetSite(coord, out MatterSite cell)
                ? Ledger.TransferNow(cell, MatterSite.External(to), reagent, moles)
                : 0f;
        }

        /// <summary>
        /// Gives <paramref name="moles"/> of a gas from an External account to the cell at once, at <paramref name="kelvin"/>
        /// (0: the cell's own), through the ledger; returns the moles moved.
        /// </summary>
        public float GiveGasNow(TileCoord coord, GasId gas, float moles, float kelvin, MatterAccount from)
        {
            ushort reagent = ReagentOf(gas.Value);
            return Ledger != null && reagent != ReagentRegistry.None && TryGetSite(coord, out MatterSite cell)
                ? Ledger.TransferNow(MatterSite.External(from), cell, reagent, moles, kelvin)
                : 0f;
        }

        /// <summary>
        /// Brings the cell at <paramref name="coord"/> to the mix <paramref name="moles"/> (a gas slot each) at
        /// <paramref name="kelvin"/> at once, every gas and the heat to or from an External account through the ledger: a map's
        /// held source or an admin's edit. A cell already within a thousandth of it, and a wall, are left alone.
        /// </summary>
        public void HoldNow(TileCoord coord, float[] moles, float kelvin, MatterAccount account)
        {
            if (!_simulation.TryGetCellIndex(coord, out int index) || _simulation.CellMeta[index].State == AtmosCellState.Blocked)
            {
                return;
            }

            for (int gas = 0; gas < _simulation.GasTypeCount; gas++)
            {
                float change = (gas < moles.Length ? moles[gas] : 0f) - _simulation.GetMoles(coord, new GasId((ushort)gas));
                if (change > HoldTolerance)
                {
                    GiveGasNow(coord, new GasId((ushort)gas), change, kelvin, account);
                }
                else if (change < -HoldTolerance)
                {
                    TakeGasNow(coord, new GasId((ushort)gas), -change, account);
                }
            }

            if (_simulation.TryGetCellTemperature(coord, out float now) && Mathf.Abs(now - kelvin) > HoldTolerance)
            {
                SetKelvinNow(coord, kelvin, account);
            }
        }

        /// <summary>
        /// Brings the cell at <paramref name="coord"/> to <paramref name="kelvin"/> at once by heat to or from an External
        /// account, through the ledger; false where the cell holds no gas to take heat.
        /// </summary>
        public bool SetKelvinNow(TileCoord coord, float kelvin, MatterAccount account)
        {
            if (Ledger == null || !TryGetSite(coord, out MatterSite cell) || !TryGetHeat(cell.Index, out float now, out float capacity))
            {
                return false;
            }

            AddHeatNow(coord, (kelvin - now) * capacity, account);
            return true;
        }

        /// <summary>
        /// Heats the cell at <paramref name="coord"/> by <paramref name="joules"/> from an External account at once, or cools it
        /// into the account when negative, through the ledger; a cell with no gas to hold it is left alone.
        /// </summary>
        public void AddHeatNow(TileCoord coord, float joules, MatterAccount account)
        {
            if (Ledger == null || !TryGetSite(coord, out MatterSite cell))
            {
                return;
            }

            MatterSite external = MatterSite.External(account);
            if (joules > 0f)
            {
                Ledger.HeatNow(external, cell, joules);
            }
            else if (joules < 0f)
            {
                Ledger.HeatNow(cell, external, -joules);
            }
        }

        /// <summary>
        /// Books what the simulation did without the ledger since last time (Decisions 98, 99): gas vented to space, air that a
        /// wall or floor change emptied or filled, and the recipes its cells ran. Once a tick, after it.
        /// </summary>
        public void BookOutstanding()
        {
            if (Ledger == null)
            {
                return;
            }

            AtmosLosses losses = _simulation.Losses;
            for (int gas = 0; gas < _simulation.GasTypeCount; gas++)
            {
                ushort reagent = ReagentOf(gas);
                if (reagent != ReagentRegistry.None)
                {
                    Ledger.BookLoss(MatterAccount.Space, reagent, losses.TakeVented(gas), 0d);
                    Ledger.BookLoss(MatterAccount.Structure, reagent, losses.TakeBuilt(gas), 0d);
                }
            }

            Ledger.BookLoss(MatterAccount.Space, MatterLedger.Heat, 0d, losses.TakeVented(AtmosConstants.MaxGasTypes));
            Ledger.BookLoss(MatterAccount.Structure, MatterLedger.Heat, 0d, losses.TakeBuilt(AtmosConstants.MaxGasTypes));
            for (int reaction = 0; reaction < _simulation.Reactions.Count; reaction++)
            {
                float batches = _simulation.Reactions.TakeRan(reaction, out RecipeRow row);
                if (row != null && batches > 0f)
                {
                    Ledger.Converted(row, batches);
                }
            }
        }

        /// <summary>For each registry index its gas slot, or -1 (the slots <see cref="AtmosGasTable"/> gives atmos).</summary>
        public static int[] GasSlots(ReagentRegistry registry)
        {
            var slots = new int[registry != null ? registry.Count : 0];
            for (ushort reagent = 0; reagent < slots.Length; reagent++)
            {
                slots[reagent] = registry.TryGetGasIndex(registry.Get(reagent), out int gas) ? gas : -1;
            }

            return slots;
        }

        /// <summary>The site of the cell at <paramref name="coord"/>; false where atmos has no cell.</summary>
        public bool TryGetSite(TileCoord coord, out MatterSite site)
        {
            site = default;
            if (_simulation == null || !_simulation.TryGetCellIndex(coord, out int index))
            {
                return false;
            }

            site = MatterSite.Cell(index);
            return true;
        }

        /// <summary>The gas slot of <paramref name="reagent"/>, or -1.</summary>
        public int GasOf(ushort reagent) =>
            reagent < _gasOfReagent.Length && _gasOfReagent[reagent] < _simulation.GasTypeCount ? _gasOfReagent[reagent] : -1;

        /// <summary>The registry index of gas slot <paramref name="gas"/>, or <see cref="ReagentRegistry.None"/>.</summary>
        public ushort ReagentOf(int gas)
        {
            for (int reagent = 0; reagent < _gasOfReagent.Length; reagent++)
            {
                if (_gasOfReagent[reagent] == gas)
                {
                    return (ushort)reagent;
                }
            }

            return ReagentRegistry.None;
        }

        /// <inheritdoc/>
        public double Total(ushort reagent)
        {
            int gas = GasOf(reagent);
            if (gas < 0)
            {
                return 0d;
            }

            double total = 0d;
            // Cell-major, a slot of MaxGasTypes a cell (GasMixture.GetMoleIndex).
            NativeArray<float>.ReadOnly moles = _simulation.MolesRead;
            for (int at = gas; at < moles.Length; at += AtmosConstants.MaxGasTypes)
            {
                total += moles[at];
            }

            // What left or changed in the cells and isn't booked yet is still theirs to the census.
            return total + _simulation.Losses.Unbooked(gas) - _simulation.Reactions.Unbooked(gas);
        }

        public float Available(int site, ushort reagent)
        {
            int gas = GasOf(reagent);
            return gas >= 0 && TryCoord(site, out TileCoord coord) ? _simulation.GetMoles(coord, new GasId((ushort)gas)) : 0f;
        }

        public bool Accepts(int site, ushort reagent) => GasOf(reagent) >= 0 && TryCoord(site, out _);

        public float Take(int site, ushort reagent, float moles)
        {
            int gas = GasOf(reagent);
            if (gas < 0 || !TryCoord(site, out TileCoord coord)
                || !_simulation.TryRemoveMoles(coord, new GasId((ushort)gas), moles, out float removed, out float kelvin))
            {
                return 0f;
            }

            return removed * SpecificHeat(gas) * kelvin;
        }

        public void Put(int site, ushort reagent, float moles, float joules)
        {
            int gas = GasOf(reagent);
            if (gas < 0 || moles <= 0f || !TryCoord(site, out TileCoord coord))
            {
                return;
            }

            float kelvin = joules / (moles * SpecificHeat(gas));
            _simulation.TryAddMolesAtTemperature(coord, new GasId((ushort)gas), moles, kelvin);
        }

        public float HeatOf(int site, ushort reagent, float moles, float kelvin)
        {
            int gas = GasOf(reagent);
            return gas >= 0 ? moles * SpecificHeat(gas) * kelvin : 0f;
        }

        public bool TryGetHeat(int site, out float kelvin, out float capacity)
        {
            kelvin = 0f;
            capacity = 0f;
            if (!TryCoord(site, out TileCoord coord) || !_simulation.TryGetCellTemperature(coord, out kelvin))
            {
                return false;
            }

            // By the site's own index: the floor asks this of every wet tile, every tick.
            NativeArray<float>.ReadOnly moles = _simulation.MolesRead;
            int first = site * AtmosConstants.MaxGasTypes;
            for (int gas = 0; gas < _simulation.GasTypeCount; gas++)
            {
                capacity += moles[first + gas] * SpecificHeat(gas);
            }

            return capacity > MinimumHeatCapacity;
        }

        public void AddHeat(int site, float joules)
        {
            if (TryGetHeat(site, out float kelvin, out float capacity) && TryCoord(site, out TileCoord coord))
            {
                _simulation.SetTemperature(coord, Mathf.Max(CosmicBackgroundTemperature, kelvin + joules / capacity));
            }
        }

        /// <summary>A cell's heat capacity in J/K.</summary>
        public float HeatCapacity(TileCoord coord)
        {
            float capacity = 0f;
            for (int gas = 0; gas < _simulation.GasTypeCount; gas++)
            {
                capacity += _simulation.GetMoles(coord, new GasId((ushort)gas)) * SpecificHeat(gas);
            }

            return capacity;
        }

        /// <summary>Gas slot <paramref name="gas"/>'s specific heat in J/(mol·K), as atmos uses it.</summary>
        public float SpecificHeat(int gas)
        {
            if (_specificHeats != null && gas < _specificHeats.Length && _specificHeats[gas] > 0f)
            {
                return _specificHeats[gas];
            }

            return gas < GasDefaults.Core.Length ? GasDefaults.Core[gas].SpecificHeat : 1f;
        }

        // Cells are only added (chunks are created, never dropped), so the index-to-tile table grows with the cell count.
        /// <summary>The tile of cell site <paramref name="site"/>; false past the simulation's cells.</summary>
        public bool TryGetCoord(int site, out TileCoord coord) => TryCoord(site, out coord);

        private bool TryCoord(int site, out TileCoord coord)
        {
            coord = default;
            if (_simulation == null || site < 0 || site >= _simulation.CellCount)
            {
                return false;
            }

            if (_coords.Count != _simulation.CellCount)
            {
                _coords.Clear();
                for (int i = 0; i < _simulation.CellCount; i++)
                {
                    _coords.Add(default);
                }

                _simulation.ForEachCell((cell, index) => _coords[index] = cell);
            }

            coord = _coords[site];
            return true;
        }
    }
}
