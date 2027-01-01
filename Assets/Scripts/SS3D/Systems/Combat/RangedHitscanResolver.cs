#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Tile;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Server hitscan resolve: accuracy-cone sample → living zone (with LOS) or structural turf.
    /// </summary>
    public static class RangedHitscanResolver
    {
        private static int _coverOcclusionMask = -1;

        /// <summary>
        /// Cover layers between muzzle and a limb. Must include Walls — many tile walls are not Default.
        /// Do not early-out on a full-range Default cast: Characters are excluded from that mask, so the
        /// ray passes through the target and can "block" on floor/props behind them, skipping the hit.
        /// Looked up on first use, not in a static initializer: in a development player LayerMask throws there ("can only be
        /// called from the main thread"), the class never initializes and every shot throws before it lands.
        /// </summary>
        private static int CoverOcclusionMask =>
            _coverOcclusionMask != -1 ? _coverOcclusionMask : _coverOcclusionMask = LayerMask.GetMask("Default", "Walls");

        public static bool TryResolveShot(
            Ray aimRay,
            in RangedWeaponProfile profile,
            float spreadDegrees,
            System.Random rng,
            HumanHealthController excludeHealth,
            out HumanHealthController health,
            out ICreatureHealth creature,
            out BodyZone zone,
            out TileCoord structuralCoord,
            out bool hitLiving,
            out bool hitStructural,
            out Vector3 impactPoint,
            out Vector3 impactNormal,
            out bool hasImpact,
            out Vector3 shotDirection)
        {
            health = null;
            creature = null;
            zone = BodyZone.Chest;
            structuralCoord = default;
            hitLiving = false;
            hitStructural = false;
            impactPoint = default;
            impactNormal = Vector3.up;
            hasImpact = false;
            shotDirection = aimRay.direction.sqrMagnitude > 0.0001f
                ? aimRay.direction.normalized
                : Vector3.forward;

            float maxRange = Mathf.Max(1f, profile.MaxRangeMeters);
            Vector3 shotDir = AccuracyCone.SampleDirection(aimRay.direction, spreadDegrees, rng);
            shotDirection = shotDir;
            Ray shotRay = new(aimRay.origin, shotDir);
            Transform ridden = excludeHealth != null ? SeatRegistry.VehicleOf(excludeHealth.gameObject) : null;

            // Living first — cover is checked only along the segment to the limb (not past it).
            if (ZoneTargetResolver.TryResolveLivingTarget(shotRay, excludeHealth, maxRange, out LivingTarget living))
            {
                Vector3 hitPoint = living.HitPoint;
                if (ShotOverWalls.TryLower(shotRay.origin, hitPoint, CoverOcclusionMask, out Vector3 lowered))
                {
                    hitPoint = lowered;
                    shotDirection = shotDir = (lowered - shotRay.origin).normalized;
                    shotRay = new Ray(shotRay.origin, shotDir);
                }

                zone = living.Zone;
                health = living.Human;
                creature = living.Creature;
                if (!LineOfSight.HasLineOfSight(shotRay.origin, hitPoint, CoverOcclusionMask, out RaycastHit coverHit))
                {
                    float coverDistance = coverHit.distance > 0f
                        ? coverHit.distance
                        : Vector3.Distance(shotRay.origin, hitPoint);

                    if (RangedStructuralHitResolver.TryResolve(shotRay, coverDistance + 0.05f, ridden, out structuralCoord, out float structuralDistance, out Vector3 structuralNormal))
                    {
                        health = null;
                        creature = null;
                        hitStructural = true;
                        impactPoint = shotRay.GetPoint(structuralDistance);
                        impactNormal = structuralNormal;
                        hasImpact = true;
                        return true;
                    }

                    health = null;
                    creature = null;
                    if (coverHit.collider != null)
                    {
                        impactPoint = coverHit.point;
                        impactNormal = coverHit.normal;
                    }
                    else
                    {
                        impactPoint = hitPoint;
                        impactNormal = -shotDir;
                    }

                    hasImpact = true;
                    return false;
                }

                // A ridden vehicle isn't on the cover layers, but stops what meets it first, as a parked one does.
                if (RangedStructuralHitResolver.TryResolveRidden(shotRay, Vector3.Distance(shotRay.origin, hitPoint), ridden, out structuralCoord, out float riddenDistance, out Vector3 riddenNormal))
                {
                    health = null;
                    creature = null;
                    hitStructural = true;
                    impactPoint = shotRay.GetPoint(riddenDistance);
                    impactNormal = riddenNormal;
                    hasImpact = true;
                    return true;
                }

                hitLiving = true;
                impactPoint = hitPoint;
                impactNormal = -shotDir;
                hasImpact = true;
                return true;
            }

            if (RangedStructuralHitResolver.TryResolve(shotRay, maxRange, ridden, out structuralCoord, out float structDist, out Vector3 structNormal))
            {
                hitStructural = true;
                impactPoint = shotRay.GetPoint(structDist);
                impactNormal = structNormal;
                hasImpact = true;
                return true;
            }

            // Soft surface / floor / prop without structural turf — still show where the round went.
            // Prefer cover layers, then any non-trigger collider (CharacterController, props, etc.).
            if (LineOfSight.TryGetFirstHit(shotRay.origin, shotDir, maxRange, CoverOcclusionMask, out RaycastHit coverSurface))
            {
                impactPoint = coverSurface.point;
                impactNormal = coverSurface.normal;
                hasImpact = true;
                return false;
            }

            if (Physics.Raycast(shotRay, out RaycastHit anyHit, maxRange, StationBounds.WithoutCeiling(~0), QueryTriggerInteraction.Ignore))
            {
                impactPoint = anyHit.point;
                impactNormal = anyHit.normal;
                hasImpact = true;
            }

            return false;
        }
    }
}
