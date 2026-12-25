using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// A swing at one's own body (the owner, 2026-12-25: "in SS13 you can hit yourself"). The aim ray starts at the swinger's eye
    /// and passes their own body, so the client says at the click which zone of it is under the cursor. Someone else under the
    /// cursor, in front or behind, is hit instead: in a fight the camera often has one's own body over them.
    /// </summary>
    public static class SelfHit
    {
        /// <summary>The click was not on one's own body.</summary>
        public const byte None = 0;

        /// <summary>Client, at the click: <see cref="AimedAt"/>, and a swing at anything else turns the body to it.</summary>
        public static byte FaceOrAim(Component swinger)
        {
            byte zone = AimedAt(swinger);
            if (zone == None && swinger.TryGetComponent(out HumanoidController humanoid) && humanoid.TryGetCombatAim(out float yaw, out _, out _))
            {
                humanoid.FaceSwing(yaw, MeleeSwingAnimation.FacingSeconds);
            }

            return zone;
        }

        /// <summary>Client: the zone of the swinger's own body under the cursor, as sent; <see cref="None"/> when it is not on it.</summary>
        public static byte AimedAt(Component swinger)
        {
            return swinger.TryGetComponent(out HumanoidController humanoid) && humanoid.TryGetCombatAimRay(out Ray ray, out _)
                && TryResolve(ray, swinger.GetComponentInChildren<HumanHealthController>(), out BodyZone zone, out _)
                    ? Encode(zone)
                    : None;
        }

        /// <summary>The zone of <paramref name="self"/> under the camera's <paramref name="ray"/>, when nobody else is under it.</summary>
        public static bool TryResolve(Ray ray, HumanHealthController self, out BodyZone zone, out Collider collider)
        {
            zone = BodyZone.Chest;
            collider = null;
            return self != null
                && !ZoneTargetResolver.TryResolveLivingTarget(ray, self, ZoneTargetResolver.DefaultMaxRayDistance, out _)
                && ZoneTargetResolver.TryResolveHoverZone(ray, null, out zone, out HumanHealthController hit, out _, out collider)
                && hit == self;
        }

        /// <summary>What the zone reticle is over: another person's zone or, for a swing, one's own.</summary>
        public static bool TryResolveReticle(Ray ray, HumanHealthController self, bool swings, out BodyZone zone, out Collider collider) =>
            ZoneTargetResolver.TryResolveHoverZone(ray, self, out zone, out _, out _, out collider)
            || (swings && TryResolve(ray, self, out zone, out collider));

        public static byte Encode(BodyZone zone) => (byte)((int)zone + 1);

        /// <summary>
        /// Server: the zone a swing of the <paramref name="side"/> hand lands on for a sent <paramref name="code"/>; null for a swing
        /// at anything else. An arm can't hit itself, so its own zone is the chest, and so is a code that names no zone.
        /// </summary>
        public static BodyZone? Decode(byte code, HandSide side)
        {
            if (code == None)
            {
                return null;
            }

            BodyZone zone = (BodyZone)(code - 1);
            BodyZone ownArm = side == HandSide.Left ? BodyZone.LeftArm : BodyZone.RightArm;
            return zone > BodyZone.Groin || zone == ownArm ? BodyZone.Chest : zone;
        }
    }
}
