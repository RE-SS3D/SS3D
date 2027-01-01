using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// What the procedural body is told each frame, in place of the game's components (<see cref="ProceduralGameBody"/>): the combat
    /// hold, the aim and the look, and the body's state. What only a round has is left at its default: a seat that limits the aim
    /// (the Objects mode poses the seated body itself), a dragged or a floating body.
    /// </summary>
    internal sealed class ViewerBodyFeed
    {
        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerBodyFeed(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        /// <summary>The body's presentation, as the game's health and combat would set it.</summary>
        internal ProceduralPresentation Presentation => _viewer.Ragdoll.IsDead ? ProceduralPresentation.Dead
            : _viewer.Ragdoll.IsCritical || _viewer.Ragdoll.KnockdownLeft > 0f ? ProceduralPresentation.Collapsed
            : _viewer.Downed.IsDowned ? ProceduralPresentation.Downed
            : ProceduralPresentation.Standing;

        /// <summary>The state the game's body state machine would be in, which says what the body may do.</summary>
        internal BodyState State => Presentation switch
        {
            ProceduralPresentation.Dead => BodyState.Dead,
            ProceduralPresentation.Collapsed => BodyState.Ragdoll,
            ProceduralPresentation.Downed => BodyState.Crawling,
            _ => _viewer.Hits.Staggered ? BodyState.Staggered : BodyState.Locomotion,
        };

        /// <summary>Every frame, before the body poses.</summary>
        internal void Drive()
        {
            HumanoidCombatMode mode = ViewerScene.ModeOf(_viewer.Stance);
            _viewer.ProceduralAnimator.PreviewPose = _viewer.Panel.PreviewPose;
            // As the game's body state builds it: a gun in one hand is a pistol held out with the other hand off it, or (any other
            // gun) held from the hip; neither has the other hand on the gun, and both hang by the item's one-handed grip.
            bool pistol = _viewer.Stance == ViewerStance.Pistol;
            bool oneHanded = _viewer.OneHandedAim && mode == HumanoidCombatMode.Ranged;
            bool hip = oneHanded && !pistol;
            bool offHandBusy = pistol && (_viewer.Loadout.OffHandBusy || oneHanded);
            HeldItemPose held = _viewer.HeldPlacement.HeldPose;
            bool twin = oneHanded && _viewer.Workbench.Holds.Posing.TwinMuzzle != null;
            ProceduralCombatState state = new()
            {
                Mode = _viewer.GameStance ? mode.ShownStance() : mode,
                FollowsAim = _viewer.GameStance && mode == HumanoidCombatMode.Melee && _viewer.ProceduralAnimator.IsSwinging,
                WieldsGun = _viewer.Loadout.Weapon != null && ViewerHeldItem.LoadoutKindOf(_viewer.Loadout.Weapon) != ViewerItemKind.Melee,
                HasLookPoint = _viewer.LooksAtAim && _viewer.Aim.HasAim && mode == HumanoidCombatMode.Peaceful,
                LookPoint = _viewer.Aim.LanePoint + ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX),
                ArmHold = _viewer.Loadout.ArmHold,
                PistolHold = pistol,
                WeaponInLeftHand = _viewer.Loadout.WeaponInLeftHand,
                OffHandBusy = offHandBusy,
                OneHanded = hip,
                HasAimPoint = _viewer.Aim.HasAim,
                AimPoint = _viewer.Aim.LanePoint + ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX),
                Muzzle = mode == HumanoidCombatMode.Ranged ? _viewer.Loadout.ProceduralMuzzle : null,
                OffHandMuzzle = twin ? _viewer.Workbench.Holds.Posing.TwinMuzzle : null,
                DualOffset = twin ? _viewer.Workbench.Holds.Grips.DualOffset : Vector3.zero,
                PrimaryGrip = held != null && held.Anchor != HeldItemAnchor.PrimaryHand && !hip && !_viewer.HeldPlacement.HangFromHand ? _viewer.HeldPlacement.PrimaryGrip : null,
                PrimaryFingers = held?.PrimaryFingers,
                // The second gun of a dual wield is held as the first, mirrored: its hand takes the first's finger base too.
                GripBaseLeft = _viewer.HeldPlacement.FingerBaseFor(true, twin && !_viewer.Loadout.WeaponInLeftHand),
                GripBaseRight = _viewer.HeldPlacement.FingerBaseFor(false, twin && _viewer.Loadout.WeaponInLeftHand),
            };
            if (held != null && held.HasSecondary && !state.GunInOneHand)
            {
                state.SecondaryGrip = _viewer.HeldPlacement.SecondaryGrip;
                state.SecondaryFingers = held.SecondaryFingers;
            }

            _viewer.Actions.Drive(ref state);
            _viewer.Workbench.Holds.Stage.DriveThrowReady(ref state);
            _viewer.ProceduralAnimator.Combat = state;
            DriveBodyState();
        }

        private void DriveBodyState()
        {
            _viewer.ProceduralAnimator.BodyState = new ProceduralBodyState
            {
                Presentation = Presentation,
                LimpSide = _viewer.Injuries.Limp,
                InjuredLeg = _viewer.Injuries.InjuredLeg,
                InjuredArmLeft = _viewer.Injuries.ArmLeft,
                InjuredArmRight = _viewer.Injuries.ArmRight,
                WaveSequence = _viewer.Injuries.WaveSequence,
                HasIntent = true,
                IntendedVelocity = _viewer.Driver.IntendedVelocity,
            };
        }
    }
}
