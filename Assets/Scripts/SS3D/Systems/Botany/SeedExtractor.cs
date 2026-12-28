using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Electricity;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>The seed extractor (botany.md §7; /tg/ <c>seed_extractor.dm</c>): held produce goes in, packets of its seeds come out.</summary>
    [RequireComponent(typeof(MachinePowerConsumer))]
    public sealed class SeedExtractor : InteractionTargetNetworkBehaviour
    {
        /// <summary>The most packets one piece of produce gives; the least is one.</summary>
        public const int MostPackets = 4;

        private readonly System.Random _random = new();
        private MachinePowerConsumer _power;

        public bool IsPowered => PowerGate.IsPowered(_power, NullConsumerPolicy.Deny);

        protected override void OnAwake()
        {
            base.OnAwake();
            _power = GetComponent<MachinePowerConsumer>();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new ExtractSeedsVerb(this) };

        /// <summary>Server: packets with <paramref name="genome"/> at <paramref name="at"/>. Returns how many.</summary>
        public int ServerExtract(SeedGenome genome, Vector3 at)
        {
            if (this.RefuseOnClient()) return 0;
            PlantCatalog catalog = PlantCatalog.Instance;
            PlantSpecies crop = catalog != null ? catalog.Get(genome.Species) : null;
            if (crop == null || !IsPowered || !SubSystems.TryGet(out ItemSubSystem items))
            {
                return 0;
            }

            _power.UseMachineOnce();
            int count = GenomeRules.Roll(_random, 1, MostPackets);
            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count;
                Vector3 beside = at + new Vector3(Mathf.Cos(angle) * 0.25f, 0.2f, Mathf.Sin(angle) * 0.25f);
                PlantTray.ServerSpawn(items, crop.Seeds.Id, beside, genome);
            }

            return count;
        }
    }

    internal sealed class ExtractSeedsVerb : BotanyVerb, IHeldItemInteraction
    {
        private readonly SeedExtractor _extractor;

        public ExtractSeedsVerb(SeedExtractor extractor) : base(extractor) => _extractor = extractor;

        public override string GetName(InteractionEvent interactionEvent) => "Extract seeds";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Crafting;

        protected override bool Applies(InteractionEvent interactionEvent) =>
            _extractor.IsPowered && HeldVessel.TryGetHeld(interactionEvent, out Produce _);

        protected override void Do(InteractionEvent interactionEvent)
        {
            if (HeldVessel.TryGetHeld(interactionEvent, out Produce produce)
                && _extractor.ServerExtract(produce.Genome, FeetOf(interactionEvent, _extractor)) > 0)
            {
                Say(BotanyLines.SeedsMade);
                ItemLifecycle.ServerDelete(produce.GetComponent<Item>());
            }
        }
    }
}
