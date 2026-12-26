using System;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// How far round from straight ahead a body that can't turn to its aim still aims a gun, degrees (combat.md §3): on a seat
    /// that doesn't turn under it (<see cref="ISeat.TryGetAimArc"/>). A body that turns has none.
    /// </summary>
    [Serializable]
    public struct AimArc
    {
        [Tooltip("A gun in one hand, out to that hand's side.")]
        public float GunSide;
        [Tooltip("A gun in one hand, across the body to the other side.")]
        public float Across;
        [Tooltip("A gun held in both hands, either side: the torso alone turns it, so it turns this far too.")]
        public float BothHands;

        /// <summary>The limit for a gun held in one hand (which one, or both when each has a gun) or in both hands.</summary>
        public readonly AimLimit For(Vector3 pivot, float facing, AimingHands hold)
        {
            float left = hold switch { AimingHands.LeftHand => GunSide, AimingHands.BothHands => BothHands, _ => Across };
            float right = hold switch { AimingHands.RightHand => GunSide, AimingHands.BothHands => BothHands, _ => Across };
            return new AimLimit(pivot, facing, left, right, hold == AimingHands.BothHands ? BothHands : 0f);
        }
    }

    /// <summary>Which hands aim: one gun in one hand, a gun in each, or one gun in both.</summary>
    public enum AimingHands
    {
        RightHand,
        LeftHand,
        GunInEach,
        BothHands,
    }
}
