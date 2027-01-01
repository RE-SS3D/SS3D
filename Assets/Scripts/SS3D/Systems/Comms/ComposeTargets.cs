using System;
using System.Collections.Generic;
using SS3D.Systems.Comms.Emotes;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Where the compose box sends a line (comms.md §5, §7). Two lists, in character and out: Tab steps through
    /// local speech (if the body can speak) and its writable radios, Shift+Tab through the out-of-character channels
    /// this player may use (AHELP for players, ADMIN for admins).
    /// A slash word beats the Tab selection for one message: an out-of-character word (/ooc, /looc, /dead, /admin,
    /// /ahelp, or an admin's /pm ckey) first, then a radio word. While the selection is in character, so do SS13's radio keys:
    /// <c>;</c> for General, <c>:</c> and a letter for the rest, <c>:h</c> for the headset's own department. The draft's
    /// frame and the send both ask <see cref="Route"/>, so the box always shows where the line will go.
    /// </summary>
    public sealed class ComposeTargets
    {
        private const string OwnDepartmentKey = ":h";

        private readonly List<CommsChannel> _radios = new();
        private readonly List<OocChannel> _ooc = new();

        /// <summary>The body has a voice. A ghost doesn't: it gets only out-of-character channels.</summary>
        public bool CanSpeak { get; private set; }

        public int Index { get; private set; }

        public int Count => OocStart + _ooc.Count;

        public bool HasRadios => _radios.Count > 0;

        private int RadioStart => CanSpeak ? 1 : 0;

        private int OocStart => RadioStart + _radios.Count;

        public CommsChannel CurrentRadio => Index >= RadioStart && Index < OocStart ? _radios[Index - RadioStart] : null;

        public OocChannel? CurrentOoc => Index >= OocStart && Index < Count ? _ooc[Index - OocStart] : null;

        /// <summary>Rebuilds the cycle; the selection is kept while it's still in range. The server still checks every send.</summary>
        public void Rebuild(bool canSpeak, bool ghost, bool admin, IEnumerable<CommsChannel> radios)
        {
            CanSpeak = canSpeak;
            _radios.Clear();
            if (canSpeak && radios != null)
            {
                _radios.AddRange(radios);
            }

            OocTargets(ghost, admin, _ooc);

            if (Index >= Count)
            {
                Index = 0;
            }
        }

        /// <summary>
        /// The out-of-character channels this player can write in, in cycle order: dead chat first for a ghost, OOC,
        /// LOOC for the living, then AHELP, or ADMIN for an admin. The compose box and the OOC column's field share it.
        /// </summary>
        public static void OocTargets(bool ghost, bool admin, List<OocChannel> into)
        {
            into.Clear();
            if (ghost)
            {
                into.Add(OocChannel.Dead);
            }

            into.Add(OocChannel.Ooc);
            if (!ghost)
            {
                into.Add(OocChannel.Looc);
            }

            // Admins answer admin help with /pm (or by clicking the line), so only players get AHELP in the cycle.
            into.Add(admin ? OocChannel.Admin : OocChannel.Help);
        }

        /// <summary>Starts on <paramref name="channel"/> if this player has it, else on the first target.</summary>
        public void Select(OocChannel? channel)
        {
            int i = channel.HasValue ? _ooc.IndexOf(channel.Value) : -1;
            Index = i >= 0 ? OocStart + i : 0;
        }

        /// <summary>
        /// The next channel of one list, wrapping within it; coming from the other list, its first. Without a voice there
        /// is nothing in character to pick, so both keys step through the out-of-character channels.
        /// </summary>
        public void Cycle(bool outOfCharacter)
        {
            bool ooc = outOfCharacter || OocStart == 0;
            int start = ooc ? OocStart : 0;
            int count = ooc ? _ooc.Count : OocStart;
            if (count == 0)
            {
                return;
            }

            bool inList = Index >= start && Index < start + count;
            Index = inList ? start + ((Index - start + 1) % count) : start;
        }

        public void Reset()
        {
            Index = 0;
            CanSpeak = false;
        }

        /// <summary>
        /// Where <paramref name="draft"/> goes. <paramref name="radioWord"/> names the radio a slash word or a radio key opens,
        /// or null. Spaces before the first word don't count: the send drops them, so the box must read past them too.
        /// </summary>
        public ComposeRoute Route(string draft, Func<string, CommsChannel> radioWord)
        {
            draft = draft?.TrimStart();
            if (CommsComposePrefix.TrySplit(draft, out string token, out string rest))
            {
                if (OocChatFormat.TrySplitPm(token, rest, out string target, out string text))
                {
                    return new ComposeRoute(OocChannel.Help, null, text, target);
                }

                if (OocChatFormat.TryParseComposeWord(token, out OocChannel word))
                {
                    return new ComposeRoute(word, null, rest);
                }

                // An announcement needs no voice: a ghost admin can make one, and the server refuses everyone else.
                CommsChannel radio = radioWord?.Invoke(token);
                if (radio != null && (CanSpeak || radio.Kind == CommsChannelKind.Announcement))
                {
                    return new ComposeRoute(null, radio, rest);
                }
            }

            // Only in character: out of character ";)" is a smile, not a line for General.
            if (CanSpeak && !CurrentOoc.HasValue && CommsComposePrefix.TrySplitKey(draft, out string key, out string said))
            {
                CommsChannel radio = key == OwnDepartmentKey ? OwnDepartment(radioWord) : radioWord?.Invoke(key);
                if (radio != null)
                {
                    return new ComposeRoute(null, radio, said);
                }
            }

            return new ComposeRoute(CurrentOoc, CurrentOoc.HasValue ? null : CurrentRadio, draft);
        }

        /// <summary>
        /// What <c>:h</c> opens: the one department the headset carries; Command on one that carries several, as the Captain's;
        /// its first channel on one with none. Without a headset it is General, which the server refuses with a notice: the
        /// line must not be said aloud instead.
        /// </summary>
        private CommsChannel OwnDepartment(Func<string, CommsChannel> radioWord)
        {
            List<CommsChannel> departments = _radios.FindAll(radio => radio.IsDepartment);
            if (departments.Count == 1)
            {
                return departments[0];
            }

            CommsChannel command = departments.Count > 1 ? _radios.Find(radio => radio.AnswersTo(CommsChannel.CommandKey)) : null;
            if (command != null)
            {
                return command;
            }

            return HasRadios ? _radios[0] : radioWord?.Invoke(CommsChannel.GeneralKey);
        }

        /// <summary>
        /// The lobby and Escape Chat tab's send: no speech or radios there, so only an admin's /pm and the OOC slash
        /// words choose; otherwise the tab's <paramref name="selected"/> channel. Without this, "/pm bob ..." typed
        /// there would go out to everyone as OOC.
        /// </summary>
        public static ComposeRoute RouteChatTab(OocChannel selected, string draft)
        {
            if (CommsComposePrefix.TrySplit(draft, out string token, out string rest))
            {
                if (OocChatFormat.TrySplitPm(token, rest, out string target, out string text))
                    return new ComposeRoute(OocChannel.Help, null, text, target);
                if (OocChatFormat.TryParseComposeWord(token, out OocChannel word))
                    return new ComposeRoute(word, null, rest);
            }

            return new ComposeRoute(selected, null, draft);
        }
    }

    /// <summary>One line's destination: out of character, a radio (or an announcement), or neither for local speech.</summary>
    public readonly struct ComposeRoute
    {
        public readonly OocChannel? Ooc;
        public readonly CommsChannel Radio;

        /// <summary>The text to send: after the slash word if one chose the route, else the whole draft.</summary>
        public readonly string Body;

        /// <summary>An admin's /pm: the player to answer. Null otherwise.</summary>
        public readonly string Target;

        /// <summary>A line starting with a star, in character. It stays in the room whatever radio is picked. An announcement may open with stars.</summary>
        public bool IsEmote => !Ooc.HasValue && (Radio == null || Radio.Kind != CommsChannelKind.Announcement) && EmoteParser.IsEmote(Body);

        public ComposeRoute(OocChannel? ooc, CommsChannel radio, string body, string target = null)
        {
            Ooc = ooc;
            Radio = radio;
            Body = body ?? string.Empty;
            Target = target;
        }
    }
}
