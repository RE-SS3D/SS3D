using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The action the procedural body plays (swings, throws, interactions and reloads each take a new sequence), and the
    /// action's part of its <see cref="ProceduralCombatState"/>.
    /// </summary>
    internal sealed class ViewerActionState
    {
        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerActionState(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        internal int Sequence { get; private set; }
        internal ProceduralAction Kind { get; private set; }
        internal byte Variant { get; private set; }
        internal float Windup { get; private set; }

        /// <summary>A new action, as the snapshot carries it; returns its sequence.</summary>
        internal int Begin(ProceduralAction kind, byte variant, float windup)
        {
            Kind = kind;
            Variant = variant;
            Windup = windup;
            return ++Sequence;
        }

        internal void Drive(ref ProceduralCombatState state)
        {
            state.Action = Kind;
            state.ActionVariant = Variant;
            state.ActionSequence = Sequence;
            state.ActionWindup = Windup;
            bool throwing = Kind == ProceduralAction.Throw;
            state.HasActionTarget = throwing || (_viewer.Dummies.StrikePull && _viewer.Dummies.Visible);
            state.FlinchHolds = true;
            state.ActionTarget = throwing ? _viewer.Throws.TargetLane + ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX) : _viewer.Dummies.ProceduralZonePoint;
            state.Contact = state.HasActionTarget && !throwing ? new SwingContact(state.ActionTarget, StruckKind.Body) : default;
            state.StrikePoint = _viewer.Loadout.ProceduralStrikePoint;
            state.ShotSequence = _viewer.Guns.ShotSequence;
            _viewer.Hits.DriveProcedural(ref state);
            _viewer.Interactions.DriveProcedural(ref state);
            _viewer.Workbench.Actions.Drive(ref state);
        }
    }
}
