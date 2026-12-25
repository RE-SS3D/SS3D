#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Stamina;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;
using Random = UnityEngine.Random;

namespace SS3D.Systems.Combat
{
    /// <summary>What a shooter's body brings to a shot: whom it must not hit, and what widens its spread.</summary>
    public readonly struct RangedShooter
    {
        public RangedShooter(HumanHealthController health, HealthSnapshot healthState, float horizontalSpeed, float exertionPenalty, int seed)
        {
            Health = health;
            HealthState = healthState;
            HorizontalSpeed = horizontalSpeed;
            ExertionPenalty = exertionPenalty;
            Seed = seed;
        }

        /// <summary>The shooter's own health, which the shot passes through (may be null).</summary>
        public HumanHealthController Health { get; }

        /// <summary>The shooter's health when it fired: a downed shooter aims worse.</summary>
        public HealthSnapshot HealthState { get; }

        /// <summary>Metres per second the shooter moves over the floor.</summary>
        public float HorizontalSpeed { get; }

        /// <summary>The stamina's exertion penalty (<see cref="StaminaController.ExertionPenalty"/>).</summary>
        public float ExertionPenalty { get; }

        /// <summary>Mixed into the spread's random draw, so two shooters in one tick do not draw the same.</summary>
        public int Seed { get; }
    }

    /// <summary>What a round did, for the notices that follow it (the muzzle flash, the hit marker, the bullet hole).</summary>
    public readonly struct RangedShotOutcome
    {
        public RangedShotOutcome(bool landed, bool hasImpact, Vector3 impactPoint, Vector3 impactNormal, Vector3 shotDirection,
            Vector3 endpoint, bool leavesBulletHole)
        {
            Landed = landed;
            HasImpact = hasImpact;
            ImpactPoint = impactPoint;
            ImpactNormal = impactNormal;
            ShotDirection = shotDirection;
            Endpoint = endpoint;
            LeavesBulletHole = leavesBulletHole;
        }

        /// <summary>The round hurt a body or broke a structure.</summary>
        public bool Landed { get; }

        /// <summary>The round hit something, which <see cref="ImpactPoint"/> and <see cref="ImpactNormal"/> describe.</summary>
        public bool HasImpact { get; }

        public Vector3 ImpactPoint { get; }

        public Vector3 ImpactNormal { get; }

        /// <summary>The direction the round left in, inside the spread.</summary>
        public Vector3 ShotDirection { get; }

        /// <summary>Where the shot's trail ends: the impact, else the end of the gun's range.</summary>
        public Vector3 Endpoint { get; }

        /// <summary>A ballistic round that hit something that is not a body.</summary>
        public bool LeavesBulletHole { get; }
    }

    /// <summary>
    /// Server: what a round from a <see cref="RangedWeaponItemExtension"/> does to the world, apart from the networking around it
    /// (which gun fired, the checks before, the RPCs after are <see cref="CombatInteractionNetwork"/>'s). The hitscan through the
    /// spread is <see cref="RangedHitscanResolver"/>; this applies what it found (damage to a body, a machine or a structure, a
    /// bulb's glass) and plays the gun's and the impact's sounds.
    /// </summary>
    public static class RangedShotResolver
    {
        /// <summary>Server: a floating shooter coasts back from its shot (<see cref="ZeroGravityRules.ShotRecoil"/>). False when it isn't floating.</summary>
        private static bool ServerPushFloatingShooter(HumanHealthController shooter, Vector3 shot, bool shotgun)
        {
            HumanoidLivingController body = shooter != null ? shooter.GetComponentInParent<HumanoidLivingController>() : null;
            if (body == null || !body.TryGetComponent(out HumanoidBodyStateMachine state) || !state.Snapshot.IsFloating)
            {
                return false;
            }

            body.ServerAddCoastImpulse(ZeroGravityRules.ShotRecoil(shot, shotgun));
            return true;
        }

        /// <summary>
        /// Server: raised when a damaging projectile (<see cref="RangedWeaponProfile.BruteDamage"/> or
        /// <see cref="RangedWeaponProfile.BurnDamage"/> &gt; 0) strikes a non-living, non-device surface.
        /// Consumed by floor liquids to ignite spilled fuel (/tg/ <c>fuel_pool/bullet_act</c>) without exposing
        /// atmospheric gases to heat (ordinary bullets never ignite airborne plasma, plasma-ignition.plan.md).
        /// </summary>
        public static event Action<Vector3, Vector3> ServerSurfaceProjectileImpact;

        /// <summary>Whether a round from <paramref name="profile"/> deals lethal damage (excludes stuns such as tasers).</summary>
        public static bool IsDamagingProjectile(in RangedWeaponProfile profile) =>
            profile.BruteDamage > 0f || profile.BurnDamage > 0f;

