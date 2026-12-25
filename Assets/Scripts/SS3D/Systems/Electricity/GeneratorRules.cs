using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>How much fuel a generator has, as every client needs to know it: whether it can start, and its lamp.</summary>
    public enum GeneratorFuelState : byte
    {
        Empty = 0,
        Low = 1,
        Fine = 2,
    }

    /// <summary>
    /// A fuel generator's numbers (/tg/ <c>port_gen.dm</c>, <c>/obj/machinery/power/port_gen/pacman</c>, electricity.md §2):
    /// what it burns, how hot it runs and when it blows up. Pure, so the tests read it without a machine.
    /// </summary>
    public static class GeneratorRules
    {
        /// <summary>/tg/ <c>max_sheets</c>.</summary>
        public const int MaxSheets = 50;

        /// <summary>/tg/ <c>pre_loaded</c>: what a mapped generator starts a round with.</summary>
        public const int MappedSheets = 15;

        /// <summary>Seconds one sheet lasts at the first power level: /tg/ <c>time_per_sheet</c>, 180 of its two-second machine ticks.</summary>
        public const float SecondsPerSheet = 360f;

        /// <summary>Few enough sheets that the low-fuel lamp is lit.</summary>
        public const int LowSheets = 5;

        public const int MinLevel = 1;

        /// <summary>The highest level the limiter allows (/tg/ without an emag).</summary>
        public const int MaxSafeLevel = 4;

        /// <summary>The level that opens up without the limiter, the one that overheats.</summary>
        public const int OverdriveLevel = 5;

        /// <summary>Seconds between heat steps (/tg/ <c>SSmachines</c>).</summary>
        public const float HeatStepSeconds = 2f;

        /// <summary>/tg/: above this it blows up.</summary>
        public const int BlowUpHeat = 300;

        /// <summary>From here it shows as overheating, on the panel and to anyone who looks at it.</summary>
        public const int HotHeat = 200;

        private const int WarmUpStep = 3;
        private const int CoolDownStep = 2;

        // After a run in overdrive /tg/ drops the heat to the level's ceiling at once; here the gauge falls there.
        private const int ShedStep = 10;

        /// <summary>/tg/ rolls -7 to 7 a step; overdrive shifts the roll up by two.</summary>
        private const int Drift = 7;
        private const int OverdriveBias = 2;

        // /tg/ explosion(2, 5): walls (100) fall out to four tiles.
        public const float BlastYield = 300f;
        public const float BlastFalloff = 50f;

        public static int MaxLevel(bool limiterOff) => limiterOff ? OverdriveLevel : MaxSafeLevel;

        public static int ClampLevel(int level, bool limiterOff) => Mathf.Clamp(level, MinLevel, MaxLevel(limiterOff));

        /// <summary>Sheets burnt in <paramref name="seconds"/>: twice the power burns twice the fuel.</summary>
        public static float SheetsBurnt(int level, float seconds) => level * seconds / SecondsPerSheet;

        /// <summary>Seconds until it runs dry with this many whole sheets and this much of the one it is burning.</summary>
        public static float SecondsLeft(int sheets, float burning, int level) =>
            (sheets + Mathf.Max(0f, burning)) * SecondsPerSheet / Mathf.Max(MinLevel, level);

        public static GeneratorFuelState FuelState(int sheets, float burning) =>
            sheets <= 0 && burning <= 0f ? GeneratorFuelState.Empty
            : sheets < LowSheets ? GeneratorFuelState.Low
            : GeneratorFuelState.Fine;

        /// <summary>How many of <paramref name="offered"/> sheets go in on top of <paramref name="sheets"/>.</summary>
        public static int SheetsTaken(int sheets, int offered) => Mathf.Clamp(offered, 0, Mathf.Max(0, MaxSheets - sheets));

        /// <summary>
        /// One heat step (/tg/ <c>UseFuel</c>, <c>handleInactive</c>). <paramref name="roll"/> is 0 to 1. Up to the fourth
        /// level it settles well short of <see cref="BlowUpHeat"/>; in overdrive it climbs until it gets there.
        /// </summary>
        public static int NextHeat(int heat, bool running, int level, float roll)
        {
            if (!running)
            {
                return Mathf.Max(0, heat - CoolDownStep);
            }

            int lower = 56 + level * 10;
            if (heat < lower)
            {
                return heat + WarmUpStep;
            }

            bool overdrive = level > MaxSafeLevel;
            int upper = overdrive ? 400 : 76 + level * 10;
            if (heat > upper)
            {
                return Mathf.Max(upper, heat - ShedStep);
            }

            int drift = Mathf.RoundToInt(Mathf.Lerp(-Drift, Drift, roll)) + (overdrive ? OverdriveBias : 0);
            return Mathf.Clamp(heat + drift, lower, upper);
        }

        public static bool Overheating(int heat) => heat >= HotHeat;

        public static bool BlowsUp(int heat) => heat > BlowUpHeat;
    }
}
