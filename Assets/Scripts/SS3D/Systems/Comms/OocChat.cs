using System;
using System.Collections.Generic;
using System.Text;
using FishNet.Broadcast;
using FishNet.CodeGenerating;
using SS3D.Permissions;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Non-diegetic chat channels (comms.md §7), shown in the HUD's right-edge column in a round and in the
    /// lobby/Escape Chat tab.
    /// </summary>
    public enum OocChannel : byte
    {
        /// <summary>Every connected player.</summary>
        Ooc = 0,
        /// <summary>Spawned players near the sender's body; not kept in history.</summary>
        Looc = 1,
        /// <summary>Administrators only.</summary>
        Admin = 2,
        /// <summary>Ghosts and observers, plus administrators (observer.md §4); not kept in history, so the living never get it replayed.</summary>
        Dead = 3,
        /// <summary>
        /// Admin help (admin-tools.md §3): a player writes to every online admin (AHELP); an admin answers one player,
        /// or writes to them first (PM, with <see cref="OocChatMessage.Recipient"/>). Never muted, never kept in history.
        /// </summary>
        Help = 4,
        /// <summary>
        /// What the player saw done around them (action-messages.md §6): the client writes these into its own log
        /// (<see cref="ClientChatLog"/>). Never sent, and the server refuses a line that claims it.
        /// </summary>
        Action = 5,
        /// <summary>
        /// What the player heard said around them (comms.md §9): spoken, whispered or shouted, at the tier they heard it. The
        /// client's own, like <see cref="Action"/>.
        /// </summary>
        Local = 6,
        /// <summary>What the player heard on a radio (comms.md §9), and the feed lines only they got. The client's own, like <see cref="Action"/>.</summary>
        Radio = 7,
    }

    /// <summary>Why the server refuses a chat line; <see cref="None"/> lets it through.</summary>
    public enum OocRefusal : byte
    {
        None = 0,
        /// <summary>Admin chat from a non-admin.</summary>
        NoAccess = 1,
        /// <summary>OOC while an admin has muted it (round-config.md §2).</summary>
        Muted = 2,
        /// <summary>Dead chat from the living.</summary>
        NotDead = 3,
        /// <summary>LOOC from a ghost: the living around it would hear the dead.</summary>
        DeadCannotLooc = 4,
    }

    /// <summary>Server → client chat line. <see cref="Id"/> is a per-server-session sequence used to dedupe history.</summary>
    public struct OocChatMessage : IBroadcast
    {
        public long Id;
        public OocChannel Channel;
        /// <summary>Sender ckey; empty for system notices.</summary>
        public string Sender;
        public ServerRoleTypes SenderRole;
        public string Text;
        public long UnixSeconds;
        public bool IsSystem;
        /// <summary>
        /// The sender's character: on LOOC shown as "Character (account)", on dead chat alone (the character the ghost
        /// joined as). Empty on every other channel, and for someone who only ever observed.
        /// </summary>
        public string Character;
        /// <summary>
        /// Stays in the HUD column until the player dismisses it, with the bwoink: an admin's message to this player
        /// (comms.md §7). Set only on the copy the player gets.
        /// </summary>
        public bool Persistent;
        /// <summary>Admin help: the player an admin wrote to (a PM). Empty for a player's AHELP and every other channel.</summary>
        public string Recipient;
        /// <summary>
        /// Set by the server on history it replays to a joining player, so the HUD column files it in the log
        /// instead of flashing it up. Marked here rather than told by timestamp, since the client's clock may be off.
        /// </summary>
        public bool Replay;
        /// <summary>
        /// Dead chat: the object id of the ghost that said it, so ghosts around it see a bubble over it (comms.md §7);
        /// -1 for an observer with no ghost and on every other channel.
        /// </summary>
        public int SpeakerObjectId;
        /// <summary>A heard line's tag when it isn't its channel's: the radio channel's name, or how a voice was used. Never sent.</summary>
        [ExcludeSerialization]
        public string Heading;
        /// <summary>A radio line's <see cref="CommsChannel.Id"/>, which colours it; null for a feed line on no channel. Never sent.</summary>
        [ExcludeSerialization]
        public string RadioId;
    }

    /// <summary>Client → server chat request; the server resolves the sender from the connection.</summary>
    public struct OocChatSendMessage : IBroadcast
    {
        public OocChannel Channel;
        public string Text;
        /// <summary>Admin help from an admin: the ckey of the player to answer. Ignored from anyone else.</summary>
        public string Target;
    }

    /// <summary>Client → server: replay the OOC (and, for admins, Admin) history to the sender.</summary>
    public struct OocChatHistoryRequest : IBroadcast
    {
        /// <summary>Highest id the client already holds; only newer lines are replayed.</summary>
        public long AfterId;
    }

    /// <summary>Pure validation rules for OOC chat (EditMode-tested).</summary>
    public static class OocChatRules
    {
        public const int MaxLength = 256;
        public const float LoocRange = 10f;

        /// <summary>Strips control characters, collapses whitespace runs and clamps length.</summary>
        public static bool TryNormalize(string text, out string normalized)
        {
            normalized = null;
            if (string.IsNullOrWhiteSpace(text)) return false;

            StringBuilder builder = new(Math.Min(text.Length, MaxLength));
            bool pendingSpace = false;
            foreach (char c in text)
            {
                if (char.IsWhiteSpace(c) || char.IsControl(c))
                {
                    pendingSpace = builder.Length > 0;
                    continue;
                }

                if (pendingSpace) builder.Append(' ');
                pendingSpace = false;
                builder.Append(c);
                if (builder.Length >= MaxLength) break;
            }

            if (builder.Length == 0) return false;
            normalized = builder.ToString();
            return true;
        }

        /// <summary>A channel a player can write in; those of <see cref="IsInWorld"/> are the client's own.</summary>
        public static bool IsValidChannel(OocChannel channel) => !IsInWorld(channel) && Enum.IsDefined(typeof(OocChannel), channel);

        /// <summary>
        /// What happened in the world and the client put in its own log: heard, or seen done. It showed there as it happened, so
        /// the column only recalls it.
        /// </summary>
        public static bool IsInWorld(OocChannel channel) => channel is OocChannel.Action or OocChannel.Local or OocChannel.Radio;

        public static bool KeepsHistory(OocChannel channel) => channel is OocChannel.Ooc or OocChannel.Admin;

        public const string MutedNotice = "OOC is muted by an admin. LOOC and dead chat still work.";

        /// <summary>
        /// Server: may a player with <paramref name="role"/> post on <paramref name="channel"/>? Admins may post OOC
        /// while it's muted, so they can say why. Dead chat is for whoever reads it (<see cref="ReadsDeadChat"/>).
        /// </summary>
        public static OocRefusal CanPost(OocChannel channel, ServerRoleTypes role, bool oocMuted, bool isDead, bool readsDeadChat)
        {
            bool admin = role >= ServerRoleTypes.Administrator;
            return channel switch
            {
                OocChannel.Admin when !admin => OocRefusal.NoAccess,
                OocChannel.Ooc when oocMuted && !admin => OocRefusal.Muted,
                OocChannel.Dead when !readsDeadChat => OocRefusal.NotDead,
                OocChannel.Looc when isDead => OocRefusal.DeadCannotLooc,
                _ => OocRefusal.None,
            };
        }

        /// <summary>
        /// Who reads (and may write) dead chat (observer.md §4): ghosts and observers; and admins, except while they
        /// play a living body, when it's off unless they turned it on for that body. A new body starts with it off.
        /// </summary>
        public static bool ReadsDeadChat(bool isDead, bool admin, bool playingLivingBody, bool turnedOnForThisBody) =>
            isDead || (admin && (!playingLivingBody || turnedOnForThisBody));

        /// <summary>What a living admin who tries dead chat with it off is told.</summary>
        public const string AdminDeadChatOffNotice = "Dead chat is off while you're playing. Type deadchat in the console to turn it on for this life.";

        /// <summary>The notice the sender gets for a refusal; null when nothing is said (an admin channel probe).</summary>
        public static string RefusalNotice(OocRefusal refusal) => refusal switch
        {
            OocRefusal.Muted => MutedNotice,
            OocRefusal.NotDead => "Dead chat is for ghosts and observers.",
            OocRefusal.DeadCannotLooc => "Ghosts can't use LOOC; use dead chat.",
            _ => null,
        };
    }

    /// <summary>How a chat line reads, shared by the HUD column, the compose box and the lobby Chat tab (EditMode-tested).</summary>
    public static class OocChatFormat
    {
        public static string Tag(OocChannel channel) => channel switch
        {
            OocChannel.Looc => "LOOC",
            OocChannel.Admin => "ADMIN",
            OocChannel.Dead => "DEAD",
            OocChannel.Help => "AHELP",
            OocChannel.Action => "ACTION",
            OocChannel.Local => "LOCAL",
            OocChannel.Radio => "RADIO",
            _ => "OOC",
        };

        /// <summary>A line's tag: as its channel's, except an admin's message to one player reads PM and a heard line may have its own.</summary>
        public static string Tag(OocChatMessage message) =>
            !string.IsNullOrEmpty(message.Heading) ? message.Heading
            : message.Channel == OocChannel.Help && !string.IsNullOrEmpty(message.Recipient) ? "PM"
            : Tag(message.Channel);

        /// <summary>
        /// The lowercase name used in style classes: <c>ooc</c>, <c>looc</c>, <c>admin</c>, <c>dead</c>, <c>ahelp</c>, <c>action</c>,
        /// <c>local</c>, <c>radio</c>.
        /// </summary>
        public static string ClassSuffix(OocChannel channel) => Tag(channel).ToLowerInvariant();

        /// <summary>The classes that colour a heard line, speech's or its radio channel's (Tokens/ui-heard.uss); none for any other line.</summary>
        public static string[] HeardClasses(OocChatMessage message) => message.Channel switch
        {
            OocChannel.Local => new[] { "heard--local" },
            OocChannel.Radio when string.IsNullOrEmpty(message.RadioId) => new[] { "heard--radio" },
            OocChannel.Radio => new[] { "heard--radio", "heard--radio-" + message.RadioId.ToLowerInvariant() },
            _ => Array.Empty<string>(),
        };

        /// <summary>
        /// The account name for OOC and admin chat, so OOC can't casually tie a player to who they're playing;
        /// "Character (account)" for LOOC, since it's about the people around you (comms.md §7); the character the
        /// ghost joined as for dead chat (owner, 2026-12-01), the account if they only observed; who was heard, never an account,
        /// for speech and radio. Empty for a system line and for an action line, which names who acts in its words.
        /// </summary>
        public static string SenderName(OocChatMessage message)
        {
            if (message.IsSystem || message.Channel == OocChannel.Action) return string.Empty;
            if (OocChatRules.IsInWorld(message.Channel)) return message.Character ?? string.Empty;
            string account = message.Sender ?? string.Empty;
            if (message.Channel == OocChannel.Help && !string.IsNullOrEmpty(message.Recipient)) return $"{account} → {message.Recipient}";
            if (message.Channel == OocChannel.Dead) return string.IsNullOrWhiteSpace(message.Character) ? account : message.Character;
            return message.Channel == OocChannel.Looc && !string.IsNullOrWhiteSpace(message.Character)
                ? $"{message.Character} ({account})"
                : account;
        }

        /// <summary>
        /// The slash word that sends one message to a channel from the compose box: /ooc, /looc, /dead, /admin, /ahelp.
        /// An admin's /pm takes a ckey as well, so it's parsed by <see cref="TrySplitPm"/>.
        /// </summary>
        public static bool TryParseComposeWord(string token, out OocChannel channel)
        {
            channel = OocChannel.Ooc;
            switch ((token ?? string.Empty).Trim().TrimStart('/').ToLowerInvariant())
            {
                case "ooc": channel = OocChannel.Ooc; return true;
                case "looc": channel = OocChannel.Looc; return true;
                case "dead": case "dsay": channel = OocChannel.Dead; return true;
                case "admin": case "asay": channel = OocChannel.Admin; return true;
                case "ahelp": case "adminhelp": channel = OocChannel.Help; return true;
                default: return false;
            }
        }

        /// <summary>An admin's <c>/pm ckey message</c>: <paramref name="token"/> is the slash word, <paramref name="rest"/> what follows it.</summary>
        public static bool TrySplitPm(string token, string rest, out string target, out string text)
        {
            target = null;
            text = string.Empty;
            if (!string.Equals((token ?? string.Empty).Trim().TrimStart('/'), "pm", StringComparison.OrdinalIgnoreCase)) return false;
            string trimmed = (rest ?? string.Empty).Trim();
            int space = trimmed.IndexOf(' ');
            target = space < 0 ? trimmed : trimmed.Substring(0, space);
            text = space < 0 ? string.Empty : trimmed.Substring(space + 1).Trim();
            return true;
        }
    }

    /// <summary>Per-sender sliding window: at most <see cref="MaxMessages"/> within <see cref="WindowSeconds"/>.</summary>
    public sealed class OocRateLimiter
    {
        public const int MaxMessages = 5;
        public const float WindowSeconds = 5f;

        private readonly Dictionary<string, Queue<float>> _sent = new();

        public bool TryConsume(string sender, float now)
        {
            if (!_sent.TryGetValue(sender, out Queue<float> times))
            {
                times = new Queue<float>();
                _sent[sender] = times;
            }

            while (times.Count > 0 && now - times.Peek() >= WindowSeconds) times.Dequeue();
            if (times.Count >= MaxMessages) return false;
            times.Enqueue(now);
            return true;
        }

        public void Forget(string sender) => _sent.Remove(sender);
    }

    /// <summary>Bounded chat log; oldest lines drop first.</summary>
    public sealed class OocChatHistory
    {
        private readonly int _capacity;
        private readonly LinkedList<OocChatMessage> _messages = new();

        public OocChatHistory(int capacity) => _capacity = Math.Max(1, capacity);

        public IEnumerable<OocChatMessage> Messages => _messages;

        public int Count => _messages.Count;

        public long LastId => _messages.Count > 0 ? _messages.Last.Value.Id : 0;

        /// <summary>
        /// Inserts in id order. A history replay can arrive after live lines, so older ids are
        /// placed before them; returns false for a duplicate or an id older than a full log.
        /// </summary>
        public bool Add(OocChatMessage message)
        {
            LinkedListNode<OocChatMessage> node = _messages.Last;
            while (node != null && node.Value.Id > message.Id) node = node.Previous;
            if (node != null && node.Value.Id == message.Id) return false;
            if (node == null && _messages.Count >= _capacity) return false;

            if (node == null) _messages.AddFirst(message);
            else _messages.AddAfter(node, message);
            while (_messages.Count > _capacity) _messages.RemoveFirst();
            return true;
        }

        public void Clear() => _messages.Clear();
    }
}