        /// <summary>
        /// What a round that left <paramref name="weapon"/> does (the round is spent and the stamina paid by the caller): the sound, the
        /// hitscan within the spread (plus <paramref name="extraSpreadDegrees"/>, the cost of a second gun), the damage or the
        /// structural hit. <paramref name="firePosition"/> is the muzzle. Never a flamethrower's (its spray is not a hitscan).
        /// </summary>
        public static RangedShotOutcome ServerResolve(RangedWeaponItemExtension weapon, Ray aimRay, Vector3 firePosition,
            in RangedShooter shooter, float extraSpreadDegrees)
        {
            PlayGunfireSound(firePosition, weapon.Profile);

            float maxRange = Mathf.Max(1f, weapon.Profile.MaxRangeMeters);
            float aimDistance = maxRange;
            if (Physics.Raycast(aimRay, out RaycastHit aimHit, maxRange, StationBounds.WithoutCeiling(~0), QueryTriggerInteraction.Ignore))
            {
                aimDistance = aimHit.distance;
            }

            float spread = DownedFireRules.Spread(weapon.CurrentSpreadDegrees(shooter.HorizontalSpeed, aimDistance, shooter.ExertionPenalty),
                shooter.HealthState) + extraSpreadDegrees;
            var rng = new System.Random(unchecked(Environment.TickCount ^ shooter.Seed ^ weapon.RoundsRemaining));

            bool resolved = RangedHitscanResolver.TryResolveShot(
                aimRay,
                weapon.Profile,
                spread,
                rng,
                shooter.Health,
                out HumanHealthController health,
                out ICreatureHealth creature,
                out BodyZone zone,
                out TileCoord structuralCoord,
                out bool hitLiving,
                out bool hitStructural,
                out Vector3 impactPoint,
                out Vector3 impactNormal,
                out bool hasImpact,
                out Vector3 shotDirection);

            // The aim ray starts at the camera; tests along the shot start level with the muzzle so nothing
            // behind the shooter is hit. Wall mounts sit inside their wall's full-tile collider, so a wall hit
            // still reaches a mounted bulb or machine.
            float stop = hasImpact ? Vector3.Distance(aimRay.origin, impactPoint) : maxRange;
            if (hitStructural)
            {
                stop += LightFixtureBulb.WallInset;
            }
            else if (hasImpact)
            {
                // Pad past the impact surface so BreakableDeviceResolver does not miss non-structural
                // devices (canisters, liquid tanks, loose handheld tanks) due to float surface rounding.
                stop += 0.05f;
            }

            // Every shot pushes a floating shooter back (/tg/ fire_casing's newtonian_move); on the deck only the debug
            // double-barrel does (ShotgunBlast).
            weapon.TryGetComponent(out ShotgunBlast blast);
            if (!ServerPushFloatingShooter(shooter.Health, shotDirection, blast != null) && blast != null)
            {
                blast.ServerPushShooter(shooter.Health, shotDirection);
            }

            float start = Mathf.Clamp(Vector3.Dot(firePosition - aimRay.origin, shotDirection), 0f, stop);
            Ray shot = new(aimRay.origin + shotDirection * start, shotDirection);
            float structuralForce = weapon.Profile.ResolveStructuralForce();

            bool landed = false;
            bool hitDevice = false;
            if (HitscanAbsorbers.TryFind(shot, stop - start, out IHitscanAbsorber absorber, out RaycastHit absorbHit))
            {
                // The supermatter swallows the shot, whatever stood behind it.
                absorber.ServerAbsorbHitscan(weapon.Profile.BruteDamage + weapon.Profile.BurnDamage,
                    weapon.Profile.VisualStyle == RangedVisualStyle.Ballistic);
                hitLiving = false;
                impactPoint = absorbHit.point;
                impactNormal = absorbHit.normal;
                hasImpact = true;
                landed = true;
                stop = start + absorbHit.distance;
            }
            else if (resolved && hitLiving && creature != null)
            {
                RangedHitEffects.ServerApplyCreatureHit(weapon.Profile, creature, firePosition);
                PlaySurfaceHitSound(impactPoint, weapon.Profile.VisualStyle, true);
                landed = true;
            }
            else if (resolved && hitLiving && health != null)
            {
                health.ServerNoteHitFrom(firePosition);
                HealthVocalAudio.NoteHitSoundPlayed(health); // The shot's own hit sound, below, replaces the flesh hit.
                RangedHitEffects.ServerApplyLivingHit(weapon.Profile, health, zone,
                    hasImpact ? ZoneTargetResolver.LateralSide(health, impactPoint) : HitSide.Center);
                if (blast != null)
                {
                    blast.ServerApplyHit(health, zone);
                }

                PlaySurfaceHitSound(impactPoint, weapon.Profile.VisualStyle, true);
                landed = true;
            }
            else if (structuralForce > 0f
                && BreakableDeviceResolver.TryFind(shot, stop - start, out BreakableDevice device, out RaycastHit deviceHit))
            {
                // A machine on the wall (an APC) takes the round instead of the wall behind it.
                device.ServerApplyDamage(structuralForce, StructuralDamageSource.Ranged, deviceHit.point, deviceHit.normal,
                    weapon.Profile.StructuralKind);
                impactPoint = deviceHit.point;
                impactNormal = deviceHit.normal;
                hasImpact = true;
                landed = true;
                hitDevice = true;
                stop = start + deviceHit.distance;
            }
            else if (resolved && hitStructural)
            {
                if (structuralForce > 0f
                    && SubSystems.TryGet(out StructuralDamageSubSystem structural)
                    && structural.TryApplyStructuralDamage(structuralCoord, structuralForce, StructuralDamageSource.Ranged,
                        impactPoint, impactNormal, weapon.Profile.StructuralKind, impactDirection: shotDirection))
                {
                    landed = true;
                }
            }

            // The round goes through a bulb's glass, so it still lands where it was resolved to.
            bool damaging = IsDamagingProjectile(weapon.Profile);
            if (damaging
                && LightFixtureBulb.TryFindStruck(shot, stop - start, out LightFixtureBulb bulb))
            {
                bulb.ServerBreak();
            }

            bool leavesBulletHole = false;
            if (hasImpact && !hitLiving)
            {
                // A landed structural hit already plays its material's sound from the impact message.
                if (!landed)
                {
                    PlaySurfaceHitSound(impactPoint, weapon.Profile.VisualStyle);
                }

                if (!hitDevice && damaging)
                {
                    ServerSurfaceProjectileImpact?.Invoke(impactPoint, impactNormal);
                }

                leavesBulletHole = weapon.Profile.VisualStyle == RangedVisualStyle.Ballistic;
            }

            return new RangedShotOutcome(landed, hasImpact, impactPoint, impactNormal, shotDirection,
                hasImpact ? impactPoint : aimRay.origin + shotDirection * maxRange, leavesBulletHole);
        }

