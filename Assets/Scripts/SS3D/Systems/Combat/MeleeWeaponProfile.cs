using System;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Health;
using SS3D.Systems.StructuralDamage;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Melee timing and damage profile. Interim lethality — retune after armor (combat plan Phase 5).
    /// A held weapon winds up for 0.15 s, long enough to see it go over the head, and a fist for 0.1 s, so a hit lands almost at once
    /// (the owner, 2026-12-25); the rest of each weapon's time is recovery, so it attacks as often as before.
    /// </summary>
    [Serializable]
    public struct MeleeWeaponProfile
    {
        public float BruteDamage;
        public float BurnDamage;

        /// <summary>
        /// Kelvin of an open flame on the business end; 0 for none. A swing with one lights what it passes over, puts the flame
        /// to what it strikes, and wears structures as heat.
        /// </summary>
        public float FlameKelvin;
        public float WindupSeconds;
        public float RecoverySeconds;
        public float StaminaCost;

        /// <summary>Kind of brute a hit deals (combat.md §2). Serialized: prefabs written before it read Blunt.</summary>
        public BruteType BruteType;

        /// <summary>Only slashing weapons sever (health.md §5).</summary>
        public bool CanSever => BruteType == BruteType.Slash;

        /// <summary>
        /// Force applied to structural turf on connect, before the target's resistance: the SS14 weapon's damage times
        /// <c>StructuralIntegrityRules.ForcePerSs14Damage</c>, so nothing hand-held dents a steel wall, as in SS14.
        /// Prefabs serialized before this field existed may store 0 — use <see cref="ResolveStructuralForce"/>.
        /// </summary>
        public float StructuralForce;

        /// <summary>
        /// Hostile exhaustion in absolute stamina points on a living hit, clamped to the target's current stamina.
        /// </summary>
        public float StaminaDamage;

        /// <summary>
        /// Seconds a living hit knocks the target down (combat.md §5); 0 never floors anyone. A contact stun:
        /// armor that blocks the taser's prongs does not stop it.
        /// </summary>
        public float KnockdownSeconds;

        /// <summary>The knockdown is the blow's own, with no charge in it: it sounds like wood on a body. Never on a prefab.</summary>
        [System.NonSerialized] public bool KnocksByBlow;

        /// <summary>Bare hands: the hit sounds like a punch (<see cref="MeleeAudio.HitClipsFor"/>). Never on a prefab.</summary>
        [System.NonSerialized] public bool Unarmed;

        public MeleeDamagePacket ToDamagePacket(HitSide side = HitSide.Center) => new(BruteDamage, BurnDamage, BruteType, side);

        /// <summary>A structure takes the hit as the weapon's brute type: blunt, slash or piercing.</summary>
        public StructuralDamageKind StructuralKind => FlameKelvin > 0f ? StructuralDamageKind.Heat : (StructuralDamageKind)BruteType;

        /// <summary>
        /// Explicit StructuralForce when set; otherwise a provisional fraction of brute so old prefabs still hit walls.
        /// </summary>
        public float ResolveStructuralForce()
        {
            if (StructuralForce > 0f)
            {
                return StructuralForce;
            }

            return BruteDamage * 0.75f;
        }

        public static MeleeWeaponProfile Fists => new()
        {
            BruteDamage = 8f,
            BurnDamage = 0f,
            WindupSeconds = 0.1f,
            RecoverySeconds = 0.5f,
            StaminaCost = 8f,
            BruteType = BruteType.Blunt,
            StructuralForce = 5f * StructuralIntegrityRules.ForcePerSs14Damage, // SS14 species unarmed, Blunt 5
            Unarmed = true,
        };

        /// <summary>Low-base fallback for any held item without a dedicated profile.</summary>
        public static MeleeWeaponProfile Improvised => new()
        {
            BruteDamage = 6f,
            BurnDamage = 0f,
            WindupSeconds = 0.15f,
            RecoverySeconds = 1.35f,
            StaminaCost = 10f,
            BruteType = BruteType.Blunt,
            StructuralForce = 5f * StructuralIntegrityRules.ForcePerSs14Damage, // SS14 BaseItem, Blunt 5
        };

        /// <summary>
        /// What an item with no dedicated weapon swings as right now: its own say (<see cref="IMeleeProfileSource"/>), else
        /// <see cref="Improvised"/>.
        /// </summary>
        public static MeleeWeaponProfile ImprovisedFor(Component item) =>
            item.TryGetComponent(out IMeleeProfileSource source) && source.TryGetMeleeProfile(out MeleeWeaponProfile profile)
                ? profile
                : Improvised;

        /// <summary>
        /// A lit welder: /tg/'s <c>weldingtool</c> force 15, all burn, on an improvised item's swing, with its flame; against
        /// structures SS14's lit welder, Heat 8.
        /// </summary>
        public static MeleeWeaponProfile LitWelder
        {
            get
            {
                MeleeWeaponProfile profile = Improvised;
                profile.BruteDamage = 0f;
                profile.BurnDamage = 15f;
                profile.FlameKelvin = AtmosIgnition.OpenFlameTemperature;
                profile.StructuralForce = 8f * StructuralIntegrityRules.ForcePerSs14Damage;
                return profile;
            }
        }

        public static MeleeWeaponProfile Crowbar => new()
        {
            BruteDamage = 18f,
            BurnDamage = 0f,
            WindupSeconds = 0.15f,
            RecoverySeconds = 1f,
            StaminaCost = 12f,
            BruteType = BruteType.Blunt,
            StructuralForce = 8f * StructuralIntegrityRules.ForcePerSs14Damage, // SS14 BaseCrowbar, Blunt 8
        };

        public static MeleeWeaponProfile Hatchet => new()
        {
            BruteDamage = 16f,
            BurnDamage = 0f,
            WindupSeconds = 0.15f,
            RecoverySeconds = 0.85f,
            StaminaCost = 11f,
            BruteType = BruteType.Slash,
            StructuralForce = 10f * StructuralIntegrityRules.ForcePerSs14Damage, // SS14 HydroponicsToolHatchet, Slash 8 + Piercing 2
        };

        public static MeleeWeaponProfile KitchenKnife => new()
        {
            BruteDamage = 12f,
            BurnDamage = 0f,
            WindupSeconds = 0.15f,
            RecoverySeconds = 0.6f,
            StaminaCost = 9f,
            BruteType = BruteType.Slash,
            StructuralForce = 10f * StructuralIntegrityRules.ForcePerSs14Damage, // SS14 KitchenKnife, Slash 10
        };

        /// <summary>
        /// Hand-assembled spear (crafting.md §2a, decision 23): kitchen knife's brute slash (12) on a slower
        /// one-handed swing (/tg/ spear force 10).
        /// </summary>
        public static MeleeWeaponProfile MakeshiftSpear => new()
        {
            BruteDamage = 12f,
            BurnDamage = 0f,
            WindupSeconds = 0.15f,
            RecoverySeconds = 1f,
            StaminaCost = 11f,
            BruteType = BruteType.Slash,
            StructuralForce = 10f * StructuralIntegrityRules.ForcePerSs14Damage,
        };

        /// <summary>A heavy steel bottle: hits about as hard as /tg/'s (force 13), slowly.</summary>
        public static MeleeWeaponProfile FireExtinguisher => new()
        {
            BruteDamage = 13f,
            BurnDamage = 0f,
            WindupSeconds = 0.15f,
            RecoverySeconds = 1.2f,
            StaminaCost = 12f,
            BruteType = BruteType.Blunt,
            StructuralForce = 10f * StructuralIntegrityRules.ForcePerSs14Damage, // SS14 FireExtinguisher, Blunt 10
        };

        /// <summary>
        /// A space carp's bite (npcs.md §5): a kitchen knife's slash, mapped from SS14 <c>BaseMobCarp</c> (Blunt 5 + Slash 7)
        /// the way the knife maps SS14 Slash 10 to 12. The carp swings it itself, so the player-swing timing and stamina
        /// fields stay unused, and it breaks nothing (smashing obstacles is a follow-up).
        /// </summary>
        public static MeleeWeaponProfile CarpBite => new()
        {
            BruteDamage = 12f,
            BurnDamage = 0f,
            BruteType = BruteType.Slash,
        };

        /// <summary>
        /// A hostile rat's bite (npcs.md §8): SS14 <c>MobRatServant</c> Slash 5 + Piercing 3, as one slash of 8. Swung by the
        /// rat itself, like <see cref="CarpBite"/>.
        /// </summary>
        public static MeleeWeaponProfile RatBite => new()
        {
            BruteDamage = 8f,
            BurnDamage = 0f,
            BruteType = BruteType.Slash,
        };

        /// <summary>
        /// Security's non-lethal option: light brute, a stamina drain and a knockdown on every living hit. When it
        /// stuns is <see cref="StunBatonRules"/>'s.
        /// </summary>
        public static MeleeWeaponProfile StunBaton => new()
        {
            BruteDamage = 5f,
            BurnDamage = 0f,
            WindupSeconds = 0.15f,
            RecoverySeconds = 0.75f,
            StaminaCost = 10f,
            BruteType = BruteType.Blunt,
            StructuralForce = 7f * StructuralIntegrityRules.ForcePerSs14Damage, // SS14 Stunbaton, Blunt 7
            StaminaDamage = 5f,
            KnockdownSeconds = StunBatonRules.KnockdownSeconds,
        };

        /// <summary>An extended telescopic baton's blow (/tg/ <c>active_force = 10</c>): it hurts and doesn't stun.</summary>
        public static MeleeWeaponProfile TelescopicBaton => new()
        {
            BruteDamage = 10f,
            BurnDamage = 0f,
            WindupSeconds = 0.15f,
            RecoverySeconds = 0.75f,
            StaminaCost = 10f,
            BruteType = BruteType.Blunt,
            StructuralForce = 7f * StructuralIntegrityRules.ForcePerSs14Damage, // as the stun baton's
        };

        /// <summary>Collapsed, it is a handle: /tg/ <c>force = 0</c>.</summary>
        public static MeleeWeaponProfile TelescopicBatonCollapsed => new()
        {
            WindupSeconds = 0.15f,
            RecoverySeconds = 0.75f,
            StaminaCost = 10f,
            BruteType = BruteType.Blunt,
        };

        /// <summary>
        /// What a telescopic baton's stun does (/tg/ <c>stamina_damage = 55</c>, <c>knockdown_time = 1.5 SECONDS</c>): short, and it
        /// tires them out. Like any contact stun, armour doesn't stop it.
        /// </summary>
        public static MeleeWeaponProfile TelescopicBatonStun => new()
        {
            BruteType = BruteType.Blunt,
            StaminaDamage = 55f,
            KnockdownSeconds = 1.5f,
            KnocksByBlow = true,
        };
    }
}
