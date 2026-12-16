using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Substances;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>A gas recipe as the job reads it; what a batch uses and makes is in <see cref="AtmosGasReactions"/>'s arrays.</summary>
    public struct GasReaction
    {
        public ReactionRate Rate;
        public float JoulesPerBatch;

        /// <summary>Gas slot of the first ingredient, which the rate is a share of.</summary>
        public int Fuel;
    }

    /// <summary>
    /// Runs the gas recipes in each active cell, in place: reactions are local, so no double buffering is needed. They run in
    /// table order, each on what the last left; a recipe's temperature window is checked against the cell's temperature at the
    /// start, its rate against the current one (2026-12_matter-model.md Decision 92). In the main assembly, not atmos's jobs
    /// one, for <see cref="ReactionRate"/>, the rate law every reservoir shares.
    /// </summary>
    [BurstCompile]
    public struct ReactAtmosJob : IJob
    {
        // Scalar fields first — keeps Burst job struct layout stable when native buffers are added.
        public int MaxGasTypes;
        public int GasTypeCount;
        public float ColdestKelvin;
        public float DeltaTime;

        [ReadOnly] public NativeArray<GasReaction> Reactions;

        // Moles a batch uses and makes, MaxGasTypes a reaction.
        [ReadOnly] public NativeArray<float> Uses;
        [ReadOnly] public NativeArray<float> Makes;
        [ReadOnly] public NativeArray<int> ActiveCells;
        [ReadOnly] public NativeArray<float> SpecificHeat;
        public NativeArray<float> Moles;
        public NativeArray<AtmosCellMeta> CellMeta;
        public NativeArray<float> BurnIntensity;

        /// <summary>Adds the batches each reaction ran, so the ledger can book them.</summary>
        public NativeArray<double> Ran;

        public void Execute()
        {
            int cellCount = MaxGasTypes > 0 ? Moles.Length / MaxGasTypes : 0;
            for (int activeIndex = 0; activeIndex < ActiveCells.Length; activeIndex++)
            {
                int cell = ActiveCells[activeIndex];
                if (cell < 0 || cell >= cellCount)
                    continue;

                AtmosCellMeta meta = CellMeta[cell];
                if (!meta.IsSimulated || meta.Temperature < ColdestKelvin)
                    continue;

                float startKelvin = meta.Temperature;
                for (int reaction = 0; reaction < Reactions.Length; reaction++)
                {
                    if (Reactions[reaction].Rate.RunsAt(startKelvin))
                        React(cell, reaction);
                }
            }
        }

        private void React(int cell, int reactionIndex)
        {
            GasReaction reaction = Reactions[reactionIndex];
            AtmosCellMeta meta = CellMeta[cell];
            int baseIndex = cell * MaxGasTypes;
            int batchIndex = reactionIndex * MaxGasTypes;
            float fuelPerBatch = Uses[batchIndex + reaction.Fuel];

            float batches = reaction.Rate.Batches(Moles[baseIndex + reaction.Fuel] / fuelPerBatch, meta.Temperature, DeltaTime);
            int gasCount = math.min(GasTypeCount, MaxGasTypes);
            for (int gas = 0; gas < gasCount; gas++)
            {
                float uses = Uses[batchIndex + gas];
                if (uses <= 0f)
                    continue;

                // A starved fire burns only as much as its scarcest gas allows.
                float held = Moles[baseIndex + gas];
                if (held < ReactionRate.LeastMoles)
                    return;

                batches = math.min(batches, held / uses);
            }

            float fuelBurned = batches * fuelPerBatch;
            if (fuelBurned < ReactionRate.LeastMoles)
                return;

            Ran[reactionIndex] += batches;
            float energy = AtmosThermo.HeatCapacity(Moles, SpecificHeat, cell, MaxGasTypes, gasCount) * meta.Temperature
                + batches * reaction.JoulesPerBatch;
            for (int gas = 0; gas < gasCount; gas++)
            {
                float change = batches * (Makes[batchIndex + gas] - Uses[batchIndex + gas]);
                Moles[baseIndex + gas] = math.max(0f, Moles[baseIndex + gas] + change);
            }

            float heatCapacityAfter = AtmosThermo.HeatCapacity(Moles, SpecificHeat, cell, MaxGasTypes, gasCount);
            if (heatCapacityAfter > HeatCapacityEpsilon)
                meta.Temperature = energy / heatCapacityAfter;

            meta.State = AtmosCellState.Active;
            CellMeta[cell] = meta;

            if (BurnIntensity.IsCreated && DeltaTime > 0f)
            {
                // Normalize burn rate into a stable 0–1 "fire intensity" range so the visualization can treat 1 as a strong
                // plasma fire. With the current tuning a hot plasma tile burns on the order of 4–5 mol/s, so we scale by
                // ~0.16 and clamp.
                float fireIntensity = math.saturate(fuelBurned / DeltaTime * 0.16f);
                BurnIntensity[cell] = math.max(BurnIntensity[cell], fireIntensity);
            }
        }

        private const float HeatCapacityEpsilon = 1e-6f;
    }
}
