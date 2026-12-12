using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Stamina;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>What a ranged hit does to a living body, for guns and for anything else that fires one (an emitter).</summary>
    public static class RangedLivingHit
    {
        /// <summary>
        /// Server only: what a shot that lands on a living body does to it (damage, stamina, knockdown).
        /// A stun on a zone shielded by <see cref="ArmorProfile.BlocksStun"/> armor only drains part of the stamina.
        /// </summary>
        public static void ServerApply(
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
