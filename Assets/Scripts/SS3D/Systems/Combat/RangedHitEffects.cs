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
        /// Server only: a shot that lands on a creature (npcs.md §6). No zones or armour; a taser's stamina and knockdown
        /// stun it. Returns whether it landed (a corpse takes nothing).
        /// </summary>
        public static bool ServerApplyCreatureHit(in RangedWeaponProfile profile, ICreatureHealth creature, Vector3 from) =>
            creature.ServerApplyHit(new CreatureHit(profile.BruteDamage, profile.BurnDamage, profile.StaminaDamage,
                profile.KnockdownSeconds, from));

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
            if (profile.KnockdownSeconds > 0f && !stunBlocked)
            {
                Ragdoll targetRagdoll = health.GetComponentInParent<Ragdoll>();
                if (targetRagdoll != null)
                {
                    targetRagdoll.ServerKnockdownAtLeast(profile.KnockdownSeconds, health.NotedHitFrom);
                }
            }
        }
    }
}
