using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Health;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>One fuel tick of a flamethrower on the server: whom the fan hits and sets alight, and where fuel lands.</summary>
    internal sealed class NapalmSpray
    {
        private readonly HashSet<HumanHealthController> _people = new();
        private readonly HashSet<ICreatureHealth> _creatures = new();

        /// <returns>Whether the spray hit anything living.</returns>
        public bool ServerFire(RangedWeaponItemExtension weapon, HumanHealthController self, Vector3 centre, Vector3 muzzle)
        {
            _people.Clear();
            _creatures.Clear();
            SubSystems.TryGet(out NapalmSubSystem napalm);
            bool landed = false;
            float nearestSurface = float.MaxValue;
            Vector3 nearestPoint = default;
            LayerMask cover = LayerMask.GetMask("Default", "Walls");
            for (int i = 0; i < NapalmSprayRules.RayCount; i++)
            {
                Vector3 direction = NapalmSprayRules.Direction(centre, i);
                // Ignore triggers: fuel landing on an invisible interaction volume burns in mid-air.
                bool physical = LineOfSight.TryGetFirstHit(muzzle, direction, NapalmSprayRules.Range, cover, out RaycastHit hit,
                    QueryTriggerInteraction.Ignore);
                float stop = physical ? hit.distance : NapalmSprayRules.Range;
                if (napalm != null) napalm.ExposeSprayHeat(muzzle, direction, stop);
                if (ZoneTargetResolver.TryResolveLivingTarget(new Ray(muzzle, direction), self, stop, out LivingTarget first)
                    && first.Creature != null
                    && LineOfSight.HasLineOfSight(muzzle, first.HitPoint, cover, out _, QueryTriggerInteraction.Ignore))
                {
                    if (_creatures.Add(first.Creature))
                    {
                        RangedHitEffects.ServerApplyCreatureHit(weapon.Profile, first.Creature, muzzle);
                        if (napalm != null) napalm.Ignite(first.Creature);
                    }
                    landed = true;
                    continue;
                }
                bool living = ZoneTargetResolver.TryResolveHoverZone(new Ray(muzzle, direction), self, stop,
                    out BodyZone zone, out HumanHealthController health, out Vector3 point, out Collider limb);
                if (living && LineOfSight.HasLineOfSight(muzzle, point, cover, out _, QueryTriggerInteraction.Ignore))
                {
                    if (_people.Add(health))
                    {
                        health.ServerNoteHitFrom(muzzle);
                        RangedHitEffects.ServerApplyLivingHit(weapon.Profile, health, zone);
                        if (napalm != null) napalm.Ignite(health, zone, limb);
                    }
                    landed = true;
                }
                else if (physical && napalm != null)
                {
                    napalm.Deposit(hit);
                    if (hit.distance < nearestSurface) { nearestSurface = hit.distance; nearestPoint = hit.point; }
                }
            }
            // The trade-off of a short-range fuel weapon: point-blank spray splashes back onto the shooter.
            if (napalm != null && self != null && nearestSurface < NapalmSprayRules.BlowbackRange) napalm.IgniteNearest(self, nearestPoint);
            return landed;
        }
    }
}
