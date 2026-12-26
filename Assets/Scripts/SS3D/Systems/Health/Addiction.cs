using System;
using SS3D.Systems.Substances;

namespace SS3D.Systems.Health
{
    /// <summary>One body's need for one kind of drug (<see cref="Addiction"/>).</summary>
    public struct AddictionState
    {
        public float Points;

        /// <summary>Since the last of the drug left the blood, while hooked.</summary>
        public float SecondsWithout;

        public bool IsHooked;
    }

    /// <summary>
    /// How a body gets hooked and gets over it (chemistry.md §8c), with /tg/'s numbers (<c>withdrawal/_addiction.dm</c>): points
    /// for each mL used up, withdrawal in three stages once the blood is clean, and points lost faster the worse it gets. What a
    /// stage does stands in for /tg/'s mood penalty. One rule for every drug; a reagent says its kind and how much hooks. Pure:
    /// <see cref="BodyAddictions"/> keeps a body's.
    /// </summary>
    public static class Addiction
    {
        public const float HookedAt = 600f;
        public const float LostBelow = 400f;
        public const float Most = 1000f;

        /// <summary>/tg/'s <c>WITHDRAWAL_STAGE1_START_CYCLE</c> and the stages after it, a cycle being a second.</summary>
        public const float StageSeconds = 60f;
        public const int WorstStage = 3;

        /// <summary>A cough: the smoke's own line, which its folder shares from here.</summary>
        public const string CoughsLine = "action.smoke_coughs";

        /// <summary>What the body alone reads as a craving sets in and gets worse, and once it is over: keys in the Examine table's <c>action.</c> range.</summary>
        public const string CravesSmoke1 = "action.craves_smoke_1";
        public const string CravesSmoke2 = "action.craves_smoke_2";
        public const string CravesSmoke3 = "action.craves_smoke_3";
        public const string CravesDrink1 = "action.craves_drink_1";
        public const string CravesDrink2 = "action.craves_drink_2";
        public const string CravesDrink3 = "action.craves_drink_3";
        public const string CravesOpioid1 = "action.craves_opioid_1";
        public const string CravesOpioid2 = "action.craves_opioid_2";
        public const string CravesOpioid3 = "action.craves_opioid_3";
        public const string OverSmoke = "action.over_smoke";
        public const string OverDrink = "action.over_drink";
        public const string OverOpioid = "action.over_opioid";

        private const float StaminaLostPerStage = 0.1f;

        /// <summary>What <paramref name="volumeMl"/> of a drug used up adds, when <paramref name="hooksAfterMl"/> of it hook a clean body.</summary>
        public static float PointsFor(float volumeMl, float hooksAfterMl) => hooksAfterMl > 0f ? HookedAt * volumeMl / hooksAfterMl : 0f;

        /// <summary><paramref name="state"/> after <paramref name="seconds"/> in which the drug gave <paramref name="gained"/> points; none without any in the blood.</summary>
        public static AddictionState Step(AddictionState state, float gained, float seconds)
        {
            if (gained > 0f)
            {
                state.Points = Math.Min(Most, state.Points + gained);
                state.SecondsWithout = 0f;
                state.IsHooked |= state.Points >= HookedAt;
                return state;
            }

            state.Points = Math.Max(0f, state.Points - (LossPerSecond(StageOf(state)) * seconds));
            state.IsHooked &= state.Points >= LostBelow;
            state.SecondsWithout = state.IsHooked ? state.SecondsWithout + seconds : 0f;
            return state;
        }

        /// <summary>How bad the withdrawal is: 0 for none, up to <see cref="WorstStage"/>.</summary>
        public static int StageOf(AddictionState state) =>
            state.IsHooked ? Math.Min(WorstStage, (int)(state.SecondsWithout / StageSeconds)) : 0;

        /// <summary>How fast stamina comes back at <paramref name="stage"/>, against a body that needs nothing.</summary>
        public static float StaminaRecovery(int stage) => 1f - (StaminaLostPerStage * Math.Clamp(stage, 0, WorstStage));

        /// <summary>0–1: how hard the body shakes.</summary>
        public static float Shake(AddictionKind kind, int stage) => (kind, stage) switch
        {
            (AddictionKind.Opioid, >= 2) => 0.15f,
            (AddictionKind.Nicotine or AddictionKind.Alcohol, 1) => 0.15f,
            (AddictionKind.Nicotine or AddictionKind.Alcohol, 2) => 0.35f,
            (AddictionKind.Nicotine or AddictionKind.Alcohol, 3) => 0.6f,
            _ => 0f,
        };

        /// <summary>Seconds between coughs on average, or infinity: /tg/'s 2 % and 5 % a second.</summary>
        public static float CoughEverySeconds(AddictionKind kind, int stage) => (kind, stage) switch
        {
            (AddictionKind.Nicotine, 2) => 50f,
            (AddictionKind.Nicotine, 3) => 20f,
            _ => float.PositiveInfinity,
        };

        /// <summary>Seconds between vomits on average, or infinity.</summary>
        public static float VomitEverySeconds(AddictionKind kind, int stage) =>
            kind == AddictionKind.Opioid && stage >= WorstStage ? 60f : float.PositiveInfinity;

        /// <summary>What the scanner calls it.</summary>
        public static string NameOf(AddictionKind kind) => kind switch
        {
            AddictionKind.Nicotine => "nicotine",
            AddictionKind.Alcohol => "alcohol",
            AddictionKind.Opioid => "opioids",
            _ => string.Empty,
        };

        /// <summary>What the body reads as its withdrawal reaches <paramref name="stage"/>, 0 being over it.</summary>
        public static string LineFor(AddictionKind kind, int stage) => (kind, stage) switch
        {
            (AddictionKind.Nicotine, 0) => OverSmoke,
            (AddictionKind.Nicotine, 1) => CravesSmoke1,
            (AddictionKind.Nicotine, 2) => CravesSmoke2,
            (AddictionKind.Nicotine, 3) => CravesSmoke3,
            (AddictionKind.Alcohol, 0) => OverDrink,
            (AddictionKind.Alcohol, 1) => CravesDrink1,
            (AddictionKind.Alcohol, 2) => CravesDrink2,
            (AddictionKind.Alcohol, 3) => CravesDrink3,
            (AddictionKind.Opioid, 0) => OverOpioid,
            (AddictionKind.Opioid, 1) => CravesOpioid1,
            (AddictionKind.Opioid, 2) => CravesOpioid2,
            (AddictionKind.Opioid, 3) => CravesOpioid3,
            _ => null,
        };

        private static float LossPerSecond(int stage) => stage switch
        {
            >= 3 => 1.5f,
            2 => 1f,
            _ => 0.5f,
        };
    }
}
