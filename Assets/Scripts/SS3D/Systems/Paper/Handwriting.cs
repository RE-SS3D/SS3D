#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Roles;
using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// Each character's handwriting: rolled once from <see cref="PaperSettings"/>' odds and the role's rules, then
    /// kept for the round. Only the server needs it, since it sets the font on every text edit itself, so it isn't
    /// synced. Silicons always get <see cref="PaperSettings.SiliconFont"/>.
    /// </summary>
    public static class Handwriting
    {
        private sealed class Rolled
        {
            public byte Font;
        }

        private static readonly ConditionalWeakTable<Mind, Rolled> ByMind = new();

        /// <summary>Server: the writer's handwriting, rolled the first time they write.</summary>
        public static byte ServerFor(Entity writer)
        {
            PaperSettings settings = PaperSettings.Get();
            if (writer == null)
            {
                return settings.PrintFont;
            }

            bool silicon = writer.GetComponent<Human>() == null;
            Mind mind = writer.Mind;
            if (mind == null)
            {
                return Roll(settings.Fonts, settings.RoleRules, settings.SiliconFont, null, silicon, Random.value);
            }

            if (ByMind.TryGetValue(mind, out Rolled rolled))
            {
                return rolled.Font;
            }

            string role = null;
            if (mind.player.Value != null && SubSystems.TryGet(out RoleSubSystem roles) && roles.TryGetRole(mind.player.Value, out RoleData data))
            {
                role = data.Name;
            }

            rolled = new Rolled { Font = Roll(settings.Fonts, settings.RoleRules, settings.SiliconFont, role, silicon, Random.value) };
            ByMind.AddOrUpdate(mind, rolled);
            return rolled.Font;
        }

        /// <summary>
        /// Picks a font id. A forced rule for the role wins; silicons get <paramref name="siliconFont"/>. Otherwise each
        /// font's weight, times every matching role rule's multiplier, is its share of <paramref name="roll"/> (0..1).
        /// </summary>
        public static byte Roll(
            IReadOnlyList<PaperFontEntry> fonts,
            IReadOnlyList<HandwritingRoleRule> rules,
            byte siliconFont,
            string role,
            bool silicon,
            float roll)
        {
            if (silicon)
            {
                return siliconFont;
            }

            if (!string.IsNullOrEmpty(role))
            {
                foreach (HandwritingRoleRule rule in rules)
                {
                    if (rule.Forced && rule.Role == role)
                    {
                        return rule.Font;
                    }
                }
            }

            float total = 0f;
            foreach (PaperFontEntry font in fonts)
            {
                total += WeightOf(font, rules, role);
            }

            if (total <= 0f)
            {
                return fonts.Count > 0 ? fonts[0].Id : (byte)0;
            }

            float pick = Mathf.Clamp01(roll) * total;
            PaperFontEntry last = null;
            foreach (PaperFontEntry font in fonts)
            {
                float weight = WeightOf(font, rules, role);
                if (weight <= 0f)
                {
                    continue;
                }

                last = font;
                if (pick < weight)
                {
                    return font.Id;
                }

                pick -= weight;
            }

            return last?.Id ?? 0;
        }

        /// <summary>A font's odds for a role, before normalising against the others.</summary>
        public static float WeightOf(PaperFontEntry font, IReadOnlyList<HandwritingRoleRule> rules, string role)
        {
            float weight = font.Weight;
            if (string.IsNullOrEmpty(role))
            {
                return weight;
            }

            foreach (HandwritingRoleRule rule in rules)
            {
                if (!rule.Forced && rule.Role == role && rule.Font == font.Id)
                {
                    weight *= rule.Multiplier;
                }
            }

            return weight;
        }
    }
}
