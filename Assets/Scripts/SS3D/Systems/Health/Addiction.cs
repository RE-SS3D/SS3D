using System;
using System.Collections.Generic;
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
    /// stage does stands in for /tg/'s mood penalty. One rule for every drug: a reagent says its kind and how much hooks, and <see cref="Profiles"/> what each kind does. Pure:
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

        private static readonly AddictionProfile[] Known =
        {
            // It coughs at /tg/'s 2 % and 5 % a second.
            new(AddictionKind.Nicotine, "nicotine", new[] { OverSmoke, CravesSmoke1, CravesSmoke2, CravesSmoke3 },
                shake: new[] { 0.15f, 0.35f, 0.6f }, coughs: new[] { 0f, 50f, 20f }),
            new(AddictionKind.Alcohol, "alcohol", new[] { OverDrink, CravesDrink1, CravesDrink2, CravesDrink3 },
                shake: new[] { 0.15f, 0.35f, 0.6f }),
            new(AddictionKind.Opioid, "opioids", new[] { OverOpioid, CravesOpioid1, CravesOpioid2, CravesOpioid3 },
                shake: new[] { 0f, 0.15f, 0.15f }, vomits: new[] { 0f, 0f, 60f }),
        };

        /// <summary>Every kind of drug a body can come to need. All else reads this list: nothing branches on the kind.</summary>
        public static IReadOnlyList<AddictionProfile> Profiles => Known;

        /// <summary>What <paramref name="volumeMl"/> of a drug used up adds, when <paramref name="hooksAfterMl"/> of it hook a clean body.</summary>
        public static float PointsFor(float volumeMl, float hooksAfterMl) => hooksAfterMl > 0f ? HookedAt * volumeMl / hooksAfterMl : 0f;

        /// <summary>
        /// <paramref name="state"/> after <paramref name="seconds"/>. While the drug <paramref name="isInBlood"/> nothing is missing,
        /// even with a dead liver that uses none of it up; what was used up gave <paramref name="gained"/> points.
        /// </summary>
        public static AddictionState Step(AddictionState state, bool isInBlood, float gained, float seconds)
        {
            if (isInBlood)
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

        /// <summary>Its place in <see cref="Profiles"/>, or -1 for a kind that has none.</summary>
        public static int IndexOf(AddictionKind kind)
        {
            for (int i = 0; i < Known.Length; i++)
            {
                if (Known[i].Kind == kind)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>What the scanner calls it.</summary>
        public static string NameOf(AddictionKind kind) => IndexOf(kind) is >= 0 and var index ? Known[index].Name : string.Empty;

        private static float LossPerSecond(int stage) => stage switch
        {
            >= 3 => 1.5f,
            2 => 1f,
            _ => 0.5f,
        };
    }
}
