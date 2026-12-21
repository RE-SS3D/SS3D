#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// Client: UI Toolkit font definitions for <see cref="PaperSettings"/> fonts, by id. Each is a dynamic SDF font
    /// asset made once from the bundled TTF, so glyphs are added to its atlas as pages use them.
    /// </summary>
    public static class PaperFonts
    {
        private static readonly Dictionary<byte, FontDefinition> Cache = new();

        public static FontDefinition Get(byte id)
        {
            if (Cache.TryGetValue(id, out FontDefinition definition))
            {
                return definition;
            }

            definition = default;
            if (PaperSettings.Get().TryGetFont(id, out PaperFontEntry entry) && entry.Font != null)
            {
                FontAsset asset = FontAsset.CreateFontAsset(entry.Font);
                if (asset != null)
                {
                    asset.hideFlags = HideFlags.DontSave;
                    definition = FontDefinition.FromSDFFont(asset);
                }
                else
                {
                    definition = FontDefinition.FromFont(entry.Font);
                }
            }

            Cache[id] = definition;
            return definition;
        }
    }
}
