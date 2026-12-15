using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Guns: each shot (<see cref="ProceduralCombatState.ShotSequence"/>) kicks one spring (<see cref="SpringKick"/>), in place of
    /// the game's rifle fire clip and pistol IK kick. A pistol shot pitches the gun forearm up (decision 20, matched to
    /// <see cref="SS3D.Systems.Entities.Humanoid.Body.PistolStanceAnimation.EvaluateShotKick"/>); a rifle shot pitches the spine and chest back and pushes the
    /// hands back along the barrel. The support hand stays where it held the gun. The kick runs last, after the head's look, so
    /// nothing corrects it away.
    /// </summary>
    public sealed class Recoil
    {
        private SpringKick _shotKick;
        private int _shotSequence;
        private bool _shotSequenceSeen;
        private float _shotKickValue;
        /// <summary>The gun hand without and with this frame's kick of its arm, in the chest's frame (<see cref="Carry"/>).</summary>
        private Pose _handBefore;
        private Pose _handKicked;
        private bool _armKicked;

        /// <summary>
        /// The shot kick this frame, as a share of a lone shot's peak (0 at rest, 1 at a lone shot's peak, more when shots
        /// pile up).
        /// </summary>
        internal float Value => _shotKickValue;

        /// <summary>The kick that makes a spring at rest peak at exactly 1 (a lone shot's, a hit's).</summary>
        public static float KickSpeed(SpringShape shape)
        {
            float peak = SpringKick.PeakPerSpeed(shape);
            return peak > 0f ? 1f / peak : 0f;
        }

        /// <summary>A gun's kick multiple (<see cref="ProceduralCombatState.ShotKickScale"/>): unset (0 or less) is 1.</summary>
        public static float KickScale(float scale) => scale > 0f ? scale : 1f;

        /// <summary>Kicks the spring for each new shot, moves it on, and kicks the arms (and for a rifle the chest) by it.</summary>
        internal void Apply(ProceduralFrame frame, float dt)
        {
            if (!_shotSequenceSeen)
            {
                // Shots fired before the body existed are over.
                _shotSequence = frame.Combat.ShotSequence;
                _shotSequenceSeen = true;
            }
            else if (frame.Combat.ShotSequence != _shotSequence)
            {
                _shotSequence = frame.Combat.ShotSequence;
                if (frame.HoldsGun)
                {
                    _shotKick.Kick(KickSpeed(frame.Body.ShotKick) * KickScale(frame.Combat.ShotKickScale));
                }
            }

            _shotKickValue = _shotKick.Step(dt, frame.Body.ShotKick);
            _armKicked = false;
            if (Mathf.Abs(_shotKickValue) < 0.0001f || !frame.HoldsGun)
            {
                return;
            }

            ProceduralRig rig = frame.Rig;
            ProceduralBodySettings body = frame.Body;
            bool left = frame.Combat.WeaponInLeftHand;
            TwoBoneChain gunArm = left ? rig.ArmLeft : rig.ArmRight;
            Transform gunHand = gunArm.End;
            bool supporting = SupportGrip.TryHold(frame, out SupportGrip grip);

            if (frame.Combat.PistolHold || frame.Combat.HipHold)
            {
                _handBefore = InFrameOf(rig.Chest, gunHand);
                // As the game's kick: the gun forearm turns muzzle up about the body's right axis (a gun held in one hand from the
                // hip kicks the same way).
                gunArm.Lower.rotation = Quaternion.AngleAxis(-body.PistolKickDegrees * _shotKickValue, frame.Root.right) * gunArm.Lower.rotation;
            }
            else
            {
                float pitch = body.RifleKickDegrees * _shotKickValue;
                frame.TurnForAim(rig.Spine, body.RifleKickSpineShare, 0f, pitch);
                frame.TurnForAim(rig.Chest, 1f - body.RifleKickSpineShare, 0f, pitch);
                // After the chest: a gun placed from it rides that turn already, and only the arm's move has to be carried.
                _handBefore = InFrameOf(rig.Chest, gunHand);
                Vector3 back = -frame.Combat.Muzzle.forward * (body.RifleKickHandsBack * _shotKickValue);
                Quaternion hand = gunHand.rotation;
                // From the stance's own arm: solving it afresh would throw the elbow to the pole while the kick lasts.
                gunArm.Shift(gunHand.position + back);
                gunHand.rotation = hand;
            }

            _handKicked = InFrameOf(rig.Chest, gunHand);
            _armKicked = true;
            if (supporting)
            {
                grip.Restore();
            }
        }

        /// <summary>
        /// Moves a world pose as this frame's kick moved the gun hand's arm: a gun placed from the body does not hang from the
        /// hand, so whoever places it kicks it with this. Left as it is when no arm was kicked.
        /// </summary>
        internal void Carry(Transform chest, ref Vector3 position, ref Quaternion rotation)
        {
            if (!_armKicked)
            {
                return;
            }

            Quaternion turn = _handKicked.rotation * Quaternion.Inverse(_handBefore.rotation);
            Quaternion toChest = Quaternion.Inverse(chest.rotation);
            Vector3 local = _handKicked.position + (turn * ((toChest * (position - chest.position)) - _handBefore.position));
            position = chest.position + (chest.rotation * local);
            rotation = chest.rotation * turn * toChest * rotation;
        }

        private static Pose InFrameOf(Transform chest, Transform hand)
        {
            Quaternion toChest = Quaternion.Inverse(chest.rotation);
            return new Pose(toChest * (hand.position - chest.position), toChest * hand.rotation);
        }
    }
}
