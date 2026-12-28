using System;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.StructuralDamage;

namespace SS3D.Systems.Combat
{
    /// <summary>Which animation set a wielded gun uses. Serialized on prefabs: append, never reorder.</summary>
    public enum WeaponHoldStyle : byte
    {
        Rifle = 0,
        Pistol = 1,
    }

    /// <summary>
    /// Which gunshot and reload sounds a ballistic gun plays (<see cref="CombatAudioTrackIds.SoundsFor"/>).
    /// Energy weapons sound by <see cref="RangedVisualStyle"/> instead. Serialized on prefabs: append, never reorder.
    /// </summary>
    public enum FirearmSoundSet : byte
    {
        Rifle = 0,
        Smg = 1,
        Pistol = 2,
        ServicePistol = 3,
        /// <summary>The debug double-barrel shotgun: /tg/'s shotgun report.</summary>
        Shotgun = 4,
    }

    /// <summary>
    /// Hitscan firearm profile. Accuracy cone is weapon-intrinsic and readable via reticle bloom.
    /// Mag refill is timed reload (no loose ammo items this pass).
    /// </summary>
    [Serializable]
    public struct RangedWeaponProfile
    {
        /// <summary>Client presentation; Ballistic preserves existing firearms.</summary>
        public RangedVisualStyle VisualStyle;

        public float BruteDamage;
        public float BurnDamage;

        /// <summary>
        /// Hostile exhaustion in absolute stamina points (a default body holds StaminaFactory.DefaultMax = 10),
        /// clamped to available stamina so it cannot create oxy debt.
        /// </summary>
        public float StaminaDamage;

        /// <summary>Seconds a living hit knocks the target down (combat.md §5); 0 never floors anyone.</summary>
        public float KnockdownSeconds;

        /// <summary>Kind of brute a round deals (combat.md §2); bullets pierce. Energy weapons deal no brute.</summary>
        public BruteType BruteType;

        /// <summary>Only slashing hits sever (health.md §5); no ranged weapon does.</summary>
        public bool CanSever => BruteType == BruteType.Slash;

        /// <summary>Base half-angle of the accuracy cone in degrees.</summary>
        public float BaseSpreadDegrees;

        /// <summary>Added spread degrees per stacked recoil unit.</summary>
        public float RecoilClimbDegrees;

        /// <summary>Recoil stacks added per shot.</summary>
        public float RecoilPerShot;

        /// <summary>Recoil stacks decayed per second while not firing.</summary>
        public float RecoilDecayPerSecond;

        /// <summary>Extra spread degrees per m/s of horizontal movement.</summary>
        public float MovementBloomPerSpeed;

        /// <summary>Distance (m) before range falloff begins widening the cone.</summary>
        public float FalloffStartMeters;

        /// <summary>Distance (m) at which range falloff reaches full extra spread.</summary>
        public float FalloffEndMeters;

        /// <summary>Extra spread degrees at FalloffEndMeters.</summary>
        public float FalloffExtraSpreadDegrees;

        /// <summary>Hitscan max range in meters.</summary>
        public float MaxRangeMeters;

        /// <summary>Minimum seconds between shots.</summary>
        public float FireCooldownSeconds;

        public int MagazineSize;
        public float ReloadSeconds;

        /// <summary>
        /// Force a hit puts into a structure before its resistance (<c>StructuralIntegrityRules.ResolveResistance</c>).
        /// Taken from the SS14 projectile's damage times <c>StructuralIntegrityRules.ForcePerSs14Damage</c>, so a
        /// steel wall takes SS14's round count: about 50 rifle rounds, and reinforced walls shrug off small arms.
        /// </summary>
        public float StructuralForce;

        /// <summary>Stamina cost per shot fired.</summary>
        public float StaminaCost;

        /// <summary>Extra spread degrees at full exhaustion (ExertionPenalty == 1).</summary>
        public float ExhaustionSpreadDegrees;

        /// <summary>
        /// A heavy gun: a downed shooter cannot fire it (<c>DownedFireRules</c>). The name is from when it could only be held with
        /// both hands. Every gun is held with one hand or both now, whatever this says: the player puts the other hand on it
        /// (<c>Hands.TwoHandGrip</c>), and then it sits in the selected hand, the other hand rests on it and takes nothing
        /// (<c>TwoHandedWeaponRules</c>).
        /// </summary>
        public bool RequiresBothHands;

        /// <summary>
        /// The gun's authored hand (M4: Right; the default is Right). Nothing reads it in play any more: a gun held with both hands
        /// sits in the hand the player selected (<c>TwoHandedWeaponRules.TryFindGripCandidate</c>, 2026-12-14).
        /// </summary>
        public HandSide RequiredHand;

        /// <summary>
        /// Body pose while wielded. Presentation only: how many hands hold the gun is the player's choice
        /// (<c>TwoHandedWeaponRules</c>), and the pose is never inferred from <see cref="RequiresBothHands"/>.
        /// </summary>
        public WeaponHoldStyle HoldStyle;

        /// <summary>Gunshot and reload sounds for a ballistic gun; ignored by energy weapons.</summary>
        public FirearmSoundSet SoundSet;

