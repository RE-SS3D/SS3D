using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Area
{
    /// <summary>A room's light: the colour its fixtures shine in Normal and how bright they run (rendering-lighting.md §6).</summary>
    public readonly struct LightProfile
    {
        public readonly string Id;

        /// <summary>Light and fixture-glass colour in Normal. Emergency keeps the fixture's own tint (§4).</summary>
        public readonly Color LightColor;

        /// <summary>Multiplies the fixture's own intensity, so a dimmer colour can be brought back up.</summary>
        public readonly float IntensityMultiplier;

        /// <summary>0..1: how much colour the room's light washes out of what the viewer sees (sodium).</summary>
        public readonly float Desaturate;

        public LightProfile(string id, Color lightColor, float intensityMultiplier, float desaturate)
        {
            Id = id;
            LightColor = lightColor;
            IntensityMultiplier = intensityMultiplier;
            Desaturate = desaturate;
        }
    }

    /// <summary>
    /// The room light profiles and each department's default (area.md, Room light profiles). Values are tuning
    /// (rendering-lighting.md §11): change them here.
    /// </summary>
    public static class LightProfiles
    {
        public const string Warm = "warm";
        public const string Neutral = "neutral";
        public const string Cold = "cold";
        public const string Fluorescent = "fluorescent";
        public const string Sodium = "sodium";

        /// <summary>For a room with no department, no room at all, or an id that no longer exists.</summary>
        public const string FallbackId = Neutral;

        // Neutral: the fixtures' prefab colour the station look was tuned on. Sodium: SS14 SodiumLightTube.
        // Warm and Cold started at /tg/ LIGHT_COLOR_TUNGSTEN and LIGHT_COLOR_FAINT_BLUE, Fluorescent at a pale green; the
        // 2026-12-08 look pass pushed all three further from Neutral (+10% intensity to make up for the darker colour)
        // because they read too close to it, and halved sodium's view wash (0.6 → 0.3) because it read brown-grey.
        private static readonly LightProfile[] Profiles =
        {
            new(Warm, new Color32(0xFF, 0xC2, 0x80, 0xFF), 1.1f, 0f),
            new(Neutral, new Color(1f, 0.96f, 0.9f), 1f, 0f),
            new(Cold, new Color32(0xB8, 0xD8, 0xFF, 0xFF), 1.1f, 0f),
            new(Fluorescent, new Color32(0xCC, 0xF5, 0xA0, 0xFF), 1.1f, 0f),
            new(Sodium, new Color32(0xFF, 0xAF, 0x38, 0xFF), 1f, 0.3f),
        };

        // Q2/Q5 of the plan: Engineering is warm per rendering-lighting.md §6; the rest follow the request.
        private static readonly Dictionary<string, string> DepartmentDefaults = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Command"] = Cold,
            ["Security"] = Cold,
            ["Engineering"] = Warm,
            ["Medical"] = Cold,
            ["Science"] = Cold,
            ["Service"] = Warm,
            ["Cargo"] = Fluorescent,
            ["Maintenance"] = Sodium,
            ["Hallways"] = Neutral,
        };

        public static IReadOnlyList<LightProfile> All => Profiles;

        public static IEnumerable<string> Ids
        {
            get
            {
                foreach (LightProfile profile in Profiles)
                {
                    yield return profile.Id;
                }
            }
        }

        public static bool TryGet(string id, out LightProfile profile)
        {
            foreach (LightProfile candidate in Profiles)
            {
                if (string.Equals(candidate.Id, id?.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    profile = candidate;
                    return true;
                }
            }

            profile = default;
            return false;
        }

        /// <summary>The profile named <paramref name="id"/>, or the fallback when there's no such profile.</summary>
        public static LightProfile Resolve(string id)
        {
            if (TryGet(id, out LightProfile profile))
            {
                return profile;
            }

            TryGet(FallbackId, out profile);
            return profile;
        }

        /// <summary>The listed id for <paramref name="id"/>, or empty for anything unknown (meaning "department default").</summary>
        public static string Normalize(string id) => TryGet(id, out LightProfile profile) ? profile.Id : string.Empty;

        /// <summary>Whether <paramref name="department"/> has its own row; one without lights Neutral.</summary>
        public static bool HasDepartmentDefault(string department) =>
            !string.IsNullOrWhiteSpace(department) && DepartmentDefaults.ContainsKey(department.Trim());

        /// <summary>The profile a department's rooms get unless they override it.</summary>
        public static string DefaultIdFor(string department) =>
            !string.IsNullOrWhiteSpace(department) && DepartmentDefaults.TryGetValue(department.Trim(), out string id)
                ? id
                : FallbackId;

        /// <summary>
        /// Saturation offset (−100..0) for a viewer standing in a room lit by <paramref name="profileId"/>: the
        /// profile's <see cref="LightProfile.Desaturate"/> while the room is Normal, nothing in Emergency or Dark
        /// (a switched-off room derives Dark).
        /// </summary>
        public static float ViewSaturationOffset(AreaLightingState state, string profileId) =>
            state == AreaLightingState.Normal ? -100f * Mathf.Clamp01(Resolve(profileId).Desaturate) : 0f;

        /// <summary>
        /// Colour, intensity and glass tint a fixture shows in Normal under <paramref name="profile"/>. The glass tint
        /// is relative to Neutral, so a neutral room's glass keeps its material's own emission (white tint).
        /// </summary>
        public static void ComposeNormal(LightProfile profile, float baseIntensity, out Color lightColor,
            out float intensity, out Color emissionTint)
        {
            lightColor = profile.LightColor;
            intensity = baseIntensity * Mathf.Max(0f, profile.IntensityMultiplier);

            Color neutral = Resolve(Neutral).LightColor;
            emissionTint = new Color(
                Ratio(lightColor.r, neutral.r),
                Ratio(lightColor.g, neutral.g),
                Ratio(lightColor.b, neutral.b),
                1f);
        }

        private static float Ratio(float channel, float neutralChannel) =>
            neutralChannel > 0f ? Mathf.Clamp01(channel / neutralChannel) : channel;
    }
}
