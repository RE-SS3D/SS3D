using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// A vessel's pour amounts (chemistry §3, §11): a few authored steps, one of them set, as /tg/'s
    /// <c>possible_transfer_amounts</c> and <c>amount_per_transfer_from_this</c>. Pure, so the rules are tested without a vessel:
    /// picking one, the next and previous, wrapping and clamping, and the words the hand slot and the verbs show.
    /// </summary>
    public static class PourSteps
    {
        /// <summary>A vessel that authors no steps pours this much at a time.</summary>
        public const int FallbackMl = 25;

        /// <summary><paramref name="index"/> kept inside <paramref name="count"/> steps: a list that shrank leaves it on its last.</summary>
        public static int Clamp(int index, int count) => count <= 0 ? 0 : Mathf.Clamp(index, 0, count - 1);

        /// <summary>The step after <paramref name="index"/>, back to the first after the last (the use key).</summary>
        public static int Next(int index, int count) => count <= 0 ? 0 : (Clamp(index, count) + 1) % count;

        /// <summary>
        /// One step up (<paramref name="direction"/> 1) or down (-1), stopping at either end (the pour amount keys): a key held
        /// down never jumps from the most to the least.
        /// </summary>
        public static int Step(int index, int count, int direction) => Clamp(Clamp(index, count) + Math.Sign(direction), count);

        /// <summary>The mL step <paramref name="index"/> pours, or <see cref="FallbackMl"/> with no steps.</summary>
        public static int AmountMl(IReadOnlyList<int> stepsMl, int index) =>
            stepsMl == null || stepsMl.Count == 0 ? FallbackMl : Mathf.Max(1, stepsMl[Clamp(index, stepsMl.Count)]);

        /// <summary>An amount in words, as short as a slot label: "10 mL", "250 mL", "1 L", "1.5 L".</summary>
        public static string Label(float millilitres)
        {
            float ml = Mathf.Max(0f, millilitres);
            if (ml >= 1000f)
            {
                return (ml / 1000f).ToString("0.#", CultureInfo.InvariantCulture) + " L";
            }

            return Mathf.RoundToInt(ml).ToString(CultureInfo.InvariantCulture) + " mL";
        }

        /// <summary>What every change of the amount says: "Pouring 10 mL".</summary>
        public static string ChangedLine(float millilitres) => "Pouring " + Label(millilitres);

        /// <summary>The pour verb, with its amount: "Pour 10 mL into".</summary>
        public static string PourIntoName(float millilitres) => "Pour " + Label(millilitres) + " into";

        /// <summary>The floor verbs, with their amount: "Pour out 50 mL", "Scoop up 50 mL".</summary>
        public static string PourOutName(float millilitres) => "Pour out " + Label(millilitres);

        public static string ScoopName(float millilitres) => "Scoop up " + Label(millilitres);

        /// <summary>A dropper's fill: "Draw up 5 mL".</summary>
        public static string DrawUpName(float millilitres) => "Draw up " + Label(millilitres);

        /// <summary>A syringe's pour, into a vessel or a body: "Inject 5 mL".</summary>
        public static string InjectName(float millilitres) => "Inject " + Label(millilitres);

        /// <summary>A syringe's fill from the menu: "Draw 5 mL".</summary>
        public static string DrawName(float millilitres) => "Draw " + Label(millilitres);

        /// <summary>The fill verb, with its amount: "Fill 10 mL from".</summary>
        public static string FillFromName(float millilitres) => "Fill " + Label(millilitres) + " from";

        /// <summary>An entry in the Amount list; the set one says so in words, not by colour alone.</summary>
        public static string ListEntryName(float millilitres, bool isSet) => isSet ? Label(millilitres) + " (set)" : Label(millilitres);
    }
}
