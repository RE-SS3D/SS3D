#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using Coimbra;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>One handwriting (or printing) font a page can be written in.</summary>
    [Serializable]
    public sealed class PaperFontEntry
    {
        [Tooltip("Stable id stored in every text edit. Never reuse or renumber one.")]
        public byte Id;

        public string Name;

        public Font Font;

        [Tooltip("Base odds of a character getting this handwriting, against the other weights. 0 = only through a role rule.")]
        [Min(0f)]
        public float Weight = 1f;
    }

    /// <summary>A role's change to the handwriting odds.</summary>
    [Serializable]
    public sealed class HandwritingRoleRule
    {
        [Tooltip("The role's name (RoleData.Name), e.g. Doctor.")]
        public string Role;

        public byte Font;

        [Tooltip("Multiplies the font's base weight for this role.")]
        [Min(0f)]
        public float Multiplier = 1f;

        [Tooltip("Everyone with this role gets this font, whatever the odds.")]
        public bool Forced;
    }

    /// <summary>
    /// A stamp's mark, by the id a stamp utensil and its edits carry: its picture (white art, inked in
    /// <see cref="Ink"/>) or, without one, a box around its word, and the flag stamping sets on the document.
    /// </summary>
    [Serializable]
    public sealed class PaperStampEntry
    {
        public byte Id;

        public string Name;

        [Tooltip("The stamp's word, e.g. APPROVED: drawn in a box when there's no picture.")]
        public string Label;

        [Tooltip("The mark: white art on transparent, tinted with the ink.")]
        public Texture2D Image;

        public Color32 Ink = new(141, 49, 49, 255);

        [Tooltip("Flag stamping sets on the document (who stamped it is kept with it). Empty = none.")]
        public string Flag;

        [Tooltip("The stamp's size on the page, in page units (a page is 1000 wide).")]
        public Vector2 Size = new(240, 240);
    }

    /// <summary>
    /// Paper's content: the fonts handwriting and printing use, the handwriting odds and their role rules, and the
    /// stamp images. Edit in Project Settings › SS3D › Assets › Paper. Font and stamp ids are stored in written
    /// pages, so keep them stable. Rolling a hand is <see cref="Handwriting.Roll"/>.
    /// </summary>
    [ProjectSettings("SS3D/Assets", "Paper")]
    public sealed class PaperSettings : ScriptableSettings
    {
        [SerializeField]
        private List<PaperFontEntry> _fonts = new();

        [SerializeField]
        private List<HandwritingRoleRule> _roleRules = new();

        [Tooltip("Silicons (borgs) always write in this font.")]
        [SerializeField]
        private byte _siliconFont;

        [Tooltip("Text the server prints (forms, packing slips) uses this font.")]
        [SerializeField]
        private byte _printFont;

        [SerializeField]
        private List<PaperStampEntry> _stamps = new();

        private static PaperSettings RuntimeFallback;

        public IReadOnlyList<PaperFontEntry> Fonts => _fonts;

        public IReadOnlyList<HandwritingRoleRule> RoleRules => _roleRules;

        public byte SiliconFont => _siliconFont;

        public byte PrintFont => _printFont;

        public IReadOnlyList<PaperStampEntry> Stamps => _stamps;

        /// <summary>The loaded settings, or an empty fallback (no fonts, no stamps) when the asset is missing.</summary>
        public static PaperSettings Get()
        {
            PaperSettings settings = GetOrFind<PaperSettings>();
            if (settings != null)
            {
                return settings;
            }

            if (RuntimeFallback == null)
            {
                RuntimeFallback = CreateInstance<PaperSettings>();
                RuntimeFallback.hideFlags = HideFlags.HideAndDontSave;
            }

            return RuntimeFallback;
        }

        public bool TryGetFont(byte id, out PaperFontEntry font)
        {
            foreach (PaperFontEntry entry in _fonts)
            {
                if (entry.Id == id)
                {
                    font = entry;
                    return true;
                }
            }

            font = null;
            return false;
        }

        public bool TryGetStamp(byte id, out PaperStampEntry stamp)
        {
            foreach (PaperStampEntry entry in _stamps)
            {
                if (entry.Id == id)
                {
                    stamp = entry;
                    return true;
                }
            }

            stamp = null;
            return false;
        }

#if UNITY_EDITOR
        /// <summary>Editor recipes: replace the content in one go.</summary>
        public void EditorSet(List<PaperFontEntry> fonts, List<HandwritingRoleRule> rules, byte siliconFont, byte printFont, List<PaperStampEntry> stamps)
        {
            _fonts = fonts;
            _roleRules = rules;
            _siliconFont = siliconFont;
            _printFont = printFont;
            _stamps = stamps;
        }
#endif
    }
}