        /// <summary>
        /// The gun has a fire selector (combat.md §3): it starts on semi-automatic, one shot per click, and its menu switches it
        /// to automatic, which fires every <see cref="FireCooldownSeconds"/> while the trigger is held. The M4 and C-20r have one.
        /// </summary>
        public bool HasAutoFire;

        /// <summary>
        /// An electric stun: a hit that knocks the target down also shocks it (<c>Ragdoll.ServerShock</c>), as the taser's
        /// electrode does. A hardsuit that stops the stun stops the shock.
        /// </summary>
        public bool ShocksOnStun;

        public MeleeDamagePacket ToDamagePacket(HitSide side = HitSide.Center) => new(BruteDamage, BurnDamage, BruteType, side);

        /// <summary>What a hit does to a structure's resistance: bullets pierce, energy and flame burn.</summary>
        public StructuralDamageKind StructuralKind =>
            VisualStyle == RangedVisualStyle.Ballistic ? StructuralDamageKind.Piercing : StructuralDamageKind.Heat;

        public float ResolveStructuralForce()
        {
            if (StructuralForce > 0f)
            {
                return StructuralForce;
            }

            return BruteDamage * 0.5f;
        }

        /// <summary>Assault rifle — tight standing cone at station ranges; bloom stays readable under move/recoil.</summary>
        public static RangedWeaponProfile M4 => new()
        {
            BruteDamage = 18f,
            BurnDamage = 0f,
            BruteType = BruteType.Piercing,
            BaseSpreadDegrees = 0.32f,
            RecoilClimbDegrees = 0.2f,
            RecoilPerShot = 1f,
            RecoilDecayPerSecond = 4f,
            MovementBloomPerSpeed = 0.2f,
            FalloffStartMeters = 22f,
            FalloffEndMeters = 50f,
            FalloffExtraSpreadDegrees = 1.4f,
            MaxRangeMeters = 50f,
            FireCooldownSeconds = 0.12f,
            MagazineSize = 30,
            ReloadSeconds = RifleReloadClipTiming.ReadySeconds,
            StructuralForce = BulletRifleForce,
            StaminaCost = 3f,
            ExhaustionSpreadDegrees = 1.6f,
            RequiresBothHands = true,
            RequiredHand = HandSide.Right,
            HasAutoFire = true,
        };
        /// <summary>
        /// Operative SMG: a bigger magazine and faster cadence than the M4 for lighter hits and a wider cone.
        /// First-guess balance, to tune from playtests.
        /// </summary>
        public static RangedWeaponProfile C20R
        {
            get
            {
                RangedWeaponProfile profile = M4;
                profile.BruteDamage = 14f;
                profile.BaseSpreadDegrees = 0.5f;
                profile.RecoilClimbDegrees = 0.25f;
                profile.FalloffStartMeters = 15f;
                profile.FalloffEndMeters = 35f;
                profile.FalloffExtraSpreadDegrees = 2f;
                profile.MaxRangeMeters = 35f;
                profile.FireCooldownSeconds = 0.1f;
                profile.MagazineSize = 24;
                profile.StructuralForce = BulletPistolForce;
                profile.SoundSet = FirearmSoundSet.Smg;
                return profile;
            }
        }

        /// <summary>Operative sidearm: one-handed, hits harder per round than the security pistol.</summary>
        /// <summary>
        /// The debug double-barrel shotgun (<c>BreakActionShotgun</c>): a shell per barrel, loaded by hand, each shot one heavy,
        /// short-ranged hit with a big kick. Not /tg/'s shotgun balance: a debug weapon (design combat.md §3).
        /// </summary>
        public static RangedWeaponProfile DoubleBarrelShotgun
        {
            get
            {
                RangedWeaponProfile profile = M4;
                profile.BruteDamage = 40f;
                profile.BaseSpreadDegrees = 0.8f;
                profile.RecoilClimbDegrees = 1.5f;
                profile.RecoilPerShot = 3f;
                profile.RecoilDecayPerSecond = 3f;
                profile.FalloffStartMeters = 8f;
                profile.FalloffEndMeters = 20f;
                profile.FalloffExtraSpreadDegrees = 3f;
                profile.MaxRangeMeters = 25f;
                profile.FireCooldownSeconds = 0.25f;
                profile.MagazineSize = BreakActionChambers.Barrels;
                profile.StaminaCost = 6f;
                profile.HasAutoFire = false;
                profile.SoundSet = FirearmSoundSet.Shotgun;
                return profile;
            }
        }

        public static RangedWeaponProfile Stechkin => Pistol(18f, 8, 0.3f, FirearmSoundSet.Pistol);

        /// <summary>Security sidearm: one-handed, the crew's standard lethal option before the armory M4.</summary>
        public static RangedWeaponProfile SecurityPistol => Pistol(15f, 10, 0.25f, FirearmSoundSet.ServicePistol);

        public const float PistolReloadSeconds = 1.6f;

        /// <summary>SS14 <c>BulletRifle</c> (Piercing 17) in SS3D structural force.</summary>
        public const float BulletRifleForce = 17f * StructuralIntegrityRules.ForcePerSs14Damage;

