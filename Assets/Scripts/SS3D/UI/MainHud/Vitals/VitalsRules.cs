#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using SS3D.Systems.Health;
using SS3D.UI.MachineInterface;
using UnityEngine;

namespace SS3D.UI.MainHud.Vitals
{
    /// <summary>
    /// /tg/'s health bands (<c>carbon.dm</c>, <c>update_health_hud</c>), best to worst: full; over 80, 60, 40, 20 and 0 % of max
    /// health; crit; dead (main-hud.md §5).
    /// </summary>
    public enum VitalsHealthBand
    {
        Full,
        Fine,
        Sore,
        Hurt,
        Bad,
        Worst,
        Crit,
        Dead,
    }

    /// <summary>The internals icon: /tg/'s internal0–2, the third read here as on with an empty tank (main-hud.md §5).</summary>
    public enum VitalsInternals
    {
        Off,
        On,
        Empty,
    }

    /// <summary>One body part on the vitals doll: its /tg/ colour, what it blinks to, and its checker and wound outline.</summary>
    public struct VitalsPart
    {
        public Color Color;

        /// <summary>The colour every other half second shows, when <see cref="Blinks"/>.</summary>
        public Color Blink;

        public bool Blinks;

        /// <summary>A red and grey checker (/tg/'s disabled limb) instead of a flat colour.</summary>
        public bool Disabled;

        /// <summary>The part's outline pulses /tg/'s wound red.</summary>
        public bool Wounded;
    }

    /// <summary>
    /// What the vitals column (main-hud.md §5; UI bible <c>GpVitals</c> in <c>gameplay/new.js</c>) draws from the local
    /// body's synced health: its band, each part's /tg/ doll colour and its internals. Pure, so EditMode checks it.
    /// </summary>
    public static class VitalsRules
    {
        /// <summary>/tg/'s doll has five damage levels over unhurt, each a fifth of a part's max damage.</summary>
        public const int PartLevels = 5;

        /// <summary>Damage under this reads unhurt, so a healed part's leftover fraction never tints it.</summary>
        public const float UnhurtBelow = 0.5f;

        /// <summary>/tg/'s doll colours, unhurt blue then lime, yellow, amber, orange and red (screen_gen.dmi's limb states).</summary>
        public static readonly Color[] Levels =
        {
            Hex(0x2a72aa), Hex(0xa6bd00), Hex(0xbda600), Hex(0xbd7e00), Hex(0xbd4200), Hex(0xbd0600),
        };

        /// <summary>The worst level blinks to this.</summary>
        public static readonly Color WorstBlink = Hex(0xff0000);

        /// <summary>A lost part, and the whole doll once dead.</summary>
        public static readonly Color Grey = Hex(0x5e5e5e);

        /// <summary>A lost part blinks to this.</summary>
        public static readonly Color LostBlink = Hex(0x343434);

        /// <summary>The disabled checker's red square; the other square is <see cref="Grey"/>.</summary>
        public static readonly Color DisabledRed = Hex(0xbd0600);

        /// <summary>/tg/'s wound outline, #ff0033.</summary>
        public static readonly Color WoundOutline = Hex(0xff0033);

        /// <summary>
        /// The band to show. Crit and dead come from the body's own state, since SS3D's critical is a set of thresholds
        /// (health.md §4), not a health number at zero; otherwise the band is /tg/'s for <paramref name="percent"/>, and a
        /// body that is not critical never reads past the worst living band however low the number goes.
        /// </summary>
        public static VitalsHealthBand Band(HealthState state, float percent)
        {
            if (state == HealthState.Dead)
            {
                return VitalsHealthBand.Dead;
            }

            if (state is HealthState.Critical or HealthState.CardiacArrest)
            {
                return VitalsHealthBand.Crit;
            }

            if (Mathf.RoundToInt(percent) >= 100)
            {
                return VitalsHealthBand.Full;
            }

            if (percent > 80f)
            {
                return VitalsHealthBand.Fine;
            }

            if (percent > 60f)
            {
                return VitalsHealthBand.Sore;
            }

            if (percent > 40f)
            {
                return VitalsHealthBand.Hurt;
            }

            return percent > 20f ? VitalsHealthBand.Bad : VitalsHealthBand.Worst;
        }

