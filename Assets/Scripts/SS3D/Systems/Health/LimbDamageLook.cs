using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// How a person's limb damage shows on them (health.md §5), drawn by <see cref="CharacterSootView"/> through the
    /// station shader (<c>Station_CharacterWound</c> in <c>StationWounds.hlsl</c>). For each zone: how bruised it is, how
    /// cut it is, and whether the cuts are slashes or punctures. Skin shows bruises and red cuts; a garment worn over the
    /// zone shows the same damage as scuffs and bloody tears. It follows each zone's synced brute
    /// (<see cref="HealthDebugDetail"/>), so it heals as the zone does. Burn shows as soot (<see cref="CharacterSootRules"/>).
    /// </summary>
    public static class LimbDamageLook
    {
        /// <summary>The shader's room: one float4 per zone, as <c>_SS3DDamage</c> holds it.</summary>
        public const int Slots = 8;

        /// <summary>A blunt hit cuts this much less than a slash or a puncture does: a club bruises.</summary>
        public const float BluntCutDamping = 0.7f;

        /// <summary>How bruised a zone looks, 0 to 1: from a bruise (<see cref="HealthConstants.BruisedThreshold"/>) to a disabled limb.</summary>
        public static float Bruise(in ZoneDamageState zone) => zone.IsSevered
            ? 0f
            : Mathf.InverseLerp(HealthConstants.BruisedThreshold, HealthConstants.DisabledThreshold, zone.Brute);

        /// <summary>
        /// How cut a zone looks, 0 to 1: from an open wound (<see cref="HealthConstants.WoundThreshold"/>) to a disabled
        /// limb, less as more of its brute is blunt.
        /// </summary>
        public static float Cut(in ZoneDamageState zone) => zone.IsSevered
            ? 0f
            : Mathf.InverseLerp(HealthConstants.WoundThreshold, HealthConstants.DisabledThreshold, zone.Brute)
              * (1f - BluntCutDamping * Mathf.Clamp01(zone.BluntShare));

        /// <summary>
        /// How much of a zone's cutting is slashes rather than punctures, 0 to 1. The brute that is neither slash nor
        /// blunt is piercing (<see cref="ZoneDamageState.BluntShare"/>); an all-blunt zone reads halfway.
        /// </summary>
        public static float Slash(in ZoneDamageState zone)
        {
            float sharp = 1f - Mathf.Clamp01(zone.BluntShare);
            return sharp > 0.01f ? Mathf.Clamp01(zone.SlashShare / sharp) : 0.5f;
        }

        /// <summary>
        /// Writes each zone's look into <paramref name="levels"/> (<see cref="Slots"/> long, by <see cref="BodyZone"/>):
        /// x bruise, y cut, z slash. Returns whether any zone shows damage.
        /// </summary>
        public static bool Fill(in HealthDebugDetail detail, Vector4[] levels)
        {
            bool any = false;
            for (int i = 0; i < Slots; i++)
            {
                if (i >= HealthConstants.ZoneCount)
                {
                    levels[i] = Vector4.zero;
                    continue;
                }

                ZoneDamageState zone = detail.GetZone((BodyZone)i);
                float bruise = Bruise(zone);
                float cut = Cut(zone);
                any |= bruise > 0f;
                levels[i] = new Vector4(bruise, cut, Slash(zone), 0f);
            }

            return any;
        }
    }
}
