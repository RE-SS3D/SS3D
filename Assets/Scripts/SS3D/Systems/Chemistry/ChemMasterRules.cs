using System.Collections.Generic;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Chemistry
{
    /// <summary>What the ChemMaster packs (/tg/ <c>chem_master.dm</c>), apart from the machine so it tests offline.</summary>
    public static class ChemMasterRules
    {
        /// <summary>The most it makes in one run: what a pill bottle holds.</summary>
        public const int MostInARun = 10;

        public const float SecondsEach = 0.75f;

        public static readonly IReadOnlyList<int> PillMl = new[] { 5, 10, 15, 25, 50 };
        public static readonly IReadOnlyList<int> BottleMl = new[] { 10, 25, 50 };

        public static IReadOnlyList<int> Sizes(bool bottles) => bottles ? BottleMl : PillMl;

        /// <summary>How many full ones <paramref name="pickedMl"/> makes, up to a run.</summary>
        public static int Count(float pickedMl, float eachMl) =>
            eachMl > 0f ? Mathf.Clamp(Mathf.FloorToInt((pickedMl + SubstanceConstants.VolumeEpsilonMl) / eachMl), 0, MostInARun) : 0;

        /// <summary>mL of what is switched on in <paramref name="mix"/>.</summary>
        public static float PickedMl(IReadOnlyList<MixtureEntry> mix, ICollection<ushort> off)
        {
            float picked = 0f;
            for (int i = 0; i < mix.Count; i++)
            {
                picked += off.Contains(mix[i].Reagent) ? 0f : mix[i].VolumeMl;
            }

            return picked;
        }

        /// <summary>The one there is most of among what is switched on: what the label says.</summary>
        public static ushort MainReagent(IReadOnlyList<MixtureEntry> mix, ICollection<ushort> off)
        {
            ushort main = ReagentRegistry.None;
            float most = 0f;
            for (int i = 0; i < mix.Count; i++)
            {
                if (mix[i].VolumeMl > most && !off.Contains(mix[i].Reagent))
                {
                    most = mix[i].VolumeMl;
                    main = mix[i].Reagent;
                }
            }

            return main;
        }

        /// <summary>
        /// Server: <paramref name="ml"/> of what is switched on in <paramref name="from"/>, in its shares, into
        /// <paramref name="into"/> through the ledger. Returns whether it all went.
        /// </summary>
        public static bool ServerFill(SubstanceContainer from, ICollection<ushort> off, float ml, SubstanceContainer into)
        {
            MatterLedger ledger = SubstanceContainer.Ledger;
            ReagentRegistry registry = SubstanceContainer.Registry;
            float picked = PickedMl(from.Entries, off);
            if (ledger == null || registry == null || picked + SubstanceConstants.VolumeEpsilonMl < ml
                || into.RemainingVolumeMl + SubstanceConstants.VolumeEpsilonMl < ml)
            {
                return false;
            }

            float share = Mathf.Min(1f, ml / picked);
            float before = into.CurrentVolumeMl;
            using (from.BatchPut())
            using (into.BatchPut())
            {
                // Last first: one that is used up drops out of the list.
                IReadOnlyList<MixtureEntry> mix = from.Entries;
                for (int i = mix.Count - 1; i >= 0; i--)
                {
                    MixtureEntry entry = mix[i];
                    if (!off.Contains(entry.Reagent) && registry.TryGet(entry.Reagent, out ReagentDefinition reagent))
                    {
                        ledger.TransferNow(from.Site, into.Site, entry.Reagent, reagent.VolumeMlToMoles(entry.VolumeMl * share));
                    }
                }
            }

            return into.CurrentVolumeMl - before >= ml - 0.1f;
        }
    }
}
