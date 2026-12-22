using System;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Construction;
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

        private sealed class WeldInteraction : WelderInteraction
        {
            private readonly PipeRepair _repair;
            private readonly RupturablePipe _pipe;

            public WeldInteraction(PipeRepair repair)
            {
                _repair = repair;
                _pipe = repair.GetComponent<RupturablePipe>();
                Delay = WeldSeconds;
                CheckInterval = 0.2f;
            }

            protected override Vector3 WorkPoint => _pipe.transform.position;

            public override string GetName(InteractionEvent interactionEvent) => "Weld pipe shut";

            public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                bool started = base.Start(interactionEvent, reference);
                if (started)
                {
                    ExposeFlame();
                }

                return started;
            }

            protected override bool HasWork(InteractionEvent interactionEvent) => _pipe != null && _pipe.IsRuptured;

            protected override void Finish(InteractionEvent interactionEvent)
            {
                ExposeFlame();
                _repair.ServerRepair();
            }

            private void ExposeFlame()
            {
                if (SubSystems.TryGet(out AtmosSubSystem atmos))
                    atmos.ServerExposeHeat(_pipe.transform.position, FlameKelvin);
            }
        }
    }
}
