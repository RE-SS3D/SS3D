using System;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Construction;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// A welder closes a ruptured pipe where it lies (atmospherics.md §8), until players can lay pipes and swap it for a new
    /// one. Nothing stops them welding while gas still pours out: the flame lights what can burn.
    /// </summary>
    [RequireComponent(typeof(RupturablePipe))]
    public sealed class PipeRepair : InteractionTargetBehaviour
    {
        public const float WeldSeconds = 4f;

        /// <summary>Heat the welder's flame puts on the tile: as hot as a blast's, well past plasma's ignition point.</summary>
        private const float FlameKelvin = 1000f;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            GetComponent<RupturablePipe>().IsRuptured ? new IInteraction[] { new WeldInteraction(this) } : Array.Empty<IInteraction>();

        private bool ServerRepair()
        {
            PlacedTileObject pipe = GetComponent<PlacedTileObject>();
            return SubSystems.TryGet(out AtmosSubSystem atmos)
                && atmos.PipeFaultSync != null
                && atmos.PipeFaultSync.Repair(new TileCoord(pipe.MapId, pipe.WorldOrigin), pipe.Layer);
        }

        /// <remarks>Redeclares <see cref="IInteraction"/> so <see cref="Priority"/> reaches interface dispatch.</remarks>
        private sealed class WeldInteraction : DelayedInteraction, IInteraction, IToolInteraction
        {
            private readonly PipeRepair _repair;
            private readonly RupturablePipe _pipe;
            private int _cueId;

            public WeldInteraction(PipeRepair repair)
            {
                _repair = repair;
                _pipe = repair.GetComponent<RupturablePipe>();
                Delay = WeldSeconds;
                CheckInterval = 0.2f;
            }

            /// <summary>Above the construction steps (35) a welder also offers on the pipe's tile.</summary>
            public int Priority => 38;

            public override string GetName(InteractionEvent interactionEvent) => "Weld pipe shut";

            public override string GetGenericName() => "WeldPipe";

            public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

            public override bool CanInteract(InteractionEvent interactionEvent) =>
                _pipe != null
                && _pipe.IsRuptured
                && ConstructionTool.Is(interactionEvent.Source as Item, ConstructionToolKind.Welder)
                && InteractionExtensions.RangeCheck(interactionEvent);

            public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                bool started = base.Start(interactionEvent, reference);
                if (started && SubSystems.TryGet(out ConstructionPlacementSubSystem cues))
                {
                    Vector3 point = interactionEvent.HasPoint ? interactionEvent.Point : _pipe.transform.position;
                    Vector3 worker = interactionEvent.Source.GetRootSource() is IGameObjectProvider root && root.GameObject != null
                        ? root.GameObject.transform.position
                        : point;
                    _cueId = cues.ServerBeginWorkCue(point, worker, ConstructionInput.Welder, WeldSeconds);
                }

                ExposeFlame();
                return started;
            }

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference) => EndCue();

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
            {
                EndCue();
                ExposeFlame();
                _repair.ServerRepair();
            }

            private void ExposeFlame()
            {
                if (SubSystems.TryGet(out AtmosSubSystem atmos))
                    atmos.ServerExposeHeat(_pipe.transform.position, FlameKelvin);
            }

            private void EndCue()
            {
                if (_cueId > 0 && SubSystems.TryGet(out ConstructionPlacementSubSystem cues))
                    cues.ServerEndWorkCue(_cueId);

                _cueId = 0;
            }
        }
    }
}
