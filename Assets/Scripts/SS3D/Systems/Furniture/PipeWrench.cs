using System;
using FishNet.Object;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Audio;
using SS3D.Systems.Construction;
using SS3D.Systems.Engineering;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// A wrench takes an uncovered pipe out of its line in 2 s and hands back its item (atmospherics.md §8, /tg/
    /// <c>atmosmachinery.dm wrench_act</c>). The cut ends seal themselves, so only the pipe's own gas escapes, through the
    /// registry's release. A line well above the room hisses at the start and throws the wrencher at the end; one past its
    /// rating bursts the pipe instead (<see cref="PipeWrenchRules"/>). A torn pipe comes out as a steel rod.
    /// </summary>
    [RequireComponent(typeof(PlacedTileObject))]
    public sealed class PipeWrench : InteractionTargetBehaviour
    {
        /// <summary>What a torn pipe comes out as (decision 6): there is no scrap item.</summary>
        public const string TornReturn = ConstructionNames.SteelRodItem;

        private const float HissVolume = 0.9f;
        private const float HissMinRange = 2f;
        private const float HissMaxRange = 14f;

        private PlacedTileObject _placed;

        public PlacedTileObject Placed => _placed != null ? _placed : _placed = GetComponent<PlacedTileObject>();

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            PipeItems.IsWrenchable(Placed.NameString) ? new IInteraction[] { new TakeOutInteraction(this) } : Array.Empty<IInteraction>();

        private static TileMap Map => SubSystems.TryGet(out TileSubSystem tiles) ? tiles.CurrentMap : null;

        private static AtmosPipeSimulation Pipes => SubSystems.TryGet(out AtmosSubSystem atmos) ? atmos.PipeSimulation : null;

        private bool IsTorn => TryGetComponent(out RupturablePipe pipe) && pipe.IsRuptured;

        /// <summary>What stops it coming out where it is: in a wall, or under a floor tile.</summary>
        public PipeFitProblem Problem() => PipeCells.CellProblem(Map, Placed.WorldOrigin, Placed.Layer);

        /// <summary>Server: the pressures now, and what finishing would do with them.</summary>
        public PipeWrenchOutcome ServerOutcome(out float lineKpa, out float roomKpa)
        {
            PipeWrenchPressure.TryRead(Pipes, Placed, out lineKpa, out roomKpa);
            return PipeWrenchRules.Outcome(lineKpa, roomKpa, IsTorn);
        }

        /// <summary>
        /// Server: finishes the wrench for <paramref name="actor"/>, whose hand <paramref name="hand"/> gets the item. Reads
        /// the pressure again, since the line may have changed since the start. False when nothing came out.
        /// </summary>
        public bool ServerTakeOut(NetworkObject actor, Hand hand, out PipeWrenchOutcome outcome)
        {
            outcome = PipeWrenchOutcome.Loose;
            StopHiss();
            PlacedTileObject placed = Placed;
            PipeFitProblem problem = Problem();
            if (problem != PipeFitProblem.None)
            {
                PipeCells.Warn(PipeCells.KeyOf(problem), actor);
                return false;
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.Construction == null)
                return false;

            outcome = ServerOutcome(out float lineKpa, out float roomKpa);
            Vector3 world = ConstructionApply.GridWorld(placed);
            if (outcome == PipeWrenchOutcome.Burst)
            {
                bool burst = SubSystems.TryGet(out AtmosSubSystem atmos) && atmos.PipeFaultSync != null
                    && atmos.PipeFaultSync.Faults.Rupture(GasPipeSegmentKey.From(placed));
                if (burst)
                {
                    Throw(actor, world, PipeWrenchRules.ThrowSpeed(lineKpa, roomKpa));
                    PipeCells.Narrate(ActionMessageKeys.PipeBurst, actor, placed.GetComponent<NetworkObject>());
                }

                return false;
            }

            string item = IsTorn ? TornReturn : PipeItems.ItemFor(placed.NameString);
            if (!tiles.Construction.TryClearTile(world, placed.Layer, placed.Direction).Success)
                return false;

            ConstructionApply.GiveReturns(item, 1, hand, world);
            ConstructionToolAudio.ServerPlaySecured(world);
            if (outcome == PipeWrenchOutcome.Thrown)
            {
                PlayGush(world);
                Throw(actor, world, PipeWrenchRules.ThrowSpeed(lineKpa, roomKpa));
                PipeCells.Narrate(ActionMessageKeys.PipeThrown, actor, null);
            }

            return true;
        }

        /// <summary>Server: the warning hiss, on the pipe, for as long as the wrench is on it.</summary>
        private void PlayHiss()
        {
            if (SubSystems.TryGet(out AudioSubSystem audio) && TryGetComponent(out NetworkObject pipe))
            {
                audio.PlayAudioSource(AudioType.Sfx, AmbientLoopTrackIds.GasHiss, transform.position + (Vector3.up * 0.5f), pipe, false,
                    HissVolume, UnityEngine.Random.Range(0.92f, 1.08f), HissMinRange, HissMaxRange);
            }
        }

        /// <summary>Server: ends the warning hiss, the wrench taken off or the pipe out.</summary>
        private void StopHiss()
        {
            if (SubSystems.TryGet(out AudioSubSystem audio) && TryGetComponent(out NetworkObject pipe))
                audio.StopAudioSource(pipe);
        }

        /// <summary>Server: the line's gas let go in one gush, as a pipe bursting.</summary>
        private static void PlayGush(Vector3 world)
        {
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, CanisterAudioTrackIds.Burst, world + (Vector3.up * 0.5f), null, false, HissVolume,
                    UnityEngine.Random.Range(0.92f, 1.08f), HissMinRange, HissMaxRange);
            }
        }

        /// <summary>The gas knocks <paramref name="actor"/> down and throws them straight away from the pipe.</summary>
        private static void Throw(NetworkObject actor, Vector3 pipe, float speed)
        {
            if (actor == null || speed <= 0f || !actor.TryGetComponent(out Ragdoll ragdoll))
                return;

            Vector3 away = actor.transform.position - pipe;
            away.y = 0f;
            if (away.sqrMagnitude < 0.0001f)
                away = -actor.transform.forward;

            away.y = 0f;
            ragdoll.ServerApplyBlast(away.normalized * speed, knockdown: true);
        }

        /// <remarks>Redeclares <see cref="IInteraction"/> so <see cref="Priority"/> reaches interface dispatch.</remarks>
        private sealed class TakeOutInteraction : DelayedInteraction, IInteraction, IToolInteraction, INarratedInteraction
        {
            private readonly PipeWrench _wrench;

            public TakeOutInteraction(PipeWrench wrench)
            {
                _wrench = wrench;
                Delay = PipeWrenchRules.Seconds;
                CheckInterval = 0.2f;
            }

            /// <summary>Above the construction steps (35) and the weld (38), as the canister's wrench.</summary>
            public int Priority => 45;

            public override string GetName(InteractionEvent interactionEvent) => "Unwrench pipe";

            public override string GetGenericName() => "UnwrenchPipe";

            public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Wrench;

            // Someone else finishing first destroys the pipe, which ends this one: one pipe, one item.
            public override bool CanInteract(InteractionEvent interactionEvent) =>
                _wrench != null
                && MaintenancePanel.IsHolding(interactionEvent, Items.Wrench)
                && InteractionExtensions.RangeCheck(interactionEvent)
                && _wrench.Problem() == PipeFitProblem.None;

            public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                bool started = base.Start(interactionEvent, reference);
                if (!started)
                    return started;

                Vector3 world = ConstructionApply.GridWorld(_wrench.Placed);
                ConstructionToolAudio.ServerPlayWrench(world);
                _wrench.ServerOutcome(out float lineKpa, out float roomKpa);
                if (PipeWrenchRules.Warns(lineKpa, roomKpa))
                {
                    _wrench.PlayHiss();
                    PipeCells.Narrate(ActionMessageKeys.PipeUnsafe, PipeCells.ActorOf(interactionEvent), _wrench.GetComponent<NetworkObject>());
                }

                return true;
            }

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (_wrench != null)
                    _wrench.StopHiss();
            }

            public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
            {
                narration = new InteractionNarration(ActionMessageKeys.PipeUnwrench, (byte)ActionVisibility.Public,
                    InteractionNarration.ActorOf(interactionEvent), InteractionNarration.TargetOf(interactionEvent), null);
                return narration.Actor != null;
            }

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference) =>
                _wrench.ServerTakeOut(PipeCells.ActorOf(interactionEvent), HeldItems.GetActingHand(interactionEvent), out _);
        }
    }
}
