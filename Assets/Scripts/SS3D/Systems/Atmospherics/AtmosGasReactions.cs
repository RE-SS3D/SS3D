using System;
using SS3D.Core;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Substances;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// The gas recipes by gas slot, copied from the <see cref="RecipeTable"/> once when the simulation that owns this is built
    /// (2026-12_matter-model.md Decision 89), and the job that runs them in the cells.
    /// </summary>
    public sealed class AtmosGasReactions : IDisposable
    {
        private const int Slots = AtmosConstants.MaxGasTypes;

        private readonly float _coldestKelvin = float.PositiveInfinity;
        private NativeArray<GasReaction> _reactions;
        private NativeArray<float> _uses;
        private NativeArray<float> _makes;
        private NativeArray<double> _ran;
        private readonly RecipeRow[] _rows;

        private AtmosGasReactions(int count, float coldestKelvin)
        {
            _coldestKelvin = coldestKelvin;
            _reactions = new NativeArray<GasReaction>(count, Allocator.Persistent);
            _uses = new NativeArray<float>(count * Slots, Allocator.Persistent);
            _makes = new NativeArray<float>(count * Slots, Allocator.Persistent);
            _ran = new NativeArray<double>(count, Allocator.Persistent);
            _rows = new RecipeRow[count];
        }

        public int Count => _reactions.Length;

        /// <summary>The server's gas recipes, or the plasma fire alone where no registry is loaded.</summary>
        public static AtmosGasReactions ForServer(ReagentRegistry registry)
        {
            if (registry != null && SubSystems.TryGet(out SubstancesSubSystem substances) && substances.Table != null)
                return From(substances.Table, registry);

            Debug.LogWarning("Atmos started without the substances' recipes: only the built-in plasma fire reacts.");
            return PlasmaFireOnly();
        }

        /// <summary>The registry's gas recipes. One without the plasma fire is an error: nothing would burn.</summary>
        public static AtmosGasReactions From(RecipeTable table, ReagentRegistry registry)
        {
            var reactions = new AtmosGasReactions(table.Gas.Count, table.ColdestGasKelvin);
            bool burnsPlasma = false;
            for (int i = 0; i < table.Gas.Count; i++)
            {
                RecipeRow row = table.Gas[i];
                reactions._rows[i] = row;
                foreach (RecipeRow.Part part in row.Ingredients)
                    reactions._uses[i * Slots + SlotOf(registry, part)] += part.Moles;

                foreach (RecipeRow.Part part in row.Results)
                    reactions._makes[i * Slots + SlotOf(registry, part)] += part.Moles;

                int fuel = SlotOf(registry, row.Ingredients[0]);
                reactions._reactions[i] = new GasReaction { Rate = row.Rate, JoulesPerBatch = row.JoulesPerBatch, Fuel = fuel };
                burnsPlasma |= fuel == AtmosConstants.Plasma.Value;
            }

            if (!burnsPlasma)
                Debug.LogError($"{registry.name} has no gas recipe that burns plasma; plasma won't burn.");

            return reactions;
        }

        /// <summary>The plasma fire alone, for a simulation with no registry, as <see cref="GasDefaults"/> is for its heats.</summary>
        public static AtmosGasReactions PlasmaFireOnly()
        {
            var reactions = new AtmosGasReactions(1, AtmosFluxConstants.PlasmaIgnitionTemperature);
            reactions._reactions[0] = new GasReaction
            {
                Rate = new ReactionRate(AtmosFluxConstants.PlasmaIgnitionTemperature, float.PositiveInfinity,
                    AtmosFluxConstants.PlasmaBurnRate, 0f, AtmosFluxConstants.PlasmaScaleAtIgnition,
                    AtmosFluxConstants.PlasmaIgnitionTemperature),
                JoulesPerBatch = AtmosFluxConstants.FireEnergyPerMole,
                Fuel = AtmosConstants.Plasma.Value,
            };
            reactions._uses[AtmosConstants.Plasma.Value] = 1f;
            reactions._uses[AtmosConstants.Oxygen.Value] = AtmosFluxConstants.OxygenPerPlasma;
            reactions._makes[AtmosConstants.CarbonDioxide.Value] = 1f;
            return reactions;
        }

        /// <summary>One tick of every recipe over the active cells, in place.</summary>
        public void Run(NativeArray<int> activeCells, NativeArray<float> moles, NativeArray<AtmosCellMeta> cellMeta,
            NativeArray<float> burnIntensity, NativeArray<float> specificHeats, int gasTypeCount, float deltaTime)
        {
            if (Count == 0)
                return;

            new ReactAtmosJob
            {
                MaxGasTypes = Slots,
                GasTypeCount = gasTypeCount,
                ColdestKelvin = _coldestKelvin,
                DeltaTime = deltaTime,
                Reactions = _reactions,
                Uses = _uses,
                Makes = _makes,
                ActiveCells = activeCells,
                SpecificHeat = specificHeats,
                Moles = moles,
                CellMeta = cellMeta,
                BurnIntensity = burnIntensity,
                Ran = _ran,
            }.Schedule().Complete();
        }

        /// <summary>Moles of gas slot <paramref name="gas"/> the cells' reactions made, less used, that the ledger hasn't booked yet.</summary>
        public double Unbooked(int gas)
        {
            double net = 0d;
            for (int i = 0; i < _ran.Length; i++)
                net += _ran[i] * (_makes[i * Slots + gas] - _uses[i * Slots + gas]);

            return net;
        }

        /// <summary>Batches recipe <paramref name="reaction"/> ran since last taken, and its row (null for the built-in plasma fire).</summary>
        public float TakeRan(int reaction, out RecipeRow row)
        {
            row = _rows[reaction];
            var batches = (float)_ran[reaction];
            _ran[reaction] = 0d;
            return batches;
        }

        public void Dispose()
        {
            if (_reactions.IsCreated) _reactions.Dispose();
            if (_uses.IsCreated) _uses.Dispose();
            if (_makes.IsCreated) _makes.Dispose();
            if (_ran.IsCreated) _ran.Dispose();
        }

        private static int SlotOf(ReagentRegistry registry, RecipeRow.Part part) =>
            registry.TryGetGasIndex(registry.Get(part.Reagent), out int slot)
                ? slot
                : throw new InvalidOperationException($"{registry.IdOf(part.Reagent)} has no gas form");
    }
}
