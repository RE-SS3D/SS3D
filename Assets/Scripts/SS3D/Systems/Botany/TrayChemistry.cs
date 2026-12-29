using System.Collections.Generic;
using SS3D.Systems.Substances;

namespace SS3D.Systems.Botany
{
    /// <summary>What a mL of a reagent in the tray does to it each step (/tg/'s <c>on_hydroponics_apply</c>).</summary>
    public struct TrayReagentEffect
    {
        public float Health;
        public float Toxicity;
        public float Potency;
        public float Yield;
        public float InstabilityPerMl;

        /// <summary>Instability a step, however much there is.</summary>
        public float Instability;

        /// <summary>Weeds and pests it adds a step (negative kills them), rolled from 1 to this.</summary>
        public int Weeds;
        public int Pests;

        /// <summary>It changes the tray, whether or not anything grows there.</summary>
        public readonly bool WorksOnTray => Toxicity != 0f || Weeds != 0 || Pests != 0;
    }

    /// <summary>The reagents that do something in a tray, by registry index. Everything else only feeds.</summary>
    public sealed class TrayChemistry
    {
        private static readonly (string Id, TrayReagentEffect Effect)[] Authored =
        {
            ("ez_nutriment", new TrayReagentEffect { Potency = 0.3f, Yield = 0.1f, Instability = 0.2f }),
            ("left_4_zed", new TrayReagentEffect { Health = 0.1f, InstabilityPerMl = 0.2f }),
            ("robust_harvest", new TrayReagentEffect { Potency = 0.1f, Yield = 0.2f, Instability = -0.25f }),
            ("nutriment", new TrayReagentEffect { Health = 0.2f }),
            ("weed_killer", new TrayReagentEffect { Toxicity = 0.5f, Weeds = -2 }),
            ("pest_killer", new TrayReagentEffect { Toxicity = 1f, Pests = -2 }),
            ("unstable_mutagen", new TrayReagentEffect { InstabilityPerMl = 0.2f }),
            ("ammonia", new TrayReagentEffect { Health = 0.12f, Potency = 0.1f, Yield = 0.05f }),
            ("diethylamine", new TrayReagentEffect { Health = 0.1f, Potency = 0.1f, Yield = 0.05f, Pests = -2 }),
            ("sugar", new TrayReagentEffect { Weeds = 2, Pests = 2 }),
            ("toxin", new TrayReagentEffect { Toxicity = 2f }),
            ("cyanide", new TrayReagentEffect { Toxicity = 2f }),
            ("radium", new TrayReagentEffect { Health = -0.1f, Toxicity = 1f, InstabilityPerMl = 0.1f }),
            ("sulfuric_acid", new TrayReagentEffect { Health = -1f, Toxicity = 1.5f, Weeds = -2 }),
            ("chlorine", new TrayReagentEffect { Health = -1f, Toxicity = 1.5f, Weeds = -2 }),
            ("fluorine", new TrayReagentEffect { Health = -2f, Toxicity = 2.5f, Weeds = -3 }),
            ("phosphorus", new TrayReagentEffect { Health = -0.75f, Weeds = -2 }),
            ("welding_fuel", new TrayReagentEffect { Health = -0.5f, Toxicity = 1f }),
            ("oil", new TrayReagentEffect { Health = -0.5f, Toxicity = 1f }),
            ("bug_spray", new TrayReagentEffect { Toxicity = 1f, Pests = -2 }),
        };

        private readonly Dictionary<ushort, TrayReagentEffect> _effects = new();

        [ReagentIdBoundary("the authored table's ids, resolved once for a registry")]
        public TrayChemistry(ReagentRegistry registry)
        {
            Registry = registry;
            Water = registry.IndexOf(ReagentIds.Water);
            Starter = registry.IndexOf("ez_nutriment");
            Nutriment = registry.IndexOf("nutriment");
            foreach ((string id, TrayReagentEffect effect) in Authored)
            {
                ushort index = registry.IndexOf(id);
                if (index != ReagentRegistry.None)
                {
                    _effects[index] = effect;
                }
            }
        }

        public ReagentRegistry Registry { get; }

        public ushort Water { get; }

        /// <summary>What a placed tray starts with.</summary>
        public ushort Starter { get; }

        /// <summary>What composted produce turns into, and what the biogenerator grinds.</summary>
        public ushort Nutriment { get; }

        public TrayReagentEffect EffectOf(ushort reagent) => _effects.TryGetValue(reagent, out TrayReagentEffect effect) ? effect : default;

        /// <summary>The authored ids, for the content test.</summary>
        internal static IEnumerable<string> AuthoredIds
        {
            get
            {
                foreach ((string id, TrayReagentEffect _) in Authored)
                {
                    yield return id;
                }
            }
        }
    }
}
