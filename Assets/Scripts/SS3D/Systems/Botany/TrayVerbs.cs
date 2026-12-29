using System.Collections.Generic;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>Everything a hand does at a tray (botany.md §3, §6). Each verb is offered only where it does something.</summary>
    internal static class TrayVerbs
    {
        public static IInteraction[] For(PlantTray tray, InteractionEvent interactionEvent)
        {
            var verbs = new List<IInteraction>
            {
                new HarvestVerb(tray), new PlantVerb(tray), new PourVerb(tray), new WeedVerb(tray), new DigOutVerb(tray),
                new CutGraftVerb(tray), new JoinGraftVerb(tray), new CompostVerb(tray),
            };
            if (HoldsTool(interactionEvent, BotanyToolKind.GeneShears))
            {
                foreach (PlantTrait gene in PlantTraits.Split(tray.View.Traits & ~PlantTraits.Fixed))
                {
                    verbs.Add(new ShearVerb(tray, gene));
                }
            }

            return verbs.ToArray();
        }

        public static bool HoldsTool(InteractionEvent interactionEvent, BotanyToolKind kind) =>
            HeldVessel.TryGetHeld(interactionEvent, out BotanyTool tool) && tool.Kind == kind;

        /// <summary>A graft cut from a plant: one placed from the map editor has no genes, and nothing takes it.</summary>
        public static bool HoldsGraft(InteractionEvent interactionEvent) =>
            HeldVessel.TryGetHeld(interactionEvent, out PlantGraft graft) && !graft.Genome.IsNone;
    }

    /// <summary>A verb on a tray.</summary>
    internal abstract class TrayVerb : BotanyVerb
    {
        protected TrayVerb(PlantTray tray) : base(tray) => Tray = tray;

        protected PlantTray Tray { get; }
    }

    /// <summary>Picks a ripe plant, or clears a dead one, by hand. With a plant bag in the hand the crop goes in there.</summary>
    internal sealed class HarvestVerb : TrayWorkVerb
    {
        public HarvestVerb(PlantTray tray) : base(tray, 1f)
        {
        }

        public override string GetName(InteractionEvent interactionEvent) => Tray.View.Dead ? "Remove dead plant" : "Harvest";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        protected override bool Applies(InteractionEvent interactionEvent) =>
            (Tray.View.Dead || Tray.View.Ready)
            && (HeldVessel.TryGetHeld(interactionEvent, out PlantBag _) || !HeldVessel.TryGetHeld(interactionEvent, out Item _));

        protected override void Do(InteractionEvent interactionEvent)
        {
            if (Tray.View.Dead)
            {
                Tray.ServerUproot();
                Say(BotanyLines.ClearedDead);
                return;
            }

            AttachedContainer into = HeldVessel.TryGetHeld(interactionEvent, out PlantBag bag) ? bag.Contents : null;
            int picked = Tray.ServerHarvest(BotanyVerb.FeetOf(interactionEvent, Tray), into);
            Say(picked > 0 ? BotanyLines.Harvested : BotanyLines.HarvestedNothing, picked == 0);
        }
    }

    /// <summary>Plants the held seeds, or a graft, which grows into the plant it was cut from (botany.md §6).</summary>
    internal sealed class PlantVerb : TrayWorkVerb, IHeldItemInteraction
    {
        public PlantVerb(PlantTray tray) : base(tray, 1f)
        {
        }

        public override string GetName(InteractionEvent interactionEvent) => "Plant";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.ContainerStore;

        protected override bool Applies(InteractionEvent interactionEvent) =>
            !Tray.View.HasPlant && (HeldVessel.TryGetHeld(interactionEvent, out SeedPacket _) || TrayVerbs.HoldsGraft(interactionEvent));

        protected override void Do(InteractionEvent interactionEvent)
        {
            if (HeldVessel.TryGetHeld(interactionEvent, out SeedPacket seeds) && Tray.ServerPlant(seeds.Genome))
            {
                Say(BotanyLines.Planted);
                ItemLifecycle.ServerDelete(seeds.GetComponent<Item>());
            }
            else if (HeldVessel.TryGetHeld(interactionEvent, out PlantGraft graft) && Tray.ServerPlant(graft.Genome))
            {
                Say(BotanyLines.GraftPlanted);
                ItemLifecycle.ServerDelete(graft.GetComponent<Item>());
            }
        }
    }

    /// <summary>Pours the held vessel's amount in: water to the water, anything else to the nutriment.</summary>
    internal sealed class PourVerb : TrayVerb, IHeldItemInteraction
    {
        public PourVerb(PlantTray tray) : base(tray)
        {
        }

        public override int Priority => 36;

        public override string GetName(InteractionEvent interactionEvent) =>
            HeldVessel.TryGetSource(interactionEvent, out SubstanceContainer source) ? PourSteps.PourIntoName(source.TransferAmountMl) : "Pour";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Transfer;

        protected override bool Applies(InteractionEvent interactionEvent) =>
            HeldVessel.TryGetSource(interactionEvent, out SubstanceContainer source) && HeldVessel.IsUsable(source)
            && source.CanGiveOut && source.HasLoose && Tray.HasRoomFor(source);

        protected override void Do(InteractionEvent interactionEvent)
        {
            HeldVessel.TryGetSource(interactionEvent, out SubstanceContainer source);
            float poured = Tray.ServerPourFrom(source, source.TransferAmountMl);
            if (poured <= SubstanceConstants.VolumeEpsilonMl)
            {
                Say(BotanyLines.TrayFull, true);
                return;
            }

            HandPours.Raise(Tray.Vessel);
            Say(PourLines.PouredInto, true, poured);
        }
    }

    internal sealed class WeedVerb : TrayWorkVerb, IHeldItemInteraction, IToolInteraction
    {
        public WeedVerb(PlantTray tray) : base(tray, 2f)
        {
        }

        public override string GetName(InteractionEvent interactionEvent) => "Clear weeds";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Clean;

        protected override bool Applies(InteractionEvent interactionEvent) =>
            Tray.View.Weeds > 0 && TrayVerbs.HoldsTool(interactionEvent, BotanyToolKind.Cultivator);

        protected override void Do(InteractionEvent interactionEvent)
        {
            Tray.ServerWeed();
            Say(BotanyLines.Weeded);
        }
    }

    /// <summary>Digs the plant out, dead or alive.</summary>
    internal sealed class DigOutVerb : TrayWorkVerb, IHeldItemInteraction, IToolInteraction
    {
        // /tg/: 5 SECONDS.
        public DigOutVerb(PlantTray tray) : base(tray, 5f)
        {
        }

        public override string GetName(InteractionEvent interactionEvent) => "Dig out plant";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Discard;

        protected override bool Applies(InteractionEvent interactionEvent) =>
            Tray.View.HasPlant && TrayVerbs.HoldsTool(interactionEvent, BotanyToolKind.Spade);

        protected override void Do(InteractionEvent interactionEvent)
        {
            Tray.ServerUproot();
            Say(BotanyLines.DugOut);
        }
    }

    internal sealed class CutGraftVerb : TrayWorkVerb, IHeldItemInteraction, IToolInteraction
    {
        public CutGraftVerb(PlantTray tray) : base(tray, 2f)
        {
        }

        public override string GetName(InteractionEvent interactionEvent) => "Cut a graft";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Crafting;

        protected override bool Applies(InteractionEvent interactionEvent) =>
            Tray.View.Ready && !Tray.View.Grafted && TrayVerbs.HoldsTool(interactionEvent, BotanyToolKind.Secateurs);

        protected override void Do(InteractionEvent interactionEvent)
        {
            SeedGenome cut = Tray.ServerCutGraft();
            if (!cut.IsNone && SubSystems.TryGet(out ItemSubSystem items))
            {
                PlantTray.ServerSpawn(items, PlantCatalog.Instance.Graft.Id, BotanyVerb.FeetOf(interactionEvent, Tray) + (Vector3.up * 0.2f), cut);
                Say(BotanyLines.GraftCut);
            }
        }
    }

    internal sealed class JoinGraftVerb : TrayWorkVerb, IHeldItemInteraction
    {
        public JoinGraftVerb(PlantTray tray) : base(tray, 2f)
        {
        }

        public override string GetName(InteractionEvent interactionEvent) => "Graft onto plant";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Crafting;

        protected override bool Applies(InteractionEvent interactionEvent) =>
            Tray.View.Alive && TrayVerbs.HoldsGraft(interactionEvent);

        protected override void Do(InteractionEvent interactionEvent)
        {
            if (HeldVessel.TryGetHeld(interactionEvent, out PlantGraft graft) && Tray.ServerJoinGraft(graft.Genome))
            {
                Say(BotanyLines.GraftJoined);
                ItemLifecycle.ServerDelete(graft.GetComponent<Item>());
            }
        }
    }

    /// <summary>Puts produce back in: what it holds goes to the tray, and the rest of it is gone.</summary>
    internal sealed class CompostVerb : TrayVerb, IHeldItemInteraction, IMenuOnlyInteraction
    {
        public CompostVerb(PlantTray tray) : base(tray)
        {
        }

        public override int Priority => 20;

        public override string GetName(InteractionEvent interactionEvent) => "Compost";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Recycle;

        protected override bool Applies(InteractionEvent interactionEvent) =>
            HeldVessel.TryGetHeld(interactionEvent, out Produce produce) && Tray.HasRoomFor(produce.Contents);

        protected override void Do(InteractionEvent interactionEvent)
        {
            if (!HeldVessel.TryGetHeld(interactionEvent, out Produce produce))
            {
                return;
            }

            Tray.ServerPourFrom(produce.Contents, produce.Contents.CurrentVolumeMl);
            Say(BotanyLines.Composted);
            ItemLifecycle.ServerDelete(produce.GetComponent<Item>());
        }
    }

    /// <summary>Cuts one trait gene out; the menu has one of these for each it can cut.</summary>
    internal sealed class ShearVerb : TrayWorkVerb, IHeldItemInteraction, IMenuOnlyInteraction
    {
        private readonly PlantTrait _gene;

        public ShearVerb(PlantTray tray, PlantTrait gene) : base(tray, 2f) => _gene = gene;

        public override InteractionId Id => InteractionId.Of(GetType(), _gene.ToString());

        public override string GetName(InteractionEvent interactionEvent) => "Cut out " + PlantTraits.NameOf(_gene).ToLowerInvariant();

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Crafting;

        protected override bool Applies(InteractionEvent interactionEvent) =>
            Tray.View.Alive && Tray.View.SturdyEnoughToShear && (Tray.View.Traits & _gene) != 0
            && TrayVerbs.HoldsTool(interactionEvent, BotanyToolKind.GeneShears);

        protected override void Do(InteractionEvent interactionEvent)
        {
            if (Tray.ServerShear(_gene))
            {
                Say(BotanyLines.GeneCut);
            }
        }
    }
}
