using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Guns: each shot (<see cref="ProceduralCombatState.ShotSequence"/>) kicks one spring (<see cref="SpringKick"/>), in place of
    /// the game's rifle fire clip and pistol IK kick. A pistol shot pitches the gun forearm up (decision 20, matched to
    /// <see cref="PistolStanceAnimation.EvaluateShotKick"/>); a rifle shot pitches the spine and chest back and pushes the hands
    /// back along the barrel. The support hand stays where it held the gun. The kick runs last, after the head's look, so
    /// nothing corrects it away. The reload is an action (<see cref="ProceduralAction.Reload"/>); <see cref="ReloadNormalizedTime"/>
    /// tells the magazine's presentation where it is, as the game reads its reload state's time.
    /// </summary>
    public sealed partial class ProceduralHumanoidAnimator
    {
        /// <summary>The reload's Animator state: the action captured from it.</summary>
        public const string ReloadActionName = "Reload Rifle";

        private SpringKick _shotKick;
        private int _shotSequence;
        private bool _shotSequenceSeen;
        private float _shotKickValue;

        /// <summary>
        /// The shot kick this frame, as a share of a lone shot's peak (0 at rest, 1 at a lone shot's peak, more when shots
        /// pile up). Multiply by the gun's amount for degrees.
        /// </summary>
        public float ShotKick => _shotKickValue;

        /// <summary>
        /// The playing reload's time as a share of its clip (as the game's reload state's normalized time), or -1 when the body
        /// is not reloading.
        /// </summary>
        public float ReloadNormalizedTime => _action != null && _actionKind == ProceduralAction.Reload && _action.Source.Length > 0f
            ? _actionTime / _action.Source.Length
            : -1f;

        /// <summary>The kick that makes a spring at rest peak at exactly 1 (a lone shot's, a hit's).</summary>
        public static float KickSpeed(SpringShape shape)
        {
            float peak = SpringKick.PeakPerSpeed(shape);
            return peak > 0f ? 1f / peak : 0f;
        }

        private bool HoldsGun => _combat.Mode == HumanoidCombatMode.Ranged && _combat.Muzzle != null;

        /// <summary>Kicks the spring for each new shot, moves it on, and kicks the arms (and for a rifle the chest) by it.</summary>
        private void ApplyRecoil(float dt)
        {
            if (!_shotSequenceSeen)
            {
                // Shots fired before the body existed are over.
                _shotSequence = _combat.ShotSequence;
                _shotSequenceSeen = true;
            }
            else if (_combat.ShotSequence != _shotSequence)
            {
                _shotSequence = _combat.ShotSequence;
                if (HoldsGun)
                {
                    _shotKick.Kick(KickSpeed(_body.ShotKick));
                }
            }

            _shotKickValue = _shotKick.Step(dt, _body.ShotKick);
            if (Mathf.Abs(_shotKickValue) < 0.0001f || !HoldsGun)
            {
                return;
            }

            bool left = _combat.WeaponInLeftHand;
            TwoBoneChain gunArm = left ? _rig.ArmLeft : _rig.ArmRight;
            float side = left ? -1f : 1f;
            Transform gunHand = gunArm.End;
            bool supporting = TryHoldSupportGrip(out SupportGrip grip);

            if (_combat.PistolHold)
            {
                // As the game's kick: the gun forearm turns muzzle up about the body's right axis.
                gunArm.Lower.rotation = Quaternion.AngleAxis(-_body.PistolKickDegrees * _shotKickValue, transform.right) * gunArm.Lower.rotation;
            }
            else
            {
                float pitch = _body.RifleKickDegrees * _shotKickValue;
                TurnForAim(_rig.Spine, _body.RifleKickSpineShare, 0f, pitch);
                TurnForAim(_rig.Chest, 1f - _body.RifleKickSpineShare, 0f, pitch);
                Vector3 back = -_combat.Muzzle.forward * (_body.RifleKickHandsBack * _shotKickValue);
                Quaternion hand = gunHand.rotation;
                gunArm.Solve(gunHand.position + back, ElbowPole(side));
                gunHand.rotation = hand;
            }

            if (supporting)
            {
                RestoreSupportGrip(grip);
            }
        }

        /// <summary>
        /// The other hand holds the held item too: a rifle, a pistol unless that hand holds something else, or any item with a
        /// secondary grip. Notes where it holds it, relative to the holding hand, to put it back there after that hand moves.
        /// </summary>
        private bool TryHoldSupportGrip(out SupportGrip grip)
        {
            bool left = _combat.WeaponInLeftHand;
            TwoBoneChain holding = left ? _rig.ArmLeft : _rig.ArmRight;
            TwoBoneChain support = left ? _rig.ArmRight : _rig.ArmLeft;
            bool supporting = _combat.SecondaryGrip != null || (HoldsGun && (!_combat.PistolHold || !_combat.OffHandBusy));
            grip = supporting
                ? new SupportGrip(holding, support, left ? 1f : -1f,
                    Quaternion.Inverse(holding.End.rotation) * (support.End.position - holding.End.position),
                    Quaternion.Inverse(holding.End.rotation) * support.End.rotation)
                : default;
            return supporting;
        }

        /// <summary>Puts the support hand back where it held the item, on the holding hand as it is now.</summary>
        private void RestoreSupportGrip(in SupportGrip grip)
        {
            Transform hand = grip.Holding.End;
            grip.Support.Solve(hand.position + (hand.rotation * grip.Offset), ElbowPole(grip.SupportSide));
            grip.Support.End.rotation = hand.rotation * grip.Turn;
        }

        private readonly struct SupportGrip
        {
            public readonly TwoBoneChain Holding;
            public readonly TwoBoneChain Support;
            public readonly float SupportSide;
            public readonly Vector3 Offset;
            public readonly Quaternion Turn;

            public SupportGrip(TwoBoneChain holding, TwoBoneChain support, float supportSide, Vector3 offset, Quaternion turn)
            {
                Holding = holding;
                Support = support;
                SupportSide = supportSide;
                Offset = offset;
                Turn = turn;
            }
        }
    }
}
