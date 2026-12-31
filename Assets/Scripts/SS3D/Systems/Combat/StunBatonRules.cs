using SS3D.Systems.Electricity;

namespace SS3D.Systems.Combat
{
    /// <summary>Why the stun baton would not switch on (/tg/ <c>attack_self</c>'s balloon alerts).</summary>
    public enum StunBatonRefusal : byte
    {
        None = 0,
        NoCell = 1,
        NoCharge = 2,
    }

    /// <summary>
    /// The stun baton's rules as pure functions, so they test without a running game (combat.md §5, /tg/
    /// <c>/obj/item/melee/baton/security</c>). It holds one small power cell. Switched on, a hit on a living target spends
    /// one stun's charge and lands the profile's stamina drain and knockdown; switched off, out of charge or still charging
    /// from its last stun, the same hit is a plain club hit.
    /// </summary>
    public static class StunBatonRules
    {
        /// <summary>/tg/ <c>cell_hit_cost = STANDARD_CELL_CHARGE</c>: 10 kJ, one standard cell, in kWh.</summary>
        public const float HitCostKwh = 10f / 3600f;

        /// <summary>/tg/ security baton <c>cooldown = 2.5 SECONDS</c> between stuns.</summary>
        public const float CooldownSeconds = 2.5f;

        /// <summary>
        /// /tg/ security baton <c>knockdown_time = 5 SECONDS</c> (owner, 2026-12-28): long enough to put handcuffs on, which takes
        /// four. /tg/'s victim falls 2 s after the hit; ours at once.
        /// </summary>
        public const float KnockdownSeconds = 5f;

        /// <summary>
        /// How long a stunned body locks up stiff, spasming under the arcs, before it goes limp (<c>Ragdoll.ServerShock</c>).
        /// /tg/'s baton has no stiff phase; this is the visible jolt of the hit.
        /// </summary>
        public const float ShockStiffSeconds = 0.8f;

        /// <summary>
        /// How long the shock's shiver runs from the hit, through the knockdown and on, fading, once the body is up. /tg/'s
        /// security baton jitters for 40 s; cut short here so one stun doesn't leave someone shaking for most of a minute.
        /// </summary>
        public const float ShockJitterSeconds = 8f;

        /// <summary>
        /// How long the stunned stutter, from the hit: as long as they shiver, so a few seconds past getting up. /tg/'s security
        /// baton gives 16 s and its taser 10; cut short with the shiver.
        /// </summary>
        public const float ShockStutterSeconds = 8f;

        /// <summary>The cell holds enough for one more stun, float noise aside (a full standard cell holds exactly one).</summary>
        public static bool HasStunCharge(float storedKwh) => storedKwh + PowerCellItem.UseToleranceKwh >= HitCostKwh;

        /// <summary>
        /// A small cell that can pay for at least one stun fits (/tg/ refuses a cell whose <c>maxcharge</c> is below
        /// <c>cell_hit_cost</c>). A megacell is an APC's battery, not a cell, so it never fits.
        /// </summary>
        public static bool Fits(bool isMegacell, float capacityKwh) => !isMegacell && HasStunCharge(capacityKwh);

        /// <summary>What stops a switched-off baton from switching on, or <see cref="StunBatonRefusal.None"/>.</summary>
        public static StunBatonRefusal TurnOnRefusal(bool hasCell, float storedKwh)
        {
            if (!hasCell)
            {
                return StunBatonRefusal.NoCell;
            }

            return HasStunCharge(storedKwh) ? StunBatonRefusal.None : StunBatonRefusal.NoCharge;
        }

        /// <summary>
        /// /tg/ <c>attack_self</c>: a switched-off baton with a charged cell switches on; anything else (on, no cell, flat
        /// cell) switches or stays off.
        /// </summary>
        public static bool NextOnState(bool isOn, bool hasCell, float storedKwh) =>
            !isOn && TurnOnRefusal(hasCell, storedKwh) == StunBatonRefusal.None;

        /// <summary>The last stun's cooldown has run out at <paramref name="now"/>.</summary>
        public static bool CooldownOver(float now, float lastStunAt) => now >= lastStunAt + CooldownSeconds;

        /// <summary>
        /// A living hit stuns: the baton is on, its cell holds a stun's charge (an infinite cell always does) and the last
        /// stun's cooldown is over (/tg/ <c>try_stun</c> and <c>deductcharge</c>).
        /// </summary>
        public static bool HitStuns(bool isOn, bool hasCell, float storedKwh, bool infiniteCell, float now, float lastStunAt) =>
            isOn && hasCell && (infiniteCell || HasStunCharge(storedKwh)) && CooldownOver(now, lastStunAt);

        /// <summary>/tg/ <c>deductcharge</c>: after a stun, a baton whose cell can't pay for another switches off.</summary>
        public static bool StaysOnAfterStun(bool infiniteCell, float storedKwhAfter) => infiniteCell || HasStunCharge(storedKwhAfter);

        /// <summary>
        /// Help intent's stun (/tg/ left click out of combat mode, attack force 0): the drain and knockdown without the blow.
        /// </summary>
        public static MeleeWeaponProfile StunOnly(MeleeWeaponProfile stun)
        {
            MeleeWeaponProfile only = stun;
            only.BruteDamage = 0f;
            only.BurnDamage = 0f;
            only.StructuralForce = 0f;
            return only;
        }

        /// <summary>The swing as it lands when the baton doesn't stun: the same blow with no drain and no knockdown.</summary>
        public static MeleeWeaponProfile AsClub(MeleeWeaponProfile stun)
        {
            MeleeWeaponProfile club = stun;
            club.StaminaDamage = 0f;
            club.KnockdownSeconds = 0f;
            return club;
        }
    }
}