        /// <summary>
        /// /tg/'s health as a percent of max: 100 less the brute and burn on every part still attached, and the oxygen and
        /// toxin loss, each systemic pool counting 100 at its critical line (<see cref="HealthConstants"/>), as /tg/'s
        /// oxyloss and toxloss put a body in crit at 100. Below zero when the damage passes max; never above 100.
        /// </summary>
        public static float HealthPercent(in HealthSnapshot vitals, in HealthDebugDetail detail)
        {
            float lost = 0f;
            for (int i = 0; i < HealthConstants.ZoneCount; i++)
            {
                BodyZone zone = (BodyZone)i;
                ZoneDamageState state = detail.GetZone(zone);

                // A lost limb takes its damage with it, as /tg/'s dismembered part leaves the body's sum.
                if (state.IsSevered || vitals.IsZoneSevered(zone))
                {
                    continue;
                }

                lost += Mathf.Max(0f, state.Brute) + Mathf.Max(0f, state.Burn);
            }

            lost += 100f * Mathf.Max(0f, vitals.Pools.OxyDebt) / HealthConstants.CriticalOxyDebt;
            lost += 100f * Mathf.Max(0f, vitals.Pools.ToxinConcentration) / HealthConstants.CriticalToxinConcentration;
            return 100f - lost;
        }

        /// <summary>
        /// /tg/'s doll level: brute and burn over the part's max in fifths, rounded up, 0 when unhurt. The max is the
        /// health scanner's full-colour damage (<see cref="HealthScanSnapshotMapper.FullScaleZoneDamage"/>).
        /// </summary>
        public static int PartLevel(float brute, float burn)
        {
            float damage = Mathf.Max(0f, brute) + Mathf.Max(0f, burn);
            if (damage < UnhurtBelow)
            {
                return 0;
            }

            float step = HealthScanSnapshotMapper.FullScaleZoneDamage / PartLevels;
            return Mathf.Clamp(Mathf.CeilToInt(damage / step), 1, PartLevels);
        }

        /// <summary>
        /// One part as /tg/'s doll draws it: its level's colour, the worst level blinking bright red; a lost part grey
        /// blinking dark; a disabled one (it can't be used: <see cref="HealthSnapshot.DisabledZoneMask"/>, so a splinted
        /// limb is not) a red and grey checker; dead, all grey. A bleeding part, or one hurt to a wound or worse
        /// (<see cref="WoundSeverity.Wound"/>), pulses its outline.
        /// </summary>
        public static VitalsPart Part(in ZoneDamageState zone, bool severed, bool bleeding, bool disabled, bool dead)
        {
            if (dead)
            {
                return new VitalsPart { Color = Grey };
            }

            if (severed || zone.IsSevered)
            {
                return new VitalsPart { Color = Grey, Blink = LostBlink, Blinks = true };
            }

            bool wounded = bleeding || zone.BleedingRate > 0f || zone.Severity >= WoundSeverity.Wound;
            if (disabled)
            {
                return new VitalsPart { Color = Grey, Disabled = true, Wounded = wounded };
            }

            int level = PartLevel(zone.Brute, zone.Burn);
            return new VitalsPart
            {
                Color = Levels[level],
                Blink = WorstBlink,
                Blinks = level == PartLevels,
                Wounded = wounded,
            };
        }

        /// <summary>Every part of the body, indexed by <see cref="BodyZone"/>, into <paramref name="parts"/>.</summary>
        public static void Parts(in HealthSnapshot vitals, in HealthDebugDetail detail, VitalsPart[] parts)
        {
            bool dead = vitals.State == HealthState.Dead;
            for (int i = 0; i < HealthConstants.ZoneCount && i < parts.Length; i++)
            {
                BodyZone zone = (BodyZone)i;
                parts[i] = Part(
                    detail.GetZone(zone),
                    vitals.IsZoneSevered(zone),
                    vitals.IsZoneBleeding(zone),
                    vitals.IsZoneDisabled(zone),
                    dead);
            }
        }

        /// <summary>
        /// Off, on, or on with nothing to breathe: the tank the body breathes from is empty. The fill is the last health
        /// tick's, the switch the live one, so turning internals off shows at once.
        /// </summary>
        public static VitalsInternals Internals(bool internalsOn, in HealthEnvironmentState environment)
        {
            if (!internalsOn)
            {
                return VitalsInternals.Off;
            }

            return environment.OnInternals && environment.TankFill <= 0f ? VitalsInternals.Empty : VitalsInternals.On;
        }

        /// <summary>The name plate a pointed-at internals icon shows.</summary>
        public static string InternalsName(VitalsInternals state) => state switch
        {
            VitalsInternals.On => "Internals on",
            VitalsInternals.Empty => "Tank empty",
            _ => "Internals off",
        };

        /// <summary>The word in the internals icon's corner, as /tg/ writes it.</summary>
        public static string InternalsWord(VitalsInternals state) => state == VitalsInternals.Off ? "OFF" : "ON";

        private static Color Hex(int rgb)
        {
            return new Color(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f, 1f);
        }
    }
}
