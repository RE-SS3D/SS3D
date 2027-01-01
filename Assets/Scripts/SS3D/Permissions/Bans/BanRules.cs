using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SS3D.Permissions
{
    /// <summary>
    /// The rules of kicks and bans (admin-tools.md §7), with no state: what makes two names the same, which addresses may be
    /// kept, how a length is read, who may act on whom, and what a banned player reads.
    /// </summary>
    public static class BanRules
    {
        public const int MaxReasonLength = 160;

        private const long Minute = 60;
        private const long Hour = 60 * Minute;
        private const long Day = 24 * Hour;
        private const long Week = 7 * Day;
        private const long LongestLength = 3650 * Day;

        /// <summary>
        /// What two names must share to be the same person's: letters and digits in lower case, as BYOND's <c>ckey()</c> does,
        /// so "Ann_" is "ann". The marks on a letter count: in many scripts they are its vowel. A mark on a symbol goes with the symbol,
        /// and what nobody can see doesn't count. A name of symbols only is compared as it is. Empty matches nobody.
        /// </summary>
        public static string NameKey(string ckey)
        {
            if (string.IsNullOrWhiteSpace(ckey))
            {
                return string.Empty;
            }

            StringBuilder key = new(ckey.Length);
            bool isOnLetter = false;
            for (int i = 0; i < ckey.Length; i += WidthAt(ckey, i))
            {
                UnicodeCategory kind = CharUnicodeInfo.GetUnicodeCategory(ckey, i);
                if (kind == UnicodeCategory.Format)
                {
                    continue; // The zero-width joiners stand between a letter and its marks.
                }

                if (!IsCombiningMark(kind))
                {
                    isOnLetter = char.IsLetterOrDigit(ckey, i) && !IsUnseen(ckey, i);
                }

                if (isOnLetter && !IsUnseen(ckey, i))
                {
                    key.Append(ckey, i, WidthAt(ckey, i));
                }
            }

            // One letter can be typed as one character or as a plain letter and its mark: both look the same, so they are.
            return key.Length > 0 ? key.ToString().ToLowerInvariant().Normalize(NormalizationForm.FormC) : ckey.Trim().ToLowerInvariant();
        }

        /// <summary>How many chars the character at <paramref name="i"/> takes: most scripts one, the newer ones two.</summary>
        private static int WidthAt(string text, int i) => char.IsSurrogatePair(text, i) ? 2 : 1;

        private static bool IsCombiningMark(UnicodeCategory kind) =>
            kind is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

        /// <summary>
        /// A letter, mark or symbol that is drawn as nothing at all: the Hangul fillers, the empty Braille cell, two Khmer vowels, the
        /// grapheme joiner and the variation selectors.
        /// </summary>
        private static bool IsUnseen(string text, int i) => (char.IsSurrogatePair(text, i) ? char.ConvertToUtf32(text, i) : text[i])
            is 0x115F or 0x1160 or 0x3164 or 0xFFA0 or 0x2800 or 0x17B4 or 0x17B5 or 0x034F
            or (>= 0x180B and <= 0x180F) or (>= 0xFE00 and <= 0xFE0F) or (>= 0xE0100 and <= 0xE01EF);

        public static bool SameName(string a, string b) => NameKey(a).Length > 0 && NameKey(a) == NameKey(b);

        /// <summary>A name with nothing in it to see: nobody could be told who that is, or type it to kick them.</summary>
        public static bool IsBlank(string ckey)
        {
            for (int i = 0; ckey != null && i < ckey.Length; i += WidthAt(ckey, i))
            {
                UnicodeCategory kind = CharUnicodeInfo.GetUnicodeCategory(ckey, i);
                bool isMark = char.IsLetterOrDigit(ckey, i) || char.IsPunctuation(ckey, i) || char.IsSymbol(ckey, i)
                    || kind is UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber;
                if (isMark && !IsUnseen(ckey, i))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Whether <paramref name="name"/> is who a kick or ban of <paramref name="who"/> means. For someone who is connected
        /// (<paramref name="isHere"/>) that is their exact name: "ann_" is not Ann, whatever her role. For a name that isn't, it is
        /// everyone the ban would stop.
        /// </summary>
        public static bool IsMeant(string name, string who, bool isHere) => isHere ? name == who : SameName(name, who);

        /// <summary>
        /// What a ban keeps of an internet address: IPv4 whole, IPv6 as its /64 (one home has a whole /64). Null for text that
        /// isn't an address, and for one that says nothing about who it is: this machine, a home network, a provider's shared range.
        /// </summary>
        public static string AddressKey(string address)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                return null;
            }

            int slash = address.IndexOf('/');
            string bare = slash >= 0 ? address.Substring(0, slash) : address;
            if (!IPAddress.TryParse(bare.Trim(), out IPAddress ip))
            {
                return null;
            }

            if (ip.IsIPv4MappedToIPv6)
            {
                ip = ip.MapToIPv4();
            }

            byte[] bytes = ip.GetAddressBytes();
            if (ip.AddressFamily == AddressFamily.InterNetwork)
            {
                return IsPublic4(bytes) ? ip.ToString() : null;
            }

            // Public IPv6 addresses are all in 2000::/3.
            if (ip.AddressFamily != AddressFamily.InterNetworkV6 || (bytes[0] & 0xE0) != 0x20)
            {
                return null;
            }

            Array.Clear(bytes, 8, 8);
            return new IPAddress(bytes) + "/64";
        }

        private static bool IsPublic4(byte[] ip) => !(ip[0] == 0 || ip[0] == 10 || ip[0] == 127 || ip[0] >= 224
            || (ip[0] == 100 && ip[1] >= 64 && ip[1] < 128)
            || (ip[0] == 169 && ip[1] == 254)
            || (ip[0] == 172 && ip[1] >= 16 && ip[1] < 32)
            || (ip[0] == 192 && ip[1] == 168));

        /// <summary>
        /// The address a ban of <paramref name="ckey"/> keeps, or null: not one that another of <paramref name="connected"/>
        /// shares, since that ban would hit them too (a server behind a proxy sees one address for everyone).
        /// </summary>
        public static string AddressToKeep(string ckey, string address, IEnumerable<KeyValuePair<string, string>> connected)
        {
            string key = AddressKey(address);
            return key == null || connected.Any(other => !SameName(other.Key, ckey) && AddressKey(other.Value) == key) ? null : key;
        }

        /// <summary>
        /// Reads <c>30m</c>, <c>12h</c>, <c>7d</c>, <c>2w</c> or <c>perm</c>. Anything else is refused, never guessed: a bare
        /// number could be minutes or days.
        /// </summary>
        /// <param name="seconds">0 for a ban for good.</param>
        public static bool TryParseLength(string text, out long seconds, out string error)
        {
            seconds = 0;
            error = null;
            string typed = (text ?? string.Empty).Trim().ToLowerInvariant();
            if (typed is "perm" or "permanent")
            {
                return true;
            }

            long unit = typed.Length < 2 ? 0 : typed[^1] switch { 'm' => Minute, 'h' => Hour, 'd' => Day, 'w' => Week, _ => 0 };
            if (unit == 0 || !int.TryParse(typed.Substring(0, typed.Length - 1), NumberStyles.None, CultureInfo.InvariantCulture, out int count)
                || count == 0)
            {
                error = $"'{text}' is not a length. Use 30m, 12h, 7d, 2w or perm.";
                return false;
            }

            if (count * unit > LongestLength)
            {
                error = $"'{text}' is over ten years. Use perm.";
                return false;
            }

            seconds = count * unit;
            return true;
        }

        /// <summary>A length in words, to the nearest whole one: "7 days", "24 hours", "30 minutes".</summary>
        public static string Describe(long seconds)
        {
            (long size, string name) = seconds >= 2 * Day - Hour ? (Day, "day") : seconds >= 2 * Hour - Minute ? (Hour, "hour") : (Minute, "minute");
            long count = Math.Max(1, (seconds + (size / 2)) / size);
            return $"{count} {name}{(count == 1 ? string.Empty : "s")}";
        }

        /// <summary>Whether <paramref name="actor"/> may kick or ban <paramref name="target"/>; a refusal says why.</summary>
        public static bool MayActOn(ServerRoleTypes actor, ServerRoleTypes target, bool isSelf, bool isHost, out string refusal)
        {
            refusal = actor < ServerRoleTypes.Administrator ? "Only an administrator can do that."
                : isSelf ? "You can't do that to yourself."
                : isHost ? "They host this server."
                : target >= actor ? "Their role is as high as yours."
                : null;
            return refusal == null;
        }

        /// <summary>The highest role among the names in <paramref name="roles"/> that <paramref name="who"/> means (<see cref="IsMeant"/>).</summary>
        public static ServerRoleTypes RoleOf(string who, IEnumerable<KeyValuePair<string, ServerRoleTypes>> roles, bool isHere) =>
            roles.Where(role => IsMeant(role.Key, who, isHere)).Select(role => role.Value).DefaultIfEmpty(ServerRoleTypes.None).Max();

        /// <summary>An admin's reason on one line, short enough to read, without its last full stop.</summary>
        public static string CleanReason(string reason)
        {
            string line = string.Join(" ", (reason ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            line = new string(line.Where(c => !char.IsControl(c)).ToArray());
            return (line.Length > MaxReasonLength ? line.Substring(0, MaxReasonLength) : line).TrimEnd('.', ' ');
        }

        /// <summary>What the banned player reads instead of the game. It names no admin.</summary>
        public static string RefusalText(Ban ban, long now)
        {
            string until = ban.IsPermanent
                ? string.Empty
                : string.Format(CultureInfo.InvariantCulture, " until {0:yyyy-MM-dd HH:mm} UTC ({1} left)",
                    DateTimeOffset.FromUnixTimeSeconds(ban.expiresAt), Describe(ban.expiresAt - now));
            string reason = CleanReason(ban.reason);
            return $"You are banned from this server{until}.{(reason.Length > 0 ? $" Reason: {reason}." : string.Empty)} Ban #{ban.id}.";
        }

        /// <summary>One line of <c>banlist</c>. It says that an address is kept, never which.</summary>
        public static string ListLine(Ban ban, long now) =>
            $"#{ban.id} {ban.ckey}: {CleanReason(ban.reason)} ({(ban.IsPermanent ? "for good" : Describe(ban.expiresAt - now) + " left")}, "
            + $"by {ban.admin}, {(ban.HasAddress ? "name and address" : "name only")})";
    }
}
