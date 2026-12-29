using FishNet.Object;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Construction;
using SS3D.Systems.Engineering;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// A pipe item lying on a tile, wrenched for 2 s, becomes the pipe it was (atmospherics.md §8, /tg/
    /// <c>pipe/construction.dm wrench_act</c>): it goes through the map's placement, so it joins its neighbours on its line
    /// as one laid in the map editor does. It needs plating, its line free on that tile, and no wall, door, or floor tile
    /// over an underfloor line. One of a stack goes in at a time.
    /// </summary>
    [RequireComponent(typeof(Item))]
    public sealed class PipeFitting : InteractionTargetBehaviour
    {
        /// <summary>The pipe tile it fits as; set by <c>PipeItemRecipe</c> from <see cref="PipeItems.Kinds"/>.</summary>
        [SerializeField] private string _pipe;

        public string Pipe => _pipe;

        private Item Body => GetComponent<Item>();

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new FitInteraction(this) };

        /// <summary>The pipe's tile asset, or null when the map has none by that name.</summary>
        public TileObjectSo PipeAsset() =>
            SubSystems.TryGet(out TileSubSystem tiles) && !string.IsNullOrEmpty(_pipe) ? tiles.GetAsset(_pipe) as TileObjectSo : null;

        /// <summary>What stops it going in on the tile it lies on.</summary>
        public PipeFitProblem Problem()
        {
            TileObjectSo asset = PipeAsset();
            TileCoord tile = TileMaps.TileUnder(transform.position);
            TileMap map = TileMaps.MapWithId(tile.MapId);
            if (asset == null || map == null)
                return PipeFitProblem.NoPlating;

            Vector2Int cell = tile.Grid;
            return PipeWrenchRules.FitProblem(
                PipeCells.TryGet(map, cell, TileLayer.Plenum, out _),
                PipeCells.Turf(map, cell),
                TileUnderfloorVisibility.IsUnderfloorLayer(asset.layer),
                PipeCells.TryGet(map, cell, asset.layer, out _));
        }

        /// <summary>Server: fits one of the stack on the tile it lies on for <paramref name="actor"/>. False with a reason when it can't.</summary>
        public bool ServerFit(NetworkObject actor)
        {
            PipeFitProblem problem = Problem();
            if (problem != PipeFitProblem.None)
            {
                PipeCells.Warn(PipeCells.KeyOf(problem), actor);
                return false;
            }

            TileCoord tile = TileMaps.TileUnder(transform.position);
            Vector3 cell = new(tile.Grid.x, 0f, tile.Grid.y);
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.Construction == null
                || !tiles.Construction.On(tile.MapId).TryPlaceTile(PipeAsset(), cell, Direction.North, replaceExisting: false).Success)
            {
                return false;
            }

            ConstructionToolAudio.ServerPlaySecured(TileMaps.CentreOf(tile));
            Body.TryConsume(1);
            return true;
        }

        /// <remarks>Redeclares <see cref="IInteraction"/> so <see cref="Priority"/> reaches interface dispatch.</remarks>
        private sealed class FitInteraction : DelayedInteraction, IInteraction, IToolInteraction, IHeldItemInteraction, INarratedInteraction
        {
            private readonly PipeFitting _fitting;

            public FitInteraction(PipeFitting fitting)
            {
                _fitting = fitting;
                Delay = PipeWrenchRules.Seconds;
                CheckInterval = 0.2f;
            }

            public int Priority => 45;

            public override string GetName(InteractionEvent interactionEvent) => "Wrench pipe down";

            public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Wrench;

            // Only a pipe lying loose: not one in a hand or a bag. Someone else fitting the last of the stack ends this one.
            public override bool CanInteract(InteractionEvent interactionEvent) =>
                _fitting != null
                && !_fitting.Body.IsInContainer()
                && MaintenancePanel.IsHolding(interactionEvent, Items.Wrench)
                && InteractionExtensions.RangeCheck(interactionEvent);

            public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                // Everything that would stop it is said now, not after the wrench has run its time.
                PipeFitProblem problem = _fitting.Problem();
                if (problem != PipeFitProblem.None)
                {
                    PipeCells.Warn(PipeCells.KeyOf(problem), PipeCells.ActorOf(interactionEvent));
                    return false;
                }

                bool started = base.Start(interactionEvent, reference);
                if (started)
                    ConstructionToolAudio.ServerPlayWrench(_fitting.transform.position);

                return started;
            }

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
            {
            }

            public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
            {
                narration = new InteractionNarration(ActionMessageKeys.PipeWrenchDown, (byte)ActionVisibility.Public,
                    InteractionNarration.ActorOf(interactionEvent), InteractionNarration.TargetOf(interactionEvent), null);
                return narration.Actor != null;
            }

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference) =>
                _fitting.ServerFit(PipeCells.ActorOf(interactionEvent));
        }
    }
}
