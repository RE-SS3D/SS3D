using SS3D.Permissions;
using UnityEngine;

namespace SS3D.Systems.Comms
{
    public enum CommsChannelKind : byte
    {
        /// <summary>Department / public radio — left screen-space feed.</summary>
        Radio = 0,
        /// <summary>Station announcements — top-middle banner; typically code/server only.</summary>
        Announcement = 1,
        /// <summary>OOC / system / meta — not Tab-writable this pass.</summary>
        Meta = 2,
    }

    /// <summary>
    /// Non-positional comms channel definition (radio, announcements, meta).
    /// Salvaged from legacy ChatChannel; local speak/whisper/shout use <see cref="SpeechMode"/> instead.
    /// </summary>
    [CreateAssetMenu(fileName = "New Comms Channel", menuName = "SS3D/Comms/Channel")]
    public class CommsChannel : ScriptableObject
    {
        /// <summary>Command's <see cref="ComposeKey"/>.</summary>
        public const string CommandKey = ":c";

        /// <summary>General's <see cref="ComposeKey"/>.</summary>
        public const string GeneralKey = ";";

        private const int DepartmentOrder = 50;

        [Tooltip("Short tag, e.g. ENG, and in lower case the channel's slash word. Falls back to a truncated asset name when empty.")]
        public string Abbreviation;

        [Tooltip("The name players see. When empty, radio shows the asset name and announcements ALL-STATION.")]
        public string DisplayTitle;

        public Color Color = Color.white;

        public CommsChannelKind Kind = CommsChannelKind.Radio;

        [Tooltip("If true, players cannot send on this channel — server/code only.")]
        public bool CodeOnlyChannel;

        [Tooltip("If true, Tab-compose can select this radio channel. Keep the Tab list short for now.")]
        public bool AvailableInCompose;

        [Tooltip("Place in the Tab list, lowest first, after local speech: General 0, Command 10, departments 50. Channels with the same number go by name.")]
        public int ComposeOrder = DepartmentOrder;

        [Tooltip(
            "Slash token for T-compose (e.g. announce → /announce). Empty: Radio uses lowercased Abbreviation (ENG → /eng); Announcement requires an explicit value.")]
        public string ComposePrefix;

        [Tooltip("SS13's key for the channel at the start of a line, with its mark: ; for General, :e for Engineering. Use /tg/'s letter. Empty: none.")]
        public string ComposeKey;

        [Tooltip("Admin role gate (enforced when non-None).")]
        public ServerRoleTypes RoleRequiredToUse = ServerRoleTypes.None;

        [Tooltip("Trait a worn headset needs to hear and speak on this channel. Empty: no headset carries it.")]
        public Trait RequiredTraitInHeadset;

        /// <summary>Stable registry key — Unity asset name.</summary>
        public string Id => name;

        /// <summary>A department's own channel, by its place in the Tab list; not General, Command or a faction's.</summary>
        public bool IsDepartment => ComposeOrder >= DepartmentOrder;

        /// <summary>The Tab list's order: <see cref="ComposeOrder"/>, then name.</summary>
        public static int CompareInCompose(CommsChannel a, CommsChannel b)
        {
            int order = a.ComposeOrder.CompareTo(b.ComposeOrder);
            return order != 0 ? order : string.CompareOrdinal(a.name, b.name);
        }

        public string ResolveAbbreviation()
        {
            if (!string.IsNullOrWhiteSpace(Abbreviation))
            {
                return Abbreviation.Trim().ToUpperInvariant();
            }

            string source = name ?? string.Empty;
            if (source.Length <= 3)
            {
                return source.ToUpperInvariant();
            }

            // Engineering → ENG, Medical → MED, Public → PUB
            return source.Length >= 3
                ? source.Substring(0, 3).ToUpperInvariant()
                : source.ToUpperInvariant();
        }

        /// <summary>The channel's full name, as its lines and the compose box show it.</summary>
        public string ResolveRadioHeader() => string.IsNullOrWhiteSpace(DisplayTitle) ? name : DisplayTitle.Trim();

        public string ResolveAnnouncementTitle()
        {
            if (!string.IsNullOrWhiteSpace(DisplayTitle))
            {
                return DisplayTitle.Trim().ToUpperInvariant();
            }

            return "ALL-STATION";
        }

        /// <summary>
        /// Slash token without leading slash (lowercase). Null/empty = not prefix-writable.
        /// </summary>
        public string ResolveComposePrefix()
        {
            if (!string.IsNullOrWhiteSpace(ComposePrefix))
            {
                return ComposePrefix.Trim().ToLowerInvariant();
            }

            if (Kind == CommsChannelKind.Radio)
            {
                return ResolveAbbreviation().ToLowerInvariant();
            }

            return null;
        }

        /// <summary>Whether <paramref name="word"/>, in lower case, is this channel's slash word (<c>eng</c>) or its key (<c>:e</c>).</summary>
        public bool AnswersTo(string word) =>
            !string.IsNullOrEmpty(word) && (word == ResolveComposePrefix() || word == ComposeKey);

        /// <summary>
        /// Whether players may target this channel via a leading <c>/prefix</c> in T-compose.
        /// Announcement is prefix-only (not Tab); radio also needs <see cref="AvailableInCompose"/>.
        /// </summary>
        public bool IsComposePrefixWritable()
        {
            if (CodeOnlyChannel || string.IsNullOrEmpty(ResolveComposePrefix()))
            {
                return false;
            }

            return Kind switch
            {
                CommsChannelKind.Radio => AvailableInCompose,
                CommsChannelKind.Announcement => true,
                _ => false,
            };
        }
    }
}
