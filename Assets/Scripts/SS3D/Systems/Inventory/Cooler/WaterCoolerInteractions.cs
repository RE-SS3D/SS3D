using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Inventory.Cooler
{
    /// <summary>The lines the cooler's jug verbs say to the one doing them: {2} is the jug named. English is in the Examine table.</summary>
    public static class WaterCoolerLines
    {
        /// <summary>"You set the {2} on the water cooler."</summary>
        public const string Placed = "action.water_cooler_place";

        /// <summary>"You lift the {2} off the water cooler."</summary>
        public const string Taken = "action.water_cooler_take";
    }

    /// <summary>What the cooler's verbs read from an event: the held item, the acting hand, and whether that hand can act.</summary>
    internal static class WaterCoolerContext
    {
        /// <summary>The item the event holds: the source itself (a world click) or what the acting hand carries (its menu).</summary>
        public static Item HeldItem(InteractionEvent interactionEvent)
        {
            IInteractionSource source = interactionEvent?.Source;
            if (source is Item item)
            {
                return item;
            }

            GameObject held = source?.GetActorComponent<IHandsController>()?.GetActiveInteractionSource()?.GameObject;
            return held != null && held.TryGetComponent(out Item carried) ? carried : null;
        }

        public static Hand HandOf(InteractionEvent interactionEvent)
        {
            IInteractionSource source = interactionEvent?.Source;
            return source is Hand hand ? hand : source?.GetComponentInTree<Hand>();
        }

        public static bool ActorCanAct(InteractionEvent interactionEvent)
        {
            Hand hand = HandOf(interactionEvent);
            return hand != null && hand.CanActNow();
        }
    }

    /// <summary>Sets the held water jug on the cooler's socket, on its head.</summary>
    public sealed class PlaceWaterJugInteraction : IInteraction, INarratedInteraction, IHeldItemInteraction
    {
        private WaterJug _placed;

        public int Priority => 40;

        public string GetName(InteractionEvent interactionEvent) => "Set jug on cooler";

        public string GetGenericName() => "PlaceWaterJug";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.ContainerStore;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (interactionEvent?.Target is not WaterCooler cooler)
            {
                return false;
            }

            Item held = WaterCoolerContext.HeldItem(interactionEvent);
            return WaterCoolerRules.CanPlace(cooler.AcceptsJug, held != null && held.TryGetComponent(out WaterJug _),
                       WaterCoolerContext.ActorCanAct(interactionEvent))
                   && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _placed = null;
            Item held = WaterCoolerContext.HeldItem(interactionEvent);
            if (interactionEvent.Target is WaterCooler cooler && held != null && held.TryGetComponent(out WaterJug jug)
                && cooler.ServerPlaceJug(held))
            {
                _placed = jug;
            }

            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = default;
            if (_placed == null)
            {
                return false;
            }

            narration = PourLines.ToActor(interactionEvent, WaterCoolerLines.Placed, _placed.Vessel.NetworkObject);
            return true;
        }
    }

    /// <summary>Lifts the jug off the cooler into the empty hand. A menu verb: a plain click on the cooler drinks.</summary>
    public sealed class TakeWaterJugInteraction : IInteraction, INarratedInteraction, IMenuOnlyInteraction
    {
        private WaterJug _taken;

        public int Priority => 25;

        public string GetName(InteractionEvent interactionEvent) => "Take jug";

        public string GetGenericName() => "TakeWaterJug";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (interactionEvent?.Target is not WaterCooler cooler || interactionEvent.Source is not Hand hand)
            {
                return false;
            }

            return WaterCoolerRules.CanTake(cooler.Jug != null, hand.IsEmpty(), hand.CanActNow())
                   && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _taken = null;
            if (interactionEvent.Target is WaterCooler cooler && interactionEvent.Source is Hand hand)
            {
                WaterJug jug = cooler.Jug;
                if (cooler.ServerTakeJugInto(hand))
                {
                    _taken = jug;
                }
            }

            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = default;
            if (_taken == null)
            {
                return false;
            }

            narration = PourLines.ToActor(interactionEvent, WaterCoolerLines.Taken, _taken.Vessel.NetworkObject);
            return true;
        }
    }

    /// <summary>
    /// Fills the vessel in hand from the cooler's jug by the held vessel's pour amount: a plain click, as the sink's fill is. It is
    /// the same move as <see cref="FillFromInteraction"/> (which is menu-only), so the amounts, the refusals and the lines are
    /// the vessel verbs'. A dropper or syringe draws up its own way.
    /// </summary>
    public sealed class FillFromCoolerInteraction : IInteraction, INarratedInteraction, IHeldItemInteraction
    {
        private readonly FillFromInteraction _fill = new();

        // Over Drink and a plain use of the cooler.
        public int Priority => 36;

        public string GetName(InteractionEvent interactionEvent) =>
            HeldVessel.TryGetSource(interactionEvent, out SubstanceContainer held) ? "Fill " + PourSteps.Label(held.TransferAmountMl) : "Fill from cooler";

        public string GetGenericName() => "FillFromCooler";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Fill;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            interactionEvent?.Target is WaterCooler { CanServe: true }
            && HeldVessel.TryGetSource(interactionEvent, out SubstanceContainer held)
            && !held.TryGetComponent(out Dropper _) && !held.TryGetComponent(out Syringe _)
            && FillFromInteraction.CanFill(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference) => _fill.Start(interactionEvent, reference);

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration) =>
            _fill.TryGetNarration(interactionEvent, out narration);
    }

    /// <summary>Drinks a swallow from the cooler into your stomach (/tg/'s cooler pours a cup; here the spout is the cup). Yourself only.</summary>
    public sealed class DrinkFromCoolerInteraction : IInteraction, INarratedInteraction
    {
        private string _line;
        private SubstanceContainer _vessel;
        private float _drunk;

        // Under filling a vessel in hand, so a plain click with a cup fills it and an empty hand drinks.
        public int Priority => 30;

        public string GetName(InteractionEvent interactionEvent) => "Drink";

        public string GetGenericName() => "DrinkFromCooler";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Eat);

        public bool CanInteract(InteractionEvent interactionEvent) =>
            interactionEvent?.Target is WaterCooler { CanServe: true }
            && interactionEvent.Source.GetActorComponent<IIngestor>() != null
            && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _line = null;
            _vessel = null;
            IIngestor body = interactionEvent.Source.GetActorComponent<IIngestor>();
            if (body == null || interactionEvent.Target is not WaterCooler cooler || cooler.Vessel == null)
            {
                return false;
            }

            _vessel = cooler.Vessel;
            if (!_vessel.HasLoose)
            {
                _line = _vessel.IsEmpty ? PourLines.IsEmpty : PourLines.IsFrozen;
                return false;
            }

            _drunk = body.ServerIngestFrom(_vessel, WaterCoolerRules.Gulp(cooler.GulpMl, _vessel.LooseVolumeMl));
            _line = _drunk > SubstanceConstants.VolumeEpsilonMl ? PourLines.Drank : PourLines.StomachFull;
            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = default;
            if (_line == null || _vessel == null)
            {
                return false;
            }

            narration = PourLines.ToActor(interactionEvent, _line, _vessel.NetworkObject, _line == PourLines.Drank ? _drunk : float.NaN);
            return true;
        }
    }
}
