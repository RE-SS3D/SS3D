using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// How far round a sitter aims (<see cref="ISeat.TryGetAimArc"/>), for the hands they aim with now. The body's pose asks on
    /// every peer and the server asks for the shot.
    /// </summary>
    public static class SeatedAim
    {
        /// <summary>No limit when <paramref name="body"/> stands, or sits where nothing limits it.</summary>
        public static AimLimit LimitOf(GameObject body)
        {
            if (!SeatRegistry.TryGetSeatOf(body, out ISeat seat) || !seat.TryGetAimArc(out AimArc arc)
                || !body.TryGetComponent(out HumanoidBodyStateMachine state))
            {
                return default;
            }

            return arc.For(seat.SitTransform.position, seat.Facing.eulerAngles.y, HoldOf(body, state.Snapshot));
        }

        /// <summary>
        /// Server: the ray a gun fires along, from the shooter's eye to the point the client aims at (within the shooter's
        /// limit), or straight ahead when it sent none.
        /// </summary>
        public static Ray ShotRay(GameObject shooter, Vector3 serverEye, bool hasAimPoint, Vector3 clientAimPoint)
        {
            return hasAimPoint && CombatAimRay.TryBuild(serverEye, LimitOf(shooter).Clamp(clientAimPoint), out Ray ray)
                ? ray
                : new Ray(serverEye, shooter.transform.forward);
        }

        private static AimingHands HoldOf(GameObject body, BodyAnimationSnapshot snapshot)
        {
            if (!snapshot.OffHandBusy)
            {
                return AimingHands.BothHands;
            }

            if (body.TryGetComponent(out Hands hands) && DualWieldRules.TryGet(hands, out _, out _, out _, out _))
            {
                return AimingHands.GunInEach;
            }

            return snapshot.MirrorUpperBody ? AimingHands.LeftHand : AimingHands.RightHand;
        }
    }
}
