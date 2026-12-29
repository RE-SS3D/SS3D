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
    /// <summary>
    /// The seed extractor (botany.md §7; /tg/ <c>seed_extractor.dm</c>): held produce goes in and it keeps
    /// the packets of seeds that come of it, for its panel to hand out.
    /// </summary>
    [RequireComponent(typeof(MachinePowerConsumer))]
    public sealed class SeedExtractor : InteractionTargetNetworkBehaviour
    {
        /// <summary>The most packets one piece of produce gives; the least is one.</summary>
        public const int MostPackets = 4;

        private readonly System.Random _random = new();
        private readonly SeedStore _store = new();
        private MachinePowerConsumer _power;

        /// <summary>Server: the seeds in it.</summary>
        public SeedStore Store => _store;

        public bool IsPowered => PowerGate.IsPowered(_power, NullConsumerPolicy.Deny);

        protected override void OnAwake()
        {
            base.OnAwake();
            _power = GetComponent<MachinePowerConsumer>();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new ExtractSeedsVerb(this), new StoreSeedsVerb(this), new EmptyBagVerb(this) };

        /// <summary>Server: extracts the seeds of a piece of produce with <paramref name="genome"/> into its store. Returns how many packets.</summary>
        public int ServerExtract(SeedGenome genome)
        {
            if (this.RefuseOnClient()) return 0;
            if (!IsPowered)
            {
                return 0;
            }

            int stored = _store.Add(genome, GenomeRules.Roll(_random, 1, MostPackets));
            if (stored > 0)
            {
                _power.UseMachineOnce();
            }

            return stored;
        }

        /// <summary>Server: puts one packet with <paramref name="genome"/> back in. False when it is full.</summary>
        public bool ServerStore(SeedGenome genome)
        {
            if (this.RefuseOnClient()) return false;
            return _store.Add(genome, 1) > 0;
        }

        /// <summary>Server: one packet of the pile numbered <paramref name="pile"/>, made at <paramref name="at"/>; or null.</summary>
        public Item ServerTake(int pile, Vector3 at)
        {
            if (this.RefuseOnClient()) return null;
            PlantCatalog catalog = PlantCatalog.Instance;
            if (!IsPowered || catalog == null || !SubSystems.TryGet(out ItemSubSystem items) || !_store.TryTake(pile, out SeedGenome genome))
            {
                return null;
            }

            return PlantTray.ServerSpawn(items, catalog.Get(genome.Species).Seeds.Id, at, genome);
        }
    }

    internal sealed class ExtractSeedsVerb : BotanyVerb, IHeldItemInteraction
    {
        private readonly SeedExtractor _extractor;

        public ExtractSeedsVerb(SeedExtractor extractor) : base(extractor) => _extractor = extractor;

        // Over the panel, as putting a vessel in is.
        public override int Priority => 61;

        public override string GetName(InteractionEvent interactionEvent) => "Extract seeds";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Crafting;

        protected override bool Applies(InteractionEvent interactionEvent) =>
            _extractor.IsPowered && HeldVessel.TryGetHeld(interactionEvent, out Produce _);

        protected override void Do(InteractionEvent interactionEvent)
        {
            if (!HeldVessel.TryGetHeld(interactionEvent, out Produce produce))
            {
                return;
            }

            if (_extractor.ServerExtract(produce.Genome) == 0)
            {
                Say(BotanyLines.HopperFull, true);
                return;
            }

            Say(BotanyLines.SeedsMade);
            ItemLifecycle.ServerDelete(produce.GetComponent<Item>());
        }
    }

    internal sealed class StoreSeedsVerb : BotanyVerb, IHeldItemInteraction
    {
        private readonly SeedExtractor _extractor;

        public StoreSeedsVerb(SeedExtractor extractor) : base(extractor) => _extractor = extractor;

        public override int Priority => 61;

        public override string GetName(InteractionEvent interactionEvent) => "Store seeds";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.ContainerStore;

        protected override bool Applies(InteractionEvent interactionEvent) => HeldVessel.TryGetHeld(interactionEvent, out SeedPacket _);

        protected override void Do(InteractionEvent interactionEvent)
        {
            if (!HeldVessel.TryGetHeld(interactionEvent, out SeedPacket seeds))
            {
                return;
            }

            if (!_extractor.ServerStore(seeds.Genome))
            {
                Say(BotanyLines.HopperFull, true);
                return;
            }

            Say(BotanyLines.SeedsStored);
            ItemLifecycle.ServerDelete(seeds.GetComponent<Item>());
        }
    }

    /// <summary>A plant bag's worth: its seeds go in, and its produce is made into seeds, until the machine is full.</summary>
    internal sealed class EmptyBagVerb : BotanyVerb, IHeldItemInteraction
    {
        private readonly SeedExtractor _extractor;

        public EmptyBagVerb(SeedExtractor extractor) : base(extractor) => _extractor = extractor;

        public override int Priority => 61;

        public override string GetName(InteractionEvent interactionEvent) => "Empty bag into it";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.ContainerStore;

        protected override bool Applies(InteractionEvent interactionEvent) =>
            _extractor.IsPowered && HeldVessel.TryGetHeld(interactionEvent, out PlantBag _);

        protected override void Do(InteractionEvent interactionEvent)
        {
            if (!HeldVessel.TryGetHeld(interactionEvent, out PlantBag bag))
            {
                return;
            }

            bool any = false;
            bool full = false;
            foreach (SeedPacket seeds in bag.Held<SeedPacket>())
            {
                full |= !Take(_extractor.ServerStore(seeds.Genome), seeds, ref any);
            }

            foreach (Produce produce in bag.Held<Produce>())
            {
                full |= !Take(_extractor.ServerExtract(produce.Genome) > 0, produce, ref any);
            }

            Say(any ? BotanyLines.BagEmptied : full ? BotanyLines.HopperFull : BotanyLines.BagNothing, !any);
        }

        private static bool Take(bool taken, Component from, ref bool any)
        {
            if (taken)
            {
                any = true;
                ItemLifecycle.ServerDelete(from.GetComponent<Item>());
            }

            return taken;
        }
    }
}
