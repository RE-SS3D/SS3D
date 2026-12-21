using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Stamina;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Server: what a shot that lands does to a body or a creature (damage, stamina, knockdown), apart from how the shot
    /// is fired and resolved (<see cref="CombatInteractionNetwork"/>). Scenarios and automation call it directly.
    /// </summary>
    public static class RangedHitEffects
    {
        /// <summary>
        /// A shot that leaves the target standing knocks it back this share of a shove (the owner, 2026-12-15: smaller than a
        /// melee hit's third, since guns land several hits a second).
        /// </summary>
        public const float HitPushShoveShare = 0.1f;

        /// <summary>
        /// Server only: a shot that lands on a creature (npcs.md §6). No zones or armour; a taser's stamina and knockdown
        /// stun it. Returns whether it landed (a corpse takes nothing).
        /// </summary>
        public static bool ServerApplyCreatureHit(in RangedWeaponProfile profile, ICreatureHealth creature, Vector3 from) =>
            creature.ServerApplyHit(new CreatureHit(profile.BruteDamage, profile.BurnDamage, profile.StaminaDamage,
                profile.KnockdownSeconds, from));

        /// <summary>An electric stun (the taser's electrode) shocks the body it floors; a hardsuit that stops the stun stops the shock.</summary>
        public static bool ShocksOnStun(in RangedWeaponProfile profile) =>
            profile.VisualStyle == RangedVisualStyle.Taser && profile.KnockdownSeconds > 0f;

        /// <summary>
        /// Server only: what a shot that lands on a living body does to it (damage, stamina, knockdown).
        /// A stun on a zone shielded by <see cref="ArmorProfile.BlocksStun"/> armor only drains part of the stamina.
        /// </summary>
        public static void ServerApplyLivingHit(
            RangedWeaponProfile profile,
            HumanHealthController health,
            BodyZone zone,
            HitSide side = HitSide.Center)
        {
            bool stunBlocked = profile.KnockdownSeconds > 0f && health.ServerZoneBlocksStun(zone);
            if (profile.BruteDamage > 0f || profile.BurnDamage > 0f)
            {
                health.ApplyDamage(zone, profile.ToDamagePacket(side));
            }
            if (profile.StaminaDamage > 0f)
            {
                StaminaController targetStamina = health.GetComponentInParent<StaminaController>();
                if (targetStamina != null)
                {
                    float drain = profile.StaminaDamage * (stunBlocked ? RangedWeaponProfile.StunBlockedStaminaFactor : 1f);
                    targetStamina.ServerDepleteStamina(Mathf.Min(drain, targetStamina.ServerCurrentStaminaAbsolute));
                }
            }
            Ragdoll targetRagdoll = health.GetComponentInParent<Ragdoll>();
            if (targetRagdoll == null)
            {
                return;
            }

            if (profile.KnockdownSeconds > 0f && !stunBlocked)
            {
                targetRagdoll.ServerKnockdownAtLeast(profile.KnockdownSeconds, health.NotedHitFrom, health.NotedHitBone);
                if (ShocksOnStun(profile))
                {
                    // The prongs' jolt, as a baton's: locked stiff under yellow arcs, then a shiver (Ragdoll.ServerShock).
                    targetRagdoll.ServerShock(profile.KnockdownSeconds, StunBatonRules.ShockStiffSeconds, StunBatonRules.ShockJitterSeconds);
                }
            }

            HitKnockback.ServerApply(targetRagdoll, health.NotedHitFrom, HitPushShoveShare);
        }
    }
}