        /// <summary>SS14 <c>BulletPistol</c> (Piercing 16), fired by its C-20r and pistols, in SS3D structural force.</summary>
        public const float BulletPistolForce = 16f * StructuralIntegrityRules.ForcePerSs14Damage;

        /// <summary>SS14 <c>RedMediumLaser</c> (Heat 17, its laser gun) in SS3D structural force.</summary>
        public const float LaserForce = 17f * StructuralIntegrityRules.ForcePerSs14Damage;

        private static RangedWeaponProfile Pistol(float brute, int capacity, float cooldown, FirearmSoundSet sounds)
        {
            RangedWeaponProfile profile = M4;
            profile.BruteDamage = brute;
            profile.BaseSpreadDegrees = 0.45f;
            profile.RecoilClimbDegrees = 0.35f;
            profile.RecoilDecayPerSecond = 5f;
            profile.FalloffStartMeters = 12f;
            profile.FalloffEndMeters = 30f;
            profile.FalloffExtraSpreadDegrees = 2f;
            profile.MaxRangeMeters = 30f;
            profile.FireCooldownSeconds = cooldown;
            profile.MagazineSize = capacity;
            // Pistols have no reload clip (the Pistol pack only kicks the forearms), so this is a plain timer.
            profile.ReloadSeconds = PistolReloadSeconds;
            profile.StructuralForce = BulletPistolForce;
            profile.StaminaCost = 2f;
            profile.RequiresBothHands = false;
            profile.HoldStyle = WeaponHoldStyle.Pistol;
            profile.SoundSet = sounds;
            profile.HasAutoFire = false;
            return profile;
        }

        /// <summary>Short-range fuel pulses; hold primary to sustain the jet. Provisional balance.</summary>
        public static RangedWeaponProfile Flamethrower
        {
            get
            {
                RangedWeaponProfile profile = Energy(RangedVisualStyle.Flame, 4f, 0f, 60, 0.16f, NapalmSprayRules.Range);
                profile.StructuralForce = 0f;
                profile.BaseSpreadDegrees = NapalmSprayRules.HalfAngle;
                profile.RecoilClimbDegrees = 0f;
                profile.RecoilPerShot = 0f;
                profile.MovementBloomPerSpeed = 0f;
                profile.FalloffExtraSpreadDegrees = 0f;
                profile.ExhaustionSpreadDegrees = 0f;
                profile.StaminaCost = 0.15f;
                profile.ReloadSeconds = 4f;
                return profile;
            }
        }

        public static RangedWeaponProfile LaserRifle => Energy(RangedVisualStyle.Laser, 24f, 0f, 20, 0.3f, 40f);
        /// <summary>/tg/ <c>beam/emitter/hitscan</c>: 30 burn, laser armour. Only its damage and style matter; an emitter isn't held.</summary>
        public static RangedWeaponProfile EmitterBeam => Energy(RangedVisualStyle.Emitter, 30f, 0f, 1, 0f, 30f);
        public static RangedWeaponProfile IonRifle => Energy(RangedVisualStyle.Ion, 16f, 0f, 12, 0.6f, 30f);
        public static RangedWeaponProfile Taser
        {
            get
            {
                RangedWeaponProfile profile = Energy(RangedVisualStyle.Taser, 0f, 6.5f, 3, 0.75f, 12f);
                profile.KnockdownSeconds = TaserKnockdownSeconds;
                profile.ShocksOnStun = true;
                profile.ReloadSeconds = TaserRechargeSeconds;
                return profile;
            }
        }

        // First-guess taser balance, to tune from playtests: every unarmored hit floors the target, so the
        // limit is charges. Three covers one engagement with a miss or a second target, then a long recharge.

        /// <summary>Half a stun baton's (combat.md §5: roughly 2–3 s): it lands from a distance.</summary>
        public const float TaserKnockdownSeconds = 2.5f;

        public const float TaserRechargeSeconds = 9f;

        /// <summary>Share of a stun's stamina drain that still lands through armor that blocks the knockdown.</summary>
        public const float StunBlockedStaminaFactor = 0.5f;

        private static RangedWeaponProfile Energy(RangedVisualStyle style, float burn, float stamina,
            int capacity, float cooldown, float range)
        {
            RangedWeaponProfile profile = M4;
            profile.VisualStyle = style;
            profile.BruteDamage = 0f;
            profile.BurnDamage = burn;
            profile.StaminaDamage = stamina;
            profile.StructuralForce = style == RangedVisualStyle.Taser ? 0f : LaserForce;
            profile.MagazineSize = capacity;
            profile.FireCooldownSeconds = cooldown;
            profile.MaxRangeMeters = range;
            profile.FalloffStartMeters = range * 0.5f;
            profile.FalloffEndMeters = range;
            profile.RecoilPerShot = 0.3f;
            profile.StaminaCost = 2f;
            profile.RequiresBothHands = style != RangedVisualStyle.Taser;
            profile.HoldStyle = style == RangedVisualStyle.Taser ? WeaponHoldStyle.Pistol : WeaponHoldStyle.Rifle;
            profile.HasAutoFire = false;
            return profile;
        }
    }
}