        /// <summary>Server: the shot's sound at the muzzle (a flamethrower's jet owns one refreshed, occluded voice instead).</summary>
        public static void PlayGunfireSound(Vector3 position, RangedWeaponProfile profile)
        {
            if (profile.VisualStyle == RangedVisualStyle.Flame)
            {
                return;
            }

            string[] clips = profile.VisualStyle == RangedVisualStyle.Ballistic
                ? CombatAudioTrackIds.SoundsFor(profile.SoundSet).Fire
                : CombatAudioTrackIds.FireFor(profile.VisualStyle);
            string clipId = clips[Random.Range(0, clips.Length)];
            float pitch = Random.Range(0.95f, 1.05f);
            SubSystems.GetOrNull<AudioSubSystem>()?.PlayAudioSource(
                AudioType.Sfx, clipId, position, null, false, 1f, pitch, 14f, 90f);
        }

        /// <summary>Server: the click of a gun with nothing in it, at its muzzle (<paramref name="fallback"/> when there is no gun).</summary>
        public static void PlayGunEmptySound(RangedWeaponItemExtension weapon, Vector3 fallback)
        {
            Vector3 position = fallback;
            if (weapon != null)
            {
                weapon.GetMuzzleWorldPose(out position, out _);
            }

            SubSystems.GetOrNull<AudioSubSystem>()?.PlayAudioSource(
                AudioType.Sfx, weapon != null && weapon.Profile.VisualStyle != RangedVisualStyle.Ballistic
                    ? CombatAudioTrackIds.EnergyReady : CombatAudioTrackIds.GunEmpty, position, null, false, 1f, 1f, 8f, 40f);
        }

        /// <summary>Server: a round striking a surface, or (<paramref name="living"/>) a body.</summary>
        public static void PlaySurfaceHitSound(Vector3 impactPoint, RangedVisualStyle style, bool living = false)
        {
            if (style == RangedVisualStyle.Flame)
            {
                return;
            }

            string[] clips = style == RangedVisualStyle.Ballistic
                ? living ? CombatAudioTrackIds.BulletFleshHit : CombatAudioTrackIds.SurfaceHit
                : living ? CombatAudioTrackIds.EnergyFleshHit : CombatAudioTrackIds.EnergyHit;
            string clipId = clips[Random.Range(0, clips.Length)];
            float pitch = Random.Range(0.92f, 1.08f);
            SubSystems.GetOrNull<AudioSubSystem>()?.PlayAudioSource(
                AudioType.Sfx, clipId, impactPoint, null, false, 0.95f, pitch, 6f, 50f, HitClipLeadIn.Of(clipId));
        }
    }
}
