using System.Globalization;
using FishNet.Object;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Assembly;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Construction;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Engineering
{
    /// <summary>
    /// What hands do to a laid cable (electricity.md §6, /tg/ <c>cable.dm</c>): wirecutters take the tile's length out and hand
    /// it back, a multitool reads the run. Laying it is a construction step (<c>ConstructionStep.LayCable</c>). Touching a
    /// live run without insulated gloves shocks: it stops a cut, while a length just laid stays down.
    /// </summary>
    [RequireComponent(typeof(PlacedTileObject))]
    public sealed class CableWork : InteractionTargetBehaviour
    {
        public const float CutSeconds = 2f;

        private PlacedTileObject _placed;

        public PlacedTileObject Placed => _placed != null ? _placed : _placed = GetComponent<PlacedTileObject>();

        private static ElectricitySubSystem Power => SubSystems.TryGet(out ElectricitySubSystem power) ? power : null;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new CutInteraction(this), new ReadInteraction(this) };

        /// <summary>Uncovered: no floor tile, wall or door over it.</summary>
        public bool IsOpen() => PipeCells.CellProblem(SubSystems.TryGet(out TileSubSystem tiles) ? tiles.CurrentMap : null,
            Placed.WorldOrigin, Placed.Layer) == PipeFitProblem.None;

        /// <summary>Server: <paramref name="body"/> laid a cable on <paramref name="grid"/>; joining a live run shocks them.</summary>
        public static void ServerLaid(TileMap map, Vector3 grid, Entity body)
        {
            if (PipeCells.TryGet(map, PipeCells.CellOf(grid), TileLayer.Wire, out PlacedTileObject cable))
                ServerTouch(cable, body);
        }

        /// <summary>Server: takes the cable out for <paramref name="actor"/>, into <paramref name="hand"/>. False when a shock stopped it.</summary>
        public bool ServerCut(NetworkObject actor, Hand hand)
        {
            // The power may have come on since the cutters closed. Gloves have sparked once already.
            Entity body = BodyOf(actor);
            if (!Electrocution.IsInsulated(body) && ServerTouch(Placed, body) == ShockOutcome.Shocked)
                return false;

            Vector3 world = ConstructionApply.GridWorld(Placed);
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.Construction == null
                || !tiles.Construction.TryClearTile(world, Placed.Layer, Placed.Direction).Success)
            {
                return false;
            }

            ConstructionApply.GiveReturns(AssemblyNames.ElectricalCable, 1, hand, world);
            AssemblyToolAudio.ServerPlayWirecutters(world);
            return true;
        }

        /// <summary>Server: the multitool's line, e.g. "Supply 10.0 kW, demand 4.2 kW, stored 31.0 of 100.0 kWh".</summary>
        public string ServerRead()
        {
            if (!CablePower.TryRead(Power, Placed, out CableReading reading))
                return "The cable isn't powered.";

            return Describe(reading);
        }

        public static string Describe(CableReading reading)
        {
            string load = $"demand {Number(reading.DemandKw)} kW";
            string stored = reading.CapacityKwh > 0f
                ? $", stored {Number(reading.StoredKwh)} of {Number(reading.CapacityKwh)} kWh"
                : string.Empty;
            return reading.IsLive
                ? $"Supply {Number(reading.SupplyKw)} kW, {load}{stored}."
                : $"The cable isn't powered: {load}{stored}.";
        }

        private static string Number(float value) => value.ToString("0.0", CultureInfo.InvariantCulture);

        private static ShockOutcome ServerTouch(PlacedTileObject cable, Entity body) =>
            CablePower.IsLive(Power, cable)
                ? Electrocution.ServerShock(body, Electrocution.SelectedSide(body), cable.NetworkObject)
                : ShockOutcome.None;

        private static Entity BodyOf(NetworkObject actor) => actor != null ? actor.GetComponent<Entity>() : null;

        /// <remarks>Redeclares <see cref="IInteraction"/> so <see cref="Priority"/> reaches interface dispatch.</remarks>
        private sealed class CutInteraction : DelayedInteraction, IInteraction, IToolInteraction, INarratedInteraction
        {
            private readonly CableWork _cable;

            public CutInteraction(CableWork cable)
            {
                _cable = cable;
                Delay = CutSeconds;
                CheckInterval = 0.2f;
            }

            public int Priority => 45;

            public override string GetName(InteractionEvent interactionEvent) => "Cut cable";

            public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Deconstruct;

            public override bool CanInteract(InteractionEvent interactionEvent) =>
                _cable != null
                && MaintenancePanel.IsHolding(interactionEvent, Items.Wirecutters)
                && InteractionExtensions.RangeCheck(interactionEvent)
                && _cable.IsOpen();

            public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (ServerTouch(_cable.Placed, BodyOf(PipeCells.ActorOf(interactionEvent))) == ShockOutcome.Shocked)
                    return false;

                return base.Start(interactionEvent, reference);
            }

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
            {
            }

            public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
            {
                narration = new InteractionNarration(ActionMessageKeys.CableCut, (byte)ActionVisibility.Public,
                    InteractionNarration.ActorOf(interactionEvent), InteractionNarration.TargetOf(interactionEvent), null);
                return narration.Actor != null;
            }

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference) =>
                _cable.ServerCut(PipeCells.ActorOf(interactionEvent), HeldItems.GetActingHand(interactionEvent));
        }

        private sealed class ReadInteraction : IInteraction, IToolInteraction
        {
            private readonly CableWork _cable;

            public ReadInteraction(CableWork cable)
            {
                _cable = cable;
            }

            public string GetName(InteractionEvent interactionEvent) => "Read power";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Power;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _cable != null
                && MaintenancePanel.IsHolding(interactionEvent, Items.Multitool)
                && InteractionExtensions.RangeCheck(interactionEvent)
                && _cable.IsOpen();

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                NetworkObject actor = PipeCells.ActorOf(interactionEvent);
                if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
                    messages.Tell(ActionMessageKeys.CableRead, actor, _cable.ServerRead());

                return false;
            }
        }
    }
}
