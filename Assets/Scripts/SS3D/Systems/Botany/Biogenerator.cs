using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Chemistry;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>
    /// The biogenerator (botany.md §7; /tg/ <c>biogenerator.dm</c>): it grinds the produce in its hopper into biomass, and pours
    /// fertilisers out of that into the vessel in its slot.
    /// </summary>
    public sealed class Biogenerator : VesselMachine
    {
        // Server: the mL of nutriment in each piece waiting in the hopper, and the biomass ground so far.
        private readonly Queue<float> _hopper = new();
        private float _biomass;
        private float _ground;

        private ReagentRegistry _resolvedFor;
        private ushort[] _products;

        /// <summary>Server: pieces waiting.</summary>
        public int Waiting => _hopper.Count;

        /// <summary>Server: what it has to pour from.</summary>
        public float Biomass => _biomass;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            var verbs = new List<IInteraction>(base.CreateTargetInteractions(interactionEvent)) { new LoadProduceVerb(this) };
            return verbs.ToArray();
        }

        /// <summary>The reagent of product <paramref name="product"/>, or none.</summary>
        public ushort ReagentOf(int product)
        {
            ReagentRegistry registry = SubstancesSubSystem.CurrentRegistry;
            if (registry != null && !ReferenceEquals(registry, _resolvedFor))
            {
                _products = Resolve(registry);
                _resolvedFor = registry;
            }

            return _products != null && product >= 0 && product < _products.Length ? _products[product] : ReagentRegistry.None;
        }

        /// <summary>Server: a piece of produce with <paramref name="nutrimentMl"/> goes in the hopper. False when it is full.</summary>
        public bool ServerLoad(float nutrimentMl)
        {
            if (!CanWriteState || _hopper.Count >= BiogeneratorRules.HopperSize)
            {
                return false;
            }

            _hopper.Enqueue(Mathf.Max(0f, nutrimentMl));
            Power.IsIdle = false;
            return true;
        }

        /// <summary>Server: pours the vessel's own amount of <paramref name="product"/> into it. Returns the mL that went in.</summary>
        public float ServerPour(int product)
        {
            SubstanceContainer vessel = Vessel;
            ushort reagent = ReagentOf(product);
            if (!CanWriteState || !IsPowered || reagent == ReagentRegistry.None || !Accepts(vessel))
            {
                return 0f;
            }

            float cost = BiogeneratorRules.Products[product].Cost;
            float ml = BiogeneratorRules.PourMl(vessel.TransferAmountMl, vessel.RemainingVolumeMl, _biomass, cost);
            if (ml <= 0f)
            {
                return 0f;
            }

            float added = vessel.Add(MatterAccount.Supply, reagent, ml);
            _biomass = Mathf.Max(0f, _biomass - (added * cost));
            return added;
        }

        /// <summary>Server: grinds for <paramref name="seconds"/>.</summary>
        public void ServerGrind(float seconds)
        {
            if (!CanWriteState || !IsPowered || _hopper.Count == 0)
            {
                return;
            }

            _ground += seconds;
            if (_ground < BiogeneratorRules.GrindSeconds)
            {
                return;
            }

            _ground = 0f;
            _biomass += BiogeneratorRules.Grind(_hopper);
            Power.IsIdle = _hopper.Count == 0;
        }

        protected override void ServerPowerTick(float seconds) => ServerGrind(seconds);

        [ReagentIdBoundary("the products' authored ids, resolved once for a registry")]
        private static ushort[] Resolve(ReagentRegistry registry)
        {
            var products = new ushort[BiogeneratorRules.Products.Length];
            for (int i = 0; i < products.Length; i++)
            {
                products[i] = registry.IndexOf(BiogeneratorRules.Products[i].Id);
            }

            return products;
        }
    }

    internal sealed class LoadProduceVerb : BotanyVerb, IHeldItemInteraction
    {
        private readonly Biogenerator _generator;

        public LoadProduceVerb(Biogenerator generator) : base(generator) => _generator = generator;

        // Over the panel, as putting a vessel in is.
        public override int Priority => 61;

        public override string GetName(InteractionEvent interactionEvent) => "Load";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.ContainerStore;

        protected override bool Applies(InteractionEvent interactionEvent) =>
            HeldVessel.TryGetHeld(interactionEvent, out Produce _);

        protected override void Do(InteractionEvent interactionEvent)
        {
            PlantCatalog catalog = PlantCatalog.Instance;
            if (!HeldVessel.TryGetHeld(interactionEvent, out Produce produce) || catalog == null || catalog.Chemistry == null)
            {
                return;
            }

            if (!_generator.ServerLoad(produce.Contents.GetVolume(catalog.Chemistry.Nutriment)))
            {
                Say(BotanyLines.HopperFull, true);
                return;
            }

            Say(BotanyLines.Loaded);
            ItemLifecycle.ServerDelete(produce.GetComponent<Item>());
        }
    }
}
