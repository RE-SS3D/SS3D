using SS3D.Systems.Substances;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Drying on the floor (<see cref="FloorLiquidTiles.Age"/>), in Burst over every wet tile, asleep or not: what dries up
    /// goes, and what stains dries where it lies, though not while something that stays wet lies with it.
    /// </summary>
    /// <summary>Litres of a kind a job left on a tile for the ledger to take off it, and how it goes (<see cref="FloorLiquidAgeJob.Book"/>).</summary>
    internal struct FloorLiquidLost
    {
        public int Cell;
        public byte Kind;
        public FloorLiquidLoss How;
        public float Litres;
        public float Held;
    }

    [BurstCompile]
    internal struct FloorLiquidAgeJob : IJob
    {
        /// <summary>
        /// What dries up loses a share of itself, at most of a full film (it dries off its surface, so a deep pool lasts:
        /// owner, 2026-12-13, a flood was half gone in 40 s), and this share of a full film besides, so the last of it goes
        /// too. The rate is such that a full film takes its DrySeconds.
        /// </summary>
        public const float LeastDrying = 0.15f;

        public NativeArray<FloorLiquidCell> Cells;
        public NativeArray<int> WetSlots;
        public NativeArray<int> AwakeSlots;
        public NativeList<int> Wet;
        public NativeList<int> Awake;
        [ReadOnly] public NativeArray<FloorLiquidKind> Kinds;
        public NativeList<int> Order;
        public NativeList<int> Touched;
        public float Seconds;

        /// <summary>Only cells whose index leaves <see cref="Slice"/> over <see cref="Slices"/> are aged.</summary>
        public int Slice;
        public int Slices;
        public float FilmLitres;

        /// <summary>ln(1 + 1 / <see cref="LeastDrying"/>): the share's pace, so a full film takes its DrySeconds.</summary>
        public float DryTimes;

        /// <summary>
        /// What dries up stays on the tile and goes into <see cref="Dried"/>, for the ledger to take as vapour (Decision 68);
        /// false takes it off here, with no ledger to book it on.
        /// </summary>
        public bool Book;

        public NativeList<FloorLiquidLost> Dried;

        public void Execute()
        {
            Order.Clear();
            Order.AddRange(Wet.AsArray());
            for (int i = 0; i < Order.Length; i++)
            {
                int cell = Order[i];
                if (cell % Slices != Slice)
                {
                    continue;
                }

                FloorLiquidCell tile = Cells[cell];
                float litres = tile.Litres;
                float stains = 0f;
                float drying = 0f;
                bool dried = false;
                int booked = Dried.IsCreated ? Dried.Length : 0;
                float bookedLitres = 0f;
                for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
                {
                    int kind = tile.Mix.Kinds[slot];
                    float held = tile.Mix.Litres[slot];
                    if (kind == 0 || held <= 0f)
                    {
                        continue;
                    }

                    FloorLiquidKind traits = Kinds[kind];
                    if (traits.Drying == FloorLiquidDrying.Stains)
                    {
                        stains += held;
                        drying += held / litres * Seconds / traits.DrySeconds;
                    }
                    else if (traits.Drying == FloorLiquidDrying.DriesUp)
                    {
                        float film = traits.Thickness * FilmLitres;
                        float lost = (Mathf.Min(litres, film) + LeastDrying * film) * held / litres * DryTimes * Seconds / traits.DrySeconds;

                        // A trace goes whole: a share of it each time would never end.
                        lost = held - lost < FloorLiquidMix.Trace ? held : lost;
                        if (Book)
                        {
                            Dried.Add(new FloorLiquidLost { Cell = cell, Kind = (byte)kind, How = FloorLiquidLoss.Dries, Litres = Mathf.Min(lost, held), Held = held });
                            bookedLitres += Mathf.Min(lost, held);
                            continue;
                        }

                        tile.Mix.Litres[slot] = Mathf.Max(held - lost, 0f);
                        dried = true;
                    }
                }

                // What would be left is less than lies wet: the rest of what dries up goes with it, as it would here.
                if (Book && litres - bookedLitres < FloorLiquidTiles.DryLitres)
                {
                    for (int entry = booked; entry < Dried.Length; entry++)
                    {
                        FloorLiquidLost whole = Dried[entry];
                        whole.Litres = whole.Held;
                        Dried[entry] = whole;
                    }
                }

                float most = stains / litres;
                float dryness = Mathf.Max(tile.Dryness, Mathf.Min(tile.Dryness + drying, most));
                if (!dried && dryness == tile.Dryness)
                {
                    continue;
                }

                // What dries up takes its heat with it: what is left keeps its temperature (Decision 55).
                float kelvin = FloorLiquidTileHeat.KelvinOf(tile);
                tile.Dryness = dryness;
                FloorLiquidStepJob.Measure(ref tile, Kinds, FilmLitres);
                tile.Heat = kelvin * tile.Capacity;
                if (tile.Litres < FloorLiquidTiles.DryLitres)
                {
                    FloorLiquidList.Remove(Awake, AwakeSlots, cell);
                    FloorLiquidList.Remove(Wet, WetSlots, cell);
                    tile = default;
                }

                Cells[cell] = tile;
                Touched.Add(cell);
            }
        }
    }
}
