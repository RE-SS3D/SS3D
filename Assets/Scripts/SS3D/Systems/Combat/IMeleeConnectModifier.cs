using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// A held weapon that decides, at the moment a swing lands on something alive, what the blow does: the stun baton
    /// spends a charge and stuns, or lands as a club (combat.md §5). The swing's profile is taken at the click; this is
    /// read at the connect frame, so a baton switched off or drained during the windup no longer stuns.
    /// </summary>
    public interface IMeleeConnectModifier
    {
        /// <summary>
        /// Server: called once for each swing that lands on a living body or creature, before anything is applied. Returns the
        /// profile the hit lands with; it may change the weapon's state (spend charge, start a cooldown).
        /// </summary>
        /// <param name="profile">The swing's profile, taken from the weapon when it was clicked.</param>
        /// <param name="attacker">The swinging body's root.</param>
        /// <param name="target">The struck body's or creature's root.</param>
        MeleeWeaponProfile ServerOnLivingConnect(MeleeWeaponProfile profile, GameObject attacker, GameObject target);
    }
}
