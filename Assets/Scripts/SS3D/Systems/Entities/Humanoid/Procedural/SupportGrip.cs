using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The other hand on a held item: where it holds it, relative to the holding hand, to put it back there after that hand
    /// moves (a shot's kick, a hit).
    /// </summary>
    internal readonly struct SupportGrip
    {
        private readonly TwoBoneChain _holding;
        private readonly TwoBoneChain _support;
        private readonly Vector3 _offset;
        private readonly Quaternion _turn;

        private SupportGrip(TwoBoneChain holding, TwoBoneChain support, Vector3 offset, Quaternion turn)
        {
            _holding = holding;
            _support = support;
            _offset = offset;
            _turn = turn;
        }

        /// <summary>
        /// The other hand holds the held item too: a rifle, a pistol unless that hand holds something else, or any item with a
        /// secondary grip. Notes where it holds it now (false when it does not).
        /// </summary>
        public static bool TryHold(ProceduralFrame frame, out SupportGrip grip)
        {
            bool left = frame.Combat.WeaponInLeftHand;
            TwoBoneChain holding = left ? frame.Rig.ArmLeft : frame.Rig.ArmRight;
            TwoBoneChain support = left ? frame.Rig.ArmRight : frame.Rig.ArmLeft;
            // (A gun from the hip is held by the one hand.)
            bool supporting = frame.Combat.SecondaryGrip != null
                || (frame.HoldsGun && !frame.Combat.HipHold && (!frame.Combat.PistolHold || !frame.Combat.OffHandBusy));
            grip = supporting
                ? new SupportGrip(holding, support,
                    Quaternion.Inverse(holding.End.rotation) * (support.End.position - holding.End.position),
                    Quaternion.Inverse(holding.End.rotation) * support.End.rotation)
                : default;
            return supporting;
        }

        /// <summary>From where the support hand is to its place on the item: after <see cref="Restore"/>, what the arm was too short for.</summary>
        public Vector3 Shortfall => _holding.End.position + (_holding.End.rotation * _offset) - _support.End.position;

        /// <summary>
        /// Puts the support hand back where it held the item, on the holding hand as it is now. The arm moves from the pose it
        /// is in (<see cref="TwoBoneChain.Shift"/>), so a kick or a hit that barely moves the item barely moves the arm.
        /// </summary>
        public void Restore()
        {
            Transform hand = _holding.End;
            _support.Shift(hand.position + (hand.rotation * _offset));
            _support.End.rotation = hand.rotation * _turn;
        }
    }
}
